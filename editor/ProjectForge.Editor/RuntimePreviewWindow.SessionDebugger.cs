using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private const int SessionDisplayLimit=128;
    private readonly WrapPanel _sessionDebugControls=new(){Margin=new Thickness(6,0)};
    private readonly TextBox _sessionDebugFilter=new(){Name="GraphSessionSearch",Width=200,MaxLength=48,Margin=new Thickness(4)};
    private readonly CheckBox _sessionDebugDeclared=new(){Name="GraphSessionDeclared",IsChecked=true,Margin=new Thickness(4)};
    private readonly TextBlock _sessionDebugText=new(){Name="GraphSessionReport",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,4)};
    private Dictionary<string,SceneSessionKeyUsage> _sessionKeyCatalog=new(StringComparer.Ordinal);
    private LogicHistoryEntry? _shownSessionHistory;
    private KeyValuePair<string,int>[]? _shownSessionValues;
    private long _sessionDebugTimestamp;

    /// <summary>Creates a read-only session monitor independently of graph event revisions.</summary>
    private void BuildSessionDebugger(StackPanel content)
    {
        _sessionDebugControls.Children.Add(_sessionDebugFilter);
        _sessionDebugControls.Children.Add(_sessionDebugDeclared);
        content.Children.Add(_sessionDebugControls);
        content.Children.Add(_sessionDebugText);
        _sessionDebugFilter.TextChanged+=(_,_)=>RefreshSessionDebugger(force:true);
        _sessionDebugDeclared.IsCheckedChanged+=(_,_)=>RefreshSessionDebugger(force:true);
        _sessionDebugControls.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _sessionDebugControls.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
    }

    /// <summary>Capture authored scene references once at F5 start; never scan source files while running.</summary>
    internal void EnableSessionKeyCatalog(SceneSessionKeyUsage[] catalog)
    {
        if(_gameMode)return;
        _sessionKeyCatalog=catalog.ToDictionary(u=>u.Key,StringComparer.Ordinal);
        RefreshLogicDebugger(force:true);
    }

    /// <summary>Editing the search field must not dispatch physical gameplay keys.</summary>
    private bool IsSessionDebugInput(KeyEventArgs e)=>_logicDebugPanel.IsVisible&&e.Source is Visual source&&
        (source==_sessionDebugControls||_sessionDebugControls.IsVisualAncestorOf(source));

    /// <summary>Read committed values at most four times per second while running, or immediately on a manual step.</summary>
    private void RefreshSessionDebugger(bool force=false)
    {
        if(_gameMode||!_logicDebugPanel.IsVisible)return;
        var selected=(_logicHistoryPicker.SelectedItem as HistoryChoice)?.Entry;
        force|=!ReferenceEquals(selected,_shownSessionHistory);
        long now=Stopwatch.GetTimestamp();
        // A selected historical snapshot is immutable; only selection/filter changes need to refresh it.
        if(!force&&(selected is not null||_sessionDebugTimestamp!=0&&Stopwatch.GetElapsedTime(_sessionDebugTimestamp,now)<TimeSpan.FromMilliseconds(250)))return;
        _sessionDebugTimestamp=now;
        _sessionDebugFilter.PlaceholderText=EditorLocalization.Get("GraphSessionSearch");
        _sessionDebugDeclared.Content=EditorLocalization.Get("GraphSessionDeclared");
        ToolTip.SetTip(_sessionDebugDeclared,EditorLocalization.Get("GraphSessionDeclaredHelp"));
        var values=selected?.Session??_runtimeService.SessionState.Inspect();
        if(!force&&_shownSessionValues is not null&&values.SequenceEqual(_shownSessionValues))return;
        _shownSessionHistory=selected;_shownSessionValues=values;
        var committed=values.ToDictionary(p=>p.Key,p=>p.Value,StringComparer.Ordinal);
        var authored=_sessionKeyCatalog;
        IEnumerable<string> all=committed.Keys;
        if(_sessionDebugDeclared.IsChecked==true)all=all.Union(authored.Keys,StringComparer.Ordinal);
        string query=(_sessionDebugFilter.Text??"").Trim();
        var matching=all.Where(k=>k.Contains(query,StringComparison.OrdinalIgnoreCase)).OrderBy(k=>k,StringComparer.Ordinal).ToArray();
        var text=new StringBuilder();
        text.Append(EditorLocalization.Get("GraphSessionVariables")).Append(" (").Append(values.Length).AppendLine("):");
        text.AppendLine(selected is null?EditorLocalization.Get("GraphHistoryLive"):EditorLocalization.Format("GraphSessionHistorical",selected.Tick,selected.Revision));
        text.AppendLine(EditorLocalization.Format("GraphSessionMatches",Math.Min(matching.Length,SessionDisplayLimit),matching.Length));
        if(authored.Count!=0)text.AppendLine(EditorLocalization.Get("GraphSessionRefLegend"));
        foreach(var key in matching.Take(SessionDisplayLimit))
        {
            text.Append(key).Append(" = ");
            if(committed.TryGetValue(key,out int value))text.Append(value.ToString(CultureInfo.CurrentCulture));
            else text.Append(EditorLocalization.Get("GraphSessionUnset"));
            if(authored.TryGetValue(key,out var usage))
                text.Append(" · ").Append(EditorLocalization.Format("GraphSessionRefs",usage.GraphReads,usage.GraphWrites,usage.HudReads,usage.BehaviourReads,usage.BehaviourWrites));
            text.AppendLine();
        }
        if(matching.Length>SessionDisplayLimit)text.AppendLine(EditorLocalization.Get("GraphSessionNarrow"));
        string report=text.ToString();
        if(_sessionDebugText.Text!=report)_sessionDebugText.Text=report;
    }
}
