using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Data;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Win32;
using Rekit.Core.Abstractions;
using Rekit.Core.Models;
using Rekit.Core.Paths;
using Rekit.Core.Text;
using Rekit.Inventory;

namespace Rekit.App.ViewModels;

public sealed partial class MainViewModel : ObservableObject
{
    private readonly InventoryService _service;
    private readonly ISystemInfo _sys;
    private ScanOutcome? _outcome;
    private CancellationTokenSource? _cts;

    public MainViewModel()
    {
        _service = ScanSetup.CreateService(out _sys);
        _outDir = ScanSetup.DefaultOutDir(_sys) ?? "";
        AppsView = CollectionViewSource.GetDefaultView(Apps);
        AppsView.Filter = FilterApp;
        AppsView.SortDescriptions.Add(new SortDescription(nameof(AppRow.Tier), ListSortDirection.Ascending));
        AppsView.SortDescriptions.Add(new SortDescription(nameof(AppRow.Name), ListSortDirection.Ascending));
        Status = "Pick where the bundle goes, then press Scan. Scanning only reads; nothing on this PC changes.";
    }

    // ---- Inputs -------------------------------------------------------------------------------

    [ObservableProperty] private string _outDir;
    [ObservableProperty] private bool _useWingetSearch = true;
    [ObservableProperty] private bool _includeDownloads;
    [ObservableProperty] private bool _measureUserFolders = true;
    [ObservableProperty] private bool _scanStore = true;
    [ObservableProperty] private bool _scanDrivers = true;
    [ObservableProperty] private bool _suggestConfigs = true;
    /// <summary>Adds BypassNRO to autounattend.xml so Windows setup allows a local account without internet.</summary>
    [ObservableProperty] private bool _bypassNro;
    public ObservableCollection<string> PortableFolders { get; } = new();
    [ObservableProperty] private string? _selectedPortable;

    partial void OnOutDirChanged(string value) => OnPropertyChanged(nameof(OutDirWarning));

    public string OutDirWarning =>
        string.IsNullOrWhiteSpace(OutDir) ? "Choose a folder on another drive or a USB stick."
        : PathUtil.IsOnDrive(OutDir, _sys.OsDrive) ? $"This is on the OS drive ({_sys.OsDrive}). A reinstall wipes it; pick another drive."
        : "";

    [RelayCommand]
    private void BrowseOut()
    {
        var d = new OpenFolderDialog { Title = "Where should the Rekit bundle go?" };
        if (Directory.Exists(OutDir)) d.InitialDirectory = OutDir;
        if (d.ShowDialog() == true) OutDir = d.FolderName;
    }

    [RelayCommand]
    private void AddPortable()
    {
        var d = new OpenFolderDialog { Title = "Pick a folder of portable apps", Multiselect = true };
        if (d.ShowDialog() != true) return;
        foreach (var f in d.FolderNames.Where(f => !PortableFolders.Contains(f, StringComparer.OrdinalIgnoreCase)))
            PortableFolders.Add(f);
    }

    [RelayCommand]
    private void RemovePortable()
    {
        if (SelectedPortable is not null) PortableFolders.Remove(SelectedPortable);
    }

    // ---- Scan ---------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NotBusy))]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(SaveCommand), nameof(CancelCommand))]
    private bool _busy;

    public bool NotBusy => !Busy;
    [ObservableProperty] private string _status = "";
    [ObservableProperty] private bool _hasResult;
    public ObservableCollection<string> Log { get; } = new();

    private bool CanScan() => !Busy;

