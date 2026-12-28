using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated duration/feedback draft for a recognized existing countdown.</summary>
internal sealed class TimedActivationEditWindow:Window
{
    internal TimedActivationEditWindow(TimedActivationEditShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptTimedEditTitle");Width=800;Height=570;MinWidth=500;MinHeight=390;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit,bool wrap)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=wrap?54:34};
            fields.Children.Add(new TextBlock{Text=label,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var seconds=Input("TimedEditSeconds",L("ScriptTimedSeconds"),original.Seconds.ToString(CultureInfo.InvariantCulture),3,false);
        var start=Input("TimedEditStart",L("ScriptTimedStart"),original.StartText,160,true);
        var end=Input("TimedEditEnd",L("ScriptTimedEnd"),original.EndText,160,true);
        var preview=new TextBlock{Name="TimedEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="TimedEditChanges",TextWrapping=TextWrapping.Wrap};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("ScriptTimedEditPreviewLabel"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        var header=new TextBlock{Name="TimedEditIdentity",Text=EditorLocalization.Format("ScriptTimedEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),shape.RemainingKey,string.Join(" / ",new[]{shape.Key,shape.Button?.ToString("D")}.OfType<string>())),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TimedEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="TimedEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="TimedEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="TimedEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptTimedEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        TimedActivationEditValues Draft()=>new(int.TryParse(seconds.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int duration)?duration:0,start.Text??"",end.Text??"");
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);
            preview.Text=EditorLocalization.Format("ScriptTimedEditPreview",draft.Seconds,draft.StartText,draft.EndText);
            var diff=new List<string>();
            if(draft.Seconds!=original.Seconds)diff.Add(L("ScriptTimedSeconds")+": "+original.Seconds+" → "+draft.Seconds);
            if(draft.StartText!=original.StartText)diff.Add("− "+original.StartText+"\n+ "+draft.StartText);
            if(draft.EndText!=original.EndText)diff.Add("− "+original.EndText+"\n+ "+draft.EndText);
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=draft.IsValid&&count>0;
            status.Text=!draft.IsValid?L("ScriptTimedEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        foreach(var box in new[]{seconds,start,end})box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{seconds.Text=original.Seconds.ToString(CultureInfo.InvariantCulture);start.Text=original.StartText;end.Text=original.EndText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.ChangedCount(draft)>0)Close(draft);else Update();};
        Opened+=(_,_)=>seconds.Focus();Update();
    }
}
