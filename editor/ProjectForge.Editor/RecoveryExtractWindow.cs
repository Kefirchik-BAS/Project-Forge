using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;

namespace ProjectForge.Editor;

/// <summary>Inspect a user-selected recovery envelope, then explicitly extract its scene to a new external file.</summary>
internal sealed class RecoveryExtractWindow : Window
{
    private readonly TextBox _source = new() { Name = "RecoveryExtractSource" };
    private readonly TextBox _output = new() { Name = "RecoveryExtractOutput" };
    private readonly TextBox _summary = new()
    {
        Name = "RecoveryExtractSummary", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = 215
    };
    private readonly TextBlock _comparison = new()
    {
        Name = "RecoveryExtractComparison", TextWrapping = TextWrapping.Wrap, FontWeight = FontWeight.SemiBold, IsVisible = false
    };
    private readonly TextBlock _message = new() { Name = "RecoveryExtractMessage", TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _warnings = new()
    {
        Name = "RecoveryExtractWarnings", TextWrapping = TextWrapping.Wrap, IsVisible = false,
        Foreground = new SolidColorBrush(Color.Parse("#FFC28A"))
    };
    private readonly Button _inspect = new() { Name = "RecoveryExtractInspect" };
    private readonly Button _browseSource = new() { Name = "RecoveryExtractBrowseSource" };
    private readonly Button _browseOutput = new() { Name = "RecoveryExtractBrowseOutput" };
    private readonly Button _extract = new() { Name = "RecoveryExtractSave" };
    private readonly Button _close = new() { Name = "RecoveryExtractClose", IsCancel = true };
    private readonly CheckBox _acknowledge = new() { Name = "RecoveryExtractAcknowledge" };
    private readonly ForgeProjectManifest _project;
    private readonly Func<bool> _stillCurrent;
    private RecoveryExtractPreview? _preview;
    private string? _attemptedSourceText;
    private bool _busy;
    /// <summary>The newly published isolated scene file, if the user explicitly extracted it.</summary>
    internal string? WrittenPath { get; private set; }

    /// <summary>Build a read-only comparison pane and explicit destination/approval controls.</summary>
    internal RecoveryExtractWindow(ForgeProjectManifest project, Func<bool> stillCurrent)
    {
        _project = project; _stillCurrent = stillCurrent;
        Title = T("RecoveryExtractTitle"); Width = 790; MinWidth = 640; Height = 650; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        Background = new SolidColorBrush(Color.Parse("#303440"));
        _source.PlaceholderText = T("RecoveryPathPlaceholder");
        _output.PlaceholderText = T("RecoveryExtractOutputPlaceholder");
        _browseSource.Content = T("RecoveryExtractChoose");
        _browseOutput.Content = T("RecoveryBrowse");
        _inspect.Content = T("RecoveryExtractInspect");
        _extract.Content = T("RecoveryExtractSave");
        _extract.Classes.Add("primary");
        _close.Content = T("RecoveryClose");
        _acknowledge.Content = new TextBlock { Text = T("RecoveryExtractAcknowledge"), TextWrapping = TextWrapping.Wrap };
        ScrollViewer.SetVerticalScrollBarVisibility(_summary, ScrollBarVisibility.Auto);
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = T("RecoveryExtractDescription"), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = T("RecoveryExtractSourceLabel") });
        panel.Children.Add(PathRow(_source, _browseSource, _inspect));
        panel.Children.Add(_comparison);
        panel.Children.Add(_summary);
        panel.Children.Add(_warnings);
        panel.Children.Add(new TextBlock { Text = T("RecoveryExtractOutputLabel") });
        panel.Children.Add(PathRow(_output, _browseOutput));
        panel.Children.Add(_acknowledge);
        panel.Children.Add(_message);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        actions.Children.Add(_close); actions.Children.Add(_extract); panel.Children.Add(actions);
        Content = new ScrollViewer { Content = panel, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        _source.TextChanged += (_, _) =>
        {
            // Avalonia can deliver TextChanged after the same field value was already inspected.
            // Compare the actual value, not the arrival of an event, before invalidating.
            if (SourceMatchesInspection()) return;
            InvalidatePreview(); UpdateControls();
        };
        _acknowledge.IsCheckedChanged += (_, _) => UpdateControls();
        _browseSource.Click += BrowseSource; _browseOutput.Click += BrowseOutput;
        _inspect.Click += Inspect; _extract.Click += Extract;
        _close.Click += (_, _) => { if (!_busy) Close(); };
        Closing += (_, args) => { if (_busy) args.Cancel = true; };
        UpdateControls();
    }

