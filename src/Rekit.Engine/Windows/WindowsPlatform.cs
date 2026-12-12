using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Microsoft.Win32;
using Rekit.Inventory.Windows;

namespace Rekit.Engine.Windows;

[SupportedOSPlatform("windows")]
public sealed partial class WindowsPlatform : IPlatform
{
    public const string ResumeTaskName = "Rekit Resume";
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(30) };
    private readonly IProcessRunner _proc;

    public WindowsPlatform(IProcessRunner proc) => _proc = proc;

    public bool IsElevated
    {
        get
        {
            using var id = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
        }
    }

    public async Task<bool> HasInternetAsync(CancellationToken ct)
    {
        // Windows' own connectivity probe host.
        foreach (var url in new[] { "http://www.msftconnecttest.com/connecttest.txt", "https://cdn.winget.microsoft.com/cache/source.msix" })
        {
            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                cts.CancelAfter(TimeSpan.FromSeconds(10));
                using var req = new HttpRequestMessage(HttpMethod.Head, url);
                using var resp = await Http.SendAsync(req, cts.Token);
                if ((int)resp.StatusCode < 500) return true;
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        }
        return false;
    }

    private static string Bare(string exe) => Path.GetFileNameWithoutExtension(exe);

    public bool IsProcessRunning(string exeName) => Process.GetProcessesByName(Bare(exeName)).Length > 0;

    public async Task<bool> CloseProcessAsync(string exeName, TimeSpan grace, CancellationToken ct)
    {
        var procs = Process.GetProcessesByName(Bare(exeName));
        foreach (var p in procs) { try { p.CloseMainWindow(); } catch { } }
        var until = DateTime.UtcNow + grace;
        while (DateTime.UtcNow < until && IsProcessRunning(exeName)) await Task.Delay(500, ct);
        foreach (var p in Process.GetProcessesByName(Bare(exeName))) { try { p.Kill(entireProcessTree: true); } catch { } }
        await Task.Delay(1000, ct);
        return !IsProcessRunning(exeName);
    }

    public bool StartDetached(string fileName, string arguments)
    {
        try { Process.Start(new ProcessStartInfo(fileName, arguments) { UseShellExecute = true }); return true; }
        catch { return false; }
    }

    [LibraryImport("shell32.dll", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int SHSetKnownFolderPath(in Guid rfid, uint dwFlags, IntPtr hToken, string pszPath);

    public void SetKnownFolder(string name, string path)
    {
        if (!WindowsSystemInfo.KnownFolders.TryGetValue(name, out var id)) throw new ArgumentException("Unknown folder " + name);
        Directory.CreateDirectory(path);
        var hr = SHSetKnownFolderPath(id, 0, IntPtr.Zero, path);
        if (hr != 0) Marshal.ThrowExceptionForHR(hr);
    }

    public bool IsRebootPending()
    {
        using var lm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        if (lm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Component Based Servicing\RebootPending") is { } a) { a.Dispose(); return true; }
        if (lm.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\WindowsUpdate\Auto Update\RebootRequired") is { } b) { b.Dispose(); return true; }
        using var sm = lm.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Session Manager");
        return sm?.GetValue("PendingFileRenameOperations") is string[] { Length: > 0 };
    }

    public void RefreshPath()
    {
        var machine = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.Machine) ?? "";
        var user = Environment.GetEnvironmentVariable("PATH", EnvironmentVariableTarget.User) ?? "";
        Environment.SetEnvironmentVariable("PATH", machine + ";" + user);
    }

    private static string Ps(string s) => "'" + s.Replace("'", "''") + "'";

    public async Task<bool> RegisterResumeAsync(string exe, string arguments, CancellationToken ct)
    {
        var script = $"""
            $a = New-ScheduledTaskAction -Execute {Ps(exe)} -Argument {Ps(arguments)}
            $t = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
            $p = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Highest
            $s = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 12)
            Register-ScheduledTask -TaskName {Ps(ResumeTaskName)} -Action $a -Trigger $t -Principal $p -Settings $s -Force | Out-Null
            """;
        var r = await _proc.RunAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", script], TimeSpan.FromMinutes(2), ct);
        return r.Started && r.ExitCode == 0;
    }

    public Task UnregisterResumeAsync(CancellationToken ct) =>
        _proc.RunAsync("powershell.exe", ["-NoProfile", "-Command", $"Unregister-ScheduledTask -TaskName {Ps(ResumeTaskName)} -Confirm:$false -ErrorAction SilentlyContinue"], TimeSpan.FromMinutes(1), ct);

    /// <summary>
    /// Per-user installers must not run elevated or they install into the admin's profile (spec §10). From an
    /// elevated Rekit we hand the command to a one-off scheduled task that runs with the signed-in user's limited token.
    /// </summary>
    public async Task<ProcessResult> RunDeElevatedAsync(string fileName, string arguments, TimeSpan timeout, CancellationToken ct)
    {
        if (!IsElevated) return await _proc.RunAsync(fileName, SplitArgs(arguments), timeout, ct);
        var name = "Rekit Install " + Guid.NewGuid().ToString("N")[..8];
        var script = $$"""
            $ErrorActionPreference = 'Stop'
            $a = New-ScheduledTaskAction -Execute {{Ps(fileName)}} -Argument {{Ps(arguments)}}
            $p = New-ScheduledTaskPrincipal -UserId $env:USERNAME -LogonType Interactive -RunLevel Limited
            Register-ScheduledTask -TaskName {{Ps(name)}} -Action $a -Principal $p -Force | Out-Null
            try {
              Start-ScheduledTask -TaskName {{Ps(name)}}
              Start-Sleep -Seconds 2
              $deadline = (Get-Date).AddSeconds({{(int)timeout.TotalSeconds}})
              while ((Get-ScheduledTask -TaskName {{Ps(name)}}).State -eq 'Running' -and (Get-Date) -lt $deadline) { Start-Sleep -Seconds 2 }
              $info = Get-ScheduledTaskInfo -TaskName {{Ps(name)}}
              exit [int]$info.LastTaskResult
            } finally { Unregister-ScheduledTask -TaskName {{Ps(name)}} -Confirm:$false }
            """;
        return await _proc.RunAsync("powershell.exe", ["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", script], timeout + TimeSpan.FromMinutes(2), ct);
    }

    public static List<string> SplitArgs(string args)
    {
        var list = new List<string>();
        var cur = new System.Text.StringBuilder();
        var quoted = false;
        foreach (var c in args)
        {
            if (c == '"') { quoted = !quoted; continue; }
            if (char.IsWhiteSpace(c) && !quoted)
            {
                if (cur.Length > 0) { list.Add(cur.ToString()); cur.Clear(); }
                continue;
            }
            cur.Append(c);
        }
        if (cur.Length > 0) list.Add(cur.ToString());
        return list;
    }

    public async Task DownloadAsync(string url, string dest, CancellationToken ct)
    {
        if (!url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Only https downloads are allowed.");
        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
        var tmp = dest + ".part";
        using (var resp = await Http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            await using var src = await resp.Content.ReadAsStreamAsync(ct);
            await using var fs = File.Create(tmp);
            await src.CopyToAsync(fs, ct);
        }
        File.Move(tmp, dest, overwrite: true);
    }
}
