using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private const int PageSteps=8;
    private readonly Expander _liveSteps=new() { Name="StudioLiveSteps", IsExpanded=false,
        HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch };
    private readonly TextBlock _stepPage=new() { VerticalAlignment=VerticalAlignment.Center };
    private readonly Button _backSteps=new() { Content="‹" }, _forwardSteps=new() { Content="›" };
    private readonly TextBlock[] _stepLabels=new TextBlock[PageSteps];
    private LogicDebugSnapshot? _stepEvent;
    private int _stepStart;

    /// <summary>Reuse a bounded page of controls even when a timer fires every frame.</summary>
    private void BuildLiveSteps(StackPanel events)
    {
        _liveSteps.Header=EditorLocalization.Get("StudioLiveSteps");
        var rows=new StackPanel { Spacing=3 };
        rows.Children.Add(new StackPanel { Orientation=Orientation.Horizontal,Spacing=6,
            Children={_backSteps,_stepPage,_forwardSteps} });
        ToolTip.SetTip(_backSteps,EditorLocalization.Get("StudioEarlierSteps"));
        ToolTip.SetTip(_forwardSteps,EditorLocalization.Get("StudioLaterSteps"));
        _backSteps.Click+=(_,_)=>{ _stepStart=Math.Max(0,_stepStart-PageSteps); PaintLiveSteps(); };
        _forwardSteps.Click+=(_,_)=>{ _stepStart+=PageSteps; PaintLiveSteps(); };
        for(int i=0;i<PageSteps;i++)
        {
            _stepLabels[i]=new TextBlock { TextWrapping=TextWrapping.Wrap,Padding=new Thickness(6,3),FontSize=12 };
            rows.Children.Add(_stepLabels[i]);
        }
        _liveSteps.Content=rows;
        _liveSteps.Expanded+=(_,_)=>PaintLiveSteps();
        events.Children.Add(_liveSteps);
    }

    /// <summary>Follow the debugger's existing live, pinned or historical event selection.</summary>
    private void UpdateLiveSteps(LogicDebugSnapshot? snapshot)
    {
        if(_stepEvent?.EventType!=snapshot?.EventType || _stepEvent?.EntityId!=snapshot?.EntityId) _stepStart=0;
        _stepEvent=snapshot;
        _liveSteps.IsVisible=snapshot?.Trace.Length>0;
        if(_liveSteps.IsExpanded) PaintLiveSteps();
    }

    /// <summary>Match by occurrence and UUID, never substitute end-of-event state for missing observations.</summary>
    private void PaintLiveSteps()
    {
        if(_stepEvent is not { } snapshot || snapshot.Trace.Length==0)return;
        int length=snapshot.Trace.Length;
        if(_stepStart>=length)_stepStart=0;
        int end=Math.Min(length,_stepStart+PageSteps);
        _stepPage.Text=$"{_stepStart+1}–{end} / {length}";
        _backSteps.IsEnabled=_stepStart>0;
        _forwardSteps.IsEnabled=end<length;
        for(int i=0;i<PageSteps;i++)
        {
            var line=_stepLabels[i];
            int index=_stepStart+i;
            line.IsVisible=index<end;
            if(index>=end)continue;
            var node=snapshot.Trace[index];
            string text=$"{index+1}   {GraphEditorWindow.NodeLabel(node.Type)}";
            IBrush tone=Brushes.LightSteelBlue;
            foreach(var value in snapshot.NodeValues)
            {
                if(value.Step!=index+1||value.NodeId!=node.Id)continue;
                text+=$"   {value.Subject}  {value.Before} → {value.After}";
                if(value.Condition is bool pass)
                {
                    text+="   "+EditorLocalization.Get(pass?"RuleThen":"RuleElse");
                    tone=pass?Brushes.MediumAquamarine:Brushes.Salmon;
                }
            }
            if(line.Text!=text)line.Text=text;
            line.Foreground=tone;
            if(!Equals(line.Tag,node.Id))
            {
                line.Tag=node.Id;
                ToolTip.SetTip(line,node.Id.ToString("D"));
            }
        }
    }
}
