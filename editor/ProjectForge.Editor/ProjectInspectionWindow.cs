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
    private readonly CancellationTokenSource _cancellation = new();
    private bool _closed, _finished;

    internal ProjectInspectionWindow(Func<CancellationToken, Task<ProjectInspection>> scan)
    {
        Title = EditorLocalization.Get("ProjectInspect");
        Width = 830; Height = 620; MinWidth = 540; MinHeight = 350;
        if (OperatingSystem.IsWindows()) FontFamily = new FontFamily("Segoe UI");
        _report.Text = EditorLocalization.Get("InspectScanning");
        var close = new Button { Content = EditorLocalization.Get("InspectClose"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        var body = new DockPanel { Margin = new Thickness(14) };
        DockPanel.SetDock(close, Dock.Bottom);
        body.Children.Add(close);
        body.Children.Add(_report);
        Content = body;
        Closed += (_, _) => { _closed = true; if (!_finished) _cancellation.Cancel(); };
        Opened += async (_, _) =>
        {
            try
            {
                var result = await Task.Run(() => scan(_cancellation.Token), _cancellation.Token);
                if (!_closed) _report.Text = Format(result);
            }
            catch (OperationCanceledException) when (_closed) { }
            catch (Exception)
            {
                if (!_closed) _report.Text = EditorLocalization.Get("InspectFailed");
            }
            finally { _finished = true; _cancellation.Dispose(); }
        };
    }

    /// <summary>Produce a localized, selectable report with stable diagnostic codes and no absolute paths or source contents.</summary>
    internal static string Format(ProjectInspection result)
    {
        var report = new StringBuilder(EditorLocalization.Get("InspectScope")).AppendLine().AppendLine();
        report.AppendLine(EditorLocalization.Format("InspectSummary", result.Scenes.Count,
            result.Scenes.Sum(row => (long)row.Entities), result.Scenes.Sum(row => (long)row.Components), result.Prefabs, result.IssueCount));
        foreach (var row in result.Scenes)
        {
            report.AppendLine().Append(Safe(row.File)).Append(row.Active ? " " + EditorLocalization.Get("InspectActive") : "").AppendLine()
                .AppendLine(EditorLocalization.Format("InspectSceneRow", row.Entities, row.Enabled, row.Components,
                    row.HudElements, row.GraphNodes?.ToString() ?? "?"));
        }
        report.AppendLine().AppendLine(EditorLocalization.Get("InspectIssues"));
        foreach (var issue in result.Issues)
            report.Append(Safe(issue.Code)).Append(" · ").Append(Safe(issue.Location)).AppendLine()
                .AppendLine(EditorLocalization.Get(issue.Explanation));
        if (result.IssueCount == 0) report.AppendLine(EditorLocalization.Get("InspectNoIssues"));
        if (result.IssueCount > result.Issues.Count)
            report.AppendLine(EditorLocalization.Format("InspectMoreIssues", result.IssueCount - result.Issues.Count));
        return report.ToString();
    }

    /// <summary>Prevent control characters from altering the report layout and bound untrusted labels.</summary>
    private static string Safe(string value) => new(value.Take(512).Select(ch => char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format ? ' ' : ch).ToArray());
}
