using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Inventory;
using Rekit.Inventory.Matching;
using Rekit.Inventory.Parsing;
using Rekit.Inventory.Scanners;
using Rekit.Recipes;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class RegistryScannerTests
{
    [Fact]
    public void Reads_all_hives_and_filters_noise()
    {
        var reg = new FakeRegistry()
            .App("Steam", "Steam", "2.10.91.91", "Valve Corporation", @"C:\Program Files (x86)\Steam", view: RegView.Registry32)
            .App("{GUID-A}", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.42.34433", "14.42.34433.0", "Microsoft Corporation")
            .App("{GUID-B}", "Microsoft Visual C++ 2022 X64 Minimum Runtime - 14.42.34433", "14.42.34433", "Microsoft Corporation", systemComponent: 1)
            .App("KB5001234", "Security Update for Thing")
            .App("Discord", "Discord", "1.0.9172", "Discord Inc.", @"C:\Users\aub\AppData\Local\Discord", hive: RegHive.CurrentUser)
            .App("Steam App 1643320", "S.T.A.L.K.E.R. 2: Heart of Chornobyl", null, "GSC Game World", @"E:\SteamLibrary\steamapps\common\S.T.A.L.K.E.R. 2 Heart of Chornobyl", uninstall: "\"C:\\Program Files (x86)\\Steam\\steam.exe\" steam://uninstall/1643320")
            .App("{NV}", "NVIDIA Graphics Driver 566.36", "566.36", "NVIDIA Corporation")
            .App("{X}", "Tool", "1.0", "Someone", link: "ms-settings:nope");
        reg.Set(RegHive.LocalMachine, RegView.Registry64, RegistryUninstallScanner.UninstallPath + "\\Child", "DisplayName", "Child");
        reg.Set(RegHive.LocalMachine, RegView.Registry64, RegistryUninstallScanner.UninstallPath + "\\Child", "ParentKeyName", "Parent");

        var raw = new RegistryUninstallScanner(reg).ReadRaw();
        var apps = RegistryUninstallScanner.ToApps(raw);
        foreach (var a in apps) AppClassifier.Classify(a);

        Assert.DoesNotContain(apps, a => a.Name.Contains("Minimum Runtime"));
        Assert.DoesNotContain(apps, a => a.Name.Contains("Security Update"));
        Assert.DoesNotContain(apps, a => a.Name == "Child");
        Assert.Equal(InstallScope.User, apps.Single(a => a.Name == "Discord").Scope);
        Assert.Equal(AppCategory.Runtime, apps.Single(a => a.Name.StartsWith("Microsoft Visual C++")).Category);
        Assert.Equal(AppCategory.DriverPackage, apps.Single(a => a.Name.StartsWith("NVIDIA Graphics")).Category);
        Assert.Contains("steam-game", apps.Single(a => a.Name.StartsWith("S.T.A.L.K.E.R.")).Notes);
        Assert.Null(apps.Single(a => a.Name == "Tool").HelpLink);
        Assert.Contains("registry:HKLM32", apps.Single(a => a.Name == "Steam").FoundIn);
    }

    [Fact]
    public void Same_app_in_two_views_merges()
    {
        var reg = new FakeRegistry()
            .App("{A}", "7-Zip 24.08 (x64)", "24.08", "Igor Pavlov")
            .App("{A}", "7-Zip 24.08 (x64)", "24.08", "Igor Pavlov", view: RegView.Registry32);
        var apps = RegistryUninstallScanner.ToApps(new RegistryUninstallScanner(reg).ReadRaw());
        Assert.Single(apps);
        Assert.Equal(2, apps[0].FoundIn.Count);
    }
}

public class AppMatcherTests
{
    private static AppEntry App(string name, string? pub = null, string? ver = null, AppCategory cat = AppCategory.App) =>
        new() { Key = name, Name = name, Publisher = pub, Version = ver, Category = cat };

    [Fact]
    public async Task Tiers_follow_the_spec_order()
    {
        var export = WingetExportParser.Parse(WingetParserTests.ExportJson);
        var list = WingetTableParser.Parse(WingetParserTests.ListOutput);
        var apps = new List<AppEntry>
        {
            App("Steam", "Valve Corporation", "2.10.91.91"),
            App("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "1.95.3"),
            App("Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.42.34433", "Microsoft Corporation", "14.42.34433.0", AppCategory.Runtime),
            App("OBS Studio", "OBS Project", "30.2.3"),                 // not in list output: export heuristic
            App("Spotify Music", "Spotify AB", null, AppCategory.StoreApp),
            App("CapFrameX", "CXWorld", "1.7.4"),                       // nowhere: winget search
            App("Weird Internal Tool", "Nobody", "0.1"),                // nothing matches
            App("Git", "The Git Development Community", "2.47.1"),
            new() { Key = "portable-revo", Name = "Revo", Category = AppCategory.Portable },
        };
        var saved = new SavedMatches();
        var searched = new List<string>();
        Task<List<WingetRow>> Search(string q, CancellationToken _)
        {
            searched.Add(q);
            return Task.FromResult(q.StartsWith("CapFrameX")
                ? new List<WingetRow> { new("CapFrameX", "CXWorld.CapFrameX", "1.7.4", null, "winget", null), new("FrameView", "Nvidia.FrameView", "1.6", null, "winget", null) }
                : new List<WingetRow> { new("Totally Different", "Foo.Bar", "9", null, "winget", null) });
        }

        var result = await new AppMatcher().MatchAsync(apps, export, list, saved, Search, null, default);
        AppEntry Get(string n) => result.Single(a => a.Name == n);

        Assert.Equal(("Valve.Steam", Tier.A, MatchConfidence.Exact), (Get("Steam").WingetId, Get("Steam").Tier, Get("Steam").Match));
        Assert.Equal("Microsoft.VisualStudioCode", Get("Microsoft Visual Studio Code (User)").WingetId);
        Assert.Equal("Microsoft.VCRedist.2015+.x64", result.Single(a => a.Name.StartsWith("Microsoft Visual C++")).WingetId); // truncated name
        Assert.Equal("OBSProject.OBSStudio", Get("OBS Studio").WingetId);
        Assert.Equal("export id by name", Get("OBS Studio").MatchMethod);
        Assert.Equal((Tier.B, "9NCBCSZSJRSB"), (Get("Spotify Music").Tier, Get("Spotify Music").WingetId));
        Assert.Equal(("CXWorld.CapFrameX", MatchConfidence.Likely), (Get("CapFrameX").WingetId, Get("CapFrameX").Match));
        Assert.Equal(Tier.D, Get("Weird Internal Tool").Tier);
        Assert.Equal(Tier.E, Get("Revo").Tier);
        Assert.Equal("Git.Git", Get("Git").WingetId);
        // Discord is in the export but had no registry entry here: added from the export so it still reinstalls.
        Assert.Contains(result, a => a.WingetId == "Discord.Discord" && a.FoundIn.Contains("winget-export") && a.Name == "Discord");
        // No winget id is used twice.
        Assert.Equal(result.Count(a => a.WingetId is not null), result.Where(a => a.WingetId is not null).Select(a => a.WingetId).Distinct().Count());
        // Only unmatched apps get searched, and portable folders never.
        Assert.Equal(["CapFrameX", "Weird Internal Tool"], searched);
    }

    [Fact]
    public async Task Cut_off_ids_in_the_list_table_resolve_to_the_export_id()
    {
        var export = WingetExportParser.Parse(WingetParserTests.ExportJson);
        var list = new List<WingetRow>
        {
            new("Microsoft Visual Studio Code (User)", "Microsoft.VisualStud…", "1.95.3", null, "winget", null),
            new("Mystery Tool", "Mystery.Too…", "1.0", null, "winget", null), // no export id starts like this: ignored
        };
        var apps = new List<AppEntry> { App("Microsoft Visual Studio Code (User)", "Microsoft Corporation", "1.95.3"), App("Mystery Tool", "Mystery") };
        var res = await new AppMatcher(new MatchOptions { UseSearch = false }).MatchAsync(apps, export, list, null, null, null, default);
        var code = res.Single(a => a.Name.StartsWith("Microsoft Visual Studio Code"));
        Assert.Equal(("Microsoft.VisualStudioCode", "winget list"), (code.WingetId, code.MatchMethod));
        Assert.Equal(Tier.D, res.Single(a => a.Name == "Mystery Tool").Tier);
        Assert.DoesNotContain(res, a => a.WingetId?.EndsWith('…') == true);
    }

    [Fact]
    public async Task Saved_matches_win_and_can_force_manual()
    {
        var saved = new SavedMatches();
        saved.Upsert(new AppEntry { Name = "Weird Internal Tool", Publisher = "Nobody", WingetId = "Nobody.Weird", WingetSource = "winget" });
        saved.Upsert(new AppEntry { Name = "Steam", Publisher = "Valve Corporation", WingetId = null });
        var apps = new List<AppEntry> { App("Weird Internal Tool", "Nobody"), App("Steam", "Valve Corporation") };
        var res = await new AppMatcher(new MatchOptions { UseSearch = false }).MatchAsync(apps, null, [], saved, null, null, default);
        Assert.Equal(("Nobody.Weird", Tier.A, MatchConfidence.Confirmed), (res[0].WingetId, res[0].Tier, res[0].Match));
        Assert.Equal((null, Tier.D, MatchConfidence.Confirmed), (res[1].WingetId, res[1].Tier, res[1].Match));
    }

    [Fact]
    public async Task Installer_recipe_makes_tier_C_and_missing_winget_degrades_to_D()
    {
        var a = App("Vendor Thing", "Vendor");
        a.HasInstallerRecipe = true;
        var res = await new AppMatcher().MatchAsync([a, App("Other")], null, [], null, null, null, default);
        Assert.Equal(Tier.C, res[0].Tier);
        Assert.Equal(Tier.D, res[1].Tier);
    }

    [Fact]
    public void Export_heuristic_does_not_confuse_edge_with_webview()
    {
        var edge = App("Microsoft Edge", "Microsoft Corporation", "131.0");
        var webview = new WingetExportPackage("Microsoft.EdgeWebView2Runtime", "131.0", "winget", null);
        var real = new WingetExportPackage("Microsoft.Edge", "131.0", "winget", null);
        var t = Rekit.Core.Text.NameMatcher.Tokens(edge.Name);
        Assert.True(AppMatcher.ExportScore(edge, t, real) > AppMatcher.ExportScore(edge, t, webview));
        Assert.True(AppMatcher.ExportScore(edge, t, webview) < 0.92);
    }

    [Theory]
    [InlineData("Microsoft SQL Server 2025 LocalDB", "Microsoft SQL Server 2025 Developer", "Microsoft.SQLServer.2025.Developer", false)]
    [InlineData("Windows Software Development Kit - Windows 10.0.26100.7705", "Windows Software Development Kit - Windows 10.0.19041.685", "Microsoft.WindowsSDK.10.0.19041", false)]
    [InlineData("Windows Software Development Kit - Windows 10.0.26100.7705", "Windows Software Development Kit - Windows 10.0.26100.7705", "Microsoft.WindowsSDK.10.0.26100", true)]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox", "Mozilla.Firefox", true)]
    [InlineData("Microsoft Azure Service Fabric", "Microsoft Azure Service Fabric Runtime", "Microsoft.ServiceFabricRuntime", true)]
    [InlineData("Spotify", "Spotify - Music and Podcasts", "9NCBCSZSJRSB", true)]
    public void Search_hits_must_be_the_same_product(string installed, string rowName, string rowId, bool ok)
    {
        var row = new WingetRow(rowName, rowId, "1.0", null, "winget", null);
        Assert.Equal(ok, AppMatcher.SearchCompatible(App(installed, null, "1.0"), row));
    }

    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "Mozilla Firefox")]
    [InlineData("7-Zip 24.08 (x64)", "7-Zip")]
    [InlineData("Notepad++ (64-bit x64)", "Notepad++")]
    public void Search_query_strips_versions_and_arch(string name, string q) => Assert.Equal(q, AppMatcher.SearchQuery(name));
}

