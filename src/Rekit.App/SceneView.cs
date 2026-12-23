using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Rekit.Scene;

namespace Rekit.App;

/// <summary>
/// The workbench picture. It redraws only while it can be seen, slower in the background or without a graphics driver
/// (a fresh Windows draws in software, and the installs need that CPU), and stands still when Windows' animations are off.
/// </summary>
public sealed class SceneView : FrameworkElement
{
    public static readonly DependencyProperty SceneProperty = DependencyProperty.Register(nameof(Scene), typeof(SceneModel), typeof(SceneView),
        new PropertyMetadata(null, (d, _) => ((SceneView)d).Reset()));
    public SceneModel? Scene { get => (SceneModel?)GetValue(SceneProperty); set => SetValue(SceneProperty, value); }

    /// <summary>A module was clicked.</summary>
    public event Action<SceneItem>? ModuleClicked;

    /// <summary>For the CI picture tool: its machine has animations switched off.</summary>
    internal static bool AlwaysMove { get; set; }

    private readonly DrawingVisual _back = new(), _front = new();
    private readonly WpfCanvas _backCanvas = new(), _frontCanvas = new();
    private readonly DispatcherTimer _timer = new(DispatcherPriority.Background);
    private readonly Stopwatch _cost = new();
    /// <summary>What one frame costs the window's thread, layout and input included.</summary>
    internal TimeSpan FrameCost { get; private set; }
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private Window? _window;
    private int _drawnLayout = -1;
    private bool _drawnNight;

    public SceneView()
    {
        ClipToBounds = true;
        AddVisualChild(_back);
        AddVisualChild(_front);
        _timer.Tick += (_, _) => Step();
        Loaded += (_, _) =>
        {
            _window = Window.GetWindow(this);
            if (_window is not null) _window.StateChanged += OnWindowChanged;
            Wake();
        };
        Unloaded += (_, _) =>
        {
            if (_window is not null) _window.StateChanged -= OnWindowChanged;
            _timer.Stop();
        };
        IsVisibleChanged += (_, _) => Wake();
    }

    private void OnWindowChanged(object? sender, EventArgs e) => Wake();

    protected override int VisualChildrenCount => 2;
    protected override Visual GetVisualChild(int index) => index == 0 ? _back : _front;
    protected override Size MeasureOverride(Size available) => new(double.IsInfinity(available.Width) ? 900 : available.Width, double.IsInfinity(available.Height) ? 380 : available.Height);
    protected override HitTestResult HitTestCore(PointHitTestParameters p) => new PointHitTestResult(this, p.HitPoint);
    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    protected override void OnRenderSizeChanged(SizeChangedInfo info)
    {
        base.OnRenderSizeChanged(info);
        Reset();
    }

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        _drawnLayout = -1;
        Draw();
    }

    private void Reset()
    {
        if (Scene is null || ActualWidth < 50 || ActualHeight < 50) return;
        Scene.Resize(ActualWidth, ActualHeight);
        _drawnLayout = -1;
        Draw();
    }

    private void Wake()
    {
        if (IsVisible && _window is { WindowState: not WindowState.Minimized }) { _clock.Restart(); _timer.Interval = TimeSpan.FromMilliseconds(30); _timer.Start(); }
        else _timer.Stop();
    }

    private void Step()
    {
        _timer.Stop();
        if (Scene is null) return;
        _cost.Restart();
        Scene.Still = !SystemParameters.ClientAreaAnimation && !AlwaysMove;
        Scene.Watched = _window is { IsActive: true } || AlwaysMove;
        var software = RenderCapability.Tier >> 16 == 0;
        var fps = Scene.Still ? 3 : _window is { IsActive: false } ? 10 : software ? 12 : 30;
        var dt = _clock.Elapsed.TotalSeconds;
        _clock.Restart();
        // Longer steps than the model takes at once would slow the crew down at low frame rates.
        for (dt = Math.Min(dt, .5); dt > 0; dt -= .05) Scene.Tick(Math.Min(dt, .05));
        Draw();
        // The next frame is planned only once this one is on screen and all waiting input is handled, and it leaves the
        // window's thread free at least two thirds of the time. On a slow PC the crew stutters; the buttons never do.
        Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
        {
            FrameCost = _cost.Elapsed;
            if (!IsVisible || _window is not { WindowState: not WindowState.Minimized }) return;
            _timer.Interval = TimeSpan.FromMilliseconds(Math.Max(1000.0 / fps, FrameCost.TotalMilliseconds * 3));
            _timer.Start();
        });
    }

    internal void Draw()
    {
        if (Scene is not { Width: > 0 } scene) return;
        scene.Night = Theme.Dark;
        var dpi = VisualTreeHelper.GetDpi(this);
        if (_drawnLayout != scene.LayoutVersion || _drawnNight != scene.Night)
        {
            _backCanvas.PixelsPerDip = _frontCanvas.PixelsPerDip = dpi.PixelsPerDip;
            using (var dc = _back.RenderOpen()) { _backCanvas.Dc = dc; ScenePainter.Background(_backCanvas, scene); }
            _back.CacheMode = new BitmapCache(dpi.DpiScaleX); // the desk never moves: one bitmap instead of a thousand shapes a frame
            (_drawnLayout, _drawnNight) = (scene.LayoutVersion, scene.Night);
        }
        using (var dc = _front.RenderOpen()) { _frontCanvas.Dc = dc; ScenePainter.Frame(_frontCanvas, scene); }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (Scene is null) return;
        var p = e.GetPosition(this);
        Scene.Hover = Scene.HitTest(p.X, p.Y);
        Cursor = Scene.Hover is not null && ModuleClicked is not null && Scene.Stage == Stage.Review ? Cursors.Hand : null;
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        if (Scene is not null) Scene.Hover = null;
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        if (Scene is null) return;
        var p = e.GetPosition(this);
        if (Scene.HitTest(p.X, p.Y) is { } item) ModuleClicked?.Invoke(item);
        else Scene.Poke(p.X, p.Y);
        e.Handled = true;
    }

    private sealed class Peer(SceneView v) : FrameworkElementAutomationPeer(v)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Image;
        protected override string GetNameCore() => "The crew at work: " + v.Scene?.Title + ". The lists below say the same in words.";
    }
}
