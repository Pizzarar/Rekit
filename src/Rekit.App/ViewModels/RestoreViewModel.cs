using System.Collections.ObjectModel;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Rekit.Engine.Restore;

namespace Rekit.App.ViewModels;

public sealed partial class StepRow : ObservableObject
{
    public string Id { get; init; } = "";
    public string Phase { get; init; } = "";
    public string Title { get; init; } = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private StepStatus _code;
    [ObservableProperty] private string? _message;
    [ObservableProperty] private string? _link;

    public void Take(StepState s)
    {
        Code = s.Status;
        Status = s.Status == StepStatus.Running ? "running…" : RestoreReport.Label(s.Status);
        Message = s.Message;
        Link = s.Link;
    }
}

public sealed partial class RestoreViewModel : ObservableObject
{
    private readonly string _bundle;
    private CancellationTokenSource? _cts;

    public RestoreViewModel(string bundleRoot)
    {
        _bundle = bundleRoot;
        try
        {
            var m = AppServices.LoadManifest(bundleRoot);
            Header = $"Bundle from {m.Machine.Name} ({m.Machine.User}), captured {m.CapturedAt.ToLocalTime():g}. {m.Apps.Count} apps.";
            Load();
        }
        catch (Exception ex)
        {
            Header = "Couldn't read the bundle: " + ex.Message;
        }
        Status = AppServices.IsElevated
            ? "Read the checklist first if you haven't, then press Start. You can stop at any point; Start picks up where it left off."
            : "Not running as admin. Press Start and Windows will ask once for permission.";
    }

