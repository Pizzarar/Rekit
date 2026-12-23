using Rekit.Core.Manifest;
using Rekit.Core.Report;
using Rekit.Core.Settings;
using Rekit.Core.Text;
using Rekit.Engine.Bundle;
using Rekit.Engine.Priority;
using Rekit.Engine.Restore.Steps;

namespace Rekit.Engine.Docs;

/// <summary>checklist.html / checklist.md: everything to do before the wipe, during setup and by hand after (spec §11).</summary>
public static class ChecklistBuilder
{
    public static readonly string[] BrowserIds = ["Google.Chrome", "Mozilla.Firefox", "Microsoft.Edge", "Brave.Brave", "Opera.Opera", "Opera.OperaGX", "Vivaldi.Vivaldi"];

    /// <summary>NVIDIA Control Panel pages that aren't in the driver profile database, so Rekit can't carry them.</summary>
    public static readonly string[] NvidiaOutsideDrs =
    [
        "Change resolution: resolution, refresh rate, output colour depth, output colour format and output dynamic range (Full/Limited), per monitor.",
        "Adjust desktop colour settings: digital vibrance, brightness, contrast, gamma and hue.",
        "Adjust desktop size and position: scaling mode, 'perform scaling on' (GPU or display) and override scaling.",
        "Set up G-SYNC: the enable tick box and windowed/full-screen choice (the 'Monitor Technology' 3D setting itself is restored).",
        "Set up multiple displays, Surround and the PhysX processor choice.",
        "Video colour and image settings.",
        "Developer > Manage GPU performance counters.",
        "NVIDIA App: overlay, Instant Replay, filters and other app settings (sign in to the NVIDIA App to bring some back).",
    ];