    /// <summary>Use the shared editor localization table for all visible text.</summary>
    private static string T(string key) => EditorLocalization.Get(key);

    /// <summary>Keep the path field flexible while placing explicit browse/inspect actions beside it.</summary>
    private static Grid PathRow(TextBox path, Button browse, Button? inspect = null)
    {
        var row = new Grid { ColumnDefinitions = new(inspect is null ? "*,Auto" : "*,Auto,Auto"), ColumnSpacing = 8 };
        row.Children.Add(path); Grid.SetColumn(browse, 1); row.Children.Add(browse);
        if (inspect is not null) { Grid.SetColumn(inspect, 2); row.Children.Add(inspect); }
        return row;
    }

    /// <summary>Source edits invalidate the exact comparison and the user's prior acknowledgment.</summary>
    private void InvalidatePreview()
    {
        _attemptedSourceText = null;
        _preview = null; _acknowledge.IsChecked = false; _summary.Text = ""; _message.Text = "";
        _comparison.Text = ""; _comparison.IsVisible = false;
        _warnings.Text = ""; _warnings.IsVisible = false;
    }

    /// <summary>Compare the exact source field text captured at inspection, including noncanonical spellings.</summary>
    private bool SourceMatchesInspection() => _attemptedSourceText is not null &&
        string.Equals(_attemptedSourceText, _source.Text ?? "", StringComparison.Ordinal);

    /// <summary>No extraction can occur while loading, without a validated matching preview, or without explicit acknowledgment.</summary>
    private void UpdateControls()
    {
        bool ready = !_busy && WrittenPath is null;
        bool matching = ready && _preview?.CanExtract == true && SourceMatchesInspection();
        _source.IsEnabled = _browseSource.IsEnabled = _inspect.IsEnabled = ready;
        _browseOutput.IsEnabled = _acknowledge.IsEnabled = matching;
        _output.IsEnabled = _browseOutput.IsEnabled || !_busy && WrittenPath is not null;
        _extract.IsEnabled = matching && _acknowledge.IsChecked == true;
        _close.IsEnabled = !_busy;
    }