    public string BundleRoot => _bundle;
    public ObservableCollection<StepRow> Steps { get; } = new();
    public ObservableCollection<string> Log { get; } = new();
    [ObservableProperty] private string _header = "";
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private string _counts = "";
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(StartCommand), nameof(RetryFailedCommand), nameof(StopCommand), nameof(DryRunCommand))]
    [NotifyPropertyChangedFor(nameof(NotBusy))]
    private bool _busy;
    public bool NotBusy => !Busy;

    /// <summary>Restart Windows by itself (after a one-minute warning) when a step needs it, so a restore runs unattended.</summary>
    [ObservableProperty] private bool _autoRestart = true;
    private bool _restartScheduled;

    partial void OnAutoRestartChanged(bool value)
    {
        if (value || !_restartScheduled) return;
        AppServices.CancelRestart();
        _restartScheduled = false;
        SceneEnd(Ending.NeedsRestart);
        Status = "Restart cancelled. Restart Windows yourself when you're ready; Rekit carries on after you sign in.";
    }

    private RestoreEngine NewEngine(bool dryRun, Action<string> log)
    {
        var ctx = AppServices.RestoreContext(_bundle, dryRun, log);
        return new RestoreEngine(ctx, PlanBuilder.Build(ctx));
    }

    private void Load()
    {
        var e = NewEngine(true, _ => { });
        if (Steps.Select(r => r.Id).SequenceEqual(e.State.Steps.Select(x => x.Id)))
        {
            foreach (var (row, s) in Steps.Zip(e.State.Steps)) row.Take(s);
        }
        else
        {
            Steps.Clear();
            foreach (var s in e.State.Steps) { var row = new StepRow { Id = s.Id, Phase = s.Phase, Title = s.Title }; row.Take(s); Steps.Add(row); }
        }
        UpdateCounts();
        SceneLoad();
    }

    private void UpdateCounts()
    {
        int C(string l) => Steps.Count(s => s.Status == l);
        Counts = $"{C("done")} done · {C("already in place")} already in place · {C("failed")} failed · {C("needs you")} need you · {C("waiting")} waiting · {C("not run yet")} to go";
    }

    internal void OnStep(StepState s) => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        var row = Steps.FirstOrDefault(r => r.Id == s.Id);
        if (row is null) return;
        row.Take(s);
        UpdateCounts();
        SceneStep(row);
    });

    private void AddLog(string line) => Application.Current.Dispatcher.BeginInvoke(() =>
    {
        Log.Add(line);
        if (Log.Count > 2000) Log.RemoveAt(0);
    });

    private bool CanRun() => !Busy;

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task Start() => Run(retryFailed: false);

    [RelayCommand(CanExecute = nameof(CanRun))]
    private Task RetryFailed() => Run(retryFailed: true);

    public async Task Run(bool retryFailed)
    {
        if (!AppServices.IsElevated)
        {
            if (AppServices.Relaunch(["--restore-ui", "--bundle", _bundle, "--start"], elevated: true))
            {
                Application.Current.Shutdown();
                return;
            }
            Status = "Windows didn't grant admin rights; running without them. Machine-wide installers will ask one by one.";
        }

        Busy = true;
        _ending = Ending.Stopped;
        _cts = new CancellationTokenSource();
        var log = AppServices.FileLog(Path.Combine(_bundle, "logs", "restore.log"), AddLog);
        try
        {
            var engine = NewEngine(false, log);
            SceneRunning();
            engine.StepChanged += OnStep;
            Status = "Restoring. Leave this window open; if Windows restarts, Rekit opens again after you sign in.";
            var r = await Task.Run(() => engine.RunAsync(new RestoreRunOptions
            {
                RetryFailed = retryFailed,
                ResumeExe = AppServices.SelfExe,
                ResumeArgs = AppServices.ResumeArgs(_bundle),
            }, _cts.Token));
            if (r.RebootNeeded && AutoRestart && r.ResumeRegistered && AppServices.ScheduleRestart(60))
            {
                _restartScheduled = true;
                Status = "Windows restarts in one minute to finish; Rekit carries on after you sign in. Untick \"Restart by itself\" to stop it.";
                _ending = Ending.Restarting;
                return;
            }
            _ending = r.RebootNeeded ? Ending.NeedsRestart : Ending.Finished;
            Status = r.RebootNeeded
                ? "Windows needs a restart to finish. Restart now; Rekit carries on after you sign in."
                : r.Deferred > 0
                    ? $"{r.Deferred} step(s) are waiting (usually the NVIDIA driver). Install it, restart, and Rekit tries again at sign-in."
                    : $"Finished: {r.Done} done, {r.Skipped} already in place, {r.Failed} failed, {r.NeedsUser} need you. Open the report for what's left.";
            if (!r.RebootNeeded) AppServices.Open(Path.Combine(_bundle, "restore", "report.html"));
        }
        catch (OperationCanceledException)
        {
            Status = "Stopped. Press Start to carry on from here.";
        }
        catch (Exception ex)
        {
            Status = "Restore stopped with an error: " + ex.Message;
            log("ERROR " + ex);
        }
        finally
        {
            Busy = false;
            Load();
            SceneFinish(_ending);
        }
    }

    private bool CanStop() => Busy;

    [RelayCommand(CanExecute = nameof(CanStop))]
    private void Stop() => _cts?.Cancel();

    [RelayCommand(CanExecute = nameof(CanRun))]
    private void DryRun()
    {
        var plan = NewEngine(true, _ => { }).DescribePlan();
        var f = Path.Combine(_bundle, "restore", "plan.md");
        Directory.CreateDirectory(Path.GetDirectoryName(f)!);
        File.WriteAllText(f, plan);
        AppServices.Open(f);
        Status = "Wrote the plan to restore\\plan.md. Nothing was changed.";
    }

    [RelayCommand]
    private void OpenChecklist() => AppServices.Open(Path.Combine(_bundle, "checklist.html"));

    [RelayCommand]
    private void OpenReport() => AppServices.Open(Path.Combine(_bundle, "restore", "report.html"));

    [RelayCommand]
    private void OpenLink(string? link)
    {
        if (!string.IsNullOrWhiteSpace(link)) AppServices.Open(link);
    }
}
