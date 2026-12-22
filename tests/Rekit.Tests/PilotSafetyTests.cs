using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Engine.Bundle;
using Rekit.Engine.Capture;
using Rekit.Engine.Docs;
using Rekit.Engine.Restore;
using Rekit.Inventory.Scanners;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

/// <summary>Ways a wipe could lose data, or a restore could never end, without Rekit saying so.</summary>
public class PilotSafetyTests
{
    private static ManifestUserFolder Docs() => new() { Name = "Documents", Path = "%USERPROFILE%\\Documents", Include = true, Action = "Copy", FileCount = 2 };

    /// <summary>robocopy copies everything except one locked file and exits 9 (copied + some failed).</summary>
    private static TestRestore OneLockedFile()
    {
        var t = new TestRestore();
        t.Fs.File(t.Layout.Exe, "exe");
        t.Fs.File(@"C:\Users\aub\Documents\a.txt", "x");
        t.Fs.File(@"C:\Users\aub\Documents\locked.pst", "y");
        t.Manifest.UserFolders.Add(Docs());
        t.Extra = (file, args) =>
        {
            if (file != "robocopy.exe" || !args[0].Contains("Documents") || args[0].StartsWith("D:")) return null;
            t.Fs.CopyTree(args[0], args[1]);
            t.Fs.DeleteFile(t.Layout.Path(@"userdata\Documents\locked.pst"));
            return new ProcessResult(9, "", "", false);
        };
        return t;
    }

    [Fact]
    public async Task One_locked_file_doesnt_drop_the_whole_folder_from_the_restore()
    {
        var t = OneLockedFile();
        await BundleBuilder.BuildAsync(t.BundleContext(), [new UserFoldersPart()]);
        Assert.False(Assert.Single(t.Manifest.Bundle!.UserData).Verified);
        Assert.Contains(t.NoPriority().Engine().Steps, s => s.Id == "userdata:Documents");
    }

    [Fact]
    public async Task Verify_fails_when_a_user_folder_copy_was_incomplete()
    {
        var t = OneLockedFile();
        await BundleBuilder.BuildAsync(t.BundleContext(), [new UserFoldersPart(), new IndexPart()]);
        var r = BundleVerifier.Verify(t.Fs, t.Layout, t.Manifest);
        Assert.False(r.Ok);
        Assert.Contains(r.Problems, p => p.Contains("Documents"));
    }

    [Fact]
    public async Task A_stuck_reboot_flag_restarts_once_not_forever()
    {
        var t = new TestRestore().NoPriority();
        t.App("Git.Git", "Git");
        t.Platform.RebootPending = true; // some machines always have PendingFileRenameOperations set
        var opt = new RestoreRunOptions { ResumeExe = @"D:\RekitBundle\Rekit.exe" };
        Assert.True((await t.Engine().RunAsync(opt)).RebootNeeded);
        var second = await t.Engine().RunAsync(opt); // after the restart: nothing left to do
        Assert.False(second.RebootNeeded);
        Assert.False(t.Platform.ResumeRegistered);
    }

    [Fact]
    public async Task Preflight_updates_winget_before_any_store_app()
    {
        var t = new TestRestore().NoPriority();
        t.App("9P7KNL5RWT25", "Sysinternals Suite", source: "msstore");
        await t.Engine().RunAsync(new RestoreRunOptions());
        var calls = t.Proc.Calls.Where(c => c.File == "winget").Select(c => c.Args[0]).ToList();
        Assert.InRange(calls.IndexOf("upgrade"), 0, calls.IndexOf("install"));
    }

    [Theory]
    [InlineData("dev-box.vhdx")]
    [InlineData("server.vmdk")]
    [InlineData("sdcard-backup.img")]
    public void Virtual_machine_disks_and_images_are_never_left_out_by_default(string name)
    {
        var i = new BigItem { Path = @"C:\Users\aub\Documents\" + name, SizeBytes = 1L << 30 };
        var scan = new ScanResult { UserFolders = [new UserFolderEntry { Name = "Documents", Path = @"C:\Users\aub\Documents", Include = true }] };
        new BigItemScanner(new FakeFileSystem(), new FakeSystemInfo()).Describe(i, scan, [], []);
        Assert.True(i.CopiedByRekit);
        Assert.True(i.Include);
    }
}

public class StoreAppTests
{
    private static AppEntry Store(string name, string? id = null)
    {
        var a = StoreScanner.ToApp(new AppxPackage(name, name + "_8wekyb3d8bbwe", "1.0", "CN=Microsoft Corporation", null, false));
        if (id is not null) { a.WingetId = id; a.WingetSource = "msstore"; a.Match = MatchConfidence.Exact; }
        return a;
    }

