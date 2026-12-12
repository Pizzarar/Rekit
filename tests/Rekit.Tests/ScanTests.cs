using System.Text;
using System.Text.Json;
using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Inventory;
using Rekit.Inventory.Scanners;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class SuggesterTests
{
    private static readonly DateTime Now = new(2026, 12, 12, 0, 0, 0, DateTimeKind.Utc);

    private static (FakeFileSystem Fs, FakeSystemInfo Sys) Setup()
    {
        var fs = new FakeFileSystem()
            .File(@"C:\Users\aub\AppData\Roaming\obs-studio\basic\profiles\main\basic.ini", "x", Now.AddDays(-3), 4096)
            .File(@"C:\Users\aub\AppData\Roaming\obs-studio\logs\2026-12-01.txt", "x", Now.AddDays(-3), 50_000_000)
            .File(@"C:\Users\aub\AppData\Roaming\obs-studio\plugin_config\GPUCache\data_0", "x", Now.AddDays(-3), 9_000_000)
            .File(@"C:\Users\aub\AppData\Roaming\Code\User\settings.json", "{}", Now.AddDays(-1), 2000)
            .File(@"C:\Users\aub\AppData\Roaming\OldThing\cfg.ini", "x", Now.AddDays(-800), 100)
            .File(@"C:\Users\aub\AppData\Roaming\Mystery\cfg.ini", "x", Now.AddDays(-2), 100)
            .File(@"C:\Users\aub\AppData\Local\Discord\app-1.0.9172\Discord.exe", "x", Now.AddDays(-5), 1000)
            .File(@"C:\Users\aub\AppData\Local\Blender Foundation\Blender\4.2\config\userpref.blend", "x", Now.AddDays(-400), 300_000_000)
            .File(@"C:\Users\aub\AppData\Local\Microsoft\Windows\whatever.dat", "x", Now, 100)
            .File(@"C:\Users\aub\Documents\My Games\Cyberpunk 2077\settings.json", "x", Now.AddDays(-10), 1000)
            .File(@"C:\Users\aub\.gitconfig", "[user]", Now.AddDays(-30), 200)
            .File(@"C:\Users\aub\.runelite\settings.properties", "x", Now.AddDays(-1), 1000);
        return (fs, new FakeSystemInfo());
    }

    private static List<ConfigSuggestion> Run(FakeFileSystem fs, FakeSystemInfo sys, IReadOnlyList<(string, string)>? recipePaths = null)
    {
        var apps = new List<AppEntry>
        {
            new() { Name = "OBS Studio", Publisher = "OBS Project" },
            new() { Name = "Microsoft Visual Studio Code (User)", Publisher = "Microsoft Corporation" },
            new() { Name = "Discord", Publisher = "Discord Inc.", InstallLocation = @"C:\Users\aub\AppData\Local\Discord" },
            new() { Name = "Blender 4.2", Publisher = "Blender Foundation" },
            new() { Name = "Git", Publisher = "The Git Development Community" },
        };
        return new RecipeSuggester(fs, sys, PathTokens.FromSystem(sys), () => Now)
            .Scan(apps, ["Cyberpunk 2077"], recipePaths ?? [], default);
    }

    [Fact]
    public void Ticks_small_recent_matched_folders_only()
    {
        var (fs, sys) = Setup();
        var s = Run(fs, sys);
        ConfigSuggestion Get(string path) => s.Single(x => x.Path.EndsWith(path, StringComparison.OrdinalIgnoreCase));

        var obs = Get(@"Roaming\obs-studio");
        Assert.True(obs.Include);
        Assert.Equal("OBS Studio", obs.AppName);
        Assert.Equal(@"%APPDATA%\obs-studio", obs.TokenPath);
        Assert.Equal(4096, obs.SizeBytes);           // logs and GPUCache excluded from the size
        Assert.True(obs.ExcludedBytes >= 59_000_000);

        Assert.Equal("Microsoft Visual Studio Code (User)", Get(@"Roaming\Code").AppName);
        Assert.True(Get(@"Roaming\Code").Include);
        Assert.False(Get(@"Local\Discord").Include);  // program files, reinstalled
        Assert.Equal(RecipeSuggester.ProgramFolderReason, Get(@"Local\Discord").MatchReason);
        Assert.False(Get(@"Local\Blender Foundation").Include); // old and big
        Assert.True(Get(@"My Games\Cyberpunk 2077").Include);
        Assert.Equal("Cyberpunk 2077", Get(@"My Games\Cyberpunk 2077").AppName);
        Assert.Null(Get(@"Roaming\Mystery").AppName);   // unmatched but recent: listed, not ticked
        Assert.False(Get(@"Roaming\Mystery").Include);
        Assert.DoesNotContain(s, x => x.Path.EndsWith("OldThing"));          // unmatched and stale: dropped
        Assert.DoesNotContain(s, x => x.Path.Contains(@"Local\Microsoft"));  // Windows' own folders skipped
        Assert.True(Get(@"\.gitconfig").IsFile);
        Assert.Equal(s.Count, s.Select(x => x.Id).Distinct().Count());
    }

    [Fact]
    public void Folder_covered_by_a_recipe_is_not_ticked()
    {
        var (fs, sys) = Setup();
        var s = Run(fs, sys, [("git", @"C:\Users\aub\.gitconfig"), ("vscode", @"C:\Users\aub\AppData\Roaming\Code\User\settings.json")]);
        Assert.Equal("git", s.Single(x => x.Path.EndsWith(".gitconfig")).CoveredByRecipe);
        Assert.Equal("vscode", s.Single(x => x.Path.EndsWith(@"Roaming\Code")).CoveredByRecipe);
        Assert.False(s.Single(x => x.Path.EndsWith(@"Roaming\Code")).Include);
    }

    [Fact]
    public void Score_prefers_recent_small_strong_matches()
    {
        Assert.True(RecipeSuggester.Score(1, 1_000_000, Now.AddDays(-1), Now) > RecipeSuggester.Score(1, 1_000_000, Now.AddDays(-300), Now));
        Assert.True(RecipeSuggester.Score(1, 1_000_000, Now, Now) > RecipeSuggester.Score(1, 5_000_000_000, Now, Now));
        Assert.True(RecipeSuggester.Score(0.9, 1_000, Now, Now) > RecipeSuggester.Score(0.2, 1_000, Now, Now));
    }

    [Theory]
    [InlineData("GPUCache", true)]
    [InlineData("Code Cache", true)]
    [InlineData("logs", true)]
    [InlineData("Login Data", true)]
    [InlineData("settings.json", false)]
    public void Exclusions(string name, bool excluded) => Assert.Equal(excluded, RecipeSuggester.IsExcluded(name));
}

