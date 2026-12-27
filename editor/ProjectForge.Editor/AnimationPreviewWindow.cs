using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace ProjectForge.Editor;

/// <summary>Preview an authored clip independently of the scene and runtime, with a bounded image cache.</summary>
internal sealed class AnimationPreviewWindow : Window
{
    private readonly SceneSpriteAnimation _clip;
    private const int ThumbnailPageSize = 7;
    private readonly ProjectBitmapCache _cache;
    private readonly ProjectBitmapCache _thumbnailCache;
    private readonly UniformGrid _thumbnailStrip = new() { Name = "AnimationPreviewThumbnails", Rows = 1, Columns = ThumbnailPageSize };
    private readonly TimelineCell[] _thumbnails = new TimelineCell[ThumbnailPageSize];
    private int _thumbnailPage = -1;
    private bool _thumbnailsLoaded;

    /// <summary>A bounded page of reusable controls; positions are assigned from the playback sequence, not authored order.</summary>
    private sealed class TimelineCell
    {
        internal readonly Button Button = new() { HorizontalAlignment = HorizontalAlignment.Stretch, Padding = new Thickness(3),
            BorderThickness = new Thickness(2), Margin = new Thickness(1) };
        internal readonly Image Image = new() { Height = 42, Width = 42, Stretch = Stretch.Uniform };
        internal readonly TextBlock Label = new() { FontSize = 11, HorizontalAlignment = HorizontalAlignment.Center };
        internal int Position = -1;
    }
    private readonly SpriteAnimationCursor _cursor;
    private readonly Image _image = new() { Name = "AnimationPreviewImage", Stretch = Stretch.Uniform };
    private readonly TextBlock _frame = new() { Name = "AnimationPreviewFrame", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _position = new() { Name = "AnimationPreviewPosition", TextWrapping = TextWrapping.Wrap };
    private readonly Slider _timeline = new() { Name = "AnimationPreviewTimeline", Minimum = 0, SmallChange = 1,
        TickFrequency = 1, IsSnapToTickEnabled = true, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _positionInput = new() { Name = "AnimationPreviewSequenceInput", Minimum = 1, Increment = 1,
        FormatString = "0", Width = 96 };
    private readonly Button _play = new() { Name = "AnimationPreviewPlay" };
    private readonly Button _previous = new() { Name = "AnimationPreviewPreviousFrame" };
    private readonly Button _next = new() { Name = "AnimationPreviewNextFrame" };
    private readonly Button _step = new() { Name = "AnimationPreviewFixedStep" };
    private readonly Button _reset = new() { Name = "AnimationPreviewReset" };
    private bool _syncing;
    private SpriteFrameReference? _paintedVisual;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1.0 / 60) };
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private long _lastTick;

