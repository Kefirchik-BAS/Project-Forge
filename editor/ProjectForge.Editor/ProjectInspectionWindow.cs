using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Modal, cancellable read-only inspection; no project data is sent anywhere.</summary>
internal sealed class ProjectInspectionWindow : Window
{
    private readonly TextBox _report = new() { Name = "InspectionReport", IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
    private readonly TextBox _search = new() { Name = "InspectionSearch", MaxLength = 256, IsEnabled = false };
    private readonly ComboBox _code = new() { Name = "InspectionCode", MinWidth = 160, MaxWidth = 260, IsEnabled = false };
    private readonly Button _clear = new() { Name = "InspectionClear", IsEnabled = false };
    private readonly TextBlock _count = new() { Name = "InspectionFilterCount", TextWrapping = TextWrapping.Wrap };
    private readonly ComboBox _targets = new() { Name = "InspectionTargets", IsEnabled = false, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly Button _reveal = new() { Name = "InspectionReveal", IsEnabled = false };
    private readonly Button _repair = new() { Name = "InspectionRepair", IsEnabled = false, IsVisible = false };
    private readonly TextBlock _navigationHint = new() { Name = "InspectionNavigationHint", IsVisible = false, TextWrapping = TextWrapping.Wrap, Opacity = .9 };
    private readonly Grid _navigation = new() { ColumnDefinitions = new("*,Auto,Auto"), ColumnSpacing = 8, IsVisible = false };
    private sealed record TargetChoice(ProjectInspectionTarget Target, string Label, bool PortalRepair) { public override string ToString() => Label; }
    private sealed record CodeChoice(string? Code, string Label) { public override string ToString() => Label; }
    private ProjectInspection? _snapshot;
    private readonly bool _allowGraphNavigation;
    private readonly bool _allowCrossSceneNavigation;
    private readonly IReadOnlySet<Guid> _repairablePortals;
    private readonly CancellationTokenSource _cancellation = new();
    private bool _closed, _finished;

    internal ProjectInspectionWindow(Func<CancellationToken, Task<ProjectInspection>> scan, bool allowGraphNavigation = true,
        IReadOnlySet<Guid>? repairablePortals = null, bool allowCrossSceneNavigation = true)
    {
        _allowGraphNavigation = allowGraphNavigation;
        _allowCrossSceneNavigation = allowCrossSceneNavigation;
        _repairablePortals = repairablePortals ?? new HashSet<Guid>();
        Title = EditorLocalization.Get("ProjectInspect");
        Width = 830; Height = 620; MinWidth = 540; MinHeight = 350;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _report.Text = EditorLocalization.Get("InspectScanning");
        _search.PlaceholderText = EditorLocalization.Get("InspectSearchHint");
        _clear.Content = EditorLocalization.Get("InspectClearFilter");
        var filters = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 8 };
        filters.Children.Add(_code); Grid.SetColumn(_search, 1); filters.Children.Add(_search);
        Grid.SetColumn(_clear, 2); filters.Children.Add(_clear);
        _targets.PlaceholderText = EditorLocalization.Get("InspectTargetHint");
        _reveal.Content = EditorLocalization.Get("InspectReveal");
        _targets.SelectionChanged += (_, _) => RefreshTargetAction();
        _reveal.Click += (_, _) =>
        {
            if (_reveal.IsEnabled && _targets.SelectedItem is TargetChoice choice) Close(choice.Target);
        };
        _repair.Content = EditorLocalization.Get("InspectRepairPreview");
        _repair.Click += (_, _) =>
        {
            if (_repair.IsEnabled && _targets.SelectedItem is TargetChoice { PortalRepair: true } choice)
                Close(choice.Target with { Kind = ProjectInspectionTargetKind.PortalRepair });
        };
        _navigation.Children.Add(_targets); Grid.SetColumn(_reveal, 1); _navigation.Children.Add(_reveal);
        Grid.SetColumn(_repair, 2); _navigation.Children.Add(_repair);
        var header = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 10), Children = { filters, _count, _navigation, _navigationHint } };
        _search.TextChanged += (_, _) => Refresh();
        _code.SelectionChanged += (_, _) => Refresh();
        _clear.Click += (_, _) => { _code.SelectedIndex = 0; _search.Text = ""; };