public class RecipeTests
{
    [Fact]
    public void Starter_recipes_all_load()
    {
        var set = RecipeLoader.LoadStarter();
        Assert.Empty(set.Errors);
        Assert.Equal(9, set.Recipes.Count);
        Assert.Contains(set.Recipes, r => r.Id == "msi-afterburner" && r.Restore.RequiresAppClosed.Contains("MSIAfterburner.exe"));
        Assert.Contains(set.Recipes, r => r.Id == "runelite" && r.Exclude.Contains("cache"));
    }

    [Fact]
    public void Rejects_unsafe_installer_and_missing_match()
    {
        Assert.Throws<InvalidDataException>(() => RecipeLoader.Parse("id: x\nmatch: { wingetId: A.B }\ninstaller: { url: 'http://x', sha256: 'ab' }", "t"));
        Assert.Throws<InvalidDataException>(() => RecipeLoader.Parse("id: x\nmatch: {}", "t"));
        var ok = RecipeLoader.Parse($"id: x\nmatch: {{ wingetId: A.B }}\ninstaller: {{ url: 'https://vendor.example/x.exe', sha256: '{new string('a', 64)}', args: '/S' }}", "t");
        Assert.Equal("/S", ok.Installer!.Args);
    }

    [Fact]
    public void User_recipe_overrides_starter_and_bad_files_are_reported()
    {
        var fs = new FakeFileSystem()
            .File(@"D:\Bundle\recipes\git.yaml", "id: git\nmatch: { wingetId: Git.Git }\ncapture:\n  files:\n    - path: '%USERPROFILE%\\.gitconfig'\n    - path: '%USERPROFILE%\\.gitignore_global'\n")
            .File(@"D:\Bundle\recipes\broken.yaml", "id: [oops")
            .File(@"D:\Bundle\recipes\suggested\cfg-obs.yaml", "id: cfg-obs\nmatch: { pathExists: '%APPDATA%\\obs-studio' }\n");
        var set = RecipeLoader.LoadAll(fs, [@"D:\Bundle\recipes"]);
        Assert.Single(set.Recipes, r => r.Id == "git");
        Assert.Equal(2, set.Recipes.Single(r => r.Id == "git").Capture.Files.Count);
        Assert.Equal("suggested", set.Recipes.Single(r => r.Id == "cfg-obs").Origin);
        Assert.Single(set.Errors);
    }