public class LibraryScannerTests
{
    private const string LibraryFolders = """
"libraryfolders"
{
	"0"
	{
		"path"		"C:\\Program Files (x86)\\Steam"
		"apps"		{ "228980"		"250000000" }
	}
	"1"
	{
		"path"		"E:\\SteamLibrary"
		"apps"		{ "1643320"		"150000000000" "730" "40000000000" }
	}
}
""";

    private static string Acf(string id, string name, string dir, long size) =>
        $"\"AppState\"\n{{\n\t\"appid\"\t\t\"{id}\"\n\t\"name\"\t\t\"{name}\"\n\t\"installdir\"\t\t\"{dir}\"\n\t\"SizeOnDisk\"\t\t\"{size}\"\n}}\n";

    [Fact]
    public void Finds_steam_epic_xbox_and_warns_about_os_drive()
    {
        var reg = new FakeRegistry().Set(RegHive.CurrentUser, RegView.Registry64, @"Software\Valve\Steam", "SteamPath", "c:/program files (x86)/steam");
        var gamingRoot = Encoding.ASCII.GetBytes("RGBX").Concat(new byte[] { 1, 0, 0, 0 }).Concat(Encoding.Unicode.GetBytes("XboxGames\0")).ToArray();
        var fs = new FakeFileSystem()
            .File(@"C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf", LibraryFolders)
            .File(@"C:\Program Files (x86)\Steam\steamapps\appmanifest_228980.acf", Acf("228980", "Steamworks Common Redistributables", "Steamworks Shared", 250000000))
            .File(@"E:\SteamLibrary\steamapps\appmanifest_1643320.acf", Acf("1643320", "S.T.A.L.K.E.R. 2: Heart of Chornobyl", "S.T.A.L.K.E.R. 2 Heart of Chornobyl", 150000000000))
            .File(@"E:\SteamLibrary\steamapps\appmanifest_730.acf", Acf("730", "Counter-Strike 2", "Counter-Strike Global Offensive", 40000000000))
            .File(@"C:\ProgramData\Epic\EpicGamesLauncher\Data\Manifests\A.item", JsonSerializer.Serialize(new { DisplayName = "Fortnite", InstallLocation = @"D:\Epic\Fortnite", InstallSize = 100 }))
            .Bytes(@"D:\.GamingRoot", gamingRoot)
            .Dir(@"D:\XboxGames\Forza Horizon 5")
            .Dir(@"D:\XboxGames\Halo Infinite");
        var sys = new FakeSystemInfo();
        var findings = new List<Finding>();
        var libs = new LibraryScanner(fs, reg, sys).Scan([], sys.Drives, findings);

        var c = libs.Single(l => l.Launcher == "steam" && l.Path.StartsWith("C:"));
        Assert.True(c.OnOsDrive);
        var e = libs.Single(l => l.Launcher == "steam" && l.Path.StartsWith("E:"));
        Assert.Equal(2, e.GameCount);
        Assert.Contains(@"E:\SteamLibrary\steamapps\common\Counter-Strike Global Offensive", e.GamePaths);
        Assert.Equal(190000000000, e.SizeBytes);
        Assert.Contains(libs, l => l.Launcher == "epic" && l.Games.Contains("Fortnite"));
        var x = libs.Single(l => l.Launcher == "xbox");
        Assert.Equal(@"D:\XboxGames", x.Path);
        Assert.Equal(2, x.GameCount);
        Assert.Contains(findings, f => f.Severity == Severity.Warning && f.Message.Contains(@"C:\Program Files (x86)\Steam"));
    }