    [RelayCommand(CanExecute = nameof(CanScan))]
    private async Task Scan()
    {
        if (string.IsNullOrWhiteSpace(OutDir))
        {
            MessageBox.Show("Choose where the bundle goes first. It reads matches.json and recipes from there too.", "Rekit");
            return;
        }
        Busy = true;
        Log.Clear();
        SceneScanning();
        _cts = new CancellationTokenSource();
        var work = ScanSetup.NewWorkDir();
        try
        {
            var opt = ScanSetup.Options(OutDir, work);
            opt.PortableFolders = PortableFolders.ToList();
            opt.UseWingetSearch = UseWingetSearch;
            opt.IncludeDownloads = IncludeDownloads;
            opt.MeasureUserFolders = MeasureUserFolders;
            opt.ScanStore = ScanStore;
            opt.ScanDrivers = ScanDrivers;
            opt.SuggestConfigs = SuggestConfigs;
            var progress = new Progress<string>(s => { Status = s; Log.Add(s); Scene.Say(s); });
            _outcome = await Task.Run(() => _service.ScanAsync(opt, progress, _cts.Token));
            Load(_outcome.Result);
            SceneReview();
            Status = $"Scan done. Review the tabs, then press Save to write the bundle to {OutDir}.";
        }
        catch (OperationCanceledException)
        {
            Status = "Scan cancelled.";
            SceneBack();
        }
        catch (Exception ex)
        {
            Status = "Scan failed: " + ex.Message;
            Log.Add(ex.ToString());
            SceneBack("Scan failed");
        }
        finally
        {
            ScanSetup.TryDelete(work);
            Busy = false;
        }
    }

    private bool CanCancel() => Busy;

    [RelayCommand(CanExecute = nameof(CanCancel))]
    private void Cancel() => _cts?.Cancel();