    [Fact]
    public void Matcher_attaches_recipes_by_id_glob_or_path()
    {
        var fs = new FakeFileSystem().Dir(@"C:\Users\aub\.runelite");
        var tokens = PathTokens.FromSystem(new FakeSystemInfo());
        var apps = new List<AppEntry>
        {
            new() { Name = "MSI Afterburner 4.6.5", Publisher = "MSI Co., LTD" },
            new() { Name = "Visual Studio Code", WingetId = "Microsoft.VisualStudioCode" },
        };
        var pathOnly = RecipeMatcher.Apply(RecipeLoader.LoadStarter().Recipes, apps, fs, tokens);
        Assert.Contains("msi-afterburner", apps[0].Recipes);
        Assert.Contains("vscode", apps[1].Recipes);
        Assert.Contains(pathOnly, r => r.Id == "runelite");
    }

    [Fact]
    public void Suggested_recipe_round_trips_through_yaml()
    {
        var s = new ConfigSuggestion { Id = "cfg-obs-studio", AppName = "OBS Studio", TokenPath = @"%APPDATA%\obs-studio", Excludes = ["*Cache*", "logs"] };
        var yaml = RecipeLoader.ToYaml(SuggestedRecipeFactory.FromSuggestion(s));
        var back = RecipeLoader.Parse(yaml, "t");
        Assert.Equal(@"%APPDATA%\obs-studio", back.Match.PathExists);
        Assert.Equal(@"%APPDATA%\obs-studio", back.Capture.Files[0].Path);
        Assert.Contains("logs", back.Exclude);
    }
}