    [Fact]
    public void Microsoft_store_apps_winget_can_reinstall_are_kept_and_the_rest_are_named()
    {
        var suite = Store("Microsoft.SysinternalsSuite", "9P7KNL5RWT25");
        var paint = Store("Microsoft.Paint");
        Assert.False(suite.Include);
        StoreScanner.KeepMatched([suite, paint]);
        Assert.True(suite.Include);
        Assert.False(paint.Include);

        var t = new TestRestore();
        t.Manifest.Excluded.Add(new ManifestExcluded { Name = "Paint", Reason = paint.ExcludedReason });
        Assert.Contains("yourself, get it from the Microsoft Store afterwards: Paint", ChecklistBuilder.Build(t.Manifest, t.Layout).ToMarkdown());
    }
}

public class NotCopiedTests
{
    private static async Task<TestRestore> Run(Action<TestRestore> setup)
    {
        var t = new TestRestore();
        setup(t);
        await BundleBuilder.BuildAsync(t.BundleContext(), [new OsDiskPart(), new NotCopiedPart(), new ChecklistPart()]);
        return t;
    }

    [Fact]
    public async Task Checklist_names_your_own_folders_that_the_bundle_doesnt_hold()
    {
        var t = await Run(t =>
        {
            t.Fs.File(@"C:\dev\game\main.gd", "x").File(@"C:\Users\aub\source\repo\a.cs", "x").File(@"C:\Users\aub\.ssh\id_ed25519", "x")
                .File(@"C:\Users\aub\Downloads\tax.pdf", "x").File(@"C:\Users\aub\AppData\LocalLow\Studio\Game\save.dat", "x")
                .File(@"C:\Users\aub\Saved Games\Old RPG\s.sav", "x").File(@"C:\Users\aub\Documents\a.txt", "x")
                .File(@"C:\Windows\x.dll", "x").File(@"C:\Users\aub\.cache\junk", "x");
            t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Documents", Path = "%USERPROFILE%\\Documents", Include = true, Action = "Copy" });
            t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Downloads", Path = "%USERPROFILE%\\Downloads", Action = "Opt-in (usually mostly junk)" });
            t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Pictures", Path = "%USERPROFILE%\\Pictures", Action = "Skip: backed up by OneDrive" });
            t.Reg.Set(RegHive.CurrentUser, RegView.Registry64, @"Software\Microsoft\Windows\CurrentVersion\Lxss\{1}", "DistributionName", "Ubuntu");
        });
        var n = t.Manifest.Bundle!.NotCopied;
        foreach (var want in new[] { @"C:\dev ", @"aub\source ", @".ssh ", @"Downloads ", "LocalLow ", @"Old RPG ", "Pictures ", "WSL" })
            Assert.Contains(n, l => l.Contains(want));
        Assert.DoesNotContain(n, l => l.Contains("Documents") || l.Contains(@"C:\Windows") || l.Contains(".cache"));
        Assert.Contains(@"C:\dev", t.Fs.ReadAllText(t.Layout.Checklist));
    }

    [Theory]
    [InlineData(",C,D", true)]
    [InlineData(",C,", false)]
    public async Task Bundle_on_the_same_disk_as_windows_is_called_out(string letters, bool shared)
    {
        var t = await Run(t => t.Extra = (f, a) => f != "powershell.exe" ? null
            : TestRestore.Ok(a[^1].Contains("Get-Disk") ? """{"Number":0,"FriendlyName":"SSD","Size":1000,"BusType":17}""" : letters));
        var text = t.Fs.ReadAllText(t.Layout.Checklist);
        Assert.Equal(shared, text.Contains("do NOT delete every partition"));
        Assert.Equal(shared, t.Manifest.Bundle!.Problems.Any(p => p.Message.Contains("same physical disk")));
    }
}