    internal void Load(ScanResult r)
    {
        Apps.Clear();
        foreach (var a in r.Apps) Apps.Add(new AppRow(a));
        Configs.Clear();
        foreach (var c in r.ConfigSuggestions)
        {
            var row = new ConfigRow(c);
            row.PropertyChanged += (_, _) => RedescribeBigItems();
            Configs.Add(row);
        }
        UserFolders.Clear();
        foreach (var u in r.UserFolders)
        {
            var row = new UserFolderRow(u);
            row.PropertyChanged += (_, _) => RedescribeBigItems();
            UserFolders.Add(row);
        }
        BigItems.Clear();
        foreach (var b in r.BigItems)
        {
            var row = new BigItemRow(b);
            row.PropertyChanged += (_, _) => RefreshBigCounts();
            BigItems.Add(row);
        }
        RefreshBigCounts();
        Libraries = r.Libraries;
        Drivers = r.Drivers;
        Warnings = r.Findings.OrderBy(f => f.Severity == Severity.Error ? 0 : f.Severity == Severity.Warning ? 1 : 2).ToList();
        Publishers = Apps.Select(a => a.Publisher).Where(p => p.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(p => p).ToList();
        HasResult = true;
        RefreshCounts();
    }

    // ---- Apps tab -----------------------------------------------------------------------------

    public ObservableCollection<AppRow> Apps { get; } = new();
    public ICollectionView AppsView { get; }
    [ObservableProperty] private string _filter = "";
    [ObservableProperty] private bool _showExcluded = true;
    [ObservableProperty] private bool _onlyToConfirm;
    /// <summary>Show only apps not opened in the last 90 days.</summary>
    [ObservableProperty] private bool _onlyUnused;
    [ObservableProperty] private List<string> _publishers = new();
    [ObservableProperty] private string? _selectedPublisher;
    [ObservableProperty] private string _counts = "";

    partial void OnFilterChanged(string value) => AppsView.Refresh();
    partial void OnShowExcludedChanged(bool value) => AppsView.Refresh();
    partial void OnOnlyToConfirmChanged(bool value) => AppsView.Refresh();
    partial void OnOnlyUnusedChanged(bool value) => AppsView.Refresh();

    private bool FilterApp(object o)
    {
        if (o is not AppRow r) return false;
        if (!ShowExcluded && !r.Include) return false;
        if (OnlyToConfirm && !(r.NeedsConfirm && !r.Confirmed)) return false;
        if (OnlyUnused && !r.Unused) return false;
        if (Filter.Length == 0) return true;
        return r.Name.Contains(Filter, StringComparison.OrdinalIgnoreCase)
               || r.Publisher.Contains(Filter, StringComparison.OrdinalIgnoreCase)
               || r.WingetId.Contains(Filter, StringComparison.OrdinalIgnoreCase);
    }

    public void RefreshCounts()
    {
        var inc = Apps.Where(a => a.Include).ToList();
        Counts = $"{inc.Count} to reinstall: A {inc.Count(a => a.E.Tier == Tier.A)} · B {inc.Count(a => a.E.Tier == Tier.B)} · C {inc.Count(a => a.E.Tier == Tier.C)} · D {inc.Count(a => a.E.Tier == Tier.D)} · E {inc.Count(a => a.E.Tier == Tier.E)}   |   {inc.Count(a => a.NeedsConfirm && !a.Confirmed)} to confirm   |   {Apps.Count - inc.Count} excluded   |   {Apps.Count(a => a.Unused)} not opened in 90 days, last opened unknown for {Apps.Count(a => a.E.LastUsedUtc is null)}";
    }

    [RelayCommand]
    private void ExcludePublisher()
    {
        if (SelectedPublisher is null) return;
        foreach (var a in Apps.Where(a => a.Publisher.Equals(SelectedPublisher, StringComparison.OrdinalIgnoreCase))) a.Include = false;
        RefreshCounts();
    }

    [RelayCommand]
    private void IncludePublisher()
    {
        if (SelectedPublisher is null) return;
        foreach (var a in Apps.Where(a => a.Publisher.Equals(SelectedPublisher, StringComparison.OrdinalIgnoreCase))) a.Include = true;
        RefreshCounts();
    }

    [RelayCommand]
    private void SetSelected(object? param)
    {
        // param: "include" | "exclude" | "confirm"; selection comes from the grid via SelectedRows.
        foreach (var a in SelectedRows)
        {
            switch (param as string)
            {
                case "include": a.Include = true; break;
                case "exclude": a.Include = false; break;
                case "confirm": if (a.E.WingetId is not null) a.Confirmed = true; break;
            }
        }
        RefreshCounts();
        AppsView.Refresh();
    }

    public List<AppRow> SelectedRows { get; set; } = new();

    [RelayCommand]
    private void PinAll(object? param)
    {
        var pin = param as string == "pin";
        foreach (var a in Apps.Where(a => a.Include && a.E.Version is not null)) a.Pin = pin;
    }

    // ---- Other tabs ---------------------------------------------------------------------------

    public ObservableCollection<ConfigRow> Configs { get; } = new();
    public ObservableCollection<UserFolderRow> UserFolders { get; } = new();
    [ObservableProperty] private List<LibraryEntry> _libraries = new();
    /// <summary>Back up the Firefox profile, encrypted with a password asked for at Save.</summary>
    [ObservableProperty] private bool _backupFirefox = true;
    [ObservableProperty] private List<DriverEntry> _drivers = new();
    [ObservableProperty] private List<Finding> _warnings = new();

    // ---- Big files tab --------------------------------------------------------------------------

    public ObservableCollection<BigItemRow> BigItems { get; } = new();
    [ObservableProperty] private string _bigCounts = "";

    private void RefreshBigCounts()
    {
        var left = BigItems.Where(b => b.CanToggle && !b.Include).ToList();
        var copied = BigItems.Where(b => b.CanToggle && b.Include).ToList();
        BigCounts = $"{BigItems.Count} big items on {_sys.OsDrive}   |   going into the bundle: {copied.Count} ({Bytes(copied.Sum(b => b.Size))})   |   left out: {left.Count} ({Bytes(left.Sum(b => b.Size))})   |   left over from removed apps: {BigItems.Count(b => b.Leftover)}";
    }

    /// <summary>Ticking a user folder or config folder changes which big items the bundle would copy.</summary>
    private void RedescribeBigItems()
    {
        if (_outcome is null) return;
        var scanner = new Rekit.Inventory.Scanners.BigItemScanner(new Rekit.Inventory.Windows.WindowsFileSystem(), _sys);
        var roots = Rekit.Inventory.Scanners.BigItemScanner.Roots(_outcome.CopyRoots, _outcome.Result.ConfigSuggestions);
        foreach (var row in BigItems)
        {
            var was = row.B.CopiedByRekit;
            var keep = row.B.Include;
            row.B.CopiedByRekit = false;
            row.B.Hint = null;
            row.B.Leftover = false;
            scanner.Describe(row.B, _outcome.Result, roots, _outcome.PortableFolders);
            if (was && row.B.CopiedByRekit) row.B.Include = keep;
            row.RaiseAll();
        }
        RefreshBigCounts();
    }

    [RelayCommand]
    private void SetBig(object? param)
    {
        foreach (var b in SelectedBig.Where(b => b.CanToggle)) b.Include = param as string == "include";
    }

    public List<BigItemRow> SelectedBig { get; set; } = new();

    [RelayCommand]
    private void OpenBigItem(BigItemRow? row)
    {
        if (row is null) return;
        var target = row.B.IsFolder ? row.B.Path : System.IO.Path.GetDirectoryName(row.B.Path);
        if (target is not null && Directory.Exists(target)) AppServices.Open(target);
    }

    // ---- Save ---------------------------------------------------------------------------------

    private bool CanSave() => !Busy && _outcome is not null;

    [RelayCommand(CanExecute = nameof(CanSave))]
    private async Task Save()
    {
        if (_outcome is null) return;
        if (PathUtil.IsOnDrive(OutDir, _sys.OsDrive) &&
            MessageBox.Show($"{OutDir} is on the OS drive. A reinstall wipes it, so you'd have to copy the bundle off first.\n\nSave there anyway?",
                "Rekit", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes)
            return;
        var openApps = Rekit.Engine.Bundle.BundleBuilder.OpenApps(new Rekit.Engine.Windows.WindowsPlatform(new Rekit.Inventory.Windows.ProcessRunner()));
        if (openApps.Count > 0 &&
            MessageBox.Show($"{string.Join(", ", openApps)} {(openApps.Count == 1 ? "is" : "are")} open. Open apps lock some of their files, so the copy (and the Firefox backup) can come out incomplete.\n\nClose {(openApps.Count == 1 ? "it" : "them")} (check the tray too), then press OK. Press Cancel to stop.",
                "Close apps first", MessageBoxButton.OKCancel, MessageBoxImage.Information) != MessageBoxResult.OK)
            return;
        Busy = true;
        _cts = new CancellationTokenSource();
        ScenePacking();
        try
        {
            var outcome = _outcome;
            var dir = OutDir;
            var files = await Task.Run(() => CaptureWriter.Write(dir, outcome));
            Status = "Inventory saved. Building the bundle (installers, configs, user folders, drivers, settings)…";
            var log = AppServices.FileLog(Path.Combine(dir, "logs", $"build-{DateTime.Now:yyyyMMdd-HHmmss}.log"));
            var opt = new Rekit.Engine.Bundle.BundleOptions { BypassNro = BypassNro };
            if (BackupFirefox && await Task.Run(AppServices.HasFirefoxProfile))
                opt.FirefoxPassword = SecretPrompt.Ask(SecretPrompt.NewFirefoxPassword, "Back up Firefox", "Skip");
            var ctx = AppServices.BundleContext(dir, opt, log);
            var parts = Rekit.Engine.Bundle.BundleBuilder.DefaultParts();
            var progress = new PartProgress(ctx, parts.Count(p => p.Enabled(ctx)), this);
            await Task.Run(() => Rekit.Engine.Bundle.BundleBuilder.BuildAsync(ctx, parts, progress, _cts.Token));
            progress.Finish();
            var problems = ctx.Info.Problems.Count;
            var incomplete = ctx.Info.Problems.Any(p => p.Severity == "error");
            ScenePacked(incomplete, problems);
            Status = (incomplete ? $"INCOMPLETE bundle in {dir}: don't wipe yet." : $"Bundle saved to {dir}.") + (problems > 0 ? $" {problems} problem(s) are listed at the top of the checklist." : "") + " Read checklist.html before you wipe.";
            AppServices.Open(File.Exists(ctx.Bundle.ChecklistHtml) ? ctx.Bundle.ChecklistHtml : files.ReportHtml);
        }
        catch (OperationCanceledException)
        {
            Status = $"Save stopped. The bundle in {OutDir} is incomplete: don't wipe yet. Press Save bundle to build it again.";
            SceneReview("Save stopped");
        }
        catch (Exception ex)
        {
            Status = "Save failed: " + ex.Message;
            SceneReview("Save failed");
            MessageBox.Show(ex.Message, "Couldn't save the bundle", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            Busy = false;
        }
    }

    public static string Bytes(long b) => Format.Bytes(b);
}
