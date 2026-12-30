using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using ProjectForge.Audio;

namespace ProjectForge.Editor;

/// <summary>Project-local metadata catalog. External and built-in import require explicit selection.</summary>
internal sealed class AudioAssetWindow : Window
{
    private readonly string _root;
    private readonly ListBox _list = new();
    private readonly TextBlock _details = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Button _import = new() { Content = EditorLocalization.Get("AudioImport") };
    private readonly Button _ready = new() { Name="AudioReadySounds", Content = EditorLocalization.Get("ReadySoundTitle") };
    private readonly Button _refresh = new() { Content = EditorLocalization.Get("RefreshSpriteAssets") };
    private ProjectAudioAsset[] _entries = [];
    private bool _busy;
    private AudioPlayback? _playback;
    private ulong _voice;
    private string? _playingPath;
    private readonly Button _play = new() { Content = EditorLocalization.Get("AudioPlay"), IsEnabled = false };
    private readonly Button _pause = new() { Content = EditorLocalization.Get("AudioPause"), IsEnabled = false };
    private readonly Button _stop = new() { Content = EditorLocalization.Get("AudioStop"), IsEnabled = false };

    internal AudioAssetWindow(string root, string? selected = null)
    {
        _root = root;
        Title = EditorLocalization.Get("AudioAssets");
        Width = 700; Height = 470; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var close = new Button { Content = EditorLocalization.Get("AudioClose") };
        close.Click += (_, _) => { if (!_busy) Close(); };
        _refresh.Click += async (_, _) => await RefreshAsync();
        _import.Click += async (_, _) => await ImportAsync();
        _ready.Click += async (_, _) => await ImportReadyAsync();
        _list.SelectionChanged += (_, _) =>
        {
            ReleasePlayback();
            ShowDetails();
            UpdatePlaybackButtons();
        };
        _play.Click += async (_, _) => await PlayAsync();
        _pause.Click += (_, _) => ChangePlayback(true);
        _stop.Click += (_, _) => ChangePlayback(false);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, Children = { _ready, _import, _refresh, _play, _pause, _stop, close } };
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        layout.Children.Add(buttons);
        Grid.SetRow(_list, 1); layout.Children.Add(_list);
        Grid.SetRow(_details, 2); layout.Children.Add(_details);
        Content = layout;
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        Opened += async (_, _) => await RefreshAsync(selected);
        Closed += (_, _) => ReleasePlayback();
    }

    /// <summary>Reads headers off the UI thread, preserving selection by relative path.</summary>
    private async Task RefreshAsync(string? selected = null)
    {
        if (_busy) return;
        SetBusy(true);
        try { await LoadAsync(selected); }
        catch (Exception error) { _details.Text = error.Message; }
        finally { SetBusy(false); }
    }

    /// <summary>Reads bounded catalog data without decoding or playing the clips.</summary>
    private async Task LoadAsync(string? selected)
    {
        selected ??= (_list.SelectedIndex >= 0 && _list.SelectedIndex < _entries.Length) ? _entries[_list.SelectedIndex].RelativePath : null;
        _entries = await Task.Run(() => ProjectAudioAssets.List(_root));
        _list.ItemsSource = _entries.Select(e => e.RelativePath + (e.Clip is null ? " ⚠" : "")).ToArray();
        _list.SelectedIndex = Array.FindIndex(_entries, e => e.RelativePath == selected);
        ShowDetails();
    }

    /// <summary>Imports an explicitly selected local WAV; no overwrite or background downloads.</summary>
    private async Task ImportAsync()
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = EditorLocalization.Get("AudioImport"),
                AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType("WAV PCM16") { Patterns = ["*.wav"] }]
            });
            if (files.FirstOrDefault() is not { } selected || !selected.Path.IsFile) return;
            var asset = await Task.Run(() => ProjectAudioAssets.ImportAsync(_root, selected.Path.LocalPath));
            await LoadAsync(asset.RelativePath);
        }
        catch (Exception error) { _details.Text = error.Message; }
        finally { SetBusy(false); }
    }

    /// <summary>Browse built-in original effects; only confirmation writes an ordinary project WAV.</summary>
    private async Task ImportReadyAsync()
    {
        if (_busy) return;
        ReleasePlayback();SetBusy(true);
        try
        {
            var selected=await new BuiltInSoundWindow().ShowDialog<BuiltInSoundCatalog.Entry?>(this);
            if(selected is null)return;
            var asset=await Task.Run(()=>ProjectAudioAssets.ImportReadyAsync(_root,selected));
            await LoadAsync(asset.RelativePath);
        }
        catch(Exception error){_details.Text=error.Message;}
        finally{SetBusy(false);}
    }

    /// <summary>Disables concurrent catalog operations while copying or scanning.</summary>
    private void SetBusy(bool busy)
    {
        _busy = busy;
        _import.IsEnabled = _ready.IsEnabled = _refresh.IsEnabled = !busy;
        _list.IsEnabled = !busy;
        UpdatePlaybackButtons();
    }

    /// <summary>Enables explicit playback only for a valid selected local file.</summary>
    private void UpdatePlaybackButtons()
    {
        _play.IsEnabled = !_busy && _list.SelectedIndex >= 0 && _list.SelectedIndex < _entries.Length &&
            _entries[_list.SelectedIndex].Clip is not null;
        _pause.IsEnabled = _stop.IsEnabled = !_busy && _voice != 0;
    }

    /// <summary>Opens the optional backend only on Play and reads PCM off the UI thread.</summary>
    private async Task PlayAsync()
    {
        if (_busy || _list.SelectedIndex < 0 || _list.SelectedIndex >= _entries.Length) return;
        var entry = _entries[_list.SelectedIndex];
        if (entry.Clip is null) return;
        SetBusy(true);
        try
        {
            if (_playingPath != entry.RelativePath || _voice == 0)
            {
                ReleasePlayback();
                if (!AudioPlayback.TryOpen(false, out _playback) || _playback is null || _playback.IsSilent)
                {
                    ReleasePlayback();
                    _details.Text = EditorLocalization.Get("AudioUnavailable");
                    return;
                }
                var clip = await Task.Run(() => ProjectAudioAssets.ReadForPlayback(_root, entry.RelativePath));
                _voice = _playback.Add(clip);
                _playingPath = entry.RelativePath;
            }
            _playback!.Play(_voice);
        }
        catch (Exception error) { ReleasePlayback(); _details.Text = error.Message; }
        finally { SetBusy(false); }
    }

    /// <summary>Pauses or stops the currently loaded voice.</summary>
    private void ChangePlayback(bool paused)
    {
        if (_busy || _playback is null || _voice == 0) return;
        try
        {
            if (paused) _playback.Pause(_voice);
            else _playback.Stop(_voice);
        }
        catch (Exception error) { ReleasePlayback(); _details.Text = error.Message; }
        finally { UpdatePlaybackButtons(); }
    }

    /// <summary>Disposes the context when selection or window changes.</summary>
    private void ReleasePlayback()
    {
        _playback?.Dispose();
        _playback = null;
        _voice = 0;
        _playingPath = null;
    }

    /// <summary>Displays metadata rather than attempting audio playback.</summary>
    private void ShowDetails()
    {
        if (_list.SelectedIndex < 0 || _list.SelectedIndex >= _entries.Length)
        {
            _details.Text = EditorLocalization.Format("AudioCount", _entries.Length);
            return;
        }
        var entry = _entries[_list.SelectedIndex];
        _details.Text = entry.Clip is { } clip
            ? EditorLocalization.Format("AudioDetails", clip.Channels, clip.SampleRate, clip.DurationSeconds, clip.DataBytes)
            : entry.Error;
    }
}
