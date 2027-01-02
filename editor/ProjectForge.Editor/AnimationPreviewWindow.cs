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
    internal sealed record EditResult(SceneSpriteAnimation Clip, int AuthoredIndex);
    private enum DraftAction { Before, After, Duplicate, Remove }
    private SceneSpriteAnimation _clip;
    private readonly SceneSpriteAnimation _originalClip;
    private readonly int? _editableFrameLimit;
    private readonly EditHistory<EditResult> _draftHistory = new();
    private bool _draftChanged, _checkingApply;
    private readonly Func<SceneSpriteAnimation,Task<string?>>? _validateApply;
    private readonly TextBlock _applyIssue = new() { Name = "AnimationTimelineApplyIssue", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold, IsVisible = false };
    private readonly Button _moveBefore = new() { Name = "AnimationTimelineMoveBefore" };
    private readonly Button _moveAfter = new() { Name = "AnimationTimelineMoveAfter" };
    private readonly Button _duplicate = new() { Name = "AnimationTimelineDuplicate" };
    private readonly Button _remove = new() { Name = "AnimationTimelineRemove" };
    private readonly Button _undo = new() { Name = "AnimationTimelineUndo" };
    private readonly Button _redo = new() { Name = "AnimationTimelineRedo" };
    private readonly Button _apply = new() { Name = "AnimationTimelineApply" };
    private readonly Button _cancel = new() { Name = "AnimationTimelineCancel", IsCancel = true };
    private readonly NumericUpDown _draftFps = new() { Name = "AnimationTimelineFps", Minimum = 1, Maximum = 60,
        Increment = 1, FormatString = "0", Width = 132 };
    private readonly NumericUpDown _draftHold = new() { Name = "AnimationTimelineHold", Minimum = 1, Maximum = SceneSpriteAnimation.MaxHold,
        Increment = 1, FormatString = "0", Width = 132 };
    private int _holdIndex = -1;
    private readonly TextBox _markerName = new() { Name = "AnimationTimelineMarkerName", MaxLength = AnimationFrameMarker.MaxName, MinWidth = 140, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _setMarker = new() { Name = "AnimationTimelineSetMarker" };
    private readonly Button _removeMarker = new() { Name = "AnimationTimelineRemoveMarker" };
    private int _markerIndex = -1;
    private readonly CheckBox _draftLoop = new() { Name = "AnimationTimelineLoop" };
    private readonly CheckBox _draftMotion = new() { Name = "AnimationTimelineMotionOnly" };
    private readonly CheckBox _draftPingPong = new() { Name = "AnimationTimelinePingPong" };
    private readonly CheckBox _draftReverse = new() { Name = "AnimationTimelineReverse" };
    private bool _syncingDraftSettings;
    private const int ThumbnailPageSize = 7;
    private static readonly IBrush StudioSelectedFrameBrush=Brush.Parse("#FFC070");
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
    private SpriteAnimationCursor _cursor;
    private readonly Image _image = new() { Name = "AnimationPreviewImage", Stretch = Stretch.Uniform };
    private readonly TextBlock _frame = new() { Name = "AnimationPreviewFrame", TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock _position = new() { Name = "AnimationPreviewPosition", TextWrapping = TextWrapping.Wrap };
    private readonly Slider _timeline = new() { Name = "AnimationPreviewTimeline", Minimum = 0, SmallChange = 1,
        TickFrequency = 1, IsSnapToTickEnabled = true, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly NumericUpDown _positionInput = new() { Name = "AnimationPreviewSequenceInput", Minimum = 1, Increment = 1,
        FormatString = "0", Width = 132 };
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

    internal AnimationPreviewWindow(string directory, SceneSpriteAnimation clip, int? editableFrameLimit = null, int initialFrame = -1, Func<SceneSpriteAnimation,Task<string?>>? validateApply = null)
    {
        clip.Validate();
        if (editableFrameLimit is int limit && (limit < clip.Frames.Length || limit > SceneSpriteAnimation.MaxFrames))
            throw new ArgumentOutOfRangeException(nameof(editableFrameLimit));
        _editableFrameLimit = editableFrameLimit;
        _validateApply = validateApply;
        _originalClip = clip;
        _clip = editableFrameLimit.HasValue ? clip with { Frames = clip.Frames.ToArray(), Regions = clip.Regions?.ToArray(), Holds = clip.Holds?.ToArray(), Markers = clip.Markers?.ToArray() } : clip;
        _cursor = new(_clip);
        if (initialFrame >= 0 && initialFrame < _clip.Frames.Length)
            _cursor.SeekSequenceIndex(FirstPositionForFrame(initialFrame));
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
        Title = EditorLocalization.Get(_editableFrameLimit.HasValue ? "AnimationTimelineEdit" : "AnimationPreview");
        Width = _editableFrameLimit.HasValue ? 980 : 720;
        Height = _editableFrameLimit.HasValue ? 710 : 585;
        MinWidth = _editableFrameLimit.HasValue ? 700 : 440; MinHeight = _editableFrameLimit.HasValue ? 550 : 425;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
        _step.Content = EditorLocalization.Get("AnimationPreviewStep");
        _reset.Content = EditorLocalization.Get("AnimationPreviewReset");
        _previous.Content = EditorLocalization.Get("AnimationPreviewPrev");
        _next.Content = EditorLocalization.Get("AnimationPreviewNext");
        RefreshTimelineRange();
        var controls = new WrapPanel { Children = { _play, _previous, _next, _step, _reset } };
        var ruler = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 8 };
        ruler.Children.Add(_timeline);
        Grid.SetColumn(_positionInput, 1); ruler.Children.Add(_positionInput);
        var bottom = new StackPanel { Spacing = 5, Children = { ruler, _thumbnailStrip, _position, controls, _frame } };
        var settings=new StackPanel{Spacing=8};
        var frameControls=new StackPanel{Spacing=5};
        var playbackControls=new StackPanel{Spacing=5};
        if (_editableFrameLimit.HasValue)
        {
            _moveBefore.Content = EditorLocalization.Get("AnimationTimelineMoveBefore");
            _moveAfter.Content = EditorLocalization.Get("AnimationTimelineMoveAfter");
            _duplicate.Content = EditorLocalization.Get("AnimationTimelineDuplicate");
            _remove.Content = EditorLocalization.Get("AnimationTimelineRemove");
            _undo.Content = EditorLocalization.Get("AnimationTimelineUndo");
            _redo.Content = EditorLocalization.Get("AnimationTimelineRedo");
            _apply.Content = EditorLocalization.Get("AnimationTimelineApply");
            _cancel.Content = EditorLocalization.Get("Cancel");
            frameControls.Children.Add(new TextBlock { Text = EditorLocalization.Get("AnimationTimelineEditHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 11 });
            frameControls.Children.Add(new WrapPanel { Children = { _moveBefore, _moveAfter, _duplicate, _remove, _undo, _redo } });
            _draftLoop.Content = EditorLocalization.Get("AnimationLoop");
            _draftMotion.Content = EditorLocalization.Get("AnimationMotionOnly");
            _draftPingPong.Content = EditorLocalization.Get("AnimationPingPong");
            _draftReverse.Content = EditorLocalization.Get("AnimationReverse");
            // Keep a full-width value field even with the two spinner buttons: a two- or three-digit value must never be clipped.
            Grid NumberRow(string key,NumericUpDown input)
            {
                var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
                row.Children.Add(new TextBlock{Text=EditorLocalization.Get(key),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
                Grid.SetColumn(input,1);row.Children.Add(input);return row;
            }
            playbackControls.Children.Add(NumberRow("AnimationRate",_draftFps));
            // Keep long localized option labels and the following checkbox from touching at narrow inspector widths.
            playbackControls.Children.Add(new StackPanel{Spacing=3,Children={_draftLoop,_draftMotion,_draftPingPong,_draftReverse}});
            frameControls.Children.Add(NumberRow("AnimationTimelineHold",_draftHold));
            ToolTip.SetTip(_draftHold, EditorLocalization.Get("AnimationTimelineHoldHelp"));
            _draftHold.ValueChanged += (_, _) => ChangeDraftHold();
            _setMarker.Content = EditorLocalization.Get("AnimationTimelineSetMarker");
            _removeMarker.Content = EditorLocalization.Get("AnimationTimelineRemoveMarker");
            _markerName.PlaceholderText = EditorLocalization.Get("AnimationTimelineMarkerName");
            ToolTip.SetTip(_markerName, EditorLocalization.Get("AnimationTimelineMarkerHelp"));
            var markerControls=new StackPanel {Spacing=4,Children={_markerName,new WrapPanel{Children={_setMarker,_removeMarker}}}};
            settings.Children.Add(StudioDialog.Section(EditorLocalization.Get("AnimationTimelineEdit"),frameControls));
            settings.Children.Add(StudioDialog.Section(EditorLocalization.Get("AnimationTimelinePlaybackSettings"),playbackControls));
            settings.Children.Add(StudioDialog.Section(EditorLocalization.Get("AnimationTimelineMarkerName"),markerControls));
            _markerName.TextChanged += (_, _) => { if (!_syncingDraftSettings) RefreshMarkerButtons(); };
            _setMarker.Click += (_, _) => ChangeDraftMarker(false);
            _removeMarker.Click += (_, _) => ChangeDraftMarker(true);
            RefreshDraftSettings();
            _draftFps.ValueChanged += (_, _) => ChangeDraftPlayback();
            _draftLoop.IsCheckedChanged += (_, _) => ChangeDraftPlayback();
            _draftMotion.IsCheckedChanged += (_, _) => ChangeDraftPlayback();
            _draftPingPong.IsCheckedChanged += (_, _) => ChangeDraftPlayback();
            _draftReverse.IsCheckedChanged += (_, _) => ChangeDraftPlayback();
            _apply.Classes.Add("primary");
            _moveBefore.Click += (_, _) => ChangeDraft(DraftAction.Before);
            _moveAfter.Click += (_, _) => ChangeDraft(DraftAction.After);
            _duplicate.Click += (_, _) => ChangeDraft(DraftAction.Duplicate);
            _remove.Click += (_, _) => ChangeDraft(DraftAction.Remove);
            _undo.Click += (_, _) => MoveDraftHistory(false);
            _redo.Click += (_, _) => MoveDraftHistory(true);
            _apply.Click += async (_, _) => await ApplyDraftAsync();
            _cancel.Click += (_, _) => Close(null);
        }
        // The large image and timeline remain visible while editing the right-hand properties.
        var body=new Grid{Margin=new Thickness(12),ColumnDefinitions=new(_editableFrameLimit.HasValue?"*,6,300":"*"),
            RowDefinitions=new(_editableFrameLimit.HasValue?"*,Auto,Auto":"*,Auto"),ColumnSpacing=5,RowSpacing=8};
        var preview=new Border{Name="StudioAnimationCanvas",Background=Brush.Parse("#141B26"),BorderBrush=Brush.Parse("#303947"),
            BorderThickness=new Thickness(1),CornerRadius=new CornerRadius(5),Child=_image};
        body.Children.Add(preview);
        if(_editableFrameLimit.HasValue)
        {
            body.ColumnDefinitions[0].MinWidth=330;body.ColumnDefinitions[2].MinWidth=230;
            var divider=StudioDialog.Divider(body,1,0,"StudioAnimationDivider");
            var inspector=new ScrollViewer{Name="StudioAnimationInspectorScroll",Content=settings,
                HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
            Grid.SetColumn(inspector,2);body.Children.Add(inspector);
            var focus=StudioPaneFocus.Create(this,body,divider,inspector,"StudioAnimationFocus");
            var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={focus,_cancel,_apply}};
            var footer=new StackPanel{Spacing=4,Children={_applyIssue,actions}};
            Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);body.Children.Add(footer);
        }
        var timeline=StudioDialog.Section(EditorLocalization.Get("AnimationPreviewTimeline"),bottom);timeline.Name="StudioAnimationTimeline";
        Grid.SetRow(timeline,1);Grid.SetColumnSpan(timeline,_editableFrameLimit.HasValue?3:1);body.Children.Add(timeline);
        Content=body;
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
            _draftHistory.Clear();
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
        RefreshDraftButtons();
    }

    /// <summary>Freeze playback without changing the displayed frame.</summary>
    private void Pause(bool refreshThumbnails = true)
    {
        _timer.Stop(); _clock.Stop();
        _play.Content = EditorLocalization.Get("AnimationPreviewPlay");
        if (refreshThumbnails) { RefreshThumbnails(); RefreshDraftButtons(); }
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
        _frame.Text = visual.Label + (_image.Source is null ? " · " + EditorLocalization.Get("SpriteUnavailable") : "") +
            (_clip.MarkerAt(_cursor.CurrentIndex) is {} marker ? " · ◆ " + marker.Name : "");
        // Repeated identical images still advance the position indicator; UI updates must never seek during playback.
        _syncing = true;
        try
        {
            _timeline.Value = _cursor.SequenceIndex;
            _positionInput.Value = _cursor.SequenceIndex + 1;
            _position.Text = EditorLocalization.Format("AnimationPreviewPosition", _cursor.CurrentIndex + 1, _clip.Frames.Length,
                _cursor.SequenceIndex + 1, _cursor.SequenceLength, _cursor.SequenceStartSeconds, _cursor.DurationSeconds);
            _previous.IsEnabled = _cursor.SequenceIndex > 0;
            _next.IsEnabled = _cursor.SequenceIndex < _cursor.SequenceLength - 1;
        }
        finally { _syncing = false; }
        RefreshThumbnails();
        RefreshDraftButtons();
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
                cell.Label.Text = EditorLocalization.Format("AnimationPreviewThumbnailLabel", position + 1, index + 1) +
                    (_clip.HoldAt(index) == 1 ? "" : $" ×{_clip.HoldAt(index)}") +
                    (_clip.MarkerAt(index) is not null ? " ◆" : "");
                ToolTip.SetTip(cell.Button, EditorLocalization.Format("AnimationPreviewThumbnailTip", position + 1, index + 1,
                    _clip.FrameAt(index).Label) + (_clip.MarkerAt(index) is {} marker ? " · ◆ " + marker.Name : ""));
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
            cell.Button.BorderBrush = cell.Position == _cursor.SequenceIndex ? StudioSelectedFrameBrush : Brushes.Transparent;
    }

    /// <summary>First visit of an authored index in the current playback sequence, even under ping-pong and reverse.</summary>
    private int FirstPositionForFrame(int index) => _clip.Reverse ? _clip.Frames.Length - 1 - index : index;

    /// <summary>Changing frame count updates both controls atomically before painting the new position.</summary>
    private void RefreshTimelineRange()
    {
        _syncing = true;
        try
        {
            _timeline.Maximum = Math.Max(1, _cursor.SequenceLength - 1);
            _timeline.IsEnabled = _cursor.SequenceLength > 1;
            _positionInput.Maximum = _cursor.SequenceLength;
            _positionInput.IsEnabled = _cursor.SequenceLength > 1;
        }
        finally { _syncing = false; }
    }

    /// <summary>Enable edits by authored index and per-clip/library capacity, never duplicate repeated ping-pong visits.</summary>
    private void RefreshDraftButtons()
    {
        if (_editableFrameLimit is not int limit) return;
        int index = _cursor.CurrentIndex;
        _moveBefore.IsEnabled = index > 0;
        _moveAfter.IsEnabled = index < _clip.Frames.Length - 1;
        _duplicate.IsEnabled = _clip.Frames.Length < limit;
        _remove.IsEnabled = _clip.Frames.Length > 1;
        _undo.IsEnabled = _draftHistory.CanUndo;
        _redo.IsEnabled = _draftHistory.CanRedo;
        if (_holdIndex != index)
        {
            _syncingDraftSettings = true;
            try { _holdIndex = index; _draftHold.Value = _clip.HoldAt(index); }
            finally { _syncingDraftSettings = false; }
        }
        // Editing a moving selection is ambiguous; pause or seek before changing the hold.
        _draftHold.IsEnabled = !_timer.IsEnabled;
        if (_markerIndex != index)
        {
            _syncingDraftSettings = true;
            try { _markerIndex = index; _markerName.Text = _clip.MarkerAt(index)?.Name ?? ""; }
            finally { _syncingDraftSettings = false; }
        }
        RefreshMarkerButtons();
        _apply.IsEnabled = !_checkingApply && _draftChanged && ValidDraftRate() && ValidDraftHold();
    }

    /// <summary>Validate the current file-backed graph before closing, so a refused edit leaves the same local draft and Undo history.</summary>
    private async Task ApplyDraftAsync()
    {
        if (_checkingApply || !_draftChanged || !ValidDraftRate() || !ValidDraftHold()) return;
        var captured = _clip;
        var index = _cursor.CurrentIndex;
        _checkingApply = true;
        RefreshDraftButtons();
        try
        {
            var issue = _validateApply is null ? null : await _validateApply(captured);
            if (!IsVisible) return;
            if (!ReferenceEquals(captured, _clip) || !ValidDraftRate() || !ValidDraftHold())
                issue = EditorLocalization.Get("AnimationEditDraftChanged");
            if (issue is null) { Close(new EditResult(captured, index)); return; }
            _applyIssue.Text = issue;
            _applyIssue.IsVisible = true;
        }
        catch (Exception)
        {
            if (IsVisible) { _applyIssue.Text = EditorLocalization.Get("AnimationEditGraphUnavailable"); _applyIssue.IsVisible = true; }
        }
        finally { _checkingApply = false; if (IsVisible) RefreshDraftButtons(); }
    }

    /// <summary>Reorder, duplicate, or remove one authored frame and its source rectangle together; no project assets are copied or erased.</summary>
    private void ChangeDraft(DraftAction action)
    {
        if (_editableFrameLimit is not int limit) return;
        int index = _cursor.CurrentIndex, selected = index;
        var frames = _clip.VisualFrames.ToList();
        var holds = _clip.HoldValues().ToList();
        var markers = _clip.MarkerValues().ToList();
        switch (action)
        {
            case DraftAction.Before when index > 0:
                selected--; (frames[index], frames[selected]) = (frames[selected], frames[index]);
                (holds[index], holds[selected]) = (holds[selected], holds[index]);
                (markers[index], markers[selected]) = (markers[selected], markers[index]); break;
            case DraftAction.After when index < frames.Count - 1:
                selected++; (frames[index], frames[selected]) = (frames[selected], frames[index]);
                (holds[index], holds[selected]) = (holds[selected], holds[index]);
                (markers[index], markers[selected]) = (markers[selected], markers[index]); break;
            case DraftAction.Duplicate when frames.Count < limit:
                selected++; frames.Insert(selected, frames[index]); holds.Insert(selected, holds[index]); markers.Insert(selected, null); break;
            case DraftAction.Remove when frames.Count > 1:
                frames.RemoveAt(index); holds.RemoveAt(index); markers.RemoveAt(index); selected = Math.Min(index, frames.Count - 1); break;
            default: return;
        }
        var regions = frames.Select(frame => frame.Region).ToArray();
        var changed = _clip with { Frames = frames.Select(frame => frame.Path).ToArray(), Regions = regions.Any(region => region.HasValue) ? regions : null,
            Holds = SceneSpriteAnimation.NormalizeHolds(holds.ToArray()),
            Markers = SceneSpriteAnimation.NormalizeMarkers(markers.ToArray()) };
        if (changed.SameAuthoredClip(_clip)) return;
        changed.Validate();
        _draftHistory.Record(new(_clip, index));
        RestoreDraft(new(changed, selected));
    }

    /// <summary>Reject an incomplete or fractional FPS value before enabling Apply; playback settings are integer 1–60.</summary>
    private bool ValidDraftRate() => _draftFps.Value is decimal rate && rate is >= 1 and <= 60 && rate == decimal.Truncate(rate);

    /// <summary>Hold values are exact nominal intervals; reject incomplete or fractional controls.</summary>
    private bool ValidDraftHold() => _draftHold.Value is decimal hold && hold is >= 1 and <= SceneSpriteAnimation.MaxHold && hold == decimal.Truncate(hold);

    /// <summary>Edit only the selected authored frame, shared by every visit in ping-pong and reverse.</summary>
    private void ChangeDraftHold()
    {
        if (!_editableFrameLimit.HasValue || _syncingDraftSettings || _timer.IsEnabled) return;
        if (!ValidDraftHold()) { RefreshDraftButtons(); return; }
        int index = _cursor.CurrentIndex, hold = (int)_draftHold.Value!.Value;
        if (_clip.HoldAt(index) == hold) { RefreshDraftButtons(); return; }
        var values = _clip.HoldValues();
        values[index] = hold;
        var changed = _clip with { Holds = SceneSpriteAnimation.NormalizeHolds(values) };
        changed.Validate();
        _draftHistory.Record(new(_clip, index));
        RestoreDraft(new(changed, index));
    }

    /// <summary>Marker edits are explicit and only possible on a paused authored frame.</summary>
    private void RefreshMarkerButtons()
    {
        if (!_editableFrameLimit.HasValue) return;
        var marker = _clip.MarkerAt(_cursor.CurrentIndex);
        string name = (_markerName.Text ?? "").Trim();
        bool enabled = !_timer.IsEnabled;
        _markerName.IsEnabled = enabled;
        _setMarker.IsEnabled = enabled && AnimationFrameMarker.ValidName(name) && marker?.Name != name;
        _removeMarker.IsEnabled = enabled && marker is not null;
    }

    /// <summary>Rename preserves identity; removing or creating is a local undoable snapshot. A duplicated frame has no marker.</summary>
    private void ChangeDraftMarker(bool remove)
    {
        if (!_editableFrameLimit.HasValue || _timer.IsEnabled) return;
        int index = _cursor.CurrentIndex;
        var old = _clip.MarkerAt(index);
        string name = (_markerName.Text ?? "").Trim();
        if (remove ? old is null : !AnimationFrameMarker.ValidName(name) || old?.Name == name) return;
        var markers = _clip.MarkerValues();
        markers[index] = remove ? null : new(old?.Id ?? Guid.NewGuid(), name);
        var changed = _clip with { Markers = SceneSpriteAnimation.NormalizeMarkers(markers) };
        changed.Validate();
        _draftHistory.Record(new(_clip,index));
        RestoreDraft(new(changed,index));
    }

    /// <summary>Synchronize settings from an immutable private snapshot without recording UI-internal changes.</summary>
    private void RefreshDraftSettings()
    {
        if (!_editableFrameLimit.HasValue) return;
        _syncingDraftSettings = true;
        try
        {
            _draftFps.Value = _clip.FramesPerSecond;
            _draftLoop.IsChecked = _clip.Loop;
            _draftMotion.IsChecked = _clip.MotionOnly;
            _draftPingPong.IsChecked = _clip.PingPong;
            _draftReverse.IsChecked = _clip.Reverse;
        }
        finally { _syncingDraftSettings = false; }
    }

    /// <summary>Apply a valid settings edit to the private draft, preserving the selected authored frame across direction or range changes.</summary>
    private void ChangeDraftPlayback()
    {
        if (!_editableFrameLimit.HasValue || _syncingDraftSettings) return;
        if (!ValidDraftRate()) { RefreshDraftButtons(); return; }
        var changed = _clip with { FramesPerSecond = (int)_draftFps.Value!.Value, Loop = _draftLoop.IsChecked == true,
            MotionOnly = _draftMotion.IsChecked == true, PingPong = _draftPingPong.IsChecked == true,
            Reverse = _draftReverse.IsChecked == true };
        if (changed.SameAuthoredClip(_clip)) { RefreshDraftButtons(); return; }
        changed.Validate();
        int selected = _cursor.CurrentIndex;
        _draftHistory.Record(new(_clip, selected));
        RestoreDraft(new(changed, selected));
    }

    /// <summary>Local undo/redo preserves immutable frame arrays and the corresponding authored selection.</summary>
    private void MoveDraftHistory(bool redo)
    {
        if (!_editableFrameLimit.HasValue || (redo ? !_draftHistory.CanRedo : !_draftHistory.CanUndo)) return;
        RestoreDraft(_draftHistory.Move(new(_clip, _cursor.CurrentIndex), redo));
    }

    /// <summary>Replace only the private clip draft, rebuilding the cursor and invalidating the cached page mapping.</summary>
    private void RestoreDraft(EditResult state)
    {
        Pause(refreshThumbnails: false);
        _clip = state.Clip;
        _applyIssue.IsVisible = false;
        _applyIssue.Text = "";
        _cursor = new(_clip);
        _cursor.SeekSequenceIndex(FirstPositionForFrame(state.AuthoredIndex));
        _draftChanged = !_clip.SameAuthoredClip(_originalClip);
        _holdIndex = -1;
        _markerIndex = -1;
        RefreshDraftSettings();
        _thumbnailPage = -1;
        RefreshTimelineRange();
        Paint();
    }

    /// <summary>Current preview asset and playback slot for the UI contract test.</summary>
    internal string CurrentFrame => _cursor.Current;
    internal TileSourceRect? CurrentRegion => _cursor.CurrentRegion;
    internal int CurrentPosition => _cursor.SequenceIndex;
}

