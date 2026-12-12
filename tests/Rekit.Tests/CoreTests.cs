using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Report;
using Rekit.Core.Text;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class PathTokenTests
{
    private static PathTokens Old() => PathTokens.FromSystem(new FakeSystemInfo());

    private static PathTokens New() => PathTokens.FromSystem(new FakeSystemInfo
    {
        UserProfile = @"C:\Users\aubre",
        AppData = @"C:\Users\aubre\AppData\Roaming",
        LocalAppData = @"C:\Users\aubre\AppData\Local",
        Known = { ["Documents"] = @"D:\Docs", ["SavedGames"] = @"C:\Users\aubre\Saved Games" },
    });

    [Theory]
    [InlineData(@"C:\Users\aub\AppData\Local\Foo\bar.ini", @"%LOCALAPPDATA%\Foo\bar.ini")]
    [InlineData(@"C:\Users\aub\AppData\Roaming\Code\User", @"%APPDATA%\Code\User")]
    [InlineData(@"c:\users\AUB\.runelite", @"%USERPROFILE%\.runelite")]
    [InlineData(@"C:\Users\aub\Documents\My Games\Foo", @"%DOCUMENTS%\My Games\Foo")]
    [InlineData(@"C:\Program Files (x86)\MSI Afterburner\Profiles", @"%PROGRAMFILES(X86)%\MSI Afterburner\Profiles")]
    [InlineData(@"C:\Program Files\Thing", @"%PROGRAMFILES%\Thing")]
    [InlineData(@"C:\Users\aubrey\x", @"%SYSTEMDRIVE%\Users\aubrey\x")]
    [InlineData(@"D:\Tools\Revo", @"D:\Tools\Revo")]
    public void Tokenize(string path, string expected) => Assert.Equal(expected, Old().Tokenize(path));

    [Fact]
    public void Tokenize_exact_root_is_just_the_token() => Assert.Equal("%APPDATA%", Old().Tokenize(@"C:\Users\aub\AppData\Roaming\"));

    [Fact]
    public void Expand_handles_mixed_case_tokens_from_recipes() =>
        Assert.Equal(@"C:\Program Files (x86)\MSI Afterburner\Profiles", Old().Expand(@"%ProgramFiles(x86)%\MSI Afterburner\Profiles"));

    [Theory]
    [InlineData(@"C:\Users\aub\AppData\Local\Foo", @"C:\Users\aubre\AppData\Local\Foo")]
    [InlineData(@"C:\Users\aub\Documents\PowerShell\profile.ps1", @"D:\Docs\PowerShell\profile.ps1")]
    [InlineData(@"C:\Users\aub\.gitconfig", @"C:\Users\aubre\.gitconfig")]
    [InlineData(@"E:\SteamLibrary", @"E:\SteamLibrary")]
    public void Rewrite_old_profile_to_new(string oldPath, string expected) =>
        Assert.Equal(expected, PathTokens.Rewrite(oldPath, Old(), New()));

    [Theory]
    [InlineData("MSI Afterburner 4.6.5", "MSI Afterburner*", true)]
    [InlineData("msi afterburner", "MSI Afterburner*", true)]
    [InlineData("Afterburner", "MSI Afterburner*", false)]
    [InlineData("NVIDIA Graphics Driver 566.36", "NVIDIA Graphics Driver*", true)]
    [InlineData("Code Cache", "*Cache*", true)]
    [InlineData("a.log", "*.log", true)]
    [InlineData("Git", "Git", true)]
    [InlineData("GitHub Desktop", "Git", false)]
    public void Glob(string text, string pattern, bool expected) => Assert.Equal(expected, PathUtil.GlobMatch(text, pattern));

    [Theory]
    [InlineData(@"C:\a\b", @"C:\a", true)]
    [InlineData(@"C:\a", @"C:\a\", true)]
    [InlineData(@"C:\ab", @"C:\a", false)]
    [InlineData(@"d:\x", @"C:\", false)]
    public void IsUnder(string p, string root, bool expected) => Assert.Equal(expected, PathUtil.IsUnder(p, root));

    [Fact]
    public void Drive_helpers()
    {
        Assert.Equal("C:", PathUtil.DriveOf(@"c:\x"));
        Assert.Null(PathUtil.DriveOf(@"\\server\share"));
        Assert.True(PathUtil.IsOnDrive(@"C:\Users", "C:"));
        Assert.Equal(@"C:\", PathUtil.GetParent(@"C:\Users"));
    }
}

public class NameMatcherTests
{
    [Theory]
    [InlineData("Mozilla Firefox (x64 en-US)", "mozilla firefox")]
    [InlineData("7-Zip 24.08 (x64)", "7 zip")]
    [InlineData("Microsoft Visual Studio Code (User)", "microsoft visual studio code")]
    [InlineData("Notepad++ (64-bit x64)", "notepad")]
    public void Normalize(string input, string expected) => Assert.Equal(expected, NameMatcher.Normalize(input));

    [Fact]
    public void IdTokens_split_camel_case()
    {
        var t = NameMatcher.IdTokens("Microsoft.VisualStudioCode");
        Assert.Contains("visual", t);
        Assert.Contains("code", t);
        Assert.Contains("visualstudiocode", t);
    }

    [Fact]
    public void Truncated_names_match_by_prefix()
    {
        Assert.True(NameMatcher.TruncatedEquals("Microsoft Visual C++ 2015-2022 Redistributable (x64)", "Microsoft Visual C++ 2015-2022 Redist…"));
        Assert.False(NameMatcher.TruncatedEquals("Microsoft Visual C++ 2013 Redistributable", "Microsoft Visual C++ 2015-2022 Redist…"));
        Assert.True(NameMatcher.TruncatedEquals("Steam", "steam"));
    }

    [Fact]
    public void Similarity_ranks_the_right_thing_higher()
    {
        Assert.True(NameMatcher.NameSimilarity("OBS Studio", "OBS Studio") > 0.99);
        Assert.True(NameMatcher.NameSimilarity("Discord", "Discord PTB") > NameMatcher.NameSimilarity("Discord", "Steam"));
        Assert.True(NameMatcher.PublisherSimilarity("Valve Corporation", "Valve.Steam") > 0.9);
        Assert.Equal(1, NameMatcher.VersionSimilarity("1.2.3", "1.2.3"));
        Assert.Equal(0.7, NameMatcher.VersionSimilarity("1.2.3", "1.2.9"));
        Assert.Equal(0.5, NameMatcher.VersionSimilarity(null, "1.0"));
    }

    [Fact]
    public void Bytes_format() => Assert.Equal("1.5 GB", Format.Bytes(1610612736));
}

public class ManifestTests
{
    [Fact]
    public void Build_round_trips_and_follows_spec_shape()
    {
        var scan = new ScanResult
        {
            CapturedAtUtc = new DateTime(2026, 12, 12, 20, 0, 0, DateTimeKind.Utc),
            Machine = new MachineInfo { Name = "BIGPP", User = "aub", OsBuild = "26100.1", OsDrive = "C:" },
            Apps =
            {
                new AppEntry { Key = "steam", Name = "Steam", WingetId = "Valve.Steam", WingetSource = "winget", Tier = Tier.A, Version = "2.1", Scope = InstallScope.Machine, Match = MatchConfidence.Exact, MatchMethod = "winget list" },
                new AppEntry { Key = "vcredist", Name = "VC++", WingetId = "Microsoft.VCRedist.2015+.x64", WingetSource = "winget", Tier = Tier.A, Category = AppCategory.Runtime, PinVersion = true, Version = "14.4" },
                new AppEntry { Key = "portable-revo", Name = "Revo", Tier = Tier.E, Category = AppCategory.Portable, InstallLocation = @"D:\Tools\Revo" },
                new AppEntry { Key = "oldthing", Name = "Old Thing", Tier = Tier.D, HelpLink = "https://example.com" },
                new AppEntry { Key = "skip", Name = "Skipped", Tier = Tier.A, WingetId = "X.Y", Include = false },
            },
            ConfigSuggestions = { new ConfigSuggestion { Id = "cfg-obs", AppName = "OBS", TokenPath = @"%APPDATA%\obs-studio", Include = true } },
            Libraries = { new LibraryEntry { Launcher = "steam", Path = @"E:\SteamLibrary", GameCount = 3 } },
            Drivers = { new DriverEntry { DeviceName = "Intel(R) Ethernet I225-V", DeviceClass = "Net", InfName = "oem12.inf" }, new DriverEntry { DeviceName = "Audio", DeviceClass = "MEDIA" } },
            Findings = { new Finding(Severity.Warning, "x", "y"), new Finding(Severity.Info, "a", "b") },
        };
        scan.Apps[0].Recipes.Add("steam-cfg");
        var m = ManifestBuilder.Build(scan, PathTokens.FromSystem(new FakeSystemInfo()), "0.1.0");

        Assert.Equal(RekitManifest.CurrentSchema, m.Schema);
        Assert.Equal(4, m.Apps.Count);
        Assert.Equal("Microsoft.VCRedist.2015+.x64", m.Apps[0].Id); // runtimes first
        Assert.Equal("14.4", m.Apps[0].Version); // pinned
        Assert.Null(m.Apps.Single(a => a.Id == "Valve.Steam").Version); // not pinned → latest
        Assert.Equal("portable", m.Apps.Single(a => a.Tier == "E").Source);
        Assert.Equal(@"D:\Tools\Revo", m.Apps.Single(a => a.Tier == "E").Path);
        Assert.Equal("https://example.com", m.Apps.Single(a => a.Tier == "D").Link);
        Assert.Single(m.Excluded);
        Assert.Contains("cfg-obs", m.Recipes);
        Assert.Contains("steam-cfg", m.Recipes);
        Assert.False(m.Drivers.Exported);
        Assert.Equal(2, m.Drivers.Count);
        Assert.Single(m.Drivers.Network);
        Assert.Single(m.Warnings);

        var json = ManifestSerializer.Serialize(m);
        Assert.Contains("\"schema\": 2", json);
        Assert.Contains("\"id\": \"Valve.Steam\"", json);
        var back = ManifestSerializer.Deserialize(json);
        Assert.Equal(m.Apps.Count, back.Apps.Count);
        Assert.Equal("E:\\SteamLibrary", back.Libraries[0].Path);
    }

    [Fact]
    public void Newer_schema_is_rejected() =>
        Assert.Throws<InvalidDataException>(() => ManifestSerializer.Deserialize("{\"schema\": 99}"));

    [Fact]
    public void Saved_matches_upsert_and_find()
    {
        var s = new SavedMatches();
        s.Upsert(new AppEntry { Name = "Steam", Publisher = "Valve Corporation", WingetId = "Valve.Steam", WingetSource = "winget", Tier = Tier.A });
        s.Upsert(new AppEntry { Name = "Steam", Publisher = "Valve Corporation", WingetId = "Valve.Steam2", WingetSource = "winget", Tier = Tier.A });
        var back = SavedMatches.Load(s.Serialize());
        Assert.Single(back.Matches);
        Assert.Equal("Valve.Steam2", back.Find("steam", "Valve Corp.")?.WingetId ?? back.Find("Steam", "Valve Corporation")!.WingetId);
    }
}

public class ReportTests
{
    [Fact]
    public void Report_lists_manual_items_and_escapes_html()
    {
        var scan = new ScanResult { Machine = new MachineInfo { Name = "BIGPP" } };
        scan.Apps.Add(new AppEntry { Name = "Thing <script>", Tier = Tier.D, HelpLink = "https://vendor.example/dl" });
        scan.Apps.Add(new AppEntry { Name = "Steam", Tier = Tier.A, WingetId = "Valve.Steam" });
        var doc = ReportBuilder.Build(scan);
        var md = doc.ToMarkdown();
        var html = doc.ToHtml();
        Assert.Contains("- [ ] Thing <script>: https://vendor.example/dl", md);
        Assert.Contains("&lt;script&gt;", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("<a href=\"https://vendor.example/dl\">", html);
        Assert.Equal(50, ReportBuilder.Stats(scan).AutoPercent);
    }
}
