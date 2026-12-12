using System.Runtime.InteropServices;
using System.Text;
using Rekit.Core.Nvidia;

namespace Rekit.Engine.Nvidia;

/// <summary>
/// NVIDIA driver settings (DRS) through nvapi64.dll. Struct layouts and function ids are from NVIDIA's public
/// nvapi.h / nvapi_interface.h (R5xx). Structures are handled as byte buffers at fixed offsets so nothing depends
/// on marshalling rules. Only runs on Windows with the NVIDIA driver; everything else reports "not available".
/// </summary>
public sealed unsafe class NvidiaDrs : INvidiaDrs
{
    // nvapi_interface.h
    private const uint IdInitialize = 0x0150e828, IdCreateSession = 0x0694d52e, IdDestroySession = 0xdad9cff8,
        IdLoadSettings = 0x375dbd6b, IdSaveSettings = 0xfcbc7e14, IdLoadFromFile = 0xd3ede889, IdSaveToFile = 0x2be25df8,
        IdCreateProfile = 0xcc176068, IdGetProfileInfo = 0x61cd6fd6, IdFindProfileByName = 0x7e4a9a0b,
        IdEnumProfiles = 0xbc371ee0, IdCreateApplication = 0x4347a9de, IdEnumApplications = 0x7fa2173a,
        IdFindApplicationByName = 0xeee566b2, IdSetSetting = 0x577dd202, IdGetSetting = 0x73bf8338,
        IdEnumSettings = 0xae3039da, IdGetSettingName = 0xd61cbe6e, IdGetBaseProfile = 0xda8466a0,
        IdDriverVersion = 0x2926aaad;

    // Status codes
    internal const int Ok = 0, EndEnumeration = -7, IncompatibleVersion = -9, InvalidUserPrivilege = -137,
        SettingNotFound = -160, ProfileNotFound = -163, ExecutableNotFound = -166, ExecutableInUse = -167;

    // NVDRS_SETTING_V1 (12320 bytes)
    internal const int SettingSize = 12320, SName = 4, SId = 4100, SType = 4104, SLocation = 4108,
        SIsCurrentPredefined = 4112, SCurrent = 8220;
    internal const uint SettingVer = SettingSize | (1u << 16);
    // NVDRS_PROFILE_V1 (4116 bytes)
    internal const int ProfileSize = 4116, PName = 4, PIsPredefined = 4104, PNumApps = 4108, PNumSettings = 4112;
    internal const uint ProfileVer = ProfileSize | (1u << 16);
    // NVDRS_APPLICATION V1..V4: same field offsets, the struct only grows.
    internal static readonly (int Size, uint Ver)[] AppVersions = [(20492, 4), (16396, 3), (16392, 2), (12296, 1)];
    internal const int AIsPredefined = 4, AName = 8, AFriendly = 4104, ALauncher = 8200;
    private const int Unicode = 2048; // NvAPI_UnicodeString = NvU16[2048]

    private readonly delegate* unmanaged[Cdecl]<uint, IntPtr> _query;
    private int _appIndex = -1;

    public bool IsAvailable { get; }
    public string? DriverVersion { get; }

    public NvidiaDrs()
    {
        if (!OperatingSystem.IsWindows() || !NativeLibrary.TryLoad("nvapi64.dll", out var lib)) return;
        if (!NativeLibrary.TryGetExport(lib, "nvapi_QueryInterface", out var q)) return;
        _query = (delegate* unmanaged[Cdecl]<uint, IntPtr>)q;
        var init = Fn(IdInitialize);
        if (init == IntPtr.Zero || ((delegate* unmanaged[Cdecl]<int>)init)() != Ok) return;
        IsAvailable = true;
        var dv = Fn(IdDriverVersion);
        if (dv != IntPtr.Zero)
        {
            uint ver;
            var branch = stackalloc byte[64];
            if (((delegate* unmanaged[Cdecl]<uint*, byte*, int>)dv)(&ver, branch) == Ok)
                DriverVersion = $"{ver / 100}.{ver % 100:00}";
        }
    }

    private IntPtr Fn(uint id) => _query((uint)id);

    private IntPtr Need(uint id)
    {
        var p = Fn(id);
        return p != IntPtr.Zero ? p : throw new NvidiaException($"This driver doesn't offer NvAPI function 0x{id:x8}.", 0);
    }

    private static void Check(int status, string what)
    {
        if (status != Ok) throw new NvidiaException($"{what} failed ({Describe(status)})", status);
    }

    internal static string Describe(int status) => status switch
    {
        InvalidUserPrivilege => "Rekit needs to run as administrator to save NVIDIA settings",
        -6 => "no NVIDIA GPU found",
        ProfileNotFound => "profile not found",
        SettingNotFound => "setting not found",
        ExecutableInUse => "the program already belongs to another profile",
        _ => $"NvAPI status {status}",
    };