    internal AnimationPreviewWindow(string directory, SceneSpriteAnimation clip)
    {
        clip.Validate();
        _clip = clip;
        _cursor = new(clip);
        _cache = new(directory, 64L * 1024 * 1024);
        // Thumbnail decoding must not consume the main preview's existing image budget.
        _thumbnailCache = new(directory, 16L * 1024 * 1024);
        for (int i = 0; i < _thumbnails.Length; i++)
        {
            var cell = new TimelineCell();
            _thumbnails[i] = cell;
            cell.Button.Name = "AnimationPreviewThumbnail" + i;
            cell.Image.Name = "AnimationPreviewThumbnailImage" + i;
            cell.Label.Name = "AnimationPreviewThumbnailLabel" + i;
            cell.Button.Content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Spacing = 2,
                Children = { cell.Image, cell.Label } };
            cell.Button.Click += (_, _) => { if (cell.Position >= 0) Seek(cell.Position); };
            _thumbnailStrip.Children.Add(cell.Button);
        }
        Title = EditorLocalization.Get("AnimationPreview");
        Width = 680; Height = 585; MinWidth = 440; MinHeight = 425;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
        _step.Content = EditorLocalization.Get("AnimationPreviewStep");
        _reset.Content = EditorLocalization.Get("AnimationPreviewReset");
        _previous.Content = EditorLocalization.Get("AnimationPreviewPrev");
        _next.Content = EditorLocalization.Get("AnimationPreviewNext");
        _timeline.Maximum = Math.Max(1, _cursor.SequenceLength - 1);
        _timeline.IsEnabled = _cursor.SequenceLength > 1;
        _positionInput.Maximum = _cursor.SequenceLength;
        _positionInput.IsEnabled = _cursor.SequenceLength > 1;
        var controls = new WrapPanel { Children = { _play, _previous, _next, _step, _reset } };
        var ruler = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        ruler.Children.Add(_timeline);
        Grid.SetColumn(_positionInput, 1); ruler.Children.Add(_positionInput);
        var bottom = new StackPanel { Spacing = 5, Children = {
            new TextBlock { Text = EditorLocalization.Get("AnimationPreviewTimeline"), FontWeight = FontWeight.SemiBold },
            ruler, _thumbnailStrip, _position, controls, _frame } };
        var body = new DockPanel { Margin = new Thickness(12) };
        DockPanel.SetDock(bottom, Dock.Bottom);
        body.Children.Add(bottom);
        body.Children.Add(new Border { Background = new SolidColorBrush(Color.Parse("#151E28")), Margin = new Thickness(0,0,0,8), Child = _image });
        Content = body;
        _play.Click += (_, _) => { if (_timer.IsEnabled) Pause(); else Play(); };
        _previous.Click += (_, _) => Seek(Math.Max(0, _cursor.SequenceIndex - 1));
        _next.Click += (_, _) => Seek(Math.Min(_cursor.SequenceLength - 1, _cursor.SequenceIndex + 1));
        _step.Click += (_, _) => { Pause(); Advance(1); };
        _reset.Click += (_, _) => { Pause(); _cursor.Restart(); Paint(); };
        _timeline.PropertyChanged += (_, e) =>
        {
            if (!_syncing && e.Property == Slider.ValueProperty) Seek((int)Math.Round(_timeline.Value));
        };
        _positionInput.ValueChanged += (_, _) =>
        {
            if (!_syncing && _positionInput.Value is decimal value && value >= 1 && value <= _cursor.SequenceLength)
                Seek((int)Math.Round(value, MidpointRounding.AwayFromZero) - 1);
        };
        _timer.Tick += (_, _) => Tick();
        Opened += (_, _) => Paint();
        Closed += (_, _) =>
        {
            Pause(refreshThumbnails: false);
            _image.Source = null;
            foreach (var cell in _thumbnails) cell.Image.Source = null;
            _thumbnailCache.Dispose();
            _cache.Dispose();
        };
    }

    /// <summary>Play against a local monotonic clock, never simulation time or selected scene state.</summary>
    private void Play()
    {
        if (_cursor.IsComplete) { _cursor.Restart(); Paint(); }
        _clock.Restart();
        _lastTick = 0;
        _play.Content = EditorLocalization.Get("AnimationPreviewPause");
        _timer.Start();
    }

    /// <summary>Freeze playback without changing the displayed frame.</summary>
    private void Pause(bool refreshThumbnails = true)
    {
        _timer.Stop(); _clock.Stop();
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
        if (refreshThumbnails) RefreshThumbnails();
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
        int previous = _cursor.SequenceIndex;
        _cursor.Advance(steps, moving: true);
        if (previous != _cursor.SequenceIndex) Paint();
        if (_cursor.IsComplete) Pause();
    }

    /// <summary>Seek to a precise playback slot, pausing the preview without affecting the authored clip or scene.</summary>
    private void Seek(int position)
    {
        if ((uint)position >= (uint)_cursor.SequenceLength) return;
        Pause(refreshThumbnails: false);
        _cursor.SeekSequenceIndex(position);
        Paint();
    }

    /// <summary>Use the shared project-local decoder policy; a missing frame stays blank and is identified.</summary>
    private void Paint()
    {
        var visual = _cursor.CurrentVisual;
        if (_paintedVisual != visual)
        {
            var bitmap = _cache.Get(visual.Path);
            _image.Source = bitmap is not null && SceneSpriteRegion.Pixels(bitmap, visual.Region).HasValue
                ? SceneSpriteRegion.Image(bitmap, visual.Region) : null;
            _paintedVisual = visual;
        }
        _frame.Text = visual.Label + (_image.Source is null ? " · " + EditorLocalization.Get("SpriteUnavailable") : "");
        // Repeated identical images still advance the position indicator; UI updates must never seek during playback.
        _syncing = true;
        try
        {
            _timeline.Value = _cursor.SequenceIndex;
            _positionInput.Value = _cursor.SequenceIndex + 1;
            _position.Text = EditorLocalization.Format("AnimationPreviewPosition", _cursor.CurrentIndex + 1, _clip.Frames.Length,
                _cursor.SequenceIndex + 1, _cursor.SequenceLength, (double)_cursor.SequenceIndex / _clip.FramesPerSecond,
                (double)_cursor.SequenceLength / _clip.FramesPerSecond);
            _previous.IsEnabled = _cursor.SequenceIndex > 0;
            _next.IsEnabled = _cursor.SequenceIndex < _cursor.SequenceLength - 1;
        }
        finally { _syncing = false; }
        RefreshThumbnails();
    }

    /// <summary>Show at most seven sequence slots. A new page while playing uses labels only; decoding occurs after pause.</summary>
    private void RefreshThumbnails()
    {
        int page = _cursor.SequenceIndex / ThumbnailPageSize;
        if (page != _thumbnailPage)
        {
            _thumbnailPage = page;
            _thumbnailsLoaded = false;
            for (int i = 0; i < ThumbnailPageSize; i++)
            {
                var cell = _thumbnails[i];
                int position = page * ThumbnailPageSize + i;
                cell.Position = position < _cursor.SequenceLength ? position : -1;
                cell.Button.IsVisible = cell.Position >= 0;
                cell.Image.Source = null;
                if (cell.Position < 0) continue;
                int index = _cursor.FrameIndexAt(position);
                cell.Label.Text = EditorLocalization.Format("AnimationPreviewThumbnailLabel", position + 1, index + 1);
                ToolTip.SetTip(cell.Button, EditorLocalization.Format("AnimationPreviewThumbnailTip", position + 1, index + 1,
                    _clip.FrameAt(index).Label));
            }
        }
        // Never decode additional images on the 60 Hz preview timer. Labels remain usable even if an image exceeds the cache budget.
        if (!_timer.IsEnabled && !_thumbnailsLoaded)
        {
            foreach (var cell in _thumbnails.Where(cell => cell.Position >= 0))
            {
                var visual = _clip.FrameAt(_cursor.FrameIndexAt(cell.Position));
                var bitmap = _thumbnailCache.Get(visual.Path);
                cell.Image.Source = bitmap is not null && SceneSpriteRegion.Pixels(bitmap, visual.Region).HasValue
                    ? SceneSpriteRegion.Image(bitmap, visual.Region) : null;
            }
            _thumbnailsLoaded = true;
        }
        foreach (var cell in _thumbnails)
            cell.Button.BorderBrush = cell.Position == _cursor.SequenceIndex ? Brushes.DeepSkyBlue : Brushes.Transparent;
    }

    /// <summary>Current preview asset and playback slot for the UI contract test.</summary>
    internal string CurrentFrame => _cursor.Current;
    internal TileSourceRect? CurrentRegion => _cursor.CurrentRegion;
    internal int CurrentPosition => _cursor.SequenceIndex;
}
