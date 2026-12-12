using Rebuild.Inventory.Parsing;
using Rebuild.Inventory.Scanners;

namespace Rebuild.Tests;

public class VdfTests
{
    public const string LibraryFoldersNew = """
"libraryfolders"
{
	"0"
	{
		"path"		"C:\\Program Files (x86)\\Steam"
		"label"		""
		"contentid"		"123"
		"totalsize"		"0"
		"apps"
		{
			"228980"		"512"
		}
	}
	"1"
	{
		"path"		"E:\\SteamLibrary"
		"label"		"games"
		"apps"
		{
			"1643320"		"160000000000"  // STALKER 2
			"2183900"		"75000000000"
		}
	}
}
""";

    [Fact]
    public void Parses_current_libraryfolders_format()
    {
        var libs = SteamFiles.ParseLibraryFolders(LibraryFoldersNew);
        Assert.Equal(2, libs.Count);
        Assert.Equal(@"C:\Program Files (x86)\Steam", libs[0].Path);
        Assert.Equal(@"E:\SteamLibrary", libs[1].Path);
        Assert.Equal(160000000000, libs[1].AppSizes["1643320"]);
    }

    [Fact]
    public void Parses_legacy_libraryfolders_format()
    {
        var libs = SteamFiles.ParseLibraryFolders("""
"LibraryFolders"
{
	"TimeNextStatsReport"		"1700000000"
	"ContentStatsID"		"-123"
	"1"		"D:\\Games\\Steam"
}
""");
        Assert.Single(libs);
        Assert.Equal(@"D:\Games\Steam", libs[0].Path);
    }

    [Fact]
    public void Parses_appmanifest()
    {
        var m = SteamFiles.ParseAppManifest("""
"AppState"
{
	"appid"		"1643320"
	"name"		"S.T.A.L.K.E.R. 2: Heart of Chornobyl"
	"installdir"		"S.T.A.L.K.E.R. 2 Heart of Chornobyl"
	"SizeOnDisk"		"152000000000"
	"UserConfig" { "language" "english" }
}
""");
        Assert.NotNull(m);
        Assert.Equal("S.T.A.L.K.E.R. 2: Heart of Chornobyl", m!.Name);
        Assert.Equal(152000000000, m.SizeOnDisk);
    }

    [Fact]
    public void Handles_escapes_comments_and_unquoted_tokens()
    {
        var root = Vdf.Parse("// header\n\"a\" { key \"va\\\"lue\" \"n\" { } }");
        Assert.Equal("va\"lue", root["a"]!.Str("key"));
        Assert.True(root["a"]!["n"]!.IsObject);
    }

    [Fact]
    public void Survives_truncated_input() => Assert.NotNull(Vdf.Parse("\"a\" { \"b\" \"c\" "));
}

public class WingetParserTests
{
    public const string ExportJson = """
{
  "$schema" : "https://aka.ms/winget-packages.schema.2.0.json",
  "CreationDate" : "2026-12-12T10:00:00.000-00:00",
  "Sources" : [
    {
      "Packages" : [
        { "PackageIdentifier" : "Valve.Steam", "Version" : "2.10.91.91" },
        { "PackageIdentifier" : "Microsoft.VisualStudioCode", "Version" : "1.95.3" },
        { "PackageIdentifier" : "Discord.Discord", "Version" : "1.0.9172" },
        { "PackageIdentifier" : "Microsoft.VCRedist.2015+.x64", "Version" : "14.42.34433.0" },
        { "PackageIdentifier" : "OBSProject.OBSStudio", "Version" : "30.2.3" },
        { "PackageIdentifier" : "Git.Git", "Version" : "2.47.1" }
      ],
      "SourceDetails" : { "Argument" : "https://cdn.winget.microsoft.com/cache", "Identifier" : "Microsoft.Winget.Source_8wekyb3d8bbwe", "Name" : "winget", "Type" : "Microsoft.PreIndexed.Package" }
    },
    {
      "Packages" : [ { "PackageIdentifier" : "9NCBCSZSJRSB" } ],
      "SourceDetails" : { "Argument" : "https://storeedgefd.dsx.mp.microsoft.com/v9.0", "Identifier" : "StoreEdgeFD", "Name" : "msstore", "Type" : "Microsoft.Rest" }
    }
  ],
  "WinGetVersion" : "1.9.25200"
}
""";

    public const string ListOutput =
        "   - \r   \\ \r" +
        "Name                                   Id                                   Version          Available Source\n" +
        "--------------------------------------------------------------------------------------------------------------\n" +
        "Steam                                  Valve.Steam                          2.10.91.91                 winget\n" +
        "Microsoft Visual Studio Code (User)    Microsoft.VisualStudioCode           1.95.3           1.96.0    winget\n" +
        "Microsoft Visual C++ 2015-2022 Redist… Microsoft.VCRedist.2015+.x64         14.42.34433.0              winget\n" +
        "Discord                                Discord.Discord                      1.0.9172                   winget\n" +
        "Spotify Music                          9NCBCSZSJRSB                         1.2.52.442.0               msstore\n" +
        "Some Old Tool                          ARP\\Machine\\X64\\{ABCDEF}             1.0\n" +
        "Git                                    Git.Git                              2.47.1                     winget\n" +
        "4 upgrades available.\n";

