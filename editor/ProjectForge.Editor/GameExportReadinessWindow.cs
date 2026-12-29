using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One explicit user decision; no report, startup choice or inspection writes project data.</summary>
internal sealed record GameExportReadinessDecision(Guid? Entry, bool InspectProject = false, CSharpExportPlan? CSharpPlan = null,
    bool OpenCSharpEditor = false, CSharpExportDiagnosticTarget? CodeLocation = null, string? SpritePath = null);

/// <summary>Read-only, cancellable export preflight and independent startup scene choice before selecting an output folder.</summary>
internal sealed class GameExportReadinessWindow : Window
{
    private readonly TextBlock _status = new() { Name = "ExportReadinessStatus", FontSize = 19, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _summary = new() { Name = "ExportReadinessSummary", TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _report = new() { Name = "ExportReadinessReport", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _startLabel = new() { Text = EditorLocalization.Get("ExportStartScene"), IsVisible = false };
    private readonly ComboBox _start = new() { Name = "ExportReadinessEntry", IsVisible = false, IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _continue = new() { Name = "ExportReadinessContinue", IsEnabled = false, IsDefault = true, MinWidth = 140 };
    private readonly CheckBox _csharpTrust = new() { Name = "ExportCSharpTrust", IsVisible = false };
    private readonly Button _code = new() { Name = "ExportReadinessCode", IsVisible = false, IsEnabled = false };
    private readonly ComboBox _codeLocations = new() { Name = "ExportReadinessLocations", MaxDropDownHeight = 250,
        HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _codeJump = new() { Name = "ExportReadinessGoCode", IsEnabled = false };
    private readonly Grid _codeLocationPanel = new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 6, IsVisible = false };
    private readonly ComboBox _spriteTargets = new() { Name = "ExportReadinessSpriteTargets", MaxDropDownHeight = 250,
        HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _spriteUses = new() { Name = "ExportReadinessSpriteUses", IsEnabled = false };
    private readonly Grid _spritePanel = new() { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 6, IsVisible = false };
    private readonly Button _refresh = new() { Name = "ExportReadinessRefresh", IsEnabled = false };
    private readonly Button _inspect = new() { Name = "ExportReadinessInspect", IsEnabled = false };
    private readonly CancellationTokenSource _cancellation = new();
    private GameExportReadiness? _snapshot;
    private bool _closed, _scanning;
    private static string T(string key) => EditorLocalization.Get(key);
    private sealed record Choice(Guid Id, string Label) { public override string ToString() => Label; }
    private sealed record LocationChoice(CSharpExportDiagnosticTarget Target, string Label) { public override string ToString() => Label; }
    private sealed record SpriteChoice(string Path, string Label) { public override string ToString() => Label; }

    internal GameExportReadinessWindow(Func<CancellationToken, Task<GameExportReadiness>> scan, bool unsavedActive)
    {
        Title = T("ExportReadinessTitle"); Width = 795; Height = 535; MinWidth = 570; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        if (OperatingSystem.IsWindows()) FontFamily = new("Segoe UI");
        _status.Text = T("InspectScanning");
        _report.Text = T("ExportReadinessChecking");
        _continue.Content = T("ExportContinue");
        _inspect.Content = T("ExportReadinessInspect");
        _refresh.Content = T("ExportReadinessRefresh");
        _code.Content = T("BoundExportOpenCode");
        _codeLocations.PlaceholderText = T("BoundExportLocationChoose");
        Avalonia.Automation.AutomationProperties.SetName(_codeLocations, T("BoundExportLocationChoose"));
        _codeJump.Content = T("BoundExportGoCode");
        ToolTip.SetTip(_codeJump, T("BoundExportGoCodeHelp"));
        _codeLocationPanel.Children.Add(_codeLocations);
        Grid.SetColumn(_codeJump, 1); _codeLocationPanel.Children.Add(_codeJump);
        _spriteTargets.PlaceholderText = T("ExportReadinessSpriteChoose");
        Avalonia.Automation.AutomationProperties.SetName(_spriteTargets, T("ExportReadinessSpriteChoose"));
        _spriteUses.Content = T("ExportReadinessSpriteUses");
        ToolTip.SetTip(_spriteUses, T("ExportReadinessSpriteUsesHelp"));
        _spritePanel.Children.Add(_spriteTargets);
        Grid.SetColumn(_spriteUses, 1); _spritePanel.Children.Add(_spriteUses);
        var cancel = new Button { Name = "ExportReadinessCancel", Content = T("Cancel"), IsCancel = true, MinWidth = 88 };
        var intro = new TextBlock { Text = T("ExportReadinessHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .9 };
        var snapshotNote = new TextBlock
        {
            Name = "ExportReadinessUnsaved", Text = T("ExportReadinessUnsaved"), Foreground = Brushes.Gold,
            IsVisible = unsavedActive, TextWrapping = TextWrapping.Wrap
        };
        var header = new StackPanel { Spacing = 8, Children = { _status, intro, snapshotNote, _summary } };
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { _refresh, _code, _inspect, cancel, _continue } };
        foreach (var button in buttons.Children.OfType<Button>()) button.Margin = new Thickness(4, 0, 0, 4);
        _csharpTrust.Content = new TextBlock { Text = T("BoundExportTrust"), TextWrapping = TextWrapping.Wrap };
        var footer = new StackPanel { Spacing = 8, Children = { _csharpTrust, _startLabel, _start, _codeLocationPanel, _spritePanel, buttons } };
        var body = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 12, Margin = new Thickness(14) };
        body.Children.Add(header); Grid.SetRow(_report, 1); body.Children.Add(_report);
        Grid.SetRow(footer, 2); body.Children.Add(footer); Content = body;
        _start.SelectionChanged += (_, _) => UpdateContinue();
        _csharpTrust.IsCheckedChanged += (_, _) => UpdateContinue();
        _continue.Click += (_, _) =>
        {
            // Even programmatic click or Enter must not bypass a pending or failed check.
            if (_snapshot is { CanExport: true } && _start.SelectedItem is Choice choice &&
                _snapshot.Scenes.Any(scene => scene.Id == choice.Id) && (_snapshot.CSharpPlan is null || _csharpTrust.IsChecked == true))
                Close(new GameExportReadinessDecision(choice.Id, CSharpPlan: _snapshot.CSharpPlan));
        };
        _inspect.Click += (_, _) =>
        {
            if (_snapshot is { HasInspectionIssues: true }) Close(new GameExportReadinessDecision(null, true));
        };
        _spriteTargets.SelectionChanged += (_, _) => _spriteUses.IsEnabled = SelectedSpritePath() is not null;
        _spriteUses.Click += (_, _) =>
        {
            if (SelectedSpritePath() is { } path)
                Close(new GameExportReadinessDecision(null, SpritePath: path));
        };
        _codeLocations.SelectionChanged += (_, _) => UpdateCodeJump();
        _codeJump.Click += (_, _) =>
        {
            // A typed row from this precise report is required; report text never becomes a path or a caret.
            if (SelectedCodeLocation() is { } location)
                Close(new GameExportReadinessDecision(null, OpenCSharpEditor: true, CodeLocation: location));
        };
        _code.Click += (_, _) =>
        {
            // Diagnostics do not authorize packaging, code execution or an implicit file/line selection.
            if (_snapshot is { CanExport: false, CanOpenCSharpEditor: true })
                Close(new GameExportReadinessDecision(null, OpenCSharpEditor: true));
        };
        cancel.Click += (_, _) => Close();
        Closed += (_, _) =>
        {
            _closed = true;
            if (_scanning) _cancellation.Cancel();
            else _cancellation.Dispose();
        };
        _refresh.Click += async (_, _) => await ScanAsync(scan);
        Opened += async (_, _) => await ScanAsync(scan);
    }

    /// <summary>Discard the previous report and its scene choice/trust before an explicit new inspection.</summary>
    private async Task ScanAsync(Func<CancellationToken, Task<GameExportReadiness>> scan)
    {
        if (_closed || _scanning) return;
        _scanning = true;
        _snapshot = null;
        _refresh.IsEnabled = _continue.IsEnabled = _inspect.IsEnabled = _code.IsEnabled = _codeJump.IsEnabled = _spriteUses.IsEnabled = false;
        _code.IsVisible = _codeLocationPanel.IsVisible = _spritePanel.IsVisible = _startLabel.IsVisible = _start.IsVisible = _csharpTrust.IsVisible = false;
        _csharpTrust.IsChecked = false;
        _start.ItemsSource = null;
        _start.IsEnabled = false;
        _codeLocations.ItemsSource = null;
        _spriteTargets.ItemsSource = null;
        _summary.Text = "";
        _status.Text = T("InspectScanning");
        _status.ClearValue(TextBlock.ForegroundProperty);
        _report.Text = T("ExportReadinessChecking");
        try
        {
            var result = await Task.Run(() => scan(_cancellation.Token), _cancellation.Token);
            if (!_closed) ShowResult(result);
        }
        catch (OperationCanceledException)
        {
            if (!_closed)
            {
                _status.Text = T("ExportReadinessCancelled");
                _status.Foreground = Brushes.Gold;
                _report.Text = T("ExportReadinessCancelled");
            }
        }
        catch (Exception)
        {
            if (!_closed)
            {
                _status.Text = T("ExportReadinessFailed");
                _status.Foreground = Brushes.Gold;
                _report.Text = T("InspectFailed");
            }
        }
        finally
        {
            _scanning = false;
            if (_closed) _cancellation.Dispose();
            else _refresh.IsEnabled = true;
        }
    }

    /// <summary>Show bounded localized diagnostics and exact inspected scene identities; no generated paths are opened or written.</summary>
    private void ShowResult(GameExportReadiness result)
    {
        _snapshot = result;
        _status.Text = result.CanExport ? T("ExportReadinessReady") :
            EditorLocalization.Format("ExportReadinessBlocked", result.IssueCount);
        _status.Foreground = result.CanExport ? Brushes.LightGreen : Brushes.Gold;
        _summary.Text = EditorLocalization.Format("ExportReadinessCounts", result.Scenes.Length,
            Count(result.Sprites), Count(result.Meshes), Count(result.Audio));
        var text = new StringBuilder();
        if (result.CanExport)
        {
            text.AppendLine(T("ExportReadinessReadyHelp"));
            if (result.CSharpPlan is { } plan)
            {
                text.AppendLine(T("BoundExportReview")).AppendLine("SHA-256 C# · " + plan.SourceDigest)
                    .AppendLine("SHA-256 DLL · " + plan.AssemblyDigest);
                foreach (var binding in plan.Reviewed.Bindings)
                {
                    text.Append(Safe(binding.SceneName)).Append(" · ").Append(Safe(binding.EntityName)).Append(" · ")
                        .Append(binding.EntityId.ToString("D")).Append(" → ").Append(Safe(binding.ClassName));
                    // ParameterSummary contains only validated ASCII names and invariant Int32 values.
                    if (binding.Authored.Parameters is { Count: > 0 }) text.Append(" · ").Append(binding.Authored.ParameterSummary);
                    if (binding.Authored.GraphBridge) text.Append(" · ").Append(T("BoundGraphBridgeOn"));
                    text.AppendLine();
                }
                _csharpTrust.IsVisible = true;
            }
        }
        else
        {
            foreach (var issue in result.Issues)
            {
                text.Append(Safe(issue.Code)).Append(" · ").AppendLine(Safe(issue.Location));
                // Compiler rows are compact; the stage summary already describes their safety and meaning.
                if (issue.Explanation != "BoundExportCompilerLocation") text.AppendLine(T(issue.Explanation)).AppendLine();
            }
            text.AppendLine();
            if (result.IssueCount > result.Issues.Length)
                text.AppendLine(EditorLocalization.Format("InspectMoreIssues", result.IssueCount - result.Issues.Length));
            if (result.CanOpenCSharpEditor) text.AppendLine(T("BoundExportRepairHelp"));
            if (result.HasInspectionIssues) text.AppendLine(T("ExportReadinessRepairHelp"));
            if (result.Issues.Any(issue => issue.SpritePath is not null))
                text.AppendLine(T("ExportReadinessSpriteUsesHelp"));
        }
        _report.Text = text.ToString();
        _inspect.IsEnabled = result.HasInspectionIssues;
        _inspect.IsVisible = !result.CanOpenCSharpEditor || result.HasInspectionIssues;
        _code.IsVisible = _code.IsEnabled = !result.CanExport && result.CanOpenCSharpEditor;
        var locations = result.Issues.Where(issue => issue.CodeTarget is not null).Select(issue =>
            new LocationChoice(issue.CodeTarget!, Safe(issue.Code) + " · " + Safe(issue.Location))).ToArray();
        _codeLocations.ItemsSource = locations;
        _codeLocations.SelectedIndex = -1; // The author explicitly selects a physical position.
        _codeLocationPanel.IsVisible = _code.IsVisible && locations.Length > 0;
        UpdateCodeJump();
        var sprites = result.Issues.Where(issue => ForgeSceneSprite2D.IsValidAssetPath(issue.SpritePath))
            .GroupBy(issue => issue.SpritePath!, StringComparer.Ordinal).Select(group =>
                new SpriteChoice(group.Key, Safe(group.First().Code) + " · " + Safe(group.Key))).ToArray();
        _spriteTargets.ItemsSource = sprites;
        _spriteTargets.SelectedIndex = -1;
        _spritePanel.IsVisible = !result.CanExport && sprites.Length > 0;
        _spriteUses.IsEnabled = SelectedSpritePath() is not null;
        if (result.CanExport)
        {
            var choices = result.Scenes.OrderByDescending(scene => scene.Default)
                .ThenBy(scene => scene.Name, StringComparer.CurrentCulture)
                .Select(scene => new Choice(scene.Id, Safe(scene.Name) + " (" + Safe(scene.File) + ")" +
                    (scene.Default ? " · " + T("ExportProjectStart") : "") +
                    (scene.Active ? " · " + T("ExportActiveScene") : ""))).ToArray();
            _start.ItemsSource = choices;
            _start.SelectedIndex = 0;
            _startLabel.IsVisible = _start.IsVisible = true;
            _start.IsEnabled = choices.Length > 1;
        }
        UpdateContinue();
    }

    /// <summary>Only an explicit typed sprite from the currently blocked report grants a read-only usage review.</summary>
    private string? SelectedSpritePath() =>
        _snapshot is { CanExport: false } report && _spriteTargets.SelectedItem is SpriteChoice choice &&
        ForgeSceneSprite2D.IsValidAssetPath(choice.Path) &&
        report.Issues.Any(issue => string.Equals(issue.SpritePath, choice.Path, StringComparison.Ordinal)) ? choice.Path : null;

    /// <summary>Only a selected typed location from the current blocked report can authorize navigation.</summary>
    private CSharpExportDiagnosticTarget? SelectedCodeLocation() =>
        _snapshot is { CanExport: false, CanOpenCSharpEditor: true } report &&
        _codeLocations.SelectedItem is LocationChoice choice &&
        report.Issues.Any(issue => ReferenceEquals(issue.CodeTarget, choice.Target)) ? choice.Target : null;

    /// <summary>Keep the explicit action disabled until a verified row is selected.</summary>
    private void UpdateCodeJump() => _codeJump.IsEnabled = SelectedCodeLocation() is not null;

    /// <summary>Disable approval unless a complete check passed and an exact scene identity remains selected.</summary>
    private void UpdateContinue() => _continue.IsEnabled = _snapshot is { CanExport: true } && _start.SelectedItem is Choice choice &&
        _snapshot.Scenes.Any(scene => scene.Id == choice.Id) && (_snapshot.CSharpPlan is null || _csharpTrust.IsChecked == true);

    private static string Count(int? count) => count?.ToString() ?? T("ExportReadinessUnknown");
    private static string Safe(string value) =>
        new(value.Take(512).Select(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());
}
