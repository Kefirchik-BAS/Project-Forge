using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input.Platform;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>An explicit local destination dialog. It never saves the authored project or closes a dirty draft.</summary>
internal sealed class RecoveryCopyWindow : Window
{
    private readonly TextBox _path = new() { Name = "RecoveryCopyPath", MinWidth = 260 };
    private readonly TextBlock _message = new() { Name = "RecoveryCopyMessage", TextWrapping = TextWrapping.Wrap };
    private readonly Button _browse = new() { Name = "RecoveryCopyBrowse" };
    private readonly Button _save = new() { Name = "RecoveryCopySave", IsDefault = true };
    private readonly Button _close = new() { Name = "RecoveryCopyClose", IsCancel = true };
    private readonly Button _copyPath = new() { Name = "RecoveryCopyPathAction", IsVisible = false };
    private readonly Func<string, Task<string>> _write;
    private readonly string _suggestedFileName;
    private bool _busy;
    private string? _writtenPath;
    /// <summary>The fully published file, if the user explicitly saved one.</summary>
    internal string? WrittenPath => _writtenPath;

    /// <summary>Compose a compact bilingual dialog with a unique, editable destination and clear scope.</summary>
    internal RecoveryCopyWindow(string suggestedFolder, Func<string, Task<string>> write)
    {
        _write = write;
        _suggestedFileName = ProjectService.SuggestRecoveryFileName();
        Title = EditorLocalization.Get("RecoveryTitle");
        Width = 650; MinWidth = 550; SizeToContent = SizeToContent.Height;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#303440"));
        _path.Text = string.IsNullOrEmpty(suggestedFolder) ? "" : Path.Combine(suggestedFolder, _suggestedFileName);
        _path.PlaceholderText = EditorLocalization.Get("RecoveryPathPlaceholder");
        _browse.Content = EditorLocalization.Get("RecoveryBrowse");
        _save.Content = EditorLocalization.Get("RecoverySave");
        _save.Classes.Add("primary");
        _copyPath.Content = EditorLocalization.Get("RecoveryCopyPathAction");
        _close.Content = EditorLocalization.Get("Cancel");
        var panel = new StackPanel { Margin = new Thickness(22), Spacing = 14 };
        panel.Children.Add(new TextBlock
        {
            Text = EditorLocalization.Get("RecoveryDescription"), TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White
        });
        panel.Children.Add(new TextBlock { Text = EditorLocalization.Get("RecoveryPathLabel"), Foreground = Brushes.White });
        var destination = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
        destination.Children.Add(_path);
        Grid.SetColumn(_browse, 1); destination.Children.Add(_browse);
        panel.Children.Add(destination);
        panel.Children.Add(new TextBlock
        {
            Text = EditorLocalization.Get("RecoveryLimitations"), TextWrapping = TextWrapping.Wrap
        });
        panel.Children.Add(_message);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(_copyPath); actions.Children.Add(_close); actions.Children.Add(_save); panel.Children.Add(actions);
        Content = panel;
        _browse.Click += Browse;
        _save.Click += Save;
        _copyPath.Click += CopyPath;
        _close.Click += (_, _) => { if (!_busy) Close(); };
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
    }

    /// <summary>Choose an existing local directory, without asking the system file picker to overwrite anything.</summary>
    private async void Browse(object? sender, RoutedEventArgs args)
    {
        if (_busy || _writtenPath is not null) return;
        SetBusy(true);
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            {
                Title = EditorLocalization.Get("RecoveryBrowse"), AllowMultiple = false
            });
            if (folders.Count == 0) return;
            if (folders[0].TryGetLocalPath() is not { } folder)
                throw new IOException(EditorLocalization.Get("RecoveryInvalidPath"));
            _path.Text = Path.Combine(folder, _suggestedFileName);
            _message.Text = "";
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    /// <summary>Only the explicit Save click can request the write; failure keeps the dialog and draft open.</summary>
    private async void Save(object? sender, RoutedEventArgs args)
    {
        if (_busy || _writtenPath is not null) return;
        SetBusy(true);
        _message.Foreground = Brushes.White;
        _message.Text = EditorLocalization.Get("RecoveryWriting");
        try
        {
            _writtenPath = await _write(_path.Text ?? "");
            _path.Text = _writtenPath;
            _path.IsReadOnly = true;
            _browse.IsVisible = _save.IsVisible = false;
            _copyPath.IsVisible = true;
            _message.Foreground = new SolidColorBrush(Color.Parse("#A7E7B5"));
            _message.Text = EditorLocalization.Get("RecoveryWrittenMessage");
            _close.Content = EditorLocalization.Get("RecoveryClose");
            _close.Focus();
        }
        catch (Exception error) { ShowError(error); }
        finally { SetBusy(false); }
    }

    /// <summary>Copy only the explicitly requested published path, with a manual selection fallback.</summary>
    private async void CopyPath(object? sender, RoutedEventArgs args)
    {
        if (_busy || _writtenPath is not { } path) return;
        bool copied = false;
        SetBusy(true);
        try
        {
            if (Clipboard is { } clipboard)
            {
                await clipboard.SetTextAsync(path);
                copied = true;
            }
        }
        catch (Exception error) { Console.Error.WriteLine($"Recovery path copy unavailable: {error.Message}"); }
        finally { SetBusy(false); }
        if (!copied) { _path.Focus(); _path.SelectAll(); }
        _message.Text = EditorLocalization.Get(copied ? "RecoveryPathCopied" : "RecoveryPathCopyFallback");
    }

    /// <summary>Display an actionable local error without discarding the entered path.</summary>
    private void ShowError(Exception error)
    {
        _message.Foreground = new SolidColorBrush(Color.Parse("#FFB1A8"));
        _message.Text = EditorLocalization.Format("RecoveryFailed", error.Message);
    }

    /// <summary>Prevent concurrent writes or closing during a pending operation.</summary>
    private void SetBusy(bool busy)
    {
        _busy = busy;
        _path.IsEnabled = !busy;
        _save.IsEnabled = _browse.IsEnabled = !busy && _writtenPath is null;
        _copyPath.IsEnabled = !busy && _writtenPath is not null;
        _close.IsEnabled = !busy;
    }
}