    public static ReportDocument Build(RekitManifest m, BundleLayout b, IFileSystem? fs = null)
    {
        var info = m.Bundle ?? new BundleInfo();
        var doc = new ReportDocument { Title = "Rekit checklist: read before you wipe" };
        doc.P($"Bundle for {m.Machine.Name} at {b.Root}, built {Format.Date(info.BuiltAt)}. Tick these off in order.");

        var problems = info.Problems.Where(p => p.Severity != "info").ToList();
        if (problems.Count > 0)
        {
            doc.H2("Fix these first");
            doc.Checklist(problems.Select(p => $"[{p.Area}] {p.Message}"));
        }

        doc.H2("Before you wipe");
        var before = new List<string>
        {
            $"Check the bundle reads back intact: Rekit.exe --verify --bundle \"{b.Root}\". Fix anything it lists.",
            $"If BitLocker or Device Encryption is on for the bundle drive ({BundleDrive(b)}), save its recovery key now (account.microsoft.com/devices/recoverykey, or manage-bde -protectors -get {BundleDrive(b)}). A fresh Windows can't open that drive without it.",
            "Windows activation: Settings > System > Activation should say the digital licence is linked to your Microsoft account. If it doesn't, sign in with your Microsoft account there first.",
            "Sign out of, or deactivate, apps with a limited number of activations (Adobe, DAWs and plugins, some games) so the seat isn't used up.",
            "Have these to hand: Microsoft account password, password manager master password, authenticator app backup, and game launcher logins.",
            "Rekit doesn't save Wi-Fi passwords. Plan to use a network cable during setup, or have the Wi-Fi password ready.",
        };
        foreach (var br in m.Apps.Where(a => BrowserIds.Contains(a.Id, StringComparer.OrdinalIgnoreCase)))
        {
            if (br.Id.Equals("Mozilla.Firefox", StringComparison.OrdinalIgnoreCase) && info.Firefox is not null)
                before.Add($"Firefox: the profile is backed up, encrypted, in {info.Firefox.File} ({info.Firefox.Files} files). Remember the password you chose; Rekit didn't save it and nobody can open the backup without it.");
            else
                before.Add($"{br.Name}: check sync is on and finished (or export bookmarks and passwords). Rekit reinstalls the browser but not its profile.");
        }
        before.Add("Know your Bitwarden master password and have your two-step login (authenticator app or key) to hand; Bitwarden is the first thing you'll sign in to.");
        foreach (var lib in m.Libraries.Where(l => l.OnOsDrive && l.GameCount > 0))
            before.Add($"{LauncherGuideStep.Name(lib.Launcher)} library {lib.Path} is on the OS drive ({lib.GameCount} game(s)). Move the games to another drive in the launcher now, or they'll need downloading again.");
        if (!info.DriversExported)
            before.Add("Drivers weren't exported. If your network adapter needs a driver Windows doesn't include, download it to the bundle drive now.");
        doc.Checklist(before);

        if (info.NotCopied.Count > 0)
        {
            doc.H3("On the Windows drive but NOT in the bundle");
            doc.P("The wipe erases these. Copy anything you want to keep to another drive, or tick it in Rekit and build again.");
            doc.Checklist(info.NotCopied);
        }

        var manual = m.Apps.Where(a => a.Source == "manual").ToList();
        if (manual.Count > 0)
        {
            doc.H3("Apps you'll reinstall by hand");
            doc.P(info.ManualInstallers.Count > 0
                ? $"{info.ManualInstallers.Count} installer(s) found in Downloads were copied to installers\\_manual."
                : "Download links where Rekit knows them:");
            doc.Checklist(manual.Select(a => a.Name + (a.Link is null ? "" : " " + a.Link)));
        }

        var assumed = m.Excluded.Where(e => e.Reason == Rekit.Inventory.Scanners.StoreScanner.InboxNote).Select(e => e.Name).ToList();
        if (assumed.Count > 0)
        {
            doc.H3("Store apps Rekit won't reinstall");
            doc.P($"Rekit takes these to be part of Windows or a driver. If you installed one yourself, get it from the Microsoft Store afterwards: {string.Join(", ", assumed)}.");
        }

        doc.H2("Installing Windows");
        var install = new List<string>
        {
            "Make the Windows installer on a separate USB stick (Microsoft's Media Creation Tool), not on the bundle drive.",
        };
        if (info.AutounattendWritten)
            install.Add("Copy autounattend.xml from the bundle to the root of that USB stick. It skips the licence and privacy pages and starts Rekit after your first sign-in. It doesn't choose a disk; setup still asks.");
        if (info.OsDisk is { } d)
            install.Add($"Wipe only the Windows disk: disk {d.Number?.ToString() ?? "?"}, {d.Model ?? "unknown model"}, {(d.SizeBytes is { } s ? Format.Bytes(s) : "unknown size")}{(d.Bus is null ? "" : ", " + d.Bus)}{(string.IsNullOrWhiteSpace(d.Serial) ? "" : ", serial " + d.Serial.Trim())}. " + (d.OtherDrives.Count == 0
                ? "In setup's disk list, delete only that disk's partitions."
                : $"{string.Join(", ", d.OtherDrives)} {(d.OtherDrives.Count == 1 ? "is" : "are")} on this same disk: do NOT delete every partition. In setup's disk list, delete only the Windows partition ({m.Machine.OsDrive}, match it by size) and keep the rest."));
        install.Add("Safest: unplug every other drive during setup. Plug the bundle drive back in before the first sign-in so Rekit can start.");
        install.Add("Use a network cable so winget can download apps straight away.");
        doc.Checklist(install);

        doc.H2("After Windows is installed");
        doc.H3("Sign back in, in this order");
        doc.P(SignInList.Why);
        doc.Checklist(SignInList.Build(m, PriorityList.Load(fs ?? NoFs.Instance, b)));
        doc.H3("Then");
        doc.Checklist(
        [
            info.AutounattendWritten
                ? $"Rekit opens by itself after the first sign-in. If it doesn't, run Rekit.exe from the bundle folder ({b.Root})."
                : $"Run Rekit.exe from the bundle folder ({b.Root}) and press Start.",
            "Let it restart when it asks; it carries on after you sign back in.",
            info.NvidiaFile is null
                ? "Install your graphics driver if Rekit didn't."
                : $"NVIDIA: Rekit puts back {info.NvidiaSettingCount} 3D setting(s) once the NVIDIA driver is installed, and waits if it isn't yet. To check afterwards: Rekit.exe --nvidia-diff --bundle \"{b.Root}\".",
            "Read restore\\report.html for anything that failed or needs you.",
            $"Changed your mind on a setting? Rekit.exe --revert-settings --bundle \"{b.Root}\" puts every Windows and NVIDIA setting Rekit changed back.",
        ]);

        doc.H2("Set again by hand");
        doc.P("Windows doesn't let tools set these reliably, so they're yours to redo:");
        doc.Checklist(SettingsCatalog.ChecklistOnly);
        if (info.NvidiaFile is not null)
        {
            doc.H3("NVIDIA Control Panel pages outside Manage 3D settings");
            doc.Checklist(NvidiaOutsideDrs);
        }
        var libs = m.Libraries.Where(l => !l.OnOsDrive && l.Launcher != "steam").ToList();
        if (libs.Count > 0)
        {
            doc.H3("Game launchers");
            doc.Checklist(libs.Select(l => $"{LauncherGuideStep.Name(l.Launcher)}: {LauncherGuideStep.Guide(l.Launcher, l.Path)}"));
        }

        var notes = m.Warnings.Where(w => w.Severity != "info").Select(w => $"[{w.Area}] {w.Message}").ToList();
        if (notes.Count > 0)
        {
            doc.H2("Scan notes");
            doc.Bullets(notes);
        }
        return doc;
    }

    private sealed class NoFs : IFileSystem
    {
        public static readonly NoFs Instance = new();
        public bool DirectoryExists(string path) => false;
        public bool FileExists(string path) => false;
        public IEnumerable<FsEntry> EnumerateEntries(string path) => [];
        public FsEntry? GetEntry(string path) => null;
        public string ReadAllText(string path) => throw new FileNotFoundException(path);
        public byte[] ReadAllBytes(string path) => throw new FileNotFoundException(path);
        public Stream OpenRead(string path) => throw new FileNotFoundException(path);
    }

    private static string BundleDrive(BundleLayout b) => Rekit.Core.Paths.PathUtil.DriveOf(b.Root) ?? b.Root;
}