public class ClassifierTests
{
    [Theory]
    [InlineData("Microsoft Visual C++ 2015-2022 Redist", null, AppCategory.Runtime)]
    [InlineData("Microsoft.VCRedist.2015+.x64", "Microsoft.VCRedist.2015+.x64", AppCategory.Runtime)]
    [InlineData("Microsoft Windows Desktop Runtime - 8.0.11 (x64)", null, AppCategory.Runtime)]
    [InlineData("Microsoft .NET SDK 9.0.101 (x64)", null, AppCategory.App)]
    [InlineData("Realtek High Definition Audio Driver", null, AppCategory.DriverPackage)]
    [InlineData("Microsoft Edge", "Microsoft.Edge", AppCategory.App)]
    public void Classifies(string name, string? key, AppCategory expected)
    {
        var a = new AppEntry { Name = name, Key = key ?? name, Publisher = name.StartsWith("Realtek") ? "Realtek Semiconductor Corp." : "Microsoft Corporation" };
        AppClassifier.Classify(a);
        Assert.Equal(expected, a.Category);
    }
}

public class ComponentRulesTests
{
    [Fact]
    public void WebView2_is_part_of_Windows_under_either_name_and_Edge_stays()
    {
        var byName = new AppEntry { Key = "a", Name = "Microsoft Edge WebView2 Runtime", Category = AppCategory.App, Tier = Tier.D };
        var byId = new AppEntry { Key = "b", Name = "Microsoft.EdgeWebView2Runtime", WingetId = "Microsoft.EdgeWebView2Runtime", Category = AppCategory.App, Tier = Tier.A };
        var edge = new AppEntry { Key = "c", Name = "Microsoft Edge", WingetId = "Microsoft.Edge", Category = AppCategory.App, Tier = Tier.A };
        Assert.Equal(2, ComponentRules.Apply([byName, byId, edge]));
        Assert.False(byName.Include);
        Assert.False(byId.Include);
        Assert.True(edge.Include);
    }

