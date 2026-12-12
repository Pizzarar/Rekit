using System.Windows;
using System.Windows.Threading;

namespace Rebuild.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Cli.IsCli(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var code = await Cli.RunAsync(e.Args);
            Shutdown(code);
            return;
        }

        DispatcherUnhandledException += OnUnhandled;
        var w = new MainWindow();
        MainWindow = w;
        w.Show();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.ToString(), "Rebuild hit an error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
