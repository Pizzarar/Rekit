using System.IO;
using System.Windows;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Engine.Bundle;
using Rekit.Scene;

namespace Rekit.App.ViewModels;

/// <summary>Keeps the workbench picture in step with the scan and the build.</summary>
public sealed partial class MainViewModel
{
    private readonly Dictionary<string, Action> _toggles = new();

    public SceneModel Scene { get; } = new() { Title = "Ready to scan" };

    /// <summary>A click on a module ticks or unticks it, the same as in the table.</summary>
    public void ToggleModule(SceneItem item)
    {
        if (!Busy && _toggles.TryGetValue(item.Id, out var t)) t();
    }

    private void SceneScanning()
    {
        Scene.ClearLog();
        Scene.SetItems([], _ => Spot.InPc);
        _toggles.Clear();
        SceneShow(Stage.Scanning, "Scanning this PC", busy: true);
    }

    private void SceneShow(Stage stage, string title, bool busy = false, double? progress = null, bool trouble = false)
    {
        Scene.GoTo(stage);
        (Scene.Title, Scene.Busy, Scene.Progress, Scene.Trouble) = (title, busy, progress, trouble);
        Scene.DriveLabel = $"{PathUtil.DriveOf(OutDir)}  {Path.GetFileName(OutDir.TrimEnd('\\', '/'))}".Trim();
    }

    /// <summary>A scan stopped: show the last result again, or the empty start.</summary>
    private void SceneBack(string? trouble = null)
    {
        if (HasResult) SceneReview(trouble);
        else SceneShow(Stage.Idle, trouble ?? "Ready to scan", trouble: trouble is not null);
    }

    internal void SceneReview(string? trouble = null)
    {
        SceneShow(Stage.Review, trouble ?? "Pick what comes along", trouble: trouble is not null);
        Scene.SetItems(Modules(), _ => trouble is null ? Spot.InPc : Spot.Desk);
        if (trouble is null) Scene.Unpack();
        SceneCount();
    }

    private static string Count(int n, string what) => $"{n} {what}{(n == 1 ? "" : "s")}";

    private void SceneCount()
    {
        if (Scene.Stage != Stage.Review || Scene.Trouble) return;
        Scene.ClearLog();
        Scene.Say(Count(Apps.Count(a => a.Include), "app") + " to reinstall");
        if (Drivers.Count > 0) Scene.Say(Count(Drivers.Count, "driver") + " to pack");
        Scene.Say(Count(UserFolders.Count(u => u.Include && u.CanToggle), "user folder") + " to copy");
        Scene.Say(Count(Configs.Count(c => c.Include), "settings folder") + " to copy");
        if (Apps.Count(a => a.NeedsConfirm && !a.Confirmed && a.Include) is > 0 and var n) Scene.Say($"{n} to confirm in the Apps tab");
        Scene.Say("Then press Save bundle");
    }

    private List<SceneItem> Modules()
    {
        var list = new List<SceneItem>();
        _toggles.Clear();
        if (Drivers.Count > 0) list.Add(new SceneItem("drivers", Count(Drivers.Count, "driver"), Crew.Drivers, Icons.Net));

        var n = 0;
        // Things Windows brings along itself were never up for choice, so only what is ticked or unused shows up.
        foreach (var a in Apps.Where(a => a.Include || a.Unused).OrderBy(a => !a.Include).ThenBy(a => a.E.Category == AppCategory.App ? 0 : 1))
        {
            var item = SceneMap.ForApp("app:" + n++, a.Name, a.E.Tier == Tier.B, a.E.Category == AppCategory.Portable, a.E.Tier == Tier.D);
            Wire(item, a, () => a.Include, v => a.Include = v);
            list.Add(item);
        }
        foreach (var u in UserFolders.Where(u => u.CanToggle))
        {
            var item = SceneMap.ForFolder("folder:" + u.Name, u.Name);
            Wire(item, u, () => u.Include, v => u.Include = v);
            list.Insert(Math.Min(list.Count, 6), item);
        }
        list.Insert(Math.Min(list.Count, 3), new SceneItem("settings", "Windows and app settings", Crew.Settings, Icons.Sliders));
        return list;
    }

    private void Wire(SceneItem item, CommunityToolkit.Mvvm.ComponentModel.ObservableObject row, Func<bool> get, Action<bool> set)
    {
        item.On = get();
        _toggles[item.Id] = () => { set(!get()); RefreshCounts(); };
        row.PropertyChanged += (_, _) =>
        {
            if (Scene.Find(item.Id) != item || item.On == get()) return;
            item.On = get();
            SceneCount();
        };
    }

    private void ScenePacking()
    {
        Scene.ClearLog();
        SceneShow(Stage.Packing, "Packing", busy: true);
        Scene.SetItems(Modules(), _ => Spot.Desk);
    }

    private IEnumerable<SceneItem> ModulesOf(string part)
    {
        var crews = SceneMap.CrewsFor(part);
        return Scene.Items.Where(i => i.On && crews.Contains(i.Crew)).ToList();
    }

    private void PartStarted(string part, double progress)
    {
        Status = "Building the bundle: " + part + "…";
        Scene.Title = part;
        Scene.Progress = progress;
        foreach (var i in ModulesOf(part)) Scene.Begin(i.Id);
    }

    private void PartFinished(string part, IReadOnlyList<ManifestFinding> problems)
    {
        Scene.Say(part, problems.Any(p => p.Severity == "error") ? false : problems.Any(p => p.Severity != "info") ? null : true);
        foreach (var i in ModulesOf(part))
        {
            var bad = problems.Any(p => p.Severity != "info" && (p.Message.StartsWith(i.Name + ":", StringComparison.OrdinalIgnoreCase) || p.Area == "Drivers" && i.Crew == Crew.Drivers));
            Scene.Finish(i.Id, bad ? Result.Failed : Result.Placed);
        }
    }

    private void ScenePacked(bool incomplete, int problems)
    {
        // Settings come in three parts; anything a skipped part would have fetched is only listed in the manifest.
        foreach (var i in Scene.Items.Where(i => i.On && i.Spot == Spot.Desk).ToList()) Scene.Finish(i.Id, Result.Placed);
        SceneShow(Stage.Packed, incomplete ? "Incomplete: don't wipe yet" : problems > 0 ? "Packed, see the checklist" : "Packed and ready", progress: 1, trouble: incomplete);
        Scene.Send(problems > 0 ? "Packed! Checklist first" : "She's good to go!");
    }

    /// <summary>
    /// Called by the builder between parts, on its own thread. That is the one moment the problem list isn't being
    /// written to, so it is read here and handed to the window as a copy.
    /// </summary>
    private sealed class PartProgress(BundleContext ctx, int total, MainViewModel vm) : IProgress<string>
    {
        private string? _part;
        private int _at, _seen;

        public void Report(string part)
        {
            Close();
            _part = part;
            var progress = (double)_at++ / Math.Max(1, total);
            Application.Current.Dispatcher.BeginInvoke(() => vm.PartStarted(part, progress));
        }

        /// <summary>After the build, on the window's thread.</summary>
        public void Finish()
        {
            Close(now: true);
            _part = null;
        }

        private void Close(bool now = false)
        {
            if (_part is not { } part) return;
            var mine = ctx.Info.Problems.Skip(_seen).ToList();
            _seen = ctx.Info.Problems.Count;
            if (now) vm.PartFinished(part, mine);
            else Application.Current.Dispatcher.BeginInvoke(() => vm.PartFinished(part, mine));
        }
    }
}
