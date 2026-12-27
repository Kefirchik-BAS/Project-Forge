using System.Diagnostics;
using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly WrapPanel _exchangeControls=new(){Margin=new Thickness(6,0)};
    private readonly CheckBox _exchangeRecord=new(){Name="GraphCSharpExchangeRecord",Margin=new Thickness(4)};
    private readonly TextBox _exchangeSearch=new(){Name="GraphCSharpExchangeSearch",Width=210,MaxLength=80,Margin=new Thickness(4)};
    private readonly Button _exchangeClear=new(){Name="GraphCSharpExchangeClear",Margin=new Thickness(4)};
    private readonly TextBlock _exchangeReport=new(){Name="GraphCSharpExchangeReport",Foreground=Brushes.White,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(10,4)};
    private long _exchangeShownRevision=-1,_exchangeTimestamp;
    private bool _exchangeClosed;

    /// <summary>Build a read-only live exchange log alongside the graph debugger.</summary>
    private void BuildCSharpExchangeDebugger(StackPanel content)
    {
        _exchangeControls.Children.Add(_exchangeRecord);
        _exchangeControls.Children.Add(_exchangeSearch);
        _exchangeControls.Children.Add(_exchangeClear);
        content.Children.Add(_exchangeControls);
        content.Children.Add(_exchangeReport);
        _exchangeRecord.IsCheckedChanged+=(_,_)=>{
            if(_exchangeClosed||_gameMode||!_logicDebugPanel.IsVisible)return;
            _runtimeService.SetCSharpExchangeEnabled(_exchangeRecord.IsChecked==true);
            RefreshCSharpExchangeDebugger(true);
        };
        _exchangeSearch.TextChanged+=(_,_)=>RefreshCSharpExchangeDebugger(true);
        _exchangeClear.Click+=(_,_)=>{
            if(_exchangeClosed||_gameMode||!_logicDebugPanel.IsVisible)return;
            _runtimeService.ClearCSharpExchange();
            RefreshCSharpExchangeDebugger(true);
        };
        _exchangeControls.GotFocus+=(_,_)=>_runtimeService.SetPreviewFocus(false);
        _exchangeControls.LostFocus+=(_,_)=>_runtimeService.SetPreviewFocus(IsActive);
    }

    /// <summary>Prevent debugger search keys from entering physical gameplay input.</summary>
    private bool IsCSharpExchangeInput(KeyEventArgs e)=>_logicDebugPanel.IsVisible&&e.Source is Visual source&&
        (source==_exchangeControls||_exchangeControls.IsVisualAncestorOf(source));

    /// <summary>Read the live observation stream independently of graph history and throttle to four Hz.</summary>
    private void RefreshCSharpExchangeDebugger(bool force=false)
    {
        if(_exchangeClosed||_gameMode||!_logicDebugPanel.IsVisible)return;
        long revision=_runtimeService.CSharpExchangeRevision,now=Stopwatch.GetTimestamp();
        if(!force&&(_exchangeShownRevision==revision||_exchangeTimestamp!=0&&Stopwatch.GetElapsedTime(_exchangeTimestamp,now)<TimeSpan.FromMilliseconds(250)))return;
        _exchangeShownRevision=revision;_exchangeTimestamp=now;
        _exchangeRecord.Content=EditorLocalization.Get("GraphCSharpExchangeRecord");
        _exchangeRecord.IsEnabled=_runtimeService.BehaviourCount!=0;
        _exchangeSearch.PlaceholderText=EditorLocalization.Get("GraphCSharpExchangeSearch");
        _exchangeClear.Content=EditorLocalization.Get("GraphCSharpExchangeClear");
        var rows=_runtimeService.InspectCSharpExchange();
        _exchangeClear.IsEnabled=rows.Length!=0;
        string query=(_exchangeSearch.Text??"").Trim();
        var matching=rows.Where(r=>r.Endpoint.Contains(query,StringComparison.OrdinalIgnoreCase)||
            r.Entity.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        var text=new StringBuilder();
        text.Append(EditorLocalization.Get("GraphCSharpExchangeTitle")).Append(" · ")
            .AppendLine(EditorLocalization.Get(_runtimeService.CSharpExchangeEnabled?"GraphCSharpExchangeLive":"GraphCSharpExchangeFrozen"));
        text.AppendLine(EditorLocalization.Format("GraphSessionMatches",matching.Length,rows.Length));
        if(_runtimeService.CSharpExchangeDropped!=0)
            text.AppendLine(EditorLocalization.Format("GraphCSharpExchangeOmitted",_runtimeService.CSharpExchangeDropped));
        foreach(var row in matching.Reverse())
        {
            text.Append('#').Append(row.Sequence).Append(" · ").Append(EditorLocalization.Format("GraphCSharpExchangeTick",row.Tick)).Append(" · ")
                .Append(row.Direction==GraphIntEndpointDirection.Command?"Graph → C#":"C# → Graph").Append(" · ")
                .Append(EditorLocalization.Get("GraphCSharpExchange"+row.Phase)).Append(" · ")
                .Append(row.Endpoint).Append(" = ").Append(row.Value.ToString(CultureInfo.CurrentCulture)).Append(" · ").AppendLine(row.Entity.ToString("D"));
        }
        string report=text.ToString();
        if(_exchangeReport.Text!=report)_exchangeReport.Text=report;
    }
}
