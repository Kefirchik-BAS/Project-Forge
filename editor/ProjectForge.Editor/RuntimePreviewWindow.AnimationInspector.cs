using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using System.Diagnostics;
using System.Text;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _animationDebugButton = new() { Name="AnimationInspectButton", IsVisible=false, Margin=new Thickness(3), Padding=new Thickness(10,5) };
    private readonly TextBlock _animationDebugText = new() { Name="AnimationInspectText", Foreground=Brushes.White, TextWrapping=TextWrapping.Wrap, Margin=new Thickness(10,5) };
    private readonly ScrollViewer _animationDebugPanel = new() { Name="AnimationInspectPanel", IsVisible=false, MaxHeight=165, VerticalScrollBarVisibility=ScrollBarVisibility.Auto };
    private long _animationInspectionTimestamp;
    private const int AnimationDisplayLimit=32;

    /// <summary>Build a read-only F5 animation panel. Exported games do not expose it.</summary>
    private void BuildAnimationInspector(WrapPanel controls,StackPanel footer)
    {
        controls.Children.Add(_animationDebugButton);
        _animationDebugPanel.Content=new Border { Background=new SolidColorBrush(Color.Parse("#303B4D")),Child=_animationDebugText };
        footer.Children.Add(_animationDebugPanel);
        _animationDebugButton.Click+=(_,_)=>
        {
            if(_gameMode || !_animationDebugButton.IsVisible)return;
            _animationDebugPanel.IsVisible=!_animationDebugPanel.IsVisible;
            RefreshAnimationInspector(force:true);
        };
    }

    /// <summary>Poll visible running diagnostics at most four times per second; a paused manual step refreshes immediately.</summary>
    private void RefreshAnimationInspector(bool force=false)
    {
        if(_gameMode)
        {
            _animationDebugButton.IsVisible=_animationDebugPanel.IsVisible=false;
            return;
        }
        int count=_runtimeService.AnimationInspectionCount;
        _animationDebugButton.IsVisible=count>0;
        if(count==0)
        {
            _animationDebugPanel.IsVisible=false;
            _animationDebugText.Text="";
            return;
        }
        _animationDebugButton.Content=EditorLocalization.Get(_animationDebugPanel.IsVisible?"AnimationInspectHide":"AnimationInspectShow");
        if(!_animationDebugPanel.IsVisible)return;
        long now=Stopwatch.GetTimestamp();
        if(!force && _animationInspectionTimestamp!=0 && Stopwatch.GetElapsedTime(_animationInspectionTimestamp,now)<TimeSpan.FromMilliseconds(250))return;
        _animationInspectionTimestamp=now;
        var rows=_runtimeService.InspectAnimationStates(AnimationDisplayLimit);
        var text=new StringBuilder().AppendLine(EditorLocalization.Format("AnimationInspectCount",count));
        foreach(var row in rows)
        {
            var sample=row.Sample;
            string status=EditorLocalization.Get(sample.Finished?"AnimationInspectFinished":sample.Paused?"AnimationInspectPaused":"AnimationInspectActive");
            text.AppendLine(EditorLocalization.Format("AnimationInspectRow",
                row.EntityName+" ["+row.EntityId.ToString("N")[..8]+"]",row.ClipName,
                sample.FrameNumber,sample.FrameCount,sample.SequenceNumber,sample.SequenceLength,sample.ProgressPercent,status));
        }
        if(count>rows.Length)text.AppendLine(EditorLocalization.Format("AnimationInspectMore",count-rows.Length));
        string report=text.ToString();
        if(_animationDebugText.Text!=report)_animationDebugText.Text=report;
    }

    /// <summary>Testable visible text; hidden diagnostics do not expose a stale report.</summary>
    internal string? AnimationInspection => _animationDebugPanel.IsVisible?_animationDebugText.Text:null;
}
