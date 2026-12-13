using Rekit.Core.Abstractions;
using Rekit.Engine.Restore;
using Rekit.Engine.Restore.Steps;
using Rekit.Engine.Tools;
using Rekit.Tests.Fakes;

namespace Rekit.Tests;

public class EngineTests
{
    [Fact]
    public void Plan_puts_preflight_then_runtimes_then_apps()
    {
        var t = new TestRestore().NoPriority();
        t.App("Mozilla.Firefox", "Firefox");
        t.App("Microsoft.VCRedist.2015+.x64", "VC++", category: "runtime");
        t.App("9NBLGGH4NNS1", "App Installer", source: "msstore");
        var e = t.Engine();
        Assert.Equal(["preflight", "winget:Microsoft.VCRedist.2015+.x64", "winget:Mozilla.Firefox", "winget:9NBLGGH4NNS1"], e.Steps.Select(s => s.Id));
    }

    [Fact]
    public async Task Installs_missing_apps_and_skips_installed_ones()
    {
        var t = new TestRestore().NoPriority();
        t.App("Mozilla.Firefox", "Firefox");
        t.App("Git.Git", "Git");
        t.Installed.Add("Git.Git");
        var r = await t.Engine().RunAsync(new RestoreRunOptions());
        Assert.Equal(2, r.Done); // preflight + firefox
        Assert.Equal(1, r.Skipped);
        Assert.Contains(t.Proc.Calls, c => c.File == "winget" && c.Args[0] == "install" && c.Args[2] == "Mozilla.Firefox");
        Assert.DoesNotContain(t.Proc.Calls, c => c.File == "winget" && c.Args[0] == "install" && c.Args[2] == "Git.Git");
        Assert.True(t.Fs.FileExists(t.Layout.State));
        Assert.True(t.Fs.FileExists(t.Layout.RestoreReportHtml));
    }

    [Fact]
    public async Task Msstore_apps_use_the_msstore_source()
    {
        var t = new TestRestore().NoPriority();
        t.App("9NKSQGP7F2NH", "WhatsApp", source: "msstore");
        await t.Engine().RunAsync(new RestoreRunOptions());
        var install = t.Proc.Calls.Single(c => c.Args[0] == "install");
        Assert.Equal("msstore", install.Args[Array.IndexOf(install.Args, "--source") + 1]);
    }

    [Fact]
    public async Task A_failure_is_retried_once_then_marked_and_the_rest_continue()
    {
        var t = new TestRestore();
        t.App("Bad.App", "Bad");
        t.App("Good.App", "Good");
        var attempts = 0;
        t.Extra = (f, a) => f == "winget" && a[0] == "install" && a[2] == "Bad.App" ? (++attempts > 0 ? new ProcessResult(unchecked((int)0x8A150011), "", "hash mismatch", false) : null) : null;
        var r = await t.Engine().RunAsync(new RestoreRunOptions());
        Assert.Equal(2, attempts);
        Assert.Equal(1, r.Failed);
        Assert.Contains("Good.App", t.Installed);
        var st = RestoreState.Load(t.Fs.ReadAllText(t.Layout.State));
        Assert.Equal(StepStatus.Failed, st.Find("winget:Bad.App")!.Status);
        Assert.Equal(2, st.Find("winget:Bad.App")!.Attempts);
    }

    [Fact]
    public async Task Reboot_codes_keep_the_resume_task_and_a_second_run_resumes()
    {
        var t = new TestRestore();
        t.App("Needs.Reboot", "Reboot app");
        t.App("After.App", "After");
        t.Extra = (f, a) => f == "winget" && a[0] == "install" && a[2] == "Needs.Reboot" ? new ProcessResult(Winget.InstallerRebootRequired, "", "", false) : null;
        var opt = new RestoreRunOptions { ResumeExe = @"D:\RekitBundle\Rekit.exe", ResumeArgs = "--restore-ui --resume" };
        var r = await t.Engine().RunAsync(opt);
        Assert.True(r.RebootNeeded);
        Assert.True(t.Platform.ResumeRegistered);

        // After the reboot: nothing is reinstalled, and the task is removed once nothing is left.
        t.Proc.Calls.Clear();
        t.Extra = null;
        var r2 = await t.Engine().RunAsync(opt);
        Assert.False(r2.RebootNeeded);
        Assert.DoesNotContain(t.Proc.Calls, c => c.Args.Length > 0 && c.Args[0] == "install");
        Assert.False(t.Platform.ResumeRegistered);
        Assert.Equal(2, RestoreState.Load(t.Fs.ReadAllText(t.Layout.State)).Runs);
    }

    [Fact]
    public async Task A_step_left_running_by_a_crash_runs_again()
    {
        var t = new TestRestore();
        t.App("Mozilla.Firefox", "Firefox");
        var state = new RestoreState { ManifestCapturedAt = t.Manifest.CapturedAt };
        state.Steps.Add(new StepState { Id = "preflight", Status = StepStatus.Done });
        state.Steps.Add(new StepState { Id = "winget:Mozilla.Firefox", Status = StepStatus.Running });
        t.Fs.WriteAllText(t.Layout.State, state.Serialize());
        await t.Engine().RunAsync(new RestoreRunOptions());
        Assert.DoesNotContain(t.Proc.Calls, c => c.Args[0] == "--version"); // preflight not rerun
        Assert.Contains("Mozilla.Firefox", t.Installed);
    }