    /// <summary>Choose only a local recovery file; the user still clicks Inspect before reading it.</summary>
    private async void BrowseSource(object? sender, RoutedEventArgs args)
    {
        if (_busy) return;
        _busy = true; UpdateControls();
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = T("RecoveryExtractChoose"), AllowMultiple = false,
                FileTypeFilter = [new FilePickerFileType(T("RecoveryExtractTitle")) { Patterns = ["*" + ProjectService.RecoveryExtension] }]
            });
            if (files.Count > 0) _source.Text = files[0].TryGetLocalPath() ?? throw new IOException(T("RecoveryExtractInputPath"));
        }
        catch (Exception error) { Error(error); }
        finally { _busy = false; UpdateControls(); }
    }

    /// <summary>Choose an output folder with a unique scene filename, never a native overwrite dialog.</summary>
    private async void BrowseOutput(object? sender, RoutedEventArgs args)
    {
        if (_busy) return;
        _busy = true; UpdateControls();
        try
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
                { Title = T("RecoveryBrowse"), AllowMultiple = false });
            if (folders.Count > 0)
                _output.Text = Path.Combine(folders[0].TryGetLocalPath() ?? throw new IOException(T("RecoveryExtractOutputPath")), NewName());
        }
        catch (Exception error) { Error(error); }
        finally { _busy = false; UpdateControls(); }
    }

    /// <summary>Offer a unique filename unrelated to untrusted source names.</summary>
    private static string NewName() => "Recovered-" + Guid.NewGuid().ToString("N") + ".forgeScene";

    /// <summary>Distinguish a changed revision from one that cannot currently be compared.</summary>
    private static string RevisionStatus(string? baseline, string? actual) =>
        actual is null || baseline is null ? T("RecoveryExtractUnavailable") :
            actual.Equals(baseline, StringComparison.OrdinalIgnoreCase) ? T("RecoveryExtractSame") : T("RecoveryExtractDifferent");

    /// <summary>Show expected and actual hashes, distinguishing disagreement from an unavailable revision.</summary>
    private static string Revision(string label, string? baseline, string? actual) =>
        EditorLocalization.Format("RecoveryExtractRevision", label,
            baseline ?? T("RecoveryExtractUnavailable"), actual ?? T("RecoveryExtractUnavailable"), RevisionStatus(baseline, actual));

    /// <summary>Explicitly parse and compare the selected envelope; no output file exists at this stage.</summary>
    private async void Inspect(object? sender, RoutedEventArgs args)
    {
        if (_busy || WrittenPath is not null) return;
        string selected = _source.Text ?? "";
        InvalidatePreview(); _attemptedSourceText = selected; _busy = true; UpdateControls();
        try
        {
            if (!_stillCurrent()) throw new IOException(T("RecoveryExtractChanged"));
            _preview = await ProjectService.InspectRecoveryAsync(_project, selected);
            if (!_stillCurrent() || !SourceMatchesInspection() || selected != (_source.Text ?? ""))
                throw new IOException(T("RecoveryExtractChanged"));
            var copy = _preview.Metadata;
            _comparison.Text = EditorLocalization.Format("RecoveryExtractComparison",
                _preview.CurrentProjectId == copy.ProjectId ? T("RecoveryExtractSame") : T("RecoveryExtractDifferent"),
                _preview.CurrentSceneId is null ? T("RecoveryExtractUnavailable") :
                    _preview.CurrentSceneId == copy.SceneId ? T("RecoveryExtractSame") : T("RecoveryExtractDifferent"),
                RevisionStatus(copy.BaseProjectSha256, _preview.CurrentProjectSha), RevisionStatus(copy.BaseSceneSha256, _preview.CurrentSceneSha));
            _comparison.IsVisible = true;
            var lines = new List<string>
            {
                EditorLocalization.Format("RecoveryExtractMetadata", copy.ProjectName, copy.ProjectId, copy.SceneName, copy.SceneId,
                    copy.SourceSceneFile, copy.CreatedUtc.ToString("u"), copy.Scene.Entities.Length),
                EditorLocalization.Format("RecoveryExtractCurrent", _preview.CurrentProjectId,
                    _preview.CurrentSceneId?.ToString("D") ?? T("RecoveryExtractUnavailable")),
                Revision(T("RecoveryExtractProjectRevision"), copy.BaseProjectSha256, _preview.CurrentProjectSha),
                Revision(T("RecoveryExtractSceneRevision"), copy.BaseSceneSha256, _preview.CurrentSceneSha),
                EditorLocalization.Format("RecoveryExtractGraphRevision", _preview.CurrentGraphSha ?? T("RecoveryExtractUnavailable"))
            };
            if (_preview.Warnings.Length == 0) lines.Add(T("RecoveryExtractBindingsOk"));
            else
            {
                _warnings.IsVisible = true;
                _warnings.Text = string.Join(Environment.NewLine, _preview.Warnings.Select(key => "• " + T(key)));
            }
            _summary.Text = string.Join(Environment.NewLine + Environment.NewLine, lines);
            string? parent = Path.GetDirectoryName(Path.GetDirectoryName(_project.ProjectFilePath));
            if (!string.IsNullOrEmpty(parent)) _output.Text = Path.Combine(parent, NewName());
            _message.Foreground = Brushes.White;
            _message.Text = T(_preview.CanExtract ? "RecoveryExtractReady" : "RecoveryExtractBlocked");
        }
        catch (Exception error)
        {
            InvalidatePreview();
            // The error belongs to the current field state; keep it through a late same-text notification.
            _attemptedSourceText = _source.Text ?? "";
            Error(error);
        }
        finally { _busy = false; UpdateControls(); }
    }

    /// <summary>Revalidation happens during staging; a changed preview must be inspected again before retry.</summary>
    private async void Extract(object? sender, RoutedEventArgs args)
    {
        if (_busy || WrittenPath is not null || _preview is not { CanExtract: true } preview || _acknowledge.IsChecked != true) return;
        // A click can precede the deferred TextChanged notification. Never use an older source preview.
        if (!SourceMatchesInspection()) { InvalidatePreview(); UpdateControls(); return; }
        _busy = true; UpdateControls();
        try
        {
            if (!_stillCurrent()) throw new IOException(T("RecoveryExtractChanged"));
            WrittenPath = await ProjectService.ExtractRecoverySceneAsync(_project, preview, _output.Text ?? "", _stillCurrent);
            _output.Text = WrittenPath; _output.IsReadOnly = true;
            _message.Foreground = new SolidColorBrush(Color.Parse("#A7E7B5"));
            _message.Text = T("RecoveryExtractWritten");
        }
        catch (Exception error)
        {
            // Keep the readable comparison but require a deliberate re-inspect after any failed publication.
            _preview = null; _acknowledge.IsChecked = false;
            Error(error);
            _message.Text += " " + T("RecoveryExtractRetry");
        }
        finally { _busy = false; UpdateControls(); }
    }

    /// <summary>Display local errors in the same window, without creating any recovery project or altering the source.</summary>
    private void Error(Exception error)
    {
        _message.Foreground = new SolidColorBrush(Color.Parse("#FFB1A8"));
        _message.Text = EditorLocalization.Format("RecoveryExtractError", error.Message);
    }
}