    [Fact]
    public void MarkGames_excludes_only_games_inside_a_library()
    {
        var libs = new List<LibraryEntry> { new() { Launcher = "battlenet", Path = @"C:\Program Files (x86)", GamePaths = [@"C:\Program Files (x86)\Diablo IV"] } };
        var apps = new List<AppEntry>
        {
            new() { Name = "Diablo IV", InstallLocation = @"C:\Program Files (x86)\Diablo IV" },
            new() { Name = "Steam", InstallLocation = @"C:\Program Files (x86)\Steam" },
        };
        InventoryService.MarkGames(apps, libs);
        Assert.False(apps[0].Include);
        Assert.True(apps[1].Include);
    }

    [Fact]
    public void GamingRoot_garbage_is_ignored() => Assert.Empty(LibraryScanner.ParseGamingRoot([1, 2, 3]));
}

public class UserFolderTests
{
    [Fact]
    public void Actions_follow_the_rules()
    {
        var sys = new FakeSystemInfo();
        sys.Known["Pictures"] = @"C:\Users\aub\OneDrive\Pictures";
        sys.Known["Music"] = @"D:\Music";
        sys.Env["OneDrive"] = @"C:\Users\aub\OneDrive";
        var fs = new FakeFileSystem()
            .File(@"C:\Users\aub\Desktop\a.txt", "hello")
            .File(@"C:\Users\aub\Documents\b.docx", "x", length: 1000)
            .File(@"C:\Users\aub\OneDrive\Pictures\p.jpg", "x")
            .File(@"D:\Music\song.flac", "x")
            .File(@"C:\Users\aub\Downloads\setup.exe", "x", length: 5000)
            .Dir(@"C:\Users\aub\Videos");
        var findings = new List<Finding>();
        var list = new UserFolderScanner(fs, sys).Scan(true, false, findings, default);
        UserFolderEntry Get(string n) => list.Single(l => l.Name == n);

        Assert.True(Get("Desktop").Include);
        Assert.Equal(1000, Get("Documents").SizeBytes);
        Assert.False(Get("Pictures").Include);
        Assert.True(Get("Pictures").InOneDrive);
        Assert.False(Get("Music").Include);
        Assert.False(Get("Downloads").Include);
        Assert.StartsWith("Opt-in", Get("Downloads").Action);
        Assert.Contains(findings, f => f.Message.Contains("OneDrive backs up Pictures"));

        var withDl = new UserFolderScanner(fs, sys).Scan(false, true, [], default);
        Assert.True(withDl.Single(l => l.Name == "Downloads").Include);
    }
}

