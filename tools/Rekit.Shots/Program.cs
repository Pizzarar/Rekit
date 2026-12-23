using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Rekit.App;
using Rekit.App.ViewModels;
using Rekit.Core.Manifest;
using Rekit.Core.Models;
using Rekit.Engine.Restore;

namespace Rekit.Shots;

/// <summary>Rekit.Shots &lt;out folder&gt; light | dark | real &lt;bundle folder&gt;</summary>
public static class Program
{
    private static string _out = "";
    private static readonly List<string> Notes = new();

    [STAThread]
    public static int Main(string[] args)
    {
        _out = Path.GetFullPath(args[0]);
        Directory.CreateDirectory(_out);
        // Any binding or layout mistake that WPF would only whisper about in a debugger counts as a failure here.
        System.Diagnostics.PresentationTraceSources.Refresh();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Switch.Level = System.Diagnostics.SourceLevels.Warning;
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Add(new Listener());
        AppDomain.CurrentDomain.UnhandledException += (_, e) => File.WriteAllText(Path.Combine(_out, "notes.txt"), "CRASH unhandled " + e.ExceptionObject);
        File.WriteAllText(Path.Combine(_out, "notes.txt"), "CRASH ended early");
        SceneView.AlwaysMove = true;
        try
        {
            var app = new Rekit.App.App();
            app.InitializeComponent();
            // As in a real click: work that finishes on another thread reports back on the window's thread.
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext(app.Dispatcher));
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown; // after App.xaml, which sets its own
            Wait(1); // the app opens its own window as soon as messages are pumped
            foreach (Window own in app.Windows) own.Close();
            if (args.ElementAtOrDefault(1) == "real") Real(args[2]);
            else { Theme.Apply(app.Resources, args[1] == "dark"); Demo(args[1]); }
        }
        catch (Exception ex) { Notes.Add("CRASH " + ex); }
        Step("end");
        File.WriteAllLines(Path.Combine(_out, "notes.txt"), Notes.Count == 0 ? ["no problems"] : Notes.Distinct());
        Environment.Exit(Notes.Any(n => n.StartsWith("CRASH") || n.StartsWith("BINDING")) ? 1 : 0);
        return 0;
    }

    private sealed class Listener : System.Diagnostics.TraceListener
    {
        public override void Write(string? m) { }
        public override void WriteLine(string? m) { if (m?.Contains("Error") == true || m?.Contains("path error") == true) Notes.Add("BINDING " + m); }
    }

    private static void Wait(double seconds)
    {
        var f = new DispatcherFrame();
        var t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(seconds) };
        t.Tick += (_, _) => { t.Stop(); f.Continue = false; };
        t.Start();
        Dispatcher.PushFrame(f);
    }

    private static bool WaitFor(Func<bool> done, double seconds)
    {
        for (var i = 0; i < seconds * 10 && !done(); i++) Wait(.1);
        return done();
    }

    private static readonly System.Diagnostics.Stopwatch Clock = System.Diagnostics.Stopwatch.StartNew();
    private static void Step(string what) => File.AppendAllText(Path.Combine(_out, "steps.txt"), $"{Clock.Elapsed.TotalSeconds:0.0} s {what}\n");

    private static void Shot(Window w, string name)
    {
        Step($"{name}, frame cost {Find<SceneView>(w)?.FrameCost.TotalMilliseconds:0} ms");
        var root = (FrameworkElement)VisualTreeHelper.GetChild(w, 0);
        var b = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        b.Render(root);
        var e = new PngBitmapEncoder();
        e.Frames.Add(BitmapFrame.Create(b));
        using var f = File.Create(Path.Combine(_out, name + ".png"));
        e.Save(f);
    }

    private static T Find<T>(DependencyObject o) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is T t) return t;
            if (Find<T>(c) is { } deeper) return deeper;
        }
        return null!;
    }

    private static ScanResult DemoScan()
    {
        (string, string, string)[] apps =
        [
            ("Steam", "Valve Corporation", "Valve.Steam"), ("Bitwarden", "Bitwarden Inc.", "Bitwarden.Bitwarden"), ("Mozilla Firefox", "Mozilla", "Mozilla.Firefox"),
            ("Discord", "Discord Inc.", "Discord.Discord"), ("VLC media player", "VideoLAN", "VideoLAN.VLC"), ("7-Zip", "Igor Pavlov", "7zip.7zip"),
            ("Spotify", "Spotify AB", "Spotify.Spotify"), ("OBS Studio", "OBS Project", "OBSProject.OBSStudio"), ("Notepad++", "Notepad++ Team", "Notepad++.Notepad++"),
            ("Playnite", "Josef Nemec", "Playnite.Playnite"), ("WinMerge", "Thingamahoochie", "WinMerge.WinMerge"), ("Everything", "voidtools", "voidtools.Everything"),
        ];
        var r = new ScanResult { Machine = new MachineInfo { Name = "DESK", User = "me" } };
        foreach (var (name, pub, id) in apps)
            r.Apps.Add(new AppEntry { Key = id, Name = name, Publisher = pub, WingetId = id, WingetSource = "winget", Version = "1.2.3", Match = name == "WinMerge" ? MatchConfidence.Likely : MatchConfidence.Confirmed, MatchMethod = "id", Tier = Tier.A, SizeBytes = 123_456_789, LastUsedUtc = DateTime.UtcNow.AddDays(-3), Unused = name == "Everything", Include = name != "Everything" });
        r.Apps.Add(new AppEntry { Key = "store", Name = "Sysinternals Suite", WingetId = "9P7KNL5RWT25", WingetSource = "msstore", Category = AppCategory.StoreApp, Tier = Tier.B, Match = MatchConfidence.Confirmed });
        r.Apps.Add(new AppEntry { Key = "port", Name = "CPU-Z", Category = AppCategory.Portable, Tier = Tier.E });
        r.Apps.Add(new AppEntry { Key = "man", Name = "Old Label Printer", Publisher = "Example", Tier = Tier.D });
        foreach (var f in new[] { "Documents", "Pictures", "Desktop", "Downloads" })
            r.UserFolders.Add(new UserFolderEntry { Name = f, Path = @"C:\Users\me\" + f, SizeBytes = 4_000_000_000, FileCount = 812, OnOsDrive = true, Include = f != "Downloads", Action = f == "Downloads" ? "Opt-in (usually mostly junk)" : "Copy" });
        for (var i = 0; i < 14; i++) r.Drivers.Add(new DriverEntry { DeviceName = "Example device " + i, Provider = "Example", DeviceClass = i == 0 ? "Net" : "System", Version = "1." + i, InfName = $"oem{i}.inf" });
        r.ConfigSuggestions.Add(new ConfigSuggestion { AppName = "OBS Studio", TokenPath = @"%APPDATA%\obs-studio", SizeBytes = 80_000, Include = true, MatchReason = "Name matches", Score = .9, LastModifiedUtc = DateTime.UtcNow });
        r.BigItems.Add(new BigItem { Path = @"C:\Users\me\Videos\clips", IsFolder = true, SizeBytes = 40_000_000_000, Area = "User folder", CopiedByRekit = true, Include = true, WhatHappens = "Copied into the bundle" });
        r.BigItems.Add(new BigItem { Path = @"C:\ProgramData\OldGame", IsFolder = true, SizeBytes = 9_000_000_000, Area = "ProgramData", Leftover = true, WhatHappens = "Goes away with the reset", Hint = "Left over from a removed app" });
        r.Libraries.Add(new LibraryEntry { Launcher = "steam", Path = @"D:\SteamLibrary", GameCount = 42, SizeBytes = 800_000_000_000, Relink = "Automatic" });
        r.Findings.Add(new Finding(Severity.Warning, "User folders", "Found an SSH folder and left it unticked."));
        return r;
    }

    private static string DemoBundle(string theme)
    {
        var dir = Path.Combine(Path.GetTempPath(), "rekit-" + theme, "RekitBundle");
        if (Directory.Exists(dir)) Directory.Delete(dir, true);
        Directory.CreateDirectory(dir);
        var s = DemoScan();
        var m = new RekitManifest { CapturedAt = DateTime.UtcNow, Machine = new ManifestMachine { Name = "DESK", User = "me", OsDrive = "C:" }, Bundle = new BundleInfo() };
        foreach (var a in s.Apps.Where(a => a.Include)) m.Apps.Add(new ManifestApp { Id = a.WingetId ?? a.Key, Name = a.Name, Source = a.WingetSource ?? "manual", Tier = a.Tier.ToString() });
        m.Bundle.Portable.Add(new BundledPortable { AppId = "cpu-z", Name = "CPU-Z", Path = @"C:\Tools\CPU-Z" });
        foreach (var f in new[] { "Documents", "Pictures", "Desktop" }) m.Bundle.UserData.Add(new BundledUserFolder { Name = f, Dir = "userdata\\" + f });
        m.Bundle.Configs.Add(new BundledConfig { RecipeId = "obs", Name = "OBS Studio", Dir = "configs\\obs" });
        m.Bundle.SettingsFile = "settings\\settings.json";
        File.WriteAllText(Path.Combine(dir, "manifest.json"), ManifestSerializer.Serialize(m));
        return dir;
    }

    private static void Demo(string theme)
    {
        var w = new MainWindow();
        w.Width = 1280; w.Height = 940;
        w.Show();
        Wait(1.5);
        Shot(w, theme + "-1-start");
        var vm = (MainViewModel)w.DataContext;
        vm.OutDir = @"D:\RekitBundle";
        vm.Load(DemoScan());
        vm.SceneReview();
        vm.Status = @"Scan done. Review the tabs, then press Save to write the bundle to D:\RekitBundle.";
        Wait(4);
        Shot(w, theme + "-2-review");
        var steam = vm.Apps.First(a => a.Name == "Steam");
        vm.ToggleModule(vm.Scene.Items.First(i => i.Name == "Steam"));
        if (steam.Include) Notes.Add("CRASH clicking a module didn't untick its row");
        var expander = Find<Expander>(w);
        expander.IsExpanded = true;
        var tabs = Find<TabControl>(w);
        ((DataGrid)((DockPanel)((TabItem)tabs.Items[0]).Content).Children[^1]).SelectedIndex = 2;
        Wait(.5);
        Shot(w, theme + "-3-options");
        expander.IsExpanded = false;
        for (var i = 1; i < tabs.Items.Count; i++)
        {
            tabs.SelectedIndex = i;
            Wait(.4);
            if (i is 1 or 4) Shot(w, $"{theme}-4-tab{i}");
        }
        w.Width = 940; w.Height = 600; tabs.SelectedIndex = 0;
        Wait(1);
        Shot(w, theme + "-5-small");
        w.Width = 1280; w.Height = 940;
        vm.Scene.GoTo(Rekit.Scene.Stage.Packing);
        foreach (var i in vm.Scene.Items) vm.Scene.Finish(i.Id, Rekit.Scene.Result.Placed);
        vm.Scene.GoTo(Rekit.Scene.Stage.Packed);
        (vm.Scene.Title, vm.Scene.Progress) = ("Packed and ready", 1);
        vm.Scene.Send("She's good to go!");
        if (!WaitFor(() => vm.Scene.Slapped, 30)) Notes.Add("CRASH nobody slapped the drive");
        Wait(.3);
        Shot(w, theme + "-5b-slap");
        w.Close();
        Step("closed");
        var bundle = DemoBundle(theme);
        Step("bundle");
        var r = new RestoreWindow(bundle, autoStart: false);
        Step("restore window");
        r.Width = 1200; r.Height = 900;
        r.Show();
        Wait(1.5);
        Shot(r, theme + "-6-restore");
        var rv = (RestoreViewModel)r.DataContext;
        rv.DemoRunning();
        var steps = rv.Steps.ToList();
        for (var i = 0; i < steps.Count; i++)
        {
            var s = new StepState { Id = steps[i].Id, Title = steps[i].Title, Phase = steps[i].Phase, Status = StepStatus.Running };
            rv.OnStep(s);
            Wait(i == 6 ? 4 : i == 7 ? 2 : .6);
            if (i == 13) Shot(r, theme + "-7b-folders");
            if (i == 6) Shot(r, theme + "-7-restoring");
            var end = steps[i].Title.Contains("VLC") ? StepStatus.Failed : steps[i].Title.Contains("Firefox") ? StepStatus.NeedsUser : StepStatus.Done;
            rv.OnStep(new StepState { Id = s.Id, Title = s.Title, Phase = s.Phase, Status = end, Message = end == StepStatus.Failed ? "winget said no (0x8A150011). Try the link." : "Installed.", Link = end == StepStatus.Failed ? "https://example.com" : null });
        }
        Wait(3);
        Shot(r, theme + "-8-failed");
        foreach (var x in steps.Where(x => x.Code != StepStatus.Done)) rv.OnStep(new StepState { Id = x.Id, Title = x.Title, Phase = x.Phase, Status = StepStatus.Done, Message = "Installed." });
        Wait(.5);
        rv.DemoFinished();
        if (!WaitFor(() => rv.Scene.Slapped, 30)) Notes.Add("CRASH nobody slapped the PC");
        Wait(.3);
        Shot(r, theme + "-8b-slap");
        Wait(4);
        Shot(r, theme + "-9-done");
        r.Close();
    }

    /// <summary>A real scan and build through the capture window.</summary>
    private static void Real(string bundle)
    {
        Theme.Apply(Application.Current.Resources);
        var w = new MainWindow();
        w.Show();
        var vm = (MainViewModel)w.DataContext;
        vm.OutDir = bundle;
        vm.UseWingetSearch = false;
        vm.ScanCommand.Execute(null);
        Wait(3);
        Shot(w, "real-1-scanning");
        if (!WaitFor(() => !vm.Busy, 420)) { Notes.Add("CRASH the scan didn't finish"); return; }
        Notes.Add("after scan: " + vm.Status);
        Wait(3);
        Shot(w, "real-2-review");
        // The runner has gigabytes in some profile folders; the picture doesn't need them.
        foreach (var u in vm.UserFolders) if (u.Size > 200_000_000) u.Include = false;
        vm.SaveCommand.Execute(null);
        Wait(2);
        vm.CancelCommand.Execute(null);
        if (!WaitFor(() => !vm.Busy, 60) || !vm.Status.StartsWith("Save stopped")) Notes.Add("CRASH Cancel didn't stop the build: " + vm.Status);
        Shot(w, "real-2b-stopped");
        vm.SaveCommand.Execute(null);
        for (var i = 0; i < 8 && vm.Busy; i++) { Wait(5); if (i < 5) Shot(w, "real-3-packing" + i); }
        if (!WaitFor(() => !vm.Busy, 420)) { Notes.Add("CRASH the build didn't finish"); return; }
        Wait(3);
        Shot(w, "real-4-packed");
        Notes.Add("after save: " + vm.Status);
        Notes.Add("picture: " + vm.Scene.Title + "; " + string.Join(", ", vm.Scene.Items.GroupBy(i => i.Spot).Select(g => g.Key + " " + g.Count())));
        if (!File.Exists(Path.Combine(bundle, "manifest.json"))) Notes.Add("CRASH no bundle was written");
        w.Close();
    }
}
