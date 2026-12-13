using System.Xml.Linq;
using Rekit.Core.Manifest;
using Rekit.Engine.Bundle;
using Rekit.Engine.Capture;
using Rekit.Engine.Docs;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class M5Tests
{
    private static readonly XNamespace U = "urn:schemas-microsoft-com:unattend";

    [Fact]
    public void Autounattend_skips_eula_and_privacy_and_starts_rekit_from_any_drive()
    {
        var xml = AutounattendBuilder.Build(new AutounattendOptions(@"\RekitBundle", "en-US", "Eastern Standard Time", BypassNro: false));
        var doc = XDocument.Parse(xml);
        Assert.Equal("true", doc.Descendants(U + "HideEULAPage").Single().Value);
        Assert.Equal("3", doc.Descendants(U + "ProtectYourPC").Single().Value);
        Assert.Equal("Eastern Standard Time", doc.Descendants(U + "TimeZone").Single().Value);
        Assert.Equal("en-US", doc.Descendants(U + "UILanguage").Single().Value);
        var cmd = doc.Descendants(U + "CommandLine").Single().Value;
        Assert.Contains(@"if exist ""%d:\RekitBundle\Rekit.exe""", cmd);
        Assert.Contains(@"--bundle ""%d:\RekitBundle"" --start", cmd);
        Assert.Empty(doc.Descendants(U + "DiskConfiguration"));
        Assert.Empty(doc.Descendants(U + "ProductKey"));
        Assert.DoesNotContain("specialize", xml);
    }

    [Fact]
    public void Autounattend_bypass_nro_and_drive_root_bundle()
    {
        var xml = AutounattendBuilder.Build(new AutounattendOptions("", null, null, BypassNro: true));
        var doc = XDocument.Parse(xml);
        Assert.Contains("BypassNRO", doc.Descendants(U + "Path").Single().Value);
        Assert.Empty(doc.Descendants(U + "UILanguage"));
        Assert.Contains(@"--bundle ""%d:\."" --start", doc.Descendants(U + "CommandLine").Single().Value);
    }

    [Fact]
    public void Os_disk_json_parses_numeric_and_text_bus_types()
    {
        var d = OsDiskPart.Parse("""{"Number":0,"FriendlyName":"Samsung SSD 980 PRO 1TB","Size":1000204886016,"SerialNumber":"  S5GXNX0R123456 ","BusType":17}""")!;
        Assert.Equal(0, d.Number);
        Assert.Equal("NVMe", d.Bus);
        Assert.Equal("S5GXNX0R123456", d.Serial);
        Assert.Equal("SATA", OsDiskPart.Parse("""[{"Number":1,"BusType":"SATA"}]""")!.Bus);
    }

    private static TestRestore Built()
    {
        var t = new TestRestore();
        t.App("Mozilla.Firefox", "Firefox");
        t.App("someapp", "Some Tool", source: "manual").Link = "https://example.com/tool";
        t.Manifest.Libraries.Add(new ManifestLibrary { Launcher = "epic", Path = @"C:\Program Files\Epic Games", OnOsDrive = true, GameCount = 3 });
        t.Manifest.Libraries.Add(new ManifestLibrary { Launcher = "gog", Path = @"D:\GOG Games", GameCount = 2 });
        t.Manifest.Bundle = new BundleInfo
        {
            BuiltAt = DateTime.UtcNow, AutounattendWritten = true, NvidiaFile = @"nvidia\profiles.json", NvidiaSettingCount = 7,
            OsDisk = new OsDiskInfo { Number = 0, Model = "Samsung SSD 980 PRO 1TB", SizeBytes = 1_000_204_886_016, Bus = "NVMe", Serial = "S5GX" },
            Problems = { new ManifestFinding { Severity = "warning", Area = "Drivers", Message = "Driver export didn't finish." } },
        };
        return t;
    }

    [Fact]
    public void Checklist_covers_the_wipe_install_and_manual_parts()
    {
        var t = Built();
        var md = ChecklistBuilder.Build(t.Manifest, t.Layout).ToMarkdown();
        Assert.Contains("## Fix these first", md);
        Assert.Contains("Driver export didn't finish.", md);
        Assert.Contains("--verify", md);
        Assert.Contains("recovery key", md);
        Assert.Contains("Firefox: check sync is on", md);
        Assert.Contains("Sign back in, in this order", md);
        Assert.Contains(@"Epic Games library C:\Program Files\Epic Games is on the OS drive (3 game(s))", md);
        Assert.Contains("Some Tool https://example.com/tool", md);
        Assert.Contains("autounattend.xml", md);
        Assert.Contains("disk 0, Samsung SSD 980 PRO 1TB", md);
        Assert.Contains("serial S5GX", md);
        Assert.Contains("7 3D setting(s)", md);
        Assert.Contains("digital vibrance", md);
        Assert.Contains("Default apps", md);
        Assert.Contains("Scan and import folders", md);
        Assert.Contains("Wi-Fi", md);
    }

    [Fact]
    public async Task Verify_catches_missing_and_changed_files()
    {
        var t = Built();
        t.Fs.WriteAllText(t.Layout.Exe, "exe");
        t.Fs.WriteAllText(t.Layout.Manifest, "{}");
        t.Fs.WriteAllText(t.Layout.Path(@"installers\app\setup.exe"), "one");
        t.Fs.WriteAllText(t.Layout.Path(@"configs\vscode\settings.json"), "two");
        t.Fs.WriteAllText(t.Layout.Path(@"userdata\Pictures\a.jpg"), "p");
        t.Fs.WriteAllText(t.Layout.Path(@"logs\build.log"), "log");
        t.Manifest.Bundle!.UserData.Add(new BundledUserFolder { Name = "Pictures", Dir = @"userdata\Pictures", Files = 2 });
        await new IndexPart().RunAsync(t.BundleContext(), default);

        var idx = BundleIndex.Load(t.Fs.ReadAllText(t.Layout.Hashes));
        Assert.Contains(@"installers\app\setup.exe", idx.Files.Keys);
        Assert.Contains("Rekit.exe", idx.Files.Keys);
        Assert.DoesNotContain(idx.Files.Keys, k => k.StartsWith("logs") || k.StartsWith("userdata") || k == "manifest.json");

        var ok = BundleVerifier.Verify(t.Fs, t.Layout, t.Manifest);
        Assert.Equal(["Pictures: 1 of 2 files present in userdata\\Pictures."], ok.Problems);

        t.Fs.WriteAllText(t.Layout.Path(@"installers\app\setup.exe"), "tampered");
        t.Fs.DeleteFile(t.Layout.Path(@"configs\vscode\settings.json"));
        var bad = BundleVerifier.Verify(t.Fs, t.Layout, t.Manifest);
        Assert.Contains(@"Changed or damaged: installers\app\setup.exe", bad.Problems);
        Assert.Contains(@"Missing: configs\vscode\settings.json", bad.Problems);
    }

    [Fact]
    public async Task Full_bundle_build_writes_checklist_autounattend_and_hashes()
    {
        var t = new TestRestore();
        t.Nvidia.IsAvailable = false;
        var opt = new BundleOptions { Locale = "en-US", TimeZone = "Eastern Standard Time", ExportDrivers = false };
        await BundleBuilder.BuildAsync(t.BundleContext(opt), BundleBuilder.DefaultParts());
        Assert.True(t.Fs.FileExists(t.Layout.ChecklistHtml));
        Assert.True(t.Fs.FileExists(t.Layout.Checklist));
        Assert.True(t.Fs.FileExists(t.Layout.Autounattend));
        Assert.True(t.Fs.FileExists(t.Layout.Hashes));
        Assert.True(t.Fs.FileExists(t.Layout.Manifest));
        Assert.True(t.Manifest.Bundle!.AutounattendWritten);
        Assert.DoesNotContain(t.Manifest.Bundle.Problems, p => p.Severity == "error");
    }
}