        var close = new Button { Content = EditorLocalization.Get("InspectClose"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        var body = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(close, Dock.Bottom);
        body.Children.Add(close);
        DockPanel.SetDock(header, Dock.Top); body.Children.Add(header);
        body.Children.Add(_report);
        Content = body;
        Closed += (_, _) => { _closed = true; if (!_finished) _cancellation.Cancel(); };
        Opened += async (_, _) =>
        {
            try
            {
                var result = await Task.Run(() => scan(_cancellation.Token), _cancellation.Token);
                if (!_closed)
                {
                    _snapshot = result;
                    _code.ItemsSource = new[] { new CodeChoice(null, EditorLocalization.Get("InspectAllCodes")) }.Concat(
                        result.Issues.GroupBy(issue => issue.Code, StringComparer.Ordinal).OrderBy(group => group.Key, StringComparer.Ordinal)
                            .Select(group => new CodeChoice(group.Key, Safe(group.Key) + " (" + group.Count() + ")"))).ToArray();
                    _code.SelectedIndex = 0;
                    _search.IsEnabled = _code.IsEnabled = _clear.IsEnabled = true;
                    Refresh();
                }
            }
            catch (OperationCanceledException) when (_closed) { }
            catch (Exception)
            {
                if (!_closed) _report.Text = EditorLocalization.Get("InspectFailed");
            }
            finally { _finished = true; _cancellation.Dispose(); }
        };
    }

    /// <summary>Search only the retained issues in the immutable scan, not hidden rows or files on disk.</summary>
    internal static ProjectInspectionIssue[] FilterIssues(ProjectInspection result, string? code, string? query)
    {
        var words = (query ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        return result.Issues.Where(issue => (code is null || issue.Code == code) &&
            words.All(word => Safe(issue.Code).Contains(word, StringComparison.OrdinalIgnoreCase) ||
                Safe(issue.Location).Contains(word, StringComparison.OrdinalIgnoreCase) ||
                (issue.Target is { } target && (Safe(target.Name).Contains(word, StringComparison.OrdinalIgnoreCase) ||
                    target.SceneFile is { } file && Safe(file).Contains(word, StringComparison.OrdinalIgnoreCase))) ||
                EditorLocalization.Get(issue.Explanation).Contains(word, StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    /// <summary>Refresh the selectable report from captured data without rescanning or changing the project.</summary>
    private void Refresh()
    {
        if (_snapshot is not { } result) return;
        string? code = (_code.SelectedItem as CodeChoice)?.Code;
        var query = _search.Text;
        var matches = FilterIssues(result, code, query);
        _count.Text = EditorLocalization.Format("InspectFilterCount", matches.Length, result.Issues.Count, result.IssueCount);
        _report.Text = Format(result, code, query, matches);
        // A selected target is an opaque scene/item UUID pair with its own namespace; never parse display text.
        var prior = (_targets.SelectedItem as TargetChoice)?.Target;
        var choices = matches.Where(issue => issue.Target is not null).GroupBy(issue => issue.Target!)
            .Select(group => new TargetChoice(group.Key, (group.Key.Kind switch
                {
                    ProjectInspectionTargetKind.HudImage or ProjectInspectionTargetKind.Hud => "HUD · ",
                    ProjectInspectionTargetKind.GraphNode => EditorLocalization.Get("ResourceKindGraph") + " · ",
                    ProjectInspectionTargetKind.Scene => EditorLocalization.Get("ResourceKindScene") + " · ",
                    _ => ""
                }) + (group.Key.SceneFile is { } file ? Safe(file) + " · " : "") + Safe(group.Key.Name) +
                    " · " + group.Key.ItemId.ToString("D") + " (" + group.Count() + ")",
                group.Key.Active && group.Key.Kind == ProjectInspectionTargetKind.Entity && group.Any(issue => issue.Code == "PI_PORTAL_TARGET")))
            .ToArray();
        _navigation.IsVisible = result.Issues.Any(issue => issue.Target is not null);
        _targets.ItemsSource = choices;
        _targets.SelectedItem = choices.FirstOrDefault(choice => choice.Target == prior) ?? choices.FirstOrDefault();
        _targets.IsEnabled = choices.Length != 0;
        RefreshTargetAction();
    }

    /// <summary>Display the appropriate destination action for the currently selected target namespace.</summary>
    private void RefreshTargetAction()
    {
        var choice = _targets.SelectedItem as TargetChoice;
        bool graph = choice?.Target.Kind == ProjectInspectionTargetKind.GraphNode;
        bool crossScene = choice?.Target.Active == false;
        _repair.IsVisible = choice?.PortalRepair == true;
        _repair.IsEnabled = choice?.PortalRepair == true && _repairablePortals.Contains(choice.Target.ItemId);
        ToolTip.SetTip(_repair, _repair.IsEnabled ? null : EditorLocalization.Get("InspectRepairProtected"));
        _reveal.IsEnabled = choice is not null && (!graph || _allowGraphNavigation) &&
            (!crossScene || _allowCrossSceneNavigation);
        _navigationHint.IsVisible = crossScene;
        _navigationHint.Text = crossScene
            ? EditorLocalization.Get(_allowCrossSceneNavigation ? "InspectCrossSceneHelp" : "InspectCrossSceneDirty") : "";
        _reveal.Content = EditorLocalization.Get(crossScene && !_allowCrossSceneNavigation ? "InspectCrossSceneSaveFirst" :
            choice?.Target.Kind switch
            {
                ProjectInspectionTargetKind.Scene => "InspectRevealScene",
                ProjectInspectionTargetKind.HudImage or ProjectInspectionTargetKind.Hud =>
                    crossScene ? "InspectRevealCrossHud" : "InspectRevealHud",
                ProjectInspectionTargetKind.GraphNode => !_allowGraphNavigation ? "InspectGraphSaveFirst" :
                    crossScene ? "InspectRevealCrossGraph" : "InspectRevealGraph",
                _ => crossScene ? "InspectRevealCrossObject" : "InspectReveal"
            });
        ToolTip.SetTip(_reveal, crossScene && !_allowCrossSceneNavigation ? EditorLocalization.Get("InspectCrossSceneDirty") :
            graph && !_allowGraphNavigation ? EditorLocalization.Get("GraphSaveSceneFirst") : null);
    }

    /// <summary>Produce a localized, selectable report with stable diagnostic codes and no absolute paths or source contents.</summary>
    internal static string Format(ProjectInspection result, string? code = null, string? query = null) =>
        Format(result, code, query, FilterIssues(result, code, query));

    /// <summary>Show totals and explicitly distinguish a filtered empty view from a clean inspection.</summary>
    private static string Format(ProjectInspection result, string? code, string? query, ProjectInspectionIssue[] matches)
    {
        bool filtered = code is not null || !string.IsNullOrWhiteSpace(query);
        var report = new StringBuilder(EditorLocalization.Get("InspectScope")).AppendLine().AppendLine();
        report.AppendLine(EditorLocalization.Format("InspectSummary", result.Scenes.Count,
            result.Scenes.Sum(row => (long)row.Entities), result.Scenes.Sum(row => (long)row.Components), result.Prefabs, result.IssueCount));
        foreach (var row in filtered ? Array.Empty<ProjectSceneInspection>() : result.Scenes)
        {
            report.AppendLine().Append(Safe(row.File)).Append(row.Active ? " " + EditorLocalization.Get("InspectActive") : "").AppendLine()
                .AppendLine(EditorLocalization.Format("InspectSceneRow", row.Entities, row.Enabled, row.Components,
                    row.HudElements, row.GraphNodes?.ToString() ?? "?"));
        }
        report.AppendLine().AppendLine(EditorLocalization.Get("InspectIssues"));
        if (filtered) report.AppendLine(EditorLocalization.Format("InspectFilterCount", matches.Length, result.Issues.Count, result.IssueCount)).AppendLine();
        foreach (var issue in matches)
            report.Append(Safe(issue.Code)).Append(" · ").Append(Safe(issue.Location))
                .Append(issue.Target is { SceneFile: { } file } && !issue.Location.Contains(file, StringComparison.Ordinal)
                    ? " · " + Safe(file) : "")
                .Append(issue.Target is { } target ? " · " + Safe(target.Name) : "").AppendLine()
                .AppendLine(EditorLocalization.Get(issue.Explanation));
        if (result.IssueCount == 0) report.AppendLine(EditorLocalization.Get("InspectNoIssues"));
        else if (matches.Length == 0 && filtered) report.AppendLine(EditorLocalization.Get("InspectFilterEmpty"));
        if (result.IssueCount > result.Issues.Count)
            report.AppendLine(EditorLocalization.Format("InspectMoreIssues", result.IssueCount - result.Issues.Count));
        return report.ToString();
    }

    /// <summary>Prevent control characters from altering the report layout and bound untrusted labels.</summary>
    private static string Safe(string value) => new(value.Take(512).Select(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());
}
