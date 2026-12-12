using System.Windows;
using Rekit.App.ViewModels;

namespace Rekit.App;

public partial class RestoreWindow : Window
{
    public RestoreWindow(string bundleRoot, bool autoStart)
    {
        InitializeComponent();
        var vm = new RestoreViewModel(bundleRoot);
        DataContext = vm;
        Title = $"Rekit {Rekit.Inventory.CaptureWriter.ToolVersion}: restore";
        if (autoStart) Loaded += async (_, _) => await vm.Run(retryFailed: false);
    }
}
