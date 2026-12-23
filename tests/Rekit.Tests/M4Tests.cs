using System.Text.Json;
using Rekit.Core.Abstractions;
using Rekit.Core.Manifest;
using Rekit.Core.Nvidia;
using Rekit.Core.Settings;
using Rekit.Engine.Capture;
using Rekit.Engine.Libraries;
using Rekit.Engine.Nvidia;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;
using Rekit.Inventory.Parsing;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class M4Tests
{
    private static SettingValueDef Dark => SettingsCatalog.Find("darkMode")!.Values[0];

    private static NvidiaCapture SampleNv() => new()
    {
        DriverVersion = "566.36",
        Profiles =
        {
            new NvProfile { Name = "Base Profile", IsBase = true, Settings = { new NvSetting { Id = 0x00A879CF, Name = "Vertical Sync", Type = NvSettingType.Dword, DwordValue = 0x47814940 } } },
            new NvProfile
            {
                Name = "My Game", IsPredefined = false,
                Apps = { new NvApp { AppName = "mygame.exe" } },
                Settings = { new NvSetting { Id = 0x10835002, Name = "Max Frame Rate", Type = NvSettingType.Dword, DwordValue = 141 } },
            },
        },
    };

    // ---------- Windows settings ----------

    [Fact]
    public async Task Settings_capture_reads_catalog_values_and_the_power_plan()
    {
        var t = new TestRestore();
        t.Reg.Set(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name, 0);
        t.Extra = (f, a) => f == "powercfg.exe" && a[0] == "/getactivescheme"
            ? TestRestore.Ok("Power Scheme GUID: 8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c  (High performance)") : null;
        var ctx = t.BundleContext();
        await new SettingsPart().RunAsync(ctx, default);

        var cap = JsonSerializer.Deserialize<SettingsCapture>(t.Fs.ReadAllText(t.Layout.SettingsFile), SettingsPart.Json)!;
        var dark = cap.Settings.Single(s => s.Id == "darkMode");
        Assert.Equal("0", dark.Values[0].Value);
        Assert.Equal("8c5e7fda-e8bf-4a96-9a85-a6e23a8c635c", cap.Power!.ActiveGuid);
        Assert.True(cap.Power.BuiltIn);
        Assert.Contains("darkMode", t.Manifest.Settings);
        Assert.Equal(@"settings\settings.json", t.Manifest.Bundle!.SettingsFile);
        Assert.DoesNotContain(cap.Settings, s => s.Id == "hiddenFiles"); // never set on the old PC
    }

    [Fact]
    public void Power_scheme_output_parses_in_other_languages()
    {
        var r = SettingsPart.ParseActive("GUID du mode de gestion de l’alimentation : 381b4222-f694-41f0-9685-ff5bb260df2e  (Utilisation normale)");
        Assert.Equal(("381b4222-f694-41f0-9685-ff5bb260df2e", "Utilisation normale"), r);
    }

    private static TestRestore WithSettings(string darkValue = "0")
    {
        var t = new TestRestore();
        var cap = new SettingsCapture
        {
            Settings =
            {
                new CapturedSetting
                {
                    Id = "darkMode", Title = "Dark mode",
                    Values = { new CapturedValue { Hive = "HKCU", Path = Dark.Path, Name = Dark.Name, Kind = RegKind.DWord, Value = darkValue } },
                },
            },
            Power = new PowerCapture { ActiveGuid = "e9a42b02-d5df-448d-aa00-03f14749eb61", ActiveName = "Ultimate Performance", BuiltIn = true },
        };
        t.Fs.WriteAllText(t.Layout.SettingsFile, JsonSerializer.Serialize(cap, SettingsPart.Json));
        t.Manifest.Bundle = new BundleInfo { SettingsFile = @"settings\settings.json" };
        return t;
    }

    [Fact]
    public async Task Settings_restore_logs_old_values_and_revert_puts_them_back()
    {
        var t = WithSettings();
        t.Reg.Set(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name, 1); // fresh Windows: light mode
        var setActive = 0;
        t.Extra = (f, a) => f != "powercfg.exe" ? null : a[0] switch
        {
            "/getactivescheme" => TestRestore.Ok("Power Scheme GUID: 381b4222-f694-41f0-9685-ff5bb260df2e  (Balanced)"),
            "/setactive" => ++setActive == 1 ? new ProcessResult(1, "", "Invalid Parameters", false) : TestRestore.Ok(""),
            "-duplicatescheme" => TestRestore.Ok("Power Scheme GUID: 11111111-2222-3333-4444-555555555555  (Ultimate Performance)"),
            _ => null,
        };
        var ctx = t.Context();
        var o = await new SettingsStep().RunAsync(ctx, default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Equal(0, t.Reg.GetValue(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name));
        Assert.Contains(t.Proc.Calls, c => c.File == "powercfg.exe" && c.Args[0] == "/setactive" && c.Args[1] == "11111111-2222-3333-4444-555555555555");

        var r = await Reverter.RevertAsync(ctx);
        Assert.Empty(r.Problems);
        Assert.Equal(1, t.Reg.GetValue(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name));
        Assert.Equal("381b4222-f694-41f0-9685-ff5bb260df2e", t.Proc.Calls.Last().Args[1]);
        Assert.All(ctx.Changes.Changes, c => Assert.True(c.Reverted));
    }

    [Fact]
    public async Task Revert_deletes_values_that_did_not_exist_before()
    {
        var t = WithSettings();
        t.Extra = (f, a) => f == "powercfg.exe" ? TestRestore.Ok("Power Scheme GUID: e9a42b02-d5df-448d-aa00-03f14749eb61  (Ultimate Performance)") : null;
        var ctx = t.Context();
        await new SettingsStep().RunAsync(ctx, default);
        Assert.Equal(0, t.Reg.GetValue(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name));
        await Reverter.RevertAsync(ctx);
        Assert.Null(t.Reg.GetValue(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name));
    }

    [Fact]
    public async Task Settings_that_already_match_are_not_written_or_logged()
    {
        var t = WithSettings();
        t.Reg.Set(Dark.Hive, RegView.Registry64, Dark.Path, Dark.Name, 0);
        t.Extra = (f, a) => f == "powercfg.exe" ? TestRestore.Ok("Power Scheme GUID: e9a42b02-d5df-448d-aa00-03f14749eb61  (Ultimate Performance)") : null;
        var ctx = t.Context();
        var o = await new SettingsStep().RunAsync(ctx, default);
        Assert.Contains("0 setting(s) changed, 1 already matched", o.Message);
        Assert.Empty(ctx.Changes.Changes);
    }

    // ---------- NVIDIA ----------

    [Fact]
    public async Task Nvidia_capture_writes_json_nip_and_full_backup()
    {
        var t = new TestRestore();
        t.Nvidia.Current = SampleNv();
        var ctx = t.BundleContext();
        await new NvidiaPart().RunAsync(ctx, default);
        Assert.True(t.Fs.FileExists(t.Layout.NvidiaFile));
        Assert.Contains("<Executeables>", t.Fs.ReadAllText(t.Layout.NvidiaNip));
        Assert.Contains("<SettingID>11041231</SettingID>", t.Fs.ReadAllText(t.Layout.NvidiaNip));
        Assert.Equal([t.Layout.NvidiaFullBackup], t.Nvidia.Saved);
        Assert.Equal(2, ctx.Info.NvidiaSettingCount);
        Assert.Equal("566.36", ctx.Info.NvidiaDriverVersion);
    }

    [Fact]
    public async Task Nvidia_capture_is_skipped_without_the_driver()
    {
        var t = new TestRestore();
        t.Nvidia.IsAvailable = false;
        await new NvidiaPart().RunAsync(t.BundleContext(), default);
        Assert.False(t.Fs.FileExists(t.Layout.NvidiaFile));
        Assert.Null(t.Manifest.Bundle?.NvidiaFile);
    }

    private static TestRestore WithNvidia()
    {
        var t = new TestRestore();
        t.Fs.WriteAllText(t.Layout.NvidiaFile, JsonSerializer.Serialize(SampleNv(), NvidiaPart.Json));
        t.Manifest.Bundle = new BundleInfo { NvidiaFile = @"nvidia\profiles.json" };
        return t;
    }

    [Fact]
    public async Task Nvidia_restore_waits_for_the_driver()
    {
        var t = WithNvidia();
        t.Nvidia.IsAvailable = false;
        var o = await new NvidiaStep().RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.Deferred, o.Status);
        Assert.Empty(t.Nvidia.Applied);
    }

    [Fact]
    public async Task Nvidia_restore_backs_up_once_applies_and_revert_loads_the_backup()
    {
        var t = WithNvidia();
        var ctx = t.Context();
        var o = await new NvidiaStep().RunAsync(ctx, default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Equal([t.Layout.NvidiaBeforeRestore], t.Nvidia.Saved);
        Assert.Single(t.Nvidia.Applied);
        Assert.Contains("2 setting(s) applied", o.Message);

        t.Fs.WriteAllText(t.Layout.NvidiaBeforeRestore, "db"); // the fake doesn't write the file itself
        await new NvidiaStep().RunAsync(ctx, default);
        Assert.Single(t.Nvidia.Saved); // the pristine backup isn't overwritten on a second run
        Assert.Single(ctx.Changes.Changes, c => c.Type == ChangeType.Nvidia);

        await Reverter.RevertAsync(ctx);
        Assert.Equal([t.Layout.NvidiaBeforeRestore], t.Nvidia.Loaded);
    }

    [Fact]
    public async Task Nvidia_restore_fails_when_nothing_applies()
    {
        var t = WithNvidia();
        t.Nvidia.Result = new NvApplyResult(0, 0, 0, ["Rekit needs to run as administrator to save NVIDIA settings"]);
        var o = await new NvidiaStep().RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.Failed, o.Status);
        Assert.Contains("administrator", o.Detail);
    }

    [Fact]
    public void Nvidia_diff_lists_changed_missing_and_unattached()
    {
        var now = SampleNv();
        now.Profiles[0].Settings[0].DwordValue = 0x08416747;
        now.Profiles[1].Apps.Clear();
        now.Profiles[1].Settings.Clear();
        var d = NvidiaDiff.Compare(SampleNv(), now);
        Assert.Equal(3, d.Count);
        Assert.Contains(d, l => l.StartsWith("Global / Vertical Sync: 0x08416747, wanted 0x47814940"));
        Assert.Contains(d, l => l.Contains("Max Frame Rate: missing"));
        Assert.Contains(d, l => l.Contains("mygame.exe not attached"));
        Assert.Empty(NvidiaDiff.Compare(SampleNv(), SampleNv()));
    }

    [Fact]
    public void Nvapi_struct_layout_matches_nvapi_h()
    {
        Assert.Equal(0x13020u, NvidiaDrs.SettingVer);
        Assert.Equal(4116u | (1u << 16), NvidiaDrs.ProfileVer);
        Assert.Equal(NvidiaDrs.SCurrent + 4100, NvidiaDrs.SettingSize);
        Assert.Equal(20492, NvidiaDrs.AppVersions[0].Size);
        var b = new byte[NvidiaDrs.SettingSize];
        NvidiaDrs.WriteString(b, NvidiaDrs.SCurrent, "hello");
        Assert.Equal("hello", NvidiaDrs.ReadString(b, NvidiaDrs.SCurrent));
        Assert.True(NvidiaDrs.Same(b, new NvSetting { Type = NvSettingType.WString, StringValue = "hello" }));
        BitConverter.TryWriteBytes(b.AsSpan(NvidiaDrs.SCurrent), 141u);
        Assert.True(NvidiaDrs.Same(b, new NvSetting { Type = NvSettingType.Dword, DwordValue = 141 }));
        if (!OperatingSystem.IsWindows()) Assert.False(new NvidiaDrs().IsAvailable); // no nvapi64.dll off Windows; on an NVIDIA PC it may well be there
    }

    // ---------- drivers ----------

    [Fact]
    public async Task Drivers_export_with_pnputil_when_elevated()
    {
        var t = new TestRestore();
        t.Extra = (f, a) =>
        {
            if (f != "pnputil.exe") return null;
            t.Fs.WriteAllText(a[2] + @"\rt640x64.inf_amd64_abc\rt640x64.inf", "x");
            t.Fs.WriteAllText(a[2] + @"\rt640x64.inf_amd64_abc\rt640x64.sys", "x");
            return TestRestore.Ok("Exported 1 out of 1 driver packages.");
        };
        var ctx = t.BundleContext();
        await new DriversPart().RunAsync(ctx, default);
        Assert.True(ctx.Info.DriversExported);
        Assert.Equal(1, ctx.Info.DriverInfCount);
        Assert.True(t.Manifest.Drivers.Exported);
    }

    [Theory]
    [InlineData(0, 0)] // none on this PC: nothing to warn about
    [InlineData(3, 1)] // the scan saw three but none came out
    public async Task Drivers_export_warns_only_when_drivers_are_missing(int scanned, int warnings)
    {
        var t = new TestRestore { Extra = (f, _) => f == "pnputil.exe" ? TestRestore.Ok("") : null };
        t.Manifest.Drivers.Count = scanned;
        var ctx = t.BundleContext();
        await new DriversPart().RunAsync(ctx, default);
        Assert.Equal(warnings, ctx.Info.Problems.Count);
        Assert.False(ctx.Info.DriversExported);
    }

    [Fact]
    public async Task Drivers_export_uses_the_elevated_helper_when_not_admin()
    {
        var t = new TestRestore();
        t.Platform.Elevated = false;
        string? asked = null;
        var ctx = t.BundleContext(new Rekit.Engine.Bundle.BundleOptions { ExportDriversElevated = (d, _) => { asked = d; return Task.FromResult(1223); } });
        await new DriversPart().RunAsync(ctx, default);
        Assert.Equal(t.Layout.Drivers, asked);
        Assert.False(ctx.Info.DriversExported);
        Assert.Contains(ctx.Info.Problems, p => p.Message.Contains("cancelled"));
    }

    // ---------- game libraries ----------

    private const string SteamVdf = """
        "libraryfolders"
        {
        	"0"
        	{
        		"path"		"C:\\Program Files (x86)\\Steam"
        		"label"		""
        		"apps"
        		{
        			"228980"		"0"
        		}
        	}
        }
        """;

    [Fact]
    public void Vdf_writer_round_trips()
    {
        var root = Vdf.Parse(SteamVdf);
        var again = Vdf.Parse(VdfWriter.Write(root));
        Assert.Equal(@"C:\Program Files (x86)\Steam", again["libraryfolders"]!["0"]!.Str("path"));
        Assert.Equal("0", again["libraryfolders"]!["0"]!["apps"]!.Str("228980"));
    }

    [Fact]
    public async Task Steam_library_is_added_with_a_backup()
    {
        var t = new TestRestore();
        t.Reg.Set(RegHive.CurrentUser, RegView.Registry64, @"Software\Valve\Steam", "SteamPath", "c:/program files (x86)/steam");
        var vdf = @"c:\program files (x86)\steam\steamapps\libraryfolders.vdf";
        t.Fs.WriteAllText(vdf, SteamVdf);
        t.Fs.Dir(@"D:\SteamLibrary\steamapps");
        t.Platform.Running.Add("steam.exe");
        var lib = new ManifestLibrary { Launcher = "steam", Path = @"D:\SteamLibrary", GameCount = 12 };
        var step = new SteamLibraryStep(lib);

        var o = await step.RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Contains("close steam.exe", t.Platform.Events);
        Assert.True(t.Fs.FileExists(vdf + ".rekit-bak"));
        var entry = Vdf.Parse(t.Fs.ReadAllText(vdf))["libraryfolders"]!["1"]!;
        Assert.Equal(@"D:\SteamLibrary", entry.Str("path"));
        Assert.NotNull(entry["apps"]);

        var again = await step.RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.Skipped, again.Status);
    }

    [Fact]
    public async Task Steam_library_needs_the_user_until_steam_is_installed()
    {
        var t = new TestRestore();
        t.Fs.Dir(@"D:\SteamLibrary\steamapps");
        var o = await new SteamLibraryStep(new ManifestLibrary { Launcher = "steam", Path = @"D:\SteamLibrary" }).RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.NeedsUser, o.Status);
        Assert.Contains("Steam isn't installed yet", o.Message);
    }

    [Fact]
    public async Task Other_launchers_get_exact_instructions()
    {
        var t = new TestRestore();
        t.Fs.Dir(@"D:\GOG Games");
        var o = await new LauncherGuideStep(new ManifestLibrary { Launcher = "gog", Path = @"D:\GOG Games" }).RunAsync(t.Context(), default);
        Assert.Equal(StepStatus.NeedsUser, o.Status);
        Assert.Contains(@"Scan and import folders, then pick D:\GOG Games", o.Message);
        var os = await new LauncherGuideStep(new ManifestLibrary { Launcher = "epic", Path = @"C:\Epic", OnOsDrive = true }).RunAsync(t.Context(), default);
        Assert.Contains("reinstalling", os.Message);
    }

    // ---------- known folders ----------

    [Fact]
    public async Task Known_folder_on_another_drive_is_repointed_and_revertable()
    {
        var t = new TestRestore();
        t.Fs.Dir(@"D:\Documents");
        t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Documents", Path = @"D:\Documents", Action = "Skip: not on the OS drive" });
        t.Manifest.UserFolders.Add(new ManifestUserFolder { Name = "Pictures", Path = @"C:\Users\aub\Pictures", Action = "Copy", Include = true });
        var ctx = t.Context();
        var steps = PlanBuilder.Build(ctx).OfType<KnownFolderStep>().ToList();
        Assert.Single(steps);
        var o = await steps[0].RunAsync(ctx, default);
        Assert.Equal(StepStatus.Done, o.Status);
        Assert.Equal(@"D:\Documents", t.Platform.KnownFolderSets["Documents"]);

        await Reverter.RevertAsync(ctx);
        Assert.Equal(@"C:\Users\aub\Documents", t.Platform.KnownFolderSets["Documents"]);
    }

    [Fact]
    public void Plan_includes_m4_steps_in_phase_order()
    {
        var t = WithNvidia();
        t.Manifest.Bundle!.SettingsFile = @"settings\settings.json";
        t.Manifest.Libraries.Add(new ManifestLibrary { Launcher = "steam", Path = @"D:\SteamLibrary" });
        t.App("Valve.Steam", "Steam");
        var e = t.Engine();
        var ids = e.Steps.Select(s => s.Id).ToList();
        Assert.True(ids.IndexOf("winget:Valve.Steam") < ids.IndexOf(SettingsStep.StepId));
        Assert.True(ids.IndexOf(SettingsStep.StepId) < ids.IndexOf(NvidiaStep.StepId));
        Assert.True(ids.IndexOf(NvidiaStep.StepId) < ids.IndexOf(@"library:steam:d:\steamlibrary"));
    }
}