    // ---------- session ----------

    private IntPtr Open(bool load = true)
    {
        if (!IsAvailable) throw new NvidiaException("The NVIDIA driver isn't installed.", -6);
        IntPtr h;
        Check(((delegate* unmanaged[Cdecl]<IntPtr*, int>)Need(IdCreateSession))(&h), "Opening the NVIDIA settings");
        if (load)
        {
            var st = ((delegate* unmanaged[Cdecl]<IntPtr, int>)Need(IdLoadSettings))(h);
            if (st != Ok) { Close(h); Check(st, "Loading the NVIDIA settings"); }
        }
        return h;
    }

    private void Close(IntPtr h) => ((delegate* unmanaged[Cdecl]<IntPtr, int>)Need(IdDestroySession))(h);

    private void Save(IntPtr h) =>
        Check(((delegate* unmanaged[Cdecl]<IntPtr, int>)Need(IdSaveSettings))(h), "Saving the NVIDIA settings");

    // ---------- export ----------

    public NvidiaCapture ExportCustomized()
    {
        var cap = new NvidiaCapture { DriverVersion = DriverVersion, CapturedAt = DateTime.UtcNow };
        var h = Open();
        try
        {
            var baseName = ProfileName(h, BaseProfile(h));
            for (uint i = 0; ; i++)
            {
                IntPtr p;
                var st = ((delegate* unmanaged[Cdecl]<IntPtr, uint, IntPtr*, int>)Need(IdEnumProfiles))(h, i, &p);
                if (st == EndEnumeration) break;
                Check(st, "Listing NVIDIA profiles");
                var info = ProfileInfo(h, p);
                var prof = new NvProfile
                {
                    Name = ReadString(info, PName),
                    IsPredefined = Bit(info, PIsPredefined),
                };
                prof.IsBase = prof.Name == baseName;
                var nSettings = BitConverter.ToUInt32(info, PNumSettings);
                if (nSettings > 0)
                    foreach (var s in Settings(h, p, nSettings))
                    {
                        // Customized = stored in this profile and not the driver's predefined value.
                        if (BitConverter.ToUInt32(s, SLocation) != 0 || Bit(s, SIsCurrentPredefined)) continue;
                        var type = (NvSettingType)BitConverter.ToUInt32(s, SType);
                        if (type == NvSettingType.Binary) { cap.SkippedBinary++; continue; }
                        var id = BitConverter.ToUInt32(s, SId);
                        var set = new NvSetting { Id = id, Type = type, Name = SettingName(id) ?? NullIfEmpty(ReadString(s, SName)) };
                        if (type == NvSettingType.Dword) set.DwordValue = BitConverter.ToUInt32(s, SCurrent);
                        else set.StringValue = ReadString(s, SCurrent);
                        prof.Settings.Add(set);
                    }
                var nApps = BitConverter.ToUInt32(info, PNumApps);
                if (nApps > 0)
                    foreach (var a in Applications(h, p, nApps))
                    {
                        if (prof.IsPredefined && Bit(a, AIsPredefined)) continue; // only programs the user added
                        prof.Apps.Add(new NvApp
                        {
                            AppName = ReadString(a, AName),
                            FriendlyName = NullIfEmpty(ReadString(a, AFriendly)),
                            Launcher = NullIfEmpty(ReadString(a, ALauncher)),
                        });
                    }
                if (prof.Settings.Count > 0 || prof.Apps.Count > 0 || !prof.IsPredefined) cap.Profiles.Add(prof);
            }
        }
        finally { Close(h); }
        return cap;
    }

    private IntPtr BaseProfile(IntPtr h)
    {
        IntPtr p;
        Check(((delegate* unmanaged[Cdecl]<IntPtr, IntPtr*, int>)Need(IdGetBaseProfile))(h, &p), "Finding the global settings");
        return p;
    }

    private byte[] ProfileInfo(IntPtr h, IntPtr p)
    {
        var b = new byte[ProfileSize];
        BitConverter.TryWriteBytes(b.AsSpan(0), ProfileVer);
        fixed (byte* pb = b)
            Check(((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte*, int>)Need(IdGetProfileInfo))(h, p, pb), "Reading an NVIDIA profile");
        return b;
    }

    private string ProfileName(IntPtr h, IntPtr p) => ReadString(ProfileInfo(h, p), PName);

