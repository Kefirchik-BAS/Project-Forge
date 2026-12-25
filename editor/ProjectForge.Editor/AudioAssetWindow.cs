using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>Project-local metadata catalog. Import always requires the user's file selection.</summary>
internal sealed class AudioAssetWindow : Window
{
    private readonly string _root;
    private readonly ListBox _list = new();
    private readonly TextBlock _details = new() { TextWrapping = Avalonia.Media.TextWrapping.Wrap };
    private readonly Button _import = new() { Content = EditorLocalization.Get("AudioImport") };
    private readonly Button _refresh = new() { Content = EditorLocalization.Get("RefreshSpriteAssets") };
    private ProjectAudioAsset[] _entries = [];
    private bool _busy;

    internal AudioAssetWindow(string root)
    {
        _root = root;
        Title = EditorLocalization.Get("AudioAssets");
        Width = 700; Height = 470; MinWidth = 440; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var close = new Button { Content = EditorLocalization.Get("AudioClose") };
        close.Click += (_, _) => { if (!_busy) Close(); };
        _refresh.Click += async (_, _) => await RefreshAsync();
        _import.Click += async (_, _) => await ImportAsync();
        _list.SelectionChanged += (_, _) => ShowDetails();
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal, Children = { _import, _refresh, close } };
        var layout = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        layout.Children.Add(buttons);
        Grid.SetRow(_list, 1); layout.Children.Add(_list);
        Grid.SetRow(_details, 2); layout.Children.Add(_details);
        Content = layout;
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        Opened += async (_, _) => await RefreshAsync();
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

    /// <summary>Disables concurrent catalog operations while copying or scanning.</summary>
    private void SetBusy(bool busy)
    {
        _busy = busy;
        _import.IsEnabled = _refresh.IsEnabled = !busy;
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
