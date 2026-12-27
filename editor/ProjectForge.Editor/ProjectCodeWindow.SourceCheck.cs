using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class ProjectCodeWindow
{
    private readonly TextBox _checkDiagnostics = new()
    {
        Name = "CodeCheckDiagnostics", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap,
        FontFamily = SourceFont(), MinHeight = 96, MaxHeight = 160, IsVisible = false
    };
    private Button? _checkButton, _cancelCheckButton;
    private CancellationTokenSource? _sourceCheckCancellation;
    private Dictionary<string, string>? _checkedSourceTexts;
    private string? _lastCheckText;
    private bool _checkMarkedStale;

    /// <summary>Compare current authored buffers to the actual captured text instead of deferred UI notification timing.</summary>
    private void NotifySourceCheckChanged()
    {
        if (_sourceCheckCancellation is not null || _lastCheckText is null) return;
        bool different = false;
        if (_checkedSourceTexts is { } checkedSources)
        {
            bool Changed(string path, string text) => !checkedSources.TryGetValue(Path.GetFileName(path), out var old) ||
                !string.Equals(old, text, StringComparison.Ordinal);
            different = (_path is not null && Changed(_path, _source.Text ?? "")) ||
                _drafts.Any(draft => Changed(draft.Key, draft.Value.Text)) ||
                _files.Items.OfType<string>().Any(name => !checkedSources.ContainsKey(name));
        }
        _checkMarkedStale |= different;
        _checkDiagnostics.Text = _lastCheckText + (_checkMarkedStale ? "\n" + EditorLocalization.Get("CodeCheckStale") : "");
    }

    /// <summary>Expose only explicit compiler validation and a cancellation control.</summary>
    private void AddCheckControls(Panel bar)
    {
        _checkButton = new Button { Name = "CodeCheckButton", Content = EditorLocalization.Get("CodeCheck"), Margin = new Thickness(4, 0) };
        _cancelCheckButton = new Button
        {
            Name = "CodeCheckCancel", Content = EditorLocalization.Get("CodeCheckCancel"), Margin = new Thickness(4, 0), IsEnabled = false
        };
        ToolTip.SetTip(_checkButton, EditorLocalization.Get("CodeCheckHint"));
        _checkButton.Click += async (_, _) => await CheckSourceSnapshotAsync();
        _cancelCheckButton.Click += (_, _) => _sourceCheckCancellation?.Cancel();
        bar.Children.Add(_checkButton); bar.Children.Add(_cancelCheckButton);
    }

    /// <summary>Read bounded top-level files and overlay unsaved active/background buffers without saving them.</summary>
    private IReadOnlyList<CSharpSourceSnapshot> CaptureSourcesForCheck()
    {
        if (Directory.Exists(_directory) && (File.GetAttributes(_directory) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Scripts");
        var sources = new Dictionary<string, CSharpSourceSnapshot>(StringComparer.Ordinal);
        int bytesTotal = 0;
        void Overlay(string path, string text)
        {
            string name = Path.GetFileName(path);
            if (!FileName().IsMatch(name) || !SafePath(path)) throw new IOException(name);
            int bytes = Encoding.UTF8.GetByteCount(text);
            if (sources.TryGetValue(name, out var previous)) bytesTotal -= Encoding.UTF8.GetByteCount(previous.Text);
            if (bytes > CSharpSourceCheck.MaxSourceBytes || (bytesTotal += bytes) > CSharpSourceCheck.MaxTotalBytes)
                throw new InvalidDataException(EditorLocalization.Get("CodeCheckInvalid"));
            sources[name] = new(name, text);
        }
        if (Directory.Exists(_directory))
        {
            string[] paths = Directory.EnumerateFiles(_directory, "*.cs").Take(CSharpSourceCheck.MaxSources + 1).ToArray();
            if (paths.Length > CSharpSourceCheck.MaxSources) throw new InvalidDataException(EditorLocalization.Get("CodeCheckInvalid"));
            foreach (string path in paths)
            {
                if (!FileName().IsMatch(Path.GetFileName(path))) throw new InvalidDataException(Path.GetFileName(path));
                if (!SafePath(path)) throw new IOException(Path.GetFileName(path));
                if (path == _path || _drafts.ContainsKey(path)) continue;
                using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (stream.Length > CSharpSourceCheck.MaxSourceBytes) throw new InvalidDataException(Path.GetFileName(path));
                byte[] bytes = new byte[checked((int)stream.Length)];
                stream.ReadExactly(bytes);
                if (stream.ReadByte() != -1) throw new IOException(Path.GetFileName(path));
                string text = new UTF8Encoding(false, true).GetString(bytes);
                Overlay(path, text.TrimStart('\uFEFF'));
            }
        }
        foreach (var (path, buffer) in _drafts) Overlay(path, buffer.Text);
        if (_path is not null) Overlay(_path, _source.Text ?? "");
        return sources.Values.OrderBy(s => s.Name, StringComparer.Ordinal).ToArray();
    }

    /// <summary>Validate the captured source snapshot asynchronously; never launch the generated assembly.</summary>
    private async Task CheckSourceSnapshotAsync()
    {
        if (_sourceCheckCancellation is not null) return;
        CSharpCheckResult result;
        _lastCheckText = null;
        _checkedSourceTexts = null;
        _checkMarkedStale = false;
        using var cancel = new CancellationTokenSource();
        _sourceCheckCancellation = cancel;
        if (_checkButton is not null) _checkButton.IsEnabled = false;
        if (_cancelCheckButton is not null) _cancelCheckButton.IsEnabled = true;
        _checkDiagnostics.IsVisible = true;
        _checkDiagnostics.Text = EditorLocalization.Get("CodeCheckRunning");
        try
        {
            var sources = CaptureSourcesForCheck();
            _checkedSourceTexts = sources.ToDictionary(source => source.Name, source => source.Text, StringComparer.Ordinal);
            result = await CSharpSourceCheck.CheckAsync(sources, cancel.Token);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException or DecoderFallbackException)
        { result = new(CSharpCheckStatus.InvalidSources, e.Message); }
        finally
        {
            _sourceCheckCancellation = null;
            if (_checkButton is not null) _checkButton.IsEnabled = true;
            if (_cancelCheckButton is not null) _cancelCheckButton.IsEnabled = false;
        }
        if (!IsVisible) return;
        string key = result.Status switch
        {
            CSharpCheckStatus.Success => "CodeCheckPass",
            CSharpCheckStatus.CompilerError => "CodeCheckError",
            CSharpCheckStatus.SdkMissing => "CodeCheckSdkMissing",
            CSharpCheckStatus.NoSources => "CodeCheckNoSources",
            CSharpCheckStatus.InvalidSources => "CodeCheckInvalid",
            CSharpCheckStatus.Cancelled => "CodeCheckCancelled",
            CSharpCheckStatus.TimedOut => "CodeCheckTimeout",
            _ => "CodeCheckUnavailable"
        };
        _lastCheckText = EditorLocalization.Get(key) +
            (result.SdkVersion.Length == 0 ? "" : " · .NET SDK " + result.SdkVersion) +
            (result.Diagnostics.Length == 0 ? "" : "\n" + result.Diagnostics);
        if (result.Behaviours is { } catalog)
        {
            _lastCheckText += "\n\n" + (catalog.Names.Length == 0
                ? EditorLocalization.Get(catalog.Complete ? "CodeCheckBehavioursNone" : "CodeCheckBehavioursIncomplete")
                : EditorLocalization.Format("CodeCheckBehaviours", catalog.Names.Length) + "\n" + string.Join("\n", catalog.Names));
            if (catalog.Names.Length > 0 && !catalog.Complete)
                _lastCheckText += "\n" + EditorLocalization.Get("CodeCheckBehavioursIncomplete");
        }
        NotifySourceCheckChanged();
    }
}
