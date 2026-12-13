using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Inventory.Scanners;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class LastUsedTests
{
    private const string Count = LastUsedScanner.UserAssistPath + @"\{CEBFF5CD-ACE2-4F4F-9178-9926F41749EA}\Count";
    private static readonly DateTime Now = new(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc);

    private static FakeRegistry Assist(params (string Path, DateTime When)[] entries)
    {
        var reg = new FakeRegistry();
        foreach (var (p, w) in entries)
            reg.Set(RegHive.CurrentUser, RegView.Registry64, Count, LastUsedScanner.Rot13(p), LastUsedScanner.Record(w));
        return reg;
    }

    [Fact]
    public void Rot13_and_the_record_round_trip()
    {
        Assert.Equal("P:\\Cebtenz Svyrf\\IYP\\iyp.rkr", LastUsedScanner.Rot13(@"C:\Program Files\VLC\vlc.exe"));
        Assert.Equal(@"C:\Program Files\VLC\vlc.exe", LastUsedScanner.Rot13(LastUsedScanner.Rot13(@"C:\Program Files\VLC\vlc.exe")));
        var t = new DateTime(2025, 3, 4, 5, 6, 7, DateTimeKind.Utc);
        Assert.Equal(t, LastUsedScanner.LastRun(LastUsedScanner.Record(t)));
        Assert.Null(LastUsedScanner.LastRun(new byte[72]));
        Assert.Null(LastUsedScanner.LastRun(new byte[16]));
    }

    [Fact]
    public void Last_opened_comes_from_explorer_history_shortcuts_store_ids_and_prefetch()
    {
        var reg = Assist(
            (@"{6D809377-6AF0-444B-8957-A3773F02200E}\VideoLAN\VLC\vlc.exe", new DateTime(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc)),
            (@"{6D809377-6AF0-444B-8957-A3773F02200E}\VideoLAN\VLC\uninstall.exe", new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc)),
            (@"{A77F5D77-2E2B-44C3-A6A2-ABA601054A51}\Audacity.lnk", new DateTime(2024, 6, 1, 0, 0, 0, DateTimeKind.Utc)),
            ("Microsoft.WindowsTerminal_8wekyb3d8bbwe!App", new DateTime(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc)));
        var fs = new FakeFileSystem()
            .File(@"C:\Program Files\VideoLAN\VLC\vlc.exe")
            .File(@"C:\Program Files\VideoLAN\VLC\uninstall.exe")
            .File(@"C:\Program Files\Notepad++\notepad++.exe")
            .File(@"C:\Windows\Prefetch\NOTEPAD++.EXE-1A2B3C4D.pf", write: new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc));
        var sys = new FakeSystemInfo();
        var vlc = new AppEntry { Name = "VLC media player", InstallLocation = @"C:\Program Files\VideoLAN\VLC" };
        var npp = new AppEntry { Name = "Notepad++", ProgramDirHint = @"C:\Program Files\Notepad++" };
        var aud = new AppEntry { Name = "Audacity" };
        var term = new AppEntry { Name = "Windows Terminal", Category = AppCategory.StoreApp, PackageFamilyName = "Microsoft.WindowsTerminal_8wekyb3d8bbwe" };
        var none = new AppEntry { Name = "Nothing Known", InstallLocation = @"C:\Program Files\Nothing" };
        var lu = new LastUsedScanner(fs, reg, sys);
        var ev = lu.Read();
        Assert.True(ev.PrefetchReadable);
        lu.Apply([vlc, npp, aud, term, none], ev);

        Assert.Equal(new DateTime(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc), vlc.LastUsedUtc); // the uninstaller run doesn't count
        Assert.Equal(LastUsedScanner.ExplorerSource, vlc.LastUsedSource);
        Assert.Equal(new DateTime(2026, 11, 30, 0, 0, 0, DateTimeKind.Utc), npp.LastUsedUtc);
        Assert.Equal(LastUsedScanner.PrefetchSource, npp.LastUsedSource);
        Assert.Equal(2024, aud.LastUsedUtc!.Value.Year);
        Assert.Equal(10, term.LastUsedUtc!.Value.Day);
        Assert.Null(none.LastUsedUtc);
    }

    [Fact]
    public void Per_user_installs_match_through_the_local_appdata_folder_id()
    {
        var reg = Assist((@"{F1B32785-6FBA-4FCF-9D55-7B8E7F157091}\Programs\WinMerge\WinMergeU.exe", new DateTime(2024, 1, 15, 0, 0, 0, DateTimeKind.Utc)));
        var sys = new FakeSystemInfo();
        var wm = new AppEntry { Name = "WinMerge x64", ProgramDirHint = RegistryUninstallScanner.ProgramDirFromUninstall(sys.LocalAppData + @"\Programs\WinMerge\unins000.exe") };
        var lu = new LastUsedScanner(new FakeFileSystem(), reg, sys);
        lu.Apply([wm], lu.Read());
        Assert.Equal(2024, wm.LastUsedUtc?.Year);
    }

    [Fact]
    public void Unused_apps_are_left_out_but_steam_bitwarden_priority_and_unknown_stay()
    {
        DateTime old = Now.AddDays(-200), recent = Now.AddDays(-10);
        var vlc = new AppEntry { Name = "VLC", WingetId = "VideoLAN.VLC", LastUsedUtc = old, LastUsedSource = "x" };
        var steam = new AppEntry { Name = "Steam", Publisher = "Valve Corporation", WingetId = "Valve.Steam", LastUsedUtc = old };
        var bw = new AppEntry { Name = "Bitwarden", LastUsedUtc = old };
        var pri = new AppEntry { Name = "Discord", WingetId = "Discord.Discord", LastUsedUtc = old };
        var fresh = new AppEntry { Name = "OBS", LastUsedUtc = recent };
        var unknown = new AppEntry { Name = "Mystery" };
        var runtime = new AppEntry { Name = "VC++", Category = AppCategory.Runtime, LastUsedUtc = old };
        var n = LastUsedScanner.MarkUnused([vlc, steam, bw, pri, fresh, unknown, runtime], Now, 90, ["Valve.Steam", "Bitwarden.Bitwarden", "Discord.Discord"], untick: true);

        Assert.Equal(1, n);
        Assert.False(vlc.Include);
        Assert.StartsWith("Not opened since ", vlc.ExcludedReason);
        Assert.True(steam.Unused);
        Assert.True(steam.Include);
        Assert.True(bw.Include);
        Assert.True(pri.Include);
        Assert.True(fresh.Include && !fresh.Unused);
        Assert.True(unknown.Include && !unknown.Unused);
        Assert.True(runtime.Include && !runtime.Unused);
    }

    [Fact]
    public void Keep_unused_marks_but_unticks_nothing()
    {
        var vlc = new AppEntry { Name = "VLC", LastUsedUtc = Now.AddDays(-400) };
        Assert.Equal(0, LastUsedScanner.MarkUnused([vlc], Now, 90, [], untick: false));
        Assert.True(vlc.Unused);
        Assert.True(vlc.Include);
    }

    [Theory]
    [InlineData("\"C:\\Program Files\\VideoLAN\\VLC\\uninstall.exe\" /S", @"C:\Program Files\VideoLAN\VLC")]
    [InlineData(@"C:\Program Files\Foo\unins000.exe", @"C:\Program Files\Foo")]
    [InlineData(@"C:\Program Files\Bar\uninstall\helper.exe --uninstall", @"C:\Program Files\Bar")]
    [InlineData("MsiExec.exe /X{1234}", null)]
    [InlineData(@"C:\Windows\System32\rundll32.exe foo", null)]
    [InlineData(@"""C:\ProgramData\Package Cache\{x}\setup.exe"" /uninstall", null)]
    public void Program_folder_from_the_uninstall_command(string uninstall, string? dir) =>
        Assert.Equal(dir, RegistryUninstallScanner.ProgramDirFromUninstall(uninstall));
}

public class BigItemTests
{
    private const long MB = 1024 * 1024, GB = 1024 * MB;

    private static (FakeFileSystem Fs, FakeSystemInfo Sys, ScanResult Scan) Machine()
    {
        var fs = new FakeFileSystem()
            .File(@"C:\Users\aub\Documents\Projects\video.mp4", length: 2 * GB)
            .File(@"C:\Users\aub\Documents\ubuntu.iso", length: 3 * GB)
            .File(@"C:\Users\aub\Documents\notes.txt", "hi")
            .File(@"C:\Users\aub\Downloads\BigSetup.exe", length: 600 * MB)
            .File(@"C:\Users\aub\AppData\Local\OldTool\data.bin", length: 1500 * MB)
            .File(@"C:\Users\aub\AppData\Local\ContosoOldTool\data.bin", length: 1500 * MB)
            .File(@"C:\Users\aub\AppData\Local\Discord\app.asar", length: 1200 * MB)
            .File(@"C:\Users\aub\AppData\Roaming\Code\User\History\big.bin", length: 1100 * MB)
            .File(@"C:\Users\aub\AppData\Local\Temp\junk.tmp", length: 1100 * MB)
            .File(@"C:\Games\Something\game.pak", length: 5 * GB)
            .File(@"C:\ProgramData\chocolatey\bin\choco.exe", length: 1 * MB)
            .File(@"C:\ProgramData\chocolatey\lib\big.nupkg", length: 1200 * MB)
            .File(@"C:\Windows.old\Windows\big.dat", length: 10 * GB)
            .File(@"C:\Windows\System32\huge.dll", length: 9 * GB)
            .File(@"C:\Program Files\App\big.dat", length: 9 * GB)
            .File(@"D:\Stuff\other.bin", length: 9 * GB);
        var scan = new ScanResult
        {
            Apps = [new AppEntry { Name = "Discord", Publisher = "Discord Inc." }, new AppEntry { Name = "Visual Studio Code", WingetId = "Microsoft.VisualStudioCode" }, new AppEntry { Name = "Contoso Widget Studio", Publisher = "Contoso Ltd" }],
            UserFolders =
            [
                new UserFolderEntry { Name = "Documents", Path = @"C:\Users\aub\Documents", Include = true },
                new UserFolderEntry { Name = "Downloads", Path = @"C:\Users\aub\Downloads", Include = false },
            ],
        };
        return (fs, new FakeSystemInfo(), scan);
    }

    private static List<BigItem> Scan(out ScanResult scan, IReadOnlyList<CopyRoot>? roots = null)
    {
        var (fs, sys, s) = Machine();
        scan = s;
        return new BigItemScanner(fs, sys).Scan(s, roots ?? [], [], new BigItemOptions(), s.Findings);
    }

    private static BigItem Item(List<BigItem> items, string path) =>
        items.Single(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase));

    [Fact]
    public void Only_the_os_drive_and_only_your_own_things_are_listed()
    {
        var items = Scan(out _);
        Assert.DoesNotContain(items, i => i.Path.StartsWith(@"C:\Windows\", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(items, i => i.Path.StartsWith(@"C:\Program Files", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(items, i => i.Path.StartsWith("D:", StringComparison.OrdinalIgnoreCase));
        Assert.Equal("Windows.old", Item(items, @"C:\Windows.old").Area);
        Assert.Equal("Other on C:", Item(items, @"C:\Games").Area);
        Assert.True(Item(items, @"C:\Games").IsFolder);
    }

    [Fact]
    public void Copied_items_can_be_left_out_and_junk_starts_unticked()
    {
        var items = Scan(out _);
        var iso = Item(items, @"C:\Users\aub\Documents\ubuntu.iso");
        Assert.True(iso.CopiedByRekit);
        Assert.False(iso.Include);
        Assert.StartsWith("Disk image", iso.Hint);
        var projects = Item(items, @"C:\Users\aub\Documents\Projects");
        Assert.True(projects.CopiedByRekit && projects.Include);
        Assert.Equal("Copied with Documents", projects.WhatHappens);
        var setup = Item(items, @"C:\Users\aub\Downloads\BigSetup.exe");
        Assert.False(setup.CopiedByRekit);
        Assert.Contains("Downloads is unticked", setup.WhatHappens);
    }

    [Fact]
    public void Folders_no_installed_app_owns_are_leftovers()
    {
        var items = Scan(out _);
        Assert.True(Item(items, @"C:\Users\aub\AppData\Local\OldTool").Leftover);
        Assert.True(Item(items, @"C:\Users\aub\AppData\Local\ContosoOldTool").Leftover); // same publisher, different app
        Assert.False(Item(items, @"C:\Users\aub\AppData\Local\Discord").Leftover);
        Assert.False(Item(items, @"C:\ProgramData\chocolatey").Leftover); // holds programs
        Assert.False(Item(items, @"C:\Users\aub\AppData\Roaming\Code").Leftover);
        var temp = Item(items, @"C:\Users\aub\AppData\Local\Temp");
        Assert.False(temp.Leftover);
        Assert.StartsWith("Cache", temp.Hint);
    }

    [Fact]
    public void A_settings_folder_inside_a_big_folder_is_partly_copied()
    {
        var items = Scan(out _, [new CopyRoot(@"C:\Users\aub\AppData\Roaming\Code\User", "VS Code settings")]);
        var code = Item(items, @"C:\Users\aub\AppData\Roaming\Code");
        Assert.False(code.CopiedByRekit);
        Assert.StartsWith("Partly copied (VS Code settings)", code.WhatHappens);
    }

    [Fact]
    public void Left_out_items_go_into_the_manifest_as_skip_paths()
    {
        var items = Scan(out var scan);
        scan.BigItems = items;
        var tokens = Rekit.Core.Paths.PathTokens.FromSystem(new FakeSystemInfo());
        var m = ManifestBuilder.Build(scan, tokens, "1.0.1");
        Assert.Contains(@"%DOCUMENTS%\ubuntu.iso", m.SkipPaths);
        Assert.DoesNotContain(m.SkipPaths, p => p.Contains("Projects"));
        Assert.DoesNotContain(m.SkipPaths, p => p.Contains("BigSetup"));
    }
}