    [Fact]
    public void Parses_export()
    {
        var e = WingetExportParser.Parse(ExportJson);
        Assert.Equal(7, e.Packages.Count);
        Assert.Equal("1.9.25200", e.WinGetVersion);
        Assert.Equal("msstore", e.Packages.Single(p => p.Id == "9NCBCSZSJRSB").SourceName);
        Assert.Null(e.Packages.Single(p => p.Id == "9NCBCSZSJRSB").Version);
    }

    [Fact]
    public void Parses_list_table()
    {
        var rows = WingetTableParser.Parse(ListOutput);
        Assert.Equal(7, rows.Count);
        var code = rows.Single(r => r.Id == "Microsoft.VisualStudioCode");
        Assert.Equal("Microsoft Visual Studio Code (User)", code.Name);
        Assert.Equal("1.95.3", code.Version);
        Assert.Equal("1.96.0", code.Available);
        Assert.Equal("winget", code.Source);
        Assert.Equal("msstore", rows.Single(r => r.Id == "9NCBCSZSJRSB").Source);
        Assert.True(rows.Single(r => r.Name == "Some Old Tool").IsLocalOnly);
        Assert.Equal("Microsoft Visual C++ 2015-2022 Redist…", rows.Single(r => r.Id.StartsWith("Microsoft.VCRedist")).Name);
    }

    [Fact]
    public void Parses_search_table_with_match_column()
    {
        var output =
            "Name        Id                  Version  Match          Source\n" +
            "--------------------------------------------------------------\n" +
            "CapFrameX   CXWorld.CapFrameX   1.7.4    Tag: capframex winget\n" +
            "FrameView   Nvidia.FrameView    1.6                     winget\n";
        var rows = WingetTableParser.Parse(output);
        Assert.Equal(2, rows.Count);
        Assert.Equal("CXWorld.CapFrameX", rows[0].Id);
        Assert.Equal("winget", rows[1].Source);
    }

    [Fact]
    public void Empty_or_garbage_output_yields_nothing()
    {
        Assert.Empty(WingetTableParser.Parse(""));
        Assert.Empty(WingetTableParser.Parse("No installed package found matching input criteria."));
    }
}

public class PowerShellJsonTests
{
    [Fact]
    public void Store_parse_accepts_single_object_and_skips_nonremovable()
    {
        using var one = System.Text.Json.JsonDocument.Parse("""{"Name":"SpotifyAB.SpotifyMusic","PackageFamilyName":"SpotifyAB.SpotifyMusic_zpdnekdrzrea0","Version":"1.2.52.442","Publisher":"CN=Spotify AB, O=x","InstallLocation":"C:\\Program Files\\WindowsApps\\x","NonRemovable":false}""");
        var pkgs = StoreScanner.Parse(one.RootElement);
        Assert.Single(pkgs);
        var app = StoreScanner.ToApp(pkgs[0]);
        Assert.Equal("Spotify Music", app.Name);
        Assert.Equal("Spotify AB", app.Publisher);
        Assert.True(app.Include);

        using var many = System.Text.Json.JsonDocument.Parse("""[{"Name":"Microsoft.WindowsCalculator","PackageFamilyName":"p","NonRemovable":false},{"Name":"Microsoft.Edge","PackageFamilyName":"q","NonRemovable":true}]""");
        var list = StoreScanner.Parse(many.RootElement);
        Assert.Single(list);
        Assert.False(StoreScanner.ToApp(list[0]).Include); // inbox app
    }

    [Fact]
    public void Driver_parse_dedupes_and_flags_network()
    {
        using var doc = System.Text.Json.JsonDocument.Parse("""
[{"DeviceName":"Intel(R) Ethernet Controller I225-V","DriverProviderName":"Intel","DriverVersion":"1.1.4.43","InfName":"oem42.inf","DeviceClass":"Net","DriverDate":"2024-05-01"},
 {"DeviceName":"Intel(R) Ethernet Controller I225-V","DriverProviderName":"Intel","DriverVersion":"1.1.4.43","InfName":"oem42.inf","DeviceClass":"Net"},
 {"DeviceName":"NVIDIA GeForce RTX 4090","DriverProviderName":"NVIDIA","DriverVersion":"32.0.15.6636","InfName":"oem7.inf","DeviceClass":"Display"}]
""");
        var d = DriverScanner.Parse(doc.RootElement);
        Assert.Equal(2, d.Count);
        Assert.True(d[0].IsNetwork);
        Assert.True(d[1].IsGpuOrChipset);
    }
}