    private List<byte[]> Settings(IntPtr h, IntPtr p, uint count)
    {
        var buf = new byte[SettingSize * count];
        for (var i = 0; i < count; i++) BitConverter.TryWriteBytes(buf.AsSpan(i * SettingSize), SettingVer);
        var n = count;
        int st;
        fixed (byte* pb = buf)
            st = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint*, byte*, int>)Need(IdEnumSettings))(h, p, 0, &n, pb);
        if (st == EndEnumeration) return [];
        Check(st, "Reading NVIDIA settings");
        return Enumerable.Range(0, (int)n).Select(i => buf.AsSpan(i * SettingSize, SettingSize).ToArray()).ToList();
    }

    private IEnumerable<byte[]> Applications(IntPtr h, IntPtr p, uint count)
    {
        var start = _appIndex < 0 ? 0 : _appIndex;
        for (var v = start; v < AppVersions.Length; v++)
        {
            var (size, ver) = AppVersions[v];
            var buf = new byte[size * count];
            for (var i = 0; i < count; i++) BitConverter.TryWriteBytes(buf.AsSpan(i * size), (uint)size | (ver << 16));
            var n = count;
            int st;
            fixed (byte* pb = buf)
                st = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, uint*, byte*, int>)Need(IdEnumApplications))(h, p, 0, &n, pb);
            if (st == IncompatibleVersion) continue;
            if (st == EndEnumeration) return [];
            Check(st, "Reading NVIDIA profile programs");
            _appIndex = v;
            return Enumerable.Range(0, (int)n).Select(i => buf.AsSpan(i * size, size).ToArray()).ToList();
        }
        throw new NvidiaException("This driver's program list format isn't supported.", IncompatibleVersion);
    }

    private string? SettingName(uint id)
    {
        var f = Fn(IdGetSettingName);
        if (f == IntPtr.Zero) return null;
        var b = new byte[Unicode * 2];
        fixed (byte* pb = b)
            if (((delegate* unmanaged[Cdecl]<uint, byte*, int>)f)(id, pb) != Ok) return null;
        return NullIfEmpty(ReadString(b, 0));
    }

    // ---------- apply ----------

    public NvApplyResult Apply(NvidiaCapture capture)
    {
        int applied = 0, unchanged = 0, created = 0;
        var problems = new List<string>();
        var h = Open();
        try
        {
            foreach (var prof in capture.Profiles)
            {
                IntPtr p;
                try { p = prof.IsBase ? BaseProfile(h) : FindOrCreateProfile(h, prof, ref created); }
                catch (NvidiaException ex) { problems.Add($"{prof.Name}: {ex.Message}"); continue; }
                if (p == IntPtr.Zero)
                {
                    problems.Add($"{prof.Name}: this driver has no profile by that name, so its settings were skipped.");
                    continue;
                }
                foreach (var app in prof.Apps)
                {
                    var r = AddApp(h, p, prof.Name, app);
                    if (r is not null) problems.Add(r);
                }
                foreach (var s in prof.Settings)
                {
                    if (s.Type == NvSettingType.Binary) continue;
                    try
                    {
                        if (SetIfDifferent(h, p, s)) applied++; else unchanged++;
                    }
                    catch (NvidiaException ex) { problems.Add($"{prof.Name} / {s.Name ?? "0x" + s.Id.ToString("x8")}: {ex.Message}"); }
                }
            }
            Save(h);
        }
        catch (NvidiaException ex) { problems.Add(ex.Message); applied = 0; }
        finally { Close(h); }
        return new NvApplyResult(applied, unchanged, created, problems);
    }

    private IntPtr FindOrCreateProfile(IntPtr h, NvProfile prof, ref int created)
    {
        var name = Unicode16(prof.Name);
        IntPtr p;
        int st;
        fixed (byte* pn = name)
            st = ((delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr*, int>)Need(IdFindProfileByName))(h, pn, &p);
        if (st == Ok) return p;
        if (st != ProfileNotFound) Check(st, "Finding a profile");
        if (prof.IsPredefined) return IntPtr.Zero;
        var info = new byte[ProfileSize];
        BitConverter.TryWriteBytes(info.AsSpan(0), ProfileVer);
        WriteString(info, PName, prof.Name);
        fixed (byte* pi = info)
            Check(((delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr*, int>)Need(IdCreateProfile))(h, pi, &p), "Creating the profile");
        created++;
        return p;
    }

    private string? AddApp(IntPtr h, IntPtr p, string profile, NvApp app)
    {
        var (size, ver) = AppVersions[_appIndex < 0 ? 0 : _appIndex];
        var name = Unicode16(app.AppName);
        var found = new byte[size];
        BitConverter.TryWriteBytes(found.AsSpan(0), (uint)size | (ver << 16));
        IntPtr owner;
        int st;
        fixed (byte* pn = name) fixed (byte* pf = found)
            st = ((delegate* unmanaged[Cdecl]<IntPtr, byte*, IntPtr*, byte*, int>)Need(IdFindApplicationByName))(h, pn, &owner, pf);
        if (st == Ok)
        {
            var ownerName = ProfileName(h, owner);
            return ownerName == profile ? null : $"{app.AppName} already belongs to the profile \"{ownerName}\" in this driver, so it stays there.";
        }
        if (st != ExecutableNotFound && st != IncompatibleVersion) return $"{app.AppName}: {Describe(st)}";

        for (var v = _appIndex < 0 ? 0 : _appIndex; v < AppVersions.Length; v++)
        {
            (size, ver) = AppVersions[v];
            var a = new byte[size];
            BitConverter.TryWriteBytes(a.AsSpan(0), (uint)size | (ver << 16));
            WriteString(a, AName, app.AppName);
            if (app.FriendlyName is not null) WriteString(a, AFriendly, app.FriendlyName);
            if (app.Launcher is not null) WriteString(a, ALauncher, app.Launcher);
            fixed (byte* pa = a)
                st = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte*, int>)Need(IdCreateApplication))(h, p, pa);
            if (st == IncompatibleVersion) continue;
            _appIndex = v;
            return st == Ok ? null : $"{app.AppName}: {Describe(st)}";
        }
        return $"{app.AppName}: this driver's program format isn't supported.";
    }

    private bool SetIfDifferent(IntPtr h, IntPtr p, NvSetting s)
    {
        var cur = new byte[SettingSize];
        BitConverter.TryWriteBytes(cur.AsSpan(0), SettingVer);
        int st;
        fixed (byte* pc = cur)
            st = ((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, uint, byte*, int>)Need(IdGetSetting))(h, p, s.Id, pc);
        if (st == Ok && BitConverter.ToUInt32(cur, SLocation) == 0 && Same(cur, s)) return false;
        if (st != Ok && st != SettingNotFound) Check(st, "Reading the setting");

        var b = new byte[SettingSize];
        BitConverter.TryWriteBytes(b.AsSpan(0), SettingVer);
        BitConverter.TryWriteBytes(b.AsSpan(SId), s.Id);
        BitConverter.TryWriteBytes(b.AsSpan(SType), (uint)s.Type);
        if (s.Type == NvSettingType.Dword) BitConverter.TryWriteBytes(b.AsSpan(SCurrent), s.DwordValue ?? 0);
        else WriteString(b, SCurrent, s.StringValue ?? "");
        fixed (byte* pb = b)
            Check(((delegate* unmanaged[Cdecl]<IntPtr, IntPtr, byte*, int>)Need(IdSetSetting))(h, p, pb), "Setting the value");
        return true;
    }

    internal static bool Same(byte[] cur, NvSetting s) => s.Type == NvSettingType.Dword
        ? BitConverter.ToUInt32(cur, SCurrent) == (s.DwordValue ?? 0)
        : ReadString(cur, SCurrent) == (s.StringValue ?? "");

    // ---------- whole database ----------

    public void SaveDatabase(string file)
    {
        var h = Open();
        try
        {
            var f = Unicode16(file);
            fixed (byte* pf = f)
                Check(((delegate* unmanaged[Cdecl]<IntPtr, byte*, int>)Need(IdSaveToFile))(h, pf), "Backing up the NVIDIA settings");
        }
        finally { Close(h); }
    }

    public void LoadDatabase(string file)
    {
        var h = Open(load: false);
        try
        {
            var f = Unicode16(file);
            fixed (byte* pf = f)
                Check(((delegate* unmanaged[Cdecl]<IntPtr, byte*, int>)Need(IdLoadFromFile))(h, pf), "Loading the NVIDIA settings backup");
            Save(h);
        }
        finally { Close(h); }
    }

    // ---------- helpers ----------

    internal static bool Bit(byte[] b, int offset) => (BitConverter.ToUInt32(b, offset) & 1) != 0;

    internal static string ReadString(byte[] b, int offset)
    {
        var span = MemoryMarshal.Cast<byte, char>(b.AsSpan(offset, Math.Min(Unicode * 2, b.Length - offset)));
        var end = span.IndexOf('\0');
        return new string(end < 0 ? span : span[..end]);
    }

    internal static void WriteString(byte[] b, int offset, string s)
    {
        if (s.Length >= Unicode) s = s[..(Unicode - 1)];
        Encoding.Unicode.GetBytes(s, b.AsSpan(offset));
        b[offset + s.Length * 2] = 0;
        b[offset + s.Length * 2 + 1] = 0;
    }

    internal static byte[] Unicode16(string s)
    {
        var b = new byte[Unicode * 2];
        WriteString(b, 0, s);
        return b;
    }

    private static string? NullIfEmpty(string s) => s.Length == 0 ? null : s;
}

public sealed class NvidiaException(string message, int status) : Exception(message)
{
    public int Status { get; } = status;
}