    private static AppEntry App(string name, Tier tier, string? id = null) =>
        new() { Key = name, Name = name, Tier = tier, WingetId = id, Category = AppCategory.App };

    [Fact]
    public void Components_leave_only_when_their_parent_reinstalls()
    {
        var apps = new List<AppEntry>
        {
            App("Visual Studio Enterprise 2022", Tier.A, "Microsoft.VisualStudio.2022.Enterprise"),
            App("Microsoft Visual Studio Installer", Tier.D),
            App("vs_CoreEditorFonts", Tier.D),
            App("Microsoft .NET SDK 11.0.100 (x64) from Visual Studio", Tier.D),
            App("Microsoft System CLR Types for SQL Server 2016", Tier.D),
            App("Mozilla Maintenance Service", Tier.D),          // no Firefox on the list: stays manual
            App("Microsoft Windows Application Compatibility Fix Database", Tier.D),
            App("Contoso Widget Studio", Tier.D),
        };
        Assert.Equal(5, ComponentRules.Apply(apps));
        Assert.False(apps.Single(a => a.Name == "vs_CoreEditorFonts").Include);
        Assert.Contains("Visual Studio Enterprise 2022", apps.Single(a => a.Name == "Microsoft Visual Studio Installer").ExcludedReason);
        Assert.True(apps.Single(a => a.Name == "Mozilla Maintenance Service").Include);
        Assert.True(apps.Single(a => a.Name == "Contoso Widget Studio").Include);
        Assert.True(apps.Single(a => a.Name == "Visual Studio Enterprise 2022").Include);
    }
}
