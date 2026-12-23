using System.Windows;
using System.Windows.Threading;

namespace Rekit.App;

public partial class App : Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if (Cli.IsCli(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            Theme.Apply(Resources); // the password box is the one window a command line can open
            var code = await Cli.RunAsync(e.Args);
            Shutdown(code);
            return;
        }

        DispatcherUnhandledException += OnUnhandled;
        Theme.Start(this);
        Window w;
        var bundle = Cli.RestoreBundle(e.Args);
        if (bundle is not null)
            w = new RestoreWindow(bundle, autoStart: e.Args.Contains("--start") || e.Args.Contains("--resume"));
        else
            w = new MainWindow();
        MainWindow = w;
        w.Show();
    }

    private static void OnUnhandled(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show(e.Exception.ToString(), "Rekit hit an error", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
