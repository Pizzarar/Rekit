using System.Windows;
using System.Windows.Threading;
using Rekit.App.ViewModels;

namespace Rekit.App;

public partial class RestoreWindow : Window
{
    public RestoreWindow(string bundleRoot, bool autoStart)
    {
        InitializeComponent();
        var vm = new RestoreViewModel(bundleRoot);
        DataContext = vm;
        Theme.Dress(this);
        ShowBench.Click += (_, _) => ShowTheBench(ShowBench.IsChecked == true);
        // Follow the work: the running step stays in view, and so does the newest log line.
        vm.StepStarted += row => StepsGrid.ScrollIntoView(row);
        vm.Log.CollectionChanged += (_, _) => Dispatcher.BeginInvoke(() => { if (LogList.IsVisible && vm.Log.Count > 0) LogList.ScrollIntoView(vm.Log[^1]); }, DispatcherPriority.Background);
        Title = $"Rekit {Rekit.Inventory.CaptureWriter.ToolVersion}: restore";
        if (autoStart) Loaded += async (_, _) => await vm.Run(retryFailed: false);
    }

    private void ShowTheBench(bool show)
    {
        BenchRow.Height = show ? new GridLength(52, GridUnitType.Star) : new GridLength(0);
        Bench.Visibility = Splitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }
}
