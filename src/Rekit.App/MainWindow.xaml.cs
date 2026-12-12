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
        Title = $"Rekit {Rekit.Inventory.CaptureWriter.ToolVersion}: capture this PC";
    }

    private MainViewModel Vm => (MainViewModel)DataContext;

    private void AppsGrid_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        Vm.SelectedRows = AppsGrid.SelectedItems.OfType<AppRow>().ToList();

    private void AppsGrid_CellEditEnding(object? sender, DataGridCellEditEndingEventArgs e) =>
        // Counts change after the binding commits, which happens after this event.
        Dispatcher.BeginInvoke(Vm.RefreshCounts, DispatcherPriority.Background);
}
