using System.IO;
using System.Net.NetworkInformation;
using Rekit.Core.Paths;
using Rekit.Engine.Restore;
using Rekit.Scene;

namespace Rekit.App.ViewModels;

/// <summary>Keeps the workbench picture in step with the restore.</summary>
public sealed partial class RestoreViewModel
{
    private enum Ending { Stopped, Finished, NeedsRestart, Restarting }
    private Ending _ending;

    public SceneModel Scene { get; } = new() { Title = "Ready to rebuild" };

    private static Spot SpotOf(StepStatus s) => s switch
    {
        StepStatus.Done or StepStatus.Skipped => Spot.InPc,
        StepStatus.Failed => Spot.Failed,
        StepStatus.NeedsUser => Spot.YourJob,
        StepStatus.Deferred => Spot.Waiting,
        _ => Spot.OnDrive,
    };

    private void SceneLoad()
    {
        if (Scene.Items.Count == 0)
        {
            Scene.DriveLabel = $"{PathUtil.DriveOf(_bundle)}  {Path.GetFileName(_bundle.TrimEnd('\\', '/'))}".Trim();
            var codes = Steps.ToDictionary(s => s.Id, s => s.Code);
            Scene.SetItems(Steps.Select(s => SceneMap.ForStep(s.Id, s.Title, s.Phase)), i => SpotOf(codes[i.Id]));
            Scene.GoTo(Stage.Ready);
            SceneEnd(Steps.Count > 0 && Steps.All(s => s.Code is not (StepStatus.Pending or StepStatus.Running or StepStatus.Deferred)) ? Ending.Finished : Ending.Stopped);
        }
        else foreach (var s in Steps) Scene.Settle(s.Id, SpotOf(s.Code));
        SceneProgress();
    }

    private void SceneProgress()
    {
        Scene.Progress = Steps.Count == 0 ? null : (double)Steps.Count(s => s.Code is not (StepStatus.Pending or StepStatus.Running or StepStatus.Deferred)) / Steps.Count;
        Scene.Trouble = Steps.Any(s => s.Code == StepStatus.Failed);
        var started = Steps.Any(s => s.Code is not (StepStatus.Pending or StepStatus.Running));
        bool online;
        try { online = NetworkInterface.GetIsNetworkAvailable(); } catch (NetworkInformationException) { online = true; }
        Scene.PcLabelBad = !online;
        Scene.PcLabel = !online ? "No network" : started ? "Online" : "Windows";
    }

    private void SceneRunning()
    {
        Scene.GoTo(Stage.Restoring);
        Scene.Busy = true;
        Scene.Title = "Rebuilding";
    }

    /// <summary>A step has just started running.</summary>
    public event Action<StepRow>? StepStarted;

    private void SceneStep(StepRow row)
    {
        switch (row.Code)
        {
            case StepStatus.Running:
                Scene.Title = row.Phase == Phases.Preflight ? "Getting ready" : row.Phase;
                Scene.Begin(row.Id);
                StepStarted?.Invoke(row);
                break;
            case StepStatus.Pending:
                Scene.Cancel(row.Id);
                break;
            default:
                Scene.Say(row.Title, row.Code is StepStatus.Done or StepStatus.Skipped ? true : row.Code == StepStatus.Failed ? false : null);
                Scene.Finish(row.Id, row.Code switch
                {
                    StepStatus.Failed => Result.Failed,
                    StepStatus.NeedsUser => Result.YourJob,
                    StepStatus.Deferred => Result.Waiting,
                    _ => Result.Placed,
                });
                break;
        }
        SceneProgress();
    }

    /// <summary>For the CI picture tool, which plays a restore without running one.</summary>
    internal void DemoRunning() => SceneRunning();
    internal void DemoFinished() => SceneFinish(Ending.Finished);

    /// <summary>A run has just ended, as opposed to a finished one being opened again.</summary>
    private void SceneFinish(Ending how)
    {
        SceneEnd(how);
        var yours = Steps.Count(s => s.Code == StepStatus.NeedsUser);
        if (how == Ending.Finished) Scene.Send(yours > 0 ? $"She's back! {yours} left for you" : "She's good to go!");
    }

    private void SceneEnd(Ending how)
    {
        int C(StepStatus s) => Steps.Count(x => x.Code == s);
        int failed = C(StepStatus.Failed), yours = C(StepStatus.NeedsUser), waiting = C(StepStatus.Deferred);
        Scene.Busy = false;
        (Scene.Title, var stage) = how switch
        {
            Ending.Restarting => ("Restarting Windows", Stage.Restarting),
            Ending.NeedsRestart => ("Restart Windows to finish", Stage.Ready),
            Ending.Finished when failed > 0 => (failed == 1 ? "1 step failed" : $"{failed} steps failed", Stage.Ready),
            Ending.Finished when waiting > 0 => (waiting == 1 ? "1 step is waiting" : $"{waiting} steps are waiting", Stage.Ready),
            Ending.Finished when yours > 0 => (yours == 1 ? "Done, 1 job for you" : $"Done, {yours} jobs for you", Stage.Done),
            Ending.Finished => ("All back in place", Stage.Done),
            _ => (Steps.Any(s => s.Code != StepStatus.Pending) ? "Paused" : "Ready to rebuild", Stage.Ready),
        };
        Scene.GoTo(stage);
    }
}