public class EndToEndTests
{
    [Fact]
    public async Task Full_scan_writes_manifest_and_report()
    {
        var sys = new FakeSystemInfo();
        var reg = new FakeRegistry()
            .App("Steam", "Steam", "2.10.91.91", "Valve Corporation", @"C:\Program Files (x86)\Steam", view: RegView.Registry32)
            .App("{VS}", "Microsoft Visual Studio Code (User)", "1.95.3", "Microsoft Corporation", @"C:\Users\aub\AppData\Local\Programs\Microsoft VS Code", hive: RegHive.CurrentUser)
            .App("{OBS}", "OBS Studio", "30.2.3", "OBS Project", @"C:\Program Files\obs-studio")
            .App("{AB}", "MSI Afterburner 4.6.5", "4.6.5", "MSI Co., LTD", @"C:\Program Files (x86)\MSI Afterburner", view: RegView.Registry32)
            .App("{OLD}", "Some Old Tool", "1.0", "Acme")
            .Set(RegHive.CurrentUser, RegView.Registry64, @"Software\Valve\Steam", "SteamPath", @"C:\Program Files (x86)\Steam");
        var fs = new FakeFileSystem()
            .File(@"C:\Program Files (x86)\Steam\steamapps\libraryfolders.vdf", "\"libraryfolders\" { \"0\" { \"path\" \"D:\\\\SteamLibrary\" } }")
            .File(@"D:\SteamLibrary\steamapps\appmanifest_730.acf", "\"AppState\" { \"appid\" \"730\" \"name\" \"Counter-Strike 2\" \"installdir\" \"cs2\" }")
            .File(@"C:\Users\aub\AppData\Roaming\obs-studio\global.ini", "x", DateTime.UtcNow.AddDays(-2), 1000)
            .File(@"C:\Users\aub\Documents\notes.txt", "x", length: 10)
            .File(@"C:\Users\aub\Desktop\a.lnk", "x")
            .File(@"C:\Tools\Revo\RevoUninstaller.exe", "x");
        var proc = new FakeProcessRunner();
        const string work = @"D:\RekitBundle\winget";
        proc.Handler = (file, args) =>
        {
            if (file == "winget" && args[0] == "--version") return new ProcessResult(0, "v1.9.25200\n", "", false, null);
            if (file == "winget" && args[0] == "export")
            {
                fs.File(args[2], WingetParserTests.ExportJson);
                return new ProcessResult(0, "", "", false, null);
            }
            if (file == "winget" && args[0] == "list") return new ProcessResult(0, WingetParserTests.ListOutput, "", false, null);
            if (file == "winget" && args[0] == "search") return new ProcessResult(0, "No package found matching input criteria.", "", false, null);
            if (file == "powershell.exe") return new ProcessResult(0, "[]", "", false, null);
            return null;
        };

        var outcome = await new InventoryService(fs, reg, proc, sys).ScanAsync(new ScanOptions
        {
            WorkDir = work,
            PortableFolders = [@"C:\Tools"],
        });
        var r = outcome.Result;

        Assert.Contains(proc.Calls, c => c.Args.SequenceEqual(new[] { "export", "-o", work + @"\apps.json", "--include-versions", "--accept-source-agreements", "--disable-interactivity" }));
        Assert.Equal(Tier.A, r.Apps.Single(a => a.Name == "Steam").Tier);
        var ab = r.Apps.Single(a => a.Name.StartsWith("MSI Afterburner"));
        Assert.Contains("msi-afterburner", ab.Recipes);
        Assert.Equal(Tier.D, ab.Tier);
        Assert.Equal(Tier.E, r.Apps.Single(a => a.Category == AppCategory.Portable).Tier);
        Assert.Contains(r.Apps, a => a.WingetId == "Discord.Discord");
        Assert.Contains(r.Libraries, l => l.Launcher == "steam" && l.Games.Contains("Counter-Strike 2"));
        Assert.Contains(r.ConfigSuggestions, c => c.AppName == "OBS Studio" && c.Include);
        Assert.Contains(r.UserFolders, u => u.Name == "Documents" && u.Include);

        if (Environment.GetEnvironmentVariable("REKIT_SAMPLE_OUT") is { Length: > 0 } sample)
            CaptureWriter.Write(sample, outcome); // lets a developer look at a sample report
        var dir = Path.Combine(Path.GetTempPath(), "rekit-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var files = CaptureWriter.Write(dir, outcome);
            var json = File.ReadAllText(files.Manifest);
            using var doc = JsonDocument.Parse(json);
            Assert.Equal(Rekit.Core.Manifest.RekitManifest.CurrentSchema, doc.RootElement.GetProperty("schema").GetInt32());
            Assert.Contains(doc.RootElement.GetProperty("apps").EnumerateArray(), a => a.TryGetProperty("id", out var w) && w.GetString() == "Valve.Steam");
            Assert.True(File.Exists(Path.Combine(dir, "winget", "apps.json")));
            Assert.True(Directory.GetFiles(Path.Combine(dir, "recipes", "suggested"), "*.yaml").Length >= 1);
            var md = File.ReadAllText(files.ReportMarkdown);
            Assert.Contains("Some Old Tool", md);
            Assert.Contains("<html", File.ReadAllText(files.ReportHtml));
            Assert.DoesNotContain(@"C:\Users\aub\AppData\Roaming", json); // tokenized
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