    [Fact]
    public async Task State_from_another_bundle_is_ignored()
    {
        var t = new TestRestore();
        t.App("Mozilla.Firefox", "Firefox");
        var state = new RestoreState { ManifestCapturedAt = new DateTime(2020, 1, 1) };
        state.Steps.Add(new StepState { Id = "winget:Mozilla.Firefox", Status = StepStatus.Done });
        t.Fs.WriteAllText(t.Layout.State, state.Serialize());
        await t.Engine().RunAsync(new RestoreRunOptions());
        Assert.Contains("Mozilla.Firefox", t.Installed);
    }

    [Fact]
    public async Task Retry_failed_runs_failed_steps_again()
    {
        var t = new TestRestore().NoPriority();
        t.App("Flaky.App", "Flaky");
        var fail = true;
        t.Extra = (f, a) => f == "winget" && a[0] == "install" && fail ? new ProcessResult(1, "", "", false) : null;
        await t.Engine().RunAsync(new RestoreRunOptions());
        fail = false;
        var r = await t.Engine().RunAsync(new RestoreRunOptions());
        Assert.Equal(1, r.Failed); // not retried without the flag
        r = await t.Engine().RunAsync(new RestoreRunOptions { RetryFailed = true });
        Assert.Equal(0, r.Failed);
        Assert.Contains("Flaky.App", t.Installed);
    }

    [Fact]
    public async Task Preflight_adds_bundle_drivers_when_offline()
    {
        var t = new TestRestore();
        t.Fs.File(@"D:\RekitBundle\drivers\oem12.inf\netrtwlane.inf", "x");
        t.Platform.Online = false;
        t.Extra = (f, a) =>
        {
            if (f == "pnputil.exe") t.Platform.Online = true;
            return null;
        };
        var o = await new PreflightStep().RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Done, o.Status);
        var p = t.Proc.Calls.Single(c => c.File == "pnputil.exe");
        Assert.Equal(@"D:\RekitBundle\drivers\*.inf", p.Args[1]);
        Assert.Contains("/subdirs", p.Args);
    }

    [Fact]
    public async Task Preflight_fails_clearly_with_no_network()
    {
        var t = new TestRestore();
        t.Platform.Online = false;
        var o = await new PreflightStep().RunAsync(t.Context(), CancellationToken.None);
        Assert.Equal(StepStatus.Failed, o.Status);
        Assert.Contains("internet", o.Message);
    }

    [Fact]
    public async Task Preflight_reregisters_app_installer_when_winget_is_missing()
    {
        var t = new TestRestore();
        var registered = false;
        t.Extra = (f, a) =>
        {
            if (f == "powershell.exe") { registered = true; return TestRestore.Ok(""); }
            if (f == "winget" && a[0] == "--version" && !registered) return new ProcessResult(-1, "", "", false, "not found");
            return null;
        };
        var o = await new PreflightStep().RunAsync(t.Context(), CancellationToken.None);
        Assert.True(registered);
        Assert.Equal(StepStatus.Done, o.Status);
    }

    [Fact]
    public void Dry_run_describes_without_writing()
    {
        var t = new TestRestore();
        t.App("Mozilla.Firefox", "Firefox");
        var e = t.Engine(t.Context(dryRun: true));
        var plan = e.DescribePlan();
        Assert.Contains("winget install --id Mozilla.Firefox", plan);
        Assert.Empty(t.Fs.Writes);
        Assert.Empty(t.Proc.Calls);
    }

    [Fact]
    public void Registry_changes_are_logged_with_the_old_value()
    {
        var t = new TestRestore();
        t.Reg.SetValue(RegHive.CurrentUser, RegView.Registry64, @"Software\X", "V", 1, RegKind.DWord);
        var ctx = t.Context();
        Assert.True(ctx.SetRegistry("settings", RegHive.CurrentUser, @"Software\X", "V", RegKind.DWord, "0"));
        Assert.False(ctx.SetRegistry("settings", RegHive.CurrentUser, @"Software\X", "V", RegKind.DWord, "0"));
        var log = ChangeLog.Load(t.Fs.ReadAllText(t.Layout.ChangeLog));
        var c = Assert.Single(log.Changes);
        Assert.Equal("1", c.OldValue);
        Assert.Equal("0", c.NewValue);
        Assert.Equal(0, t.Reg.GetValue(RegHive.CurrentUser, RegView.Registry64, @"Software\X", "V"));
    }

    [Fact]
    public void Order_respects_dependencies_inside_a_phase()
    {
        var a = new Probe("a", Phases.Apps);
        var b = new Probe("b", Phases.Apps);
        a.DependsOn.Add("b");
        var c = new Probe("c", Phases.Preflight);
        Assert.Equal(["c", "b", "a"], RestoreEngine.Order([a, b, c]).Select(s => s.Id));
    }

    private sealed class Probe(string id, string phase) : RestoreStep(id, id, phase)
    {
        public override string Describe(RestoreContext ctx) => id;
        public override Task<StepOutcome> RunAsync(RestoreContext ctx, CancellationToken ct) => Task.FromResult(StepOutcome.Done("ok"));
    }
}
