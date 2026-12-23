using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Rekit.App.ViewModels;

namespace Rekit.App;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        Theme.Dress(this);
        Bench.ModuleClicked += Vm.ToggleModule;
        ShowBench.Click += (_, _) => ShowTheBench(ShowBench.IsChecked == true);
        Title = $"Rekit {Rekit.Inventory.CaptureWriter.ToolVersion}: capture this PC";
    }

    private void ShowTheBench(bool show)
    {
        BenchRow.Height = show ? new GridLength(46, GridUnitType.Star) : new GridLength(0);
        Bench.Visibility = Splitter.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void AppsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm.SelectedRows = AppsGrid.SelectedItems.OfType<AppRow>().ToList();

    private void BigGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm.SelectedBig = BigGrid.SelectedItems.OfType<BigItemRow>().ToList();

    private void BigRow_DoubleClick(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (sender is DataGridRow { DataContext: BigItemRow row }) Vm.OpenBigItemCommand.Execute(row);
    }

    private void AppsGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) =>
        // Counts change after the binding commits, which happens after this event.
        Dispatcher.BeginInvoke(Vm.RefreshCounts, DispatcherPriority.Background);
}
