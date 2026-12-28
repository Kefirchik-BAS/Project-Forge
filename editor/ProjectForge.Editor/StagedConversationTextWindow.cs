using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated text editing and exact before/after preview for a recognized existing sequence.</summary>
internal sealed class StagedConversationTextWindow:Window
{
    internal StagedConversationTextWindow(StagedConversationTextShape shape,ForgeSceneEntity entity)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptStagesEditTitle");Width=850;Height=690;MinWidth=540;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=160,TextWrapping=TextWrapping.Wrap,MinHeight=44};
            fields.Children.Add(new TextBlock{Text=label,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var near=Input("StagesEditNear",L("ScriptStagesEditNear"),original.Near);
        var outside=Input("StagesEditOutside",L("ScriptStagesEditOutside"),original.Outside);
        var lines=original.Lines.Select((value,i)=>Input("StagesEditLine"+(i+1),EditorLocalization.Format("ScriptStagesLine",i+1),value)).ToArray();
        var revisit=Input("StagesEditRevisit",L("ScriptStagesRevisit"),original.Revisit);
        var preview=new TextBlock{Name="StagesEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="StagesEditChanges",TextWrapping=TextWrapping.Wrap};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("ScriptStagesEditPreviewLabel"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("DialogueExistingChangesLabel"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        var header=new TextBlock{Name="StagesEditIdentity",Text=EditorLocalization.Format("ScriptStagesEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),shape.ProgressKey,shape.Lines.Length,string.Join(" / ",new[]{shape.Key,shape.Button?.ToString("D")}.OfType<string>())),
            TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="StagesEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="StagesEditReset",Content=L("DialogueExistingResetLabel")};
        var cancel=new Button{Name="StagesEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="StagesEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptStagesEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        StagedConversationText Draft()=>new(near.Text??"",outside.Text??"",lines.Select(x=>x.Text??"").ToArray(),revisit.Text??"");
        void Update()
        {
            var draft=Draft();var edits=shape.Changes(draft);
            preview.Text=L("ScriptStagesEditNear")+": "+draft.Near+"\n"+L("ScriptStagesEditOutside")+": "+draft.Outside+
                "\n\n"+string.Join("\n\n",draft.Lines.Select((line,i)=>(i+1)+". "+line))+"\n\n"+L("ScriptStagesRevisit")+": "+draft.Revisit;
            changes.Text=edits.Length==0?L("DialogueExistingNoChanges"):string.Join("\n\n",edits.Select(edit=>"− "+edit.Before+"\n+ "+edit.After));
            apply.IsEnabled=draft.IsValid&&edits.Length>0;
            status.Text=!draft.IsValid?L("ScriptStagesEditInvalid"):edits.Length==0?L("DialogueExistingNoChanges"):EditorLocalization.Format("DialogueExistingCount",edits.Length);
        }
        foreach(var box in lines.Append(near).Append(outside).Append(revisit))box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{near.Text=original.Near;outside.Text=original.Outside;for(int i=0;i<lines.Length;i++)lines[i].Text=original.Lines[i];revisit.Text=original.Revisit;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&shape.Changes(draft).Length>0)Close(draft);else Update();};
        Opened+=(_,_)=>lines[0].Focus();Update();
    }
}
