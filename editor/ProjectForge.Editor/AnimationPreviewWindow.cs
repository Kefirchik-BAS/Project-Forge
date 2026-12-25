using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>Preview an authored clip independently of the scene and runtime, with a bounded image cache.</summary>
internal sealed class AnimationPreviewWindow : Window
{
    private readonly SceneSpriteAnimation _clip;
    private readonly ProjectBitmapCache _cache;
    private SpriteAnimationCursor _cursor;
    private readonly Image _image = new() { Stretch = Stretch.Uniform };
    private readonly TextBlock _frame = new() { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _play = new();
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.0 / 60) };
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long _lastTick;

    internal AnimationPreviewWindow(string directory, SceneSpriteAnimation clip)
    {
        _clip = clip;
        _cursor = new(clip);
        _cache = new(directory, 64L * 1024 * 1024);
        Title = EditorLocalization.Get("AnimationPreview");
        Width = 520; Height = 470; MinWidth = 340; MinHeight = 300;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
        var step = new Button { Content = EditorLocalization.Get("AnimationPreviewStep") };
        var reset = new Button { Content = EditorLocalization.Get("AnimationPreviewReset") };
        var controls = new WrapPanel { Children = { _play, step, reset, _frame } };
        var body = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(controls, Dock.Bottom);
        body.Children.Add(controls);
        body.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#151E28")), Margin = new Thickness(0,0,0,8), Child = _image });
        Content = body;
        _play.Click += (_, _) => { if (_timer.IsEnabled) Pause(); else Play(); };
        step.Click += (_, _) => { Pause(); Advance(1); };
        reset.Click += (_, _) => { Pause(); _cursor = new(_clip); Paint(); };
        _timer.Tick += (_, _) => Tick();
        Opened += (_, _) => Paint();
        Closed += (_, _) => { Pause(); _image.Source = null; _cache.Dispose(); };
    }

    /// <summary>Play against a local monotonic clock, never simulation time or selected scene state.</summary>
    private void Play()
    {
        if (_cursor.IsComplete) { _cursor = new(_clip); Paint(); }
        _clock.Restart();
        _lastTick = 0;
        _play.Content = EditorLocalization.Get("AnimationPreviewPause");
        _timer.Start();
    }

    /// <summary>Freeze playback without changing the displayed frame.</summary>
    private void Pause()
    {
        _timer.Stop(); _clock.Stop();
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
    }

    /// <summary>Convert elapsed time to fixed preview steps; cap one callback after UI suspension.</summary>
    private void Tick()
    {
        long tick = (long)(_clock.Elapsed.TotalSeconds * 60);
        long amount = tick - _lastTick;
        if (amount <= 0) return;
        _lastTick = tick;
        Advance((uint)Math.Min(amount, 60));
    }

    /// <summary>Preview motion-only clips as moving, without manufacturing any actual input or simulation.</summary>
    internal void Advance(uint steps)
    {
        var previous = _cursor.CurrentVisual;
        _cursor.Advance(steps, moving: true);
        if (previous != _cursor.CurrentVisual) Paint();
        if (_cursor.IsComplete) Pause();
    }

    /// <summary>Use the shared project-local decoder policy; a missing frame stays blank and is identified.</summary>
    private void Paint()
    {
        var visual=_cursor.CurrentVisual;
        var bitmap=_cache.Get(visual.Path);
        _image.Source=bitmap is not null&&SceneSpriteRegion.Pixels(bitmap,visual.Region).HasValue
            ?SceneSpriteRegion.Image(bitmap,visual.Region):null;
        _frame.Text=visual.Label+(_image.Source is null?" · "+EditorLocalization.Get("SpriteUnavailable"):"");
    }

    /// <summary>Current preview asset for the UI contract test.</summary>
    internal string CurrentFrame => _cursor.Current;
    internal TileSourceRect? CurrentRegion=>_cursor.CurrentRegion;
}
