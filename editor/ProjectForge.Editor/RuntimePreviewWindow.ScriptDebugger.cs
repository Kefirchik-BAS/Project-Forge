using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ProjectForge.ManagedRuntime;
using System.Text;
using System.Diagnostics;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _scriptDebugButton = new() { IsVisible = false, Margin = new Thickness(3), Padding = new Thickness(10, 5) };
    private readonly TextBlock _scriptDebugText = new()
    {
        TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(10, 5)
    };
    private readonly ScrollViewer _scriptDebugPanel = new()
    {
        IsVisible = false, MaxHeight = 165, VerticalScrollBarVisibility = ScrollBarVisibility.Auto
    };
    private readonly Queue<BehaviourDiagnostic> _scriptErrors = new();
    private const int ScriptHistoryLimit = 12, ScriptDisplayLimit = 32;
    private long _scriptRevision = -1, _drainedScriptRevision = -1, _routeInspectionTimestamp;
    private bool _scriptHasRoutes;

    /// <summary>Read-only developer console for F5; standalone game never exposes the controls.</summary>
    private void BuildScriptDebugger(WrapPanel controls, StackPanel footer)
    {
        controls.Children.Add(_scriptDebugButton);
        _scriptDebugPanel.Content = new Border
        {
            Background = new SolidColorBrush(Color.Parse("#303B4D")), Child = _scriptDebugText
        };
        footer.Children.Add(_scriptDebugPanel);
        _scriptDebugButton.Click += (_, _) => ToggleScriptDebugger();
    }

    /// <summary>Toggle the C# inspector without advancing or changing the world.</summary>
    private void ToggleScriptDebugger()
    {
        if (_gameMode || !_scriptDebugButton.IsVisible) return;
        _scriptDebugPanel.IsVisible = !_scriptDebugPanel.IsVisible;
        RefreshScriptDebugger(force: true);
    }

    /// <summary>Retain errors while hidden; visible route details poll at 4 Hz, with immediate updates on manual steps.</summary>
    private void RefreshScriptDebugger(bool force = false,bool routeRefresh = false)
    {
        if (_gameMode) { _scriptDebugButton.IsVisible = _scriptDebugPanel.IsVisible = false; return; }
        long revision = _runtimeService.BehaviourRevision;
        if (_drainedScriptRevision != revision || force)
        {
            var diagnostics = _runtimeService.DrainBehaviourDiagnostics();
            RecordScriptTimeline(diagnostics);
            foreach (var diagnostic in diagnostics)
            {
                if (_scriptErrors.Count == ScriptHistoryLimit) _scriptErrors.Dequeue();
                _scriptErrors.Enqueue(diagnostic);
            }
            _drainedScriptRevision = revision;
        }
        _scriptDebugButton.IsVisible = _runtimeService.BehaviourCount != 0 || _scriptErrors.Count != 0;
        if (!_scriptDebugButton.IsVisible) { _scriptDebugPanel.IsVisible = false; return; }
        _scriptDebugButton.Content = EditorLocalization.Get(_scriptDebugPanel.IsVisible ? "ScriptDebugHide" : "ScriptDebugShow");
        if (!_scriptDebugPanel.IsVisible) return;
        long now=Stopwatch.GetTimestamp();
        if(!force&&_scriptRevision==revision&&(!_scriptHasRoutes||
            (!routeRefresh&&Stopwatch.GetElapsedTime(_routeInspectionTimestamp,now)<TimeSpan.FromMilliseconds(250))))return;
        _routeInspectionTimestamp=now;
        _scriptRevision = revision;
        var bindings = _runtimeService.InspectBehaviours();
        _scriptHasRoutes=bindings.Any(binding=>binding.Route.HasValue);
        var text = new StringBuilder().AppendLine(EditorLocalization.Format("ScriptDebugCount", bindings.Length,
            bindings.Count(binding => binding.Faulted)));
        // Prioritize quarantined scripts if a large scene exceeds the visible list.
        foreach (var binding in bindings.OrderByDescending(item => item.Faulted).Take(ScriptDisplayLimit))
        {
            string key = binding.Faulted ? "ScriptDebugFaulted" : !binding.Enabled ? "ScriptDebugDisabled" :
                binding.Started ? "ScriptDebugRunning" : "ScriptDebugWaiting";
            text.Append(binding.Type).Append(" · ").Append(binding.Entity.Value.ToString("D")).Append(" · ")
                .AppendLine(EditorLocalization.Get(key));
            if(binding.Route is { } route)AppendRouteInspection(text,route);
        }
        if (bindings.Length > ScriptDisplayLimit)
            text.AppendLine(EditorLocalization.Format("ScriptDebugMore", bindings.Length - ScriptDisplayLimit));

        if (_scriptErrors.Count == 0) text.AppendLine(EditorLocalization.Get("ScriptDebugNoErrors"));
        else
        {
            text.AppendLine(EditorLocalization.Format("ScriptDebugRecent", _scriptErrors.Count));
            foreach (var error in _scriptErrors.Reverse())
                text.Append(error.Type).Append('.').Append(error.Callback).Append(" · ").AppendLine(error.Entity.Value.ToString("D"))
                    .AppendLine(error.Message).AppendLine(error.CorrelationId.ToString("D")).AppendLine(error.StackTrace);
        }
        string report=text.ToString();
        if(_scriptDebugText.Text!=report)_scriptDebugText.Text=report;
    }

    /// <summary>Localize exact runtime state and completed search result; display only observed waypoint counts.</summary>
    private static void AppendRouteInspection(StringBuilder text,in TileRouteTravelSnapshot route)
    {
        string state=EditorLocalization.Get(route.State switch
        {
            TileRouteTravelState.Moving=>"ScriptRouteMoving",
            TileRouteTravelState.Arrived=>"ScriptRouteArrived",
            TileRouteTravelState.NoRoute=>"ScriptRouteNoRoute",
            TileRouteTravelState.Interrupted=>"ScriptRouteInterrupted",
            _=>"ScriptDebugWaiting"
        });
        text.Append("  ").AppendLine(state);
        if(route.State==TileRouteTravelState.NoRoute)
        {
            string reason=EditorLocalization.Get(route.PathStatus switch
            {
                TileNavigationStatus.BlockedStart=>"ScriptRouteBlockedStart",
                TileNavigationStatus.BlockedGoal=>"ScriptRouteBlockedGoal",
                TileNavigationStatus.Unreachable=>"ScriptRouteUnreachable",
                TileNavigationStatus.OutsideBounds=>"ScriptRouteOutside",
                _=>"ScriptRouteUnavailable"
            });
            text.Append("  ").AppendLine(reason);
        }
        else if(route.Count>0)
        {
            text.Append("  ").AppendLine(EditorLocalization.Format("ScriptRouteProgress",route.Reached,route.Count,
                EditorLocalization.Get(route.Returning?"ScriptRouteReturning":"ScriptRouteOutbound")));
            if(route.NextCell is { } cell)
                text.Append("  ").AppendLine(EditorLocalization.Format("ScriptRouteNext",cell.X,cell.Y));
        }
    }

    // Testable view state, without traversing an unrealized ScrollViewer or exposing the runtime.
    internal string? ScriptInspection => _scriptDebugPanel.IsVisible ? _scriptDebugText.Text : null;
}
