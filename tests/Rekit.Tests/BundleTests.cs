using System.Text;
using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Capture;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;
using Rekit.Recipes;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class BundleTests
{
    private const string Sha = "a3f1b6e0ad1bd4e5b8c0c8d0b2a6d5f1d7c9e0a1b2c3d4e5f60718293a4b5c6d";

    private static Recipe InstallerRecipe(string sha) => RecipeLoader.Parse($$"""
        id: elgato
        name: Elgato Stream Deck
        match: { displayName: "Elgato Stream Deck*" }
        installer: { url: "https://vendor.example/dl/StreamDeck-6.8.msi", sha256: "{{sha}}", scope: machine }
        """, "test");

    [Fact]
    public async Task Tier_C_installer_is_downloaded_and_hash_checked()
    {
        var t = new TestRestore();
        var data = Encoding.UTF8.GetBytes("installer bytes");
        var sha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(data));
        t.Recipes.Recipes.Add(InstallerRecipe(sha));
        var app = t.App("elgato-stream-deck", "Elgato Stream Deck", source: "recipe");
        app.Recipes = ["elgato"];
        t.Platform.Downloads = (_, _) => data;
        await BundleBuilder.BuildAsync(t.BundleContext(), [new InstallersPart()]);
        var i = Assert.Single(t.Manifest.Bundle!.Installers);
        Assert.Equal(@"installers\elgato\StreamDeck-6.8.msi", i.File);
        Assert.True(t.Fs.FileExists(@"D:\RekitBundle\installers\elgato\StreamDeck-6.8.msi"));
        Assert.True(t.Fs.FileExists(t.Layout.Manifest));
    }

    [Fact]
    public async Task Tier_C_hash_mismatch_deletes_the_download()
    {
        var t = new TestRestore();
        t.Recipes.Recipes.Add(InstallerRecipe(Sha));
        t.App("elgato-stream-deck", "Elgato Stream Deck", source: "recipe").Recipes = ["elgato"];
        t.Platform.Downloads = (_, _) => Encoding.UTF8.GetBytes("tampered");
        await BundleBuilder.BuildAsync(t.BundleContext(), [new InstallersPart()]);
        Assert.Empty(t.Manifest.Bundle!.Installers);
        Assert.False(t.Fs.FileExists(@"D:\RekitBundle\installers\elgato\StreamDeck-6.8.msi"));
        Assert.Contains(t.Manifest.Bundle.Problems, p => p.Message.Contains("doesn't match"));
    }

    [Fact]
    public async Task Installer_step_runs_msiexec_and_refuses_a_changed_file()
    {
        var t = new TestRestore();
        t.Fs.File(@"D:\RekitBundle\installers\elgato\StreamDeck.msi", "x");
        var sha = t.Fs.Sha256(@"D:\RekitBundle\installers\elgato\StreamDeck.msi");
        var step = new InstallerStep(new BundledInstaller { RecipeId = "elgato", Name = "Stream Deck", File = @"installers\elgato\StreamDeck.msi", Sha256 = sha, DetectName = "Elgato Stream Deck*" });
        var o = await step.RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Done, o.Status);
        var call = t.Proc.Calls.Single(c => c.File == "msiexec.exe");
        Assert.Equal(["/i", @"D:\RekitBundle\installers\elgato\StreamDeck.msi", "/qn", "/norestart"], call.Args);

        t.Fs.File(@"D:\RekitBundle\installers\elgato\StreamDeck.msi", "changed");
        Assert.Equal(StepStatus.Failed, (await step.RunAsync(t.Context(), CancellationToken.None)).Status);

        t.Reg.App("{GUID}", "Elgato Stream Deck 6.8");
        Assert.Equal(StepStatus.Skipped, (await step.RunAsync(t.Context(), CancellationToken.None)).Status);
    }

    [Fact]
    public async Task Per_user_installers_run_without_admin()
    {
        var t = new TestRestore();
        t.Fs.File(@"D:\RekitBundle\installers\x\setup.exe", "x");
        var step = new InstallerStep(new BundledInstaller { RecipeId = "x", Name = "X", File = @"installers\x\setup.exe", Sha256 = t.Fs.Sha256(@"D:\RekitBundle\installers\x\setup.exe"), Args = "/S", Scope = "user" });
        await step.RunAsync(t.Context(), CancellationToken.None);
        var c = Assert.Single(t.Platform.DeElevatedCalls);
        Assert.Equal("/S", c.Args);
    }

    [Fact]
    public async Task Tier_D_installers_in_downloads_are_kept()
    {
        var t = new TestRestore();
        t.Fs.File(@"C:\Users\aub\Downloads\GoXLR_Setup_1.5.exe", "x");
        t.Fs.File(@"C:\Users\aub\Downloads\holiday.jpg", "x");
        t.App("goxlr", "GoXLR App", source: "manual");
        await BundleBuilder.BuildAsync(t.BundleContext(), [new InstallersPart()]);
        Assert.Equal([@"installers\_manual\GoXLR_Setup_1.5.exe"], t.Manifest.Bundle!.ManualInstallers);
    }

    [Fact]
    public async Task Portable_on_the_OS_drive_is_copied_and_others_stay_put()
    {
        var t = new TestRestore();
        t.Fs.File(@"C:\Tools\HWiNFO\HWiNFO64.exe", "x");
        t.Fs.File(@"D:\Apps\Rufus\rufus.exe", "x");
        t.App("hwinfo", "HWiNFO", source: "portable").Path = @"C:\Tools\HWiNFO";
        t.App("rufus", "Rufus", source: "portable").Path = @"D:\Apps\Rufus";
        await BundleBuilder.BuildAsync(t.BundleContext(), [new PortablePart()]);
        var p = t.Manifest.Bundle!.Portable;
        Assert.Equal(@"portable\hwinfo", p.Single(x => x.AppId == "hwinfo").BundleDir);
        Assert.Null(p.Single(x => x.AppId == "rufus").BundleDir);
        Assert.True(t.Fs.FileExists(@"D:\RekitBundle\portable\hwinfo\HWiNFO64.exe"));

        // Restore on a "fresh" C:
        t.Fs.DeleteFile(@"C:\Tools\HWiNFO\HWiNFO64.exe");
        var o = await new PortableStep(p.Single(x => x.AppId == "hwinfo")).RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.True(t.Fs.FileExists(@"C:\Tools\HWiNFO\HWiNFO64.exe"));
        Assert.Contains("/XO", t.Proc.Calls.Last(c => c.File == "robocopy.exe").Args);
        Assert.Equal(StepStatus.Skipped, (await new PortableStep(p.Single(x => x.AppId == "rufus")).RunAsync(t.Context(), CancellationToken.None)).Status);
    }

    private static Recipe VsCode() => RecipeLoader.Parse("""
        id: vscode
        name: Visual Studio Code
        match: { wingetId: Microsoft.VisualStudioCode }
        capture:
          files:
            - path: "%APPDATA%\\Code\\User\\settings.json"
            - path: "%APPDATA%\\Code\\User\\snippets"
              optional: true
          registry: ["HKCU\\Software\\Code"]
          commands:
            - run: "code --list-extensions"
              output: extensions.txt
        restore:
          requiresAppClosed: [Code.exe]
          pathRewrite: true
          commands:
            - run: "code --install-extension {line} --force"
        exclude: ["*.log", "*cache*"]
        """, "test");

    private static TestRestore WithVsCode()
    {
        var t = new TestRestore();
        t.Recipes.Recipes.Add(VsCode());
        t.Manifest.Recipes.Add("vscode");
        t.Fs.File(@"C:\Users\aub\AppData\Roaming\Code\User\settings.json", "{ \"git.path\": \"C:\\\\Users\\\\aub\\\\scoop\\\\git.exe\" }");
        t.Fs.File(@"C:\Users\aub\AppData\Roaming\Code\User\snippets\cs.json", "{}");
        t.Fs.File(@"C:\Users\aub\AppData\Roaming\Code\User\snippets\cache\big.bin", "zzz");
        t.RegKeys.Add(@"HKCU\Software\Code");
        t.Extra = (f, a) => f == "cmd.exe" && a[2] == "code --list-extensions" ? TestRestore.Ok("ms-dotnettools.csharp\ngithub.copilot\n") : null;
        return t;
    }

    [Fact]
    public async Task Config_capture_copies_files_registry_and_command_output()
    {
        var t = WithVsCode();
        await BundleBuilder.BuildAsync(t.BundleContext(), [new ConfigsPart()]);
        var c = Assert.Single(t.Manifest.Bundle!.Configs);
        Assert.Null(c.Skipped);
        Assert.Equal(4, c.Items);
        Assert.True(t.Fs.FileExists(@"D:\RekitBundle\configs\vscode\files\APPDATA\Code\User\settings.json"));
        Assert.True(t.Fs.FileExists(@"D:\RekitBundle\configs\vscode\files\APPDATA\Code\User\snippets\cs.json"));
        Assert.False(t.Fs.FileExists(@"D:\RekitBundle\configs\vscode\files\APPDATA\Code\User\snippets\cache\big.bin"));
        Assert.Contains("github.copilot", t.Fs.ReadAllText(@"D:\RekitBundle\configs\vscode\out\extensions.txt"));
        Assert.True(t.Fs.FileExists(@"D:\RekitBundle\configs\vscode\reg\1.reg"));
    }

    [Fact]
    public async Task Config_capture_skips_a_running_app()
    {
        var t = WithVsCode();
        t.Platform.Running.Add("Code.exe");
        await BundleBuilder.BuildAsync(t.BundleContext(), [new ConfigsPart()]);
        Assert.NotNull(t.Manifest.Bundle!.Configs.Single().Skipped);
    }

    [Fact]
    public async Task Config_restore_backs_up_rewrites_paths_imports_and_reinstalls_extensions()
    {
        var t = WithVsCode();
        await BundleBuilder.BuildAsync(t.BundleContext(), [new ConfigsPart()]);

        // New install: different user name, VS Code just created its own settings.json, and it's running.
        t.Sys.UserProfile = @"C:\Users\aubre";
        t.Sys.AppData = @"C:\Users\aubre\AppData\Roaming";
        t.Sys.LocalAppData = @"C:\Users\aubre\AppData\Local";
        t.Fs.File(@"C:\Users\aubre\AppData\Roaming\Code\User\settings.json", "{}");
        t.Platform.Running.Add("Code.exe");
        t.Proc.Calls.Clear();

        var step = new ConfigStep(t.Manifest.Bundle!.Configs.Single());
        var o = await step.RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Contains("close Code.exe", t.Platform.Events);
        Assert.Contains("refresh-path", t.Platform.Events);
        Assert.Equal("{}", t.Fs.ReadAllText(@"C:\Users\aubre\AppData\Roaming\Code\User\settings.json.rekit-bak"));
        Assert.Contains(@"C:\\Users\\aubre\\scoop", t.Fs.ReadAllText(@"C:\Users\aubre\AppData\Roaming\Code\User\settings.json"));
        Assert.True(t.Fs.FileExists(@"C:\Users\aubre\AppData\Roaming\Code\User\snippets\cs.json"));
        Assert.Single(t.Imported);
        var reg = t.Imported[0];
        Assert.EndsWith("1-rewritten.reg", reg);
        Assert.Contains(@"aubre", Encoding.Unicode.GetString(t.Fs.ReadAllBytes(reg)));
        Assert.Contains(t.Proc.Calls, c => c.File == "reg.exe" && c.Args[0] == "export" && c.Args[2].EndsWith("1-before.reg"));
        var installs = t.Proc.Calls.Where(c => c.File == "cmd.exe").Select(c => c.Args[2]).ToList();
        Assert.Equal(["code --install-extension ms-dotnettools.csharp --force", "code --install-extension github.copilot --force"], installs);
    }

    [Fact]
    public async Task User_folders_are_copied_verified_and_restored()
    {
        var t = new TestRestore();
        t.Fs.File(@"C:\Users\aub\Documents\taxes.pdf", "x");
        t.Fs.File(@"C:\Users\aub\Documents\notes\a.txt", "y");
        t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Documents", Path = "%USERPROFILE%\\Documents", Include = true, Action = "Copy", FileCount = 2 });
        t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Downloads", Path = "%USERPROFILE%\\Downloads", Include = false });
        await BundleBuilder.BuildAsync(t.BundleContext(), [new UserFoldersPart()]);
        var u = Assert.Single(t.Manifest.Bundle!.UserData);
        Assert.True(u.Verified);
        Assert.Equal(2, u.Files);

        t.Sys.Known["Documents"] = @"C:\Users\aubre\Documents";
        var o = await new UserFolderStep(u).RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.True(t.Fs.FileExists(@"C:\Users\aubre\Documents\notes\a.txt"));
    }

    [Fact]
    public void Plan_includes_bundle_steps_in_phase_order()
    {
        var t = new TestRestore().NoPriority();
        t.App("Git.Git", "Git");
        t.Manifest.Bundle = new BundleInfo
        {
            Installers = [new BundledInstaller { RecipeId = "elgato", Name = "Stream Deck", File = "x.msi" }],
            UserData = [new BundledUserFolder { Name = "Documents", Dir = @"userdata\Documents" }],
            Configs = [new BundledConfig { RecipeId = "vscode", Name = "VS Code", Dir = @"configs\vscode" }, new BundledConfig { RecipeId = "skip", Skipped = "running" }],
        };
        var ids = t.Engine().Steps.Select(s => s.Id).ToList();
        Assert.Equal(["preflight", "winget:Git.Git", "installer:elgato", "userdata:Documents", "config:vscode"], ids);
    }

    [Fact]
    public async Task Bundle_on_the_OS_drive_or_FAT32_is_flagged()
    {
        var t = new TestRestore();
        t.Sys.Drives[1].Format = "FAT32";
        await BundleBuilder.BuildAsync(t.BundleContext(), []);
        Assert.Contains(t.Manifest.Bundle!.Problems, p => p.Message.Contains("FAT32"));
    }
}
