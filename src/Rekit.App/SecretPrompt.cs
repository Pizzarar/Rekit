using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Rekit.Engine.Restore;

namespace Rekit.App;

/// <summary>A password box (twice when setting one). The password lives only in this window and the caller's variable.</summary>
public sealed class SecretPrompt : Window
{
    private readonly PasswordBox _one = new() { Margin = new Thickness(0, 4, 0, 8), Padding = new Thickness(4) };
    private readonly PasswordBox _two = new() { Margin = new Thickness(0, 4, 0, 8), Padding = new Thickness(4) };
    private readonly TextBlock _error = new() { TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) };
    private readonly bool _confirm;
    public const int MinLength = 8;
    public const string TestPasswordVariable = "REKIT_TEST_PASSWORD";

    public string? Secret { get; private set; }

    private SecretPrompt(SecretRequest req, string okLabel, string cancelLabel)
    {
        _confirm = req.Confirm;
        Theme.Dress(this);
        _error.SetResourceReference(TextBlock.ForegroundProperty, "BadInk");
        Title = req.Title;
        Width = 460;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Topmost = true;

        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(new TextBlock { Text = req.Message, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 10) });
        panel.Children.Add(new TextBlock { Text = "Password" });
        panel.Children.Add(_one);
        if (_confirm)
        {
            panel.Children.Add(new TextBlock { Text = "Type it again" });
            panel.Children.Add(_two);
        }
        _error.Text = req.Error ?? "";
        panel.Children.Add(_error);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var ok = new Button { Content = okLabel, IsDefault = true, MinWidth = 90, Padding = new Thickness(8, 3, 8, 3), Margin = new Thickness(0, 0, 8, 0) };
        var cancel = new Button { Content = cancelLabel, IsCancel = true, MinWidth = 90, Padding = new Thickness(8, 3, 8, 3) };
        ok.Click += (_, _) => Accept();
        buttons.Children.Add(ok);
        buttons.Children.Add(cancel);
        panel.Children.Add(buttons);
        Content = panel;
        Loaded += (_, _) => _one.Focus();
    }

    private void Accept()
    {
        var a = _one.Password;
        if (string.IsNullOrEmpty(a)) { _error.Text = "Type a password."; return; }
        if (_confirm)
        {
            if (a.Length < MinLength) { _error.Text = $"Use at least {MinLength} characters; a long phrase is best."; return; }
            if (a != _two.Password) { _error.Text = "The two passwords don't match."; return; }
        }
        Secret = a;
        DialogResult = true;
    }

    /// <summary>Shows the prompt on the UI thread from any thread. Null when cancelled.</summary>
    public static string? Ask(SecretRequest req, string okLabel = "OK", string cancelLabel = "Skip")
    {
        // Unattended tests only (CI, the VM loop): a throwaway password from the environment instead of the box.
        if (Environment.GetEnvironmentVariable(TestPasswordVariable) is { Length: >= MinLength } test)
        {
            Console.WriteLine($"Using the test password from {TestPasswordVariable} for \"{req.Title}\".");
            return test;
        }
        var app = Application.Current;
        if (app is null) return null;
        return app.Dispatcher.Invoke(() =>
        {
            var w = new SecretPrompt(req, okLabel, cancelLabel);
            if (app.MainWindow is { IsVisible: true } owner && !ReferenceEquals(owner, w)) w.Owner = owner;
            return w.ShowDialog() == true ? w.Secret : null;
        });
    }

    public static readonly SecretRequest NewFirefoxPassword = new(
        "Password for the Firefox backup",
        "Rekit will copy your whole Firefox profile (logins, cookies, open tabs) into the bundle, encrypted with this password. "
        + "Rekit doesn't save it, and nobody (you included) can open the backup without it. Put it in Bitwarden or write it down now. "
        + "Press Skip to leave Firefox out.",
        Confirm: true);
}
