using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Separate final text is optional and only present for the exact recognized terminal caption.</summary>
internal sealed record MissionHudEditValues(MissionHudRecipeSettings Settings,string? TerminalText);

/// <summary>Isolated editable thresholds and captions for a known mission HUD function.</summary>
internal sealed class MissionHudEditWindow:Window
{
    internal MissionHudEditWindow(MissionHudEditShape shape,HudText target)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("GraphMissionEditTitle");Width=850;Height=690;MinWidth=540;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int max,bool number=false)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=max,TextWrapping=TextWrapping.Wrap,MinHeight=number?32:44,AcceptsReturn=!number};
            fields.Children.Add(new TextBlock{Text=label,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap});fields.Children.Add(box);return box;
        }
        var ready=Input("MissionEditReadyThreshold",shape.ReadyKey+" ≥",original.Threshold.ToString(CultureInfo.InvariantCulture),7,true);
        var progress=shape.TwoKeys?Input("MissionEditProgressThreshold",shape.ProgressKey+" ≥",original.ProgressThreshold.ToString(CultureInfo.InvariantCulture),7,true):null;
        var initial=Input("MissionEditInitial",L(shape.TwoKeys?"GraphMissionTwoInitial":"GraphMissionInitial"),original.InitialText,300);
        var middle=Input("MissionEditProgress",L(shape.TwoKeys?"GraphMissionTwoProgress":"GraphMissionProgress"),original.ProgressText,300);
        var complete=Input("MissionEditReady",L("GraphMissionReady"),original.ReadyText,300);
        var terminal=shape.TerminalText is {} final?Input("MissionEditTerminal",L("GraphMissionEditTerminal"),final,300):null;
        var preview=new TextBlock{Name="MissionEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="MissionEditChanges",TextWrapping=TextWrapping.Wrap};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("GraphMissionEditPreview"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("ScriptBranchEditChanges"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        string label=PortalRepairWindow.Destination.Safe(target.Text)+" · "+target.Id.ToString("D");
        var header=new TextBlock{Name="MissionEditIdentity",Text=EditorLocalization.Format("GraphMissionEditIdentity",label,shape.Function.ToString("D"),shape.ReadyKey,shape.ProgressKey),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="MissionEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="MissionEditReset",Content=L("ScriptBranchEditReset")};var cancel=new Button{Name="MissionEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="MissionEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("GraphMissionEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox? box,int fallback)=>box is null?fallback:int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int number)?number:0;
        MissionHudRecipeSettings Draft()=>original with{Threshold=Read(ready,0),ProgressThreshold=Read(progress,1),InitialText=initial.Text??"",ProgressText=middle.Text??"",ReadyText=complete.Text??""};
        string? FinalText()=>terminal is null?null:terminal.Text??"";
        void Update()
        {
            var draft=Draft();var finalText=FinalText();bool valid=shape.Accepts(draft,finalText);var edits=shape.Changes(draft,finalText);
            preview.Text=shape.TwoKeys?EditorLocalization.Format("GraphMissionTwoPreview",label,draft.CounterKey,draft.Threshold,draft.ReadyText,
                draft.ProgressCounterKey??"",draft.ProgressThreshold,draft.ProgressText,draft.InitialText):
                EditorLocalization.Format("GraphMissionPreview",label,draft.CounterKey,draft.Threshold,draft.InitialText,
                    draft.Threshold==1?L("GraphMissionNoProgress"):EditorLocalization.Format("GraphMissionProgressPreview",draft.Threshold-1,draft.ProgressText),draft.ReadyText);
            if(terminal is not null)preview.Text+="\n\n"+L("GraphMissionEditTerminal")+": "+terminal.Text;
            changes.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before.ToString()+"\n+ "+edit.After.ToString()));
            apply.IsEnabled=valid&&edits.Length>0;
            status.Text=!valid?L("GraphMissionEditInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("ScriptBranchEditCount",edits.Length);
        }
        foreach(var box in new[]{ready,initial,middle,complete})box.TextChanged+=(_,_)=>Update();
        if(progress is not null)progress.TextChanged+=(_,_)=>Update();
        if(terminal is not null)terminal.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{ready.Text=original.Threshold.ToString(CultureInfo.InvariantCulture);if(progress is not null)progress.Text=original.ProgressThreshold.ToString(CultureInfo.InvariantCulture);
            initial.Text=original.InitialText;middle.Text=original.ProgressText;complete.Text=original.ReadyText;if(terminal is not null)terminal.Text=shape.TerminalText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();string? finalText=FinalText();
            if(shape.Accepts(draft,finalText)&&shape.Changes(draft,finalText).Length>0)Close(new MissionHudEditValues(draft,finalText));else Update();};
        Opened+=(_,_)=>ready.Focus();Update();
    }
}
