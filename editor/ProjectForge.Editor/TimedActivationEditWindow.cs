using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated duration/feedback draft for a recognized existing countdown.</summary>
internal sealed class TimedActivationEditWindow:Window
{
    internal TimedActivationEditWindow(TimedActivationEditShape shape,ForgeSceneEntity entity,ForgeSceneManifest scene,TimedPuzzleEditLink? link)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptTimedEditTitle");Width=960;Height=link is null?600:710;MinWidth=650;MinHeight=390;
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
        var before=link?.Initial;
        var key=new ComboBox{Name="TimedPuzzleEditKey",ItemsSource=link?.FreeKeys??[],SelectedItem=before?.Key,HorizontalAlignment=HorizontalAlignment.Stretch};
        var hudChoices=SceneHud.Read(scene).Buttons.Where(b=>link?.FreeButtons.Contains(b.Id)==true).Select(b=>new ComboBoxItem{Tag=b.Id,Content=PortalRepairWindow.Destination.Safe(b.Text)+" · "+b.Id.ToString("D")}).ToArray();
        var button=new ComboBox{Name="TimedPuzzleEditButton",ItemsSource=hudChoices,SelectedItem=hudChoices.SingleOrDefault(b=>b.Tag is Guid id&&id==before?.Button),HorizontalAlignment=HorizontalAlignment.Stretch};
        if(link?.KeyNode.HasValue==true){fields.Children.Add(new TextBlock{Text=L("GraphConsumableKey")});fields.Children.Add(key);}
        if(link?.ButtonNode.HasValue==true){fields.Children.Add(new TextBlock{Text=L("GraphConsumableButton")});fields.Children.Add(button);}
        var hint=link is null?null:Input("TimedPuzzleEditHint",L("ScriptObjectiveBlockedText"),before!.Hint,160,true);
        var success=link is null?null:Input("TimedPuzzleEditSuccess",L("ScriptObjectiveEditSuccess"),before!.Success,280,true);
        var preview=new TextBlock{Name="TimedEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="TimedEditChanges",TextWrapping=TextWrapping.Wrap};
        int remaining=0;bool finished=false;
        var begin=new Button{Name="TimedPreviewStart",Content=L("RecipeTimedStart")};
        var tick=new Button{Name="TimedPreviewTick",Content=L("RecipeTimedTick")};
        var clear=new Button{Name="TimedPreviewReset",Content=L("RecipeTimedReset")};
        var bar=new ProgressBar{Name="TimedPreviewBar",Minimum=0,Maximum=1,Height=16};
        var simulated=new TextBlock{Name="TimedPreviewResult",TextWrapping=TextWrapping.Wrap};
        var linkedState=new TextBlock{Name="TimedPreviewGate",TextWrapping=TextWrapping.Wrap,IsVisible=link is not null};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={begin,tick,clear}},bar,simulated,linkedState}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"TimedEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var header=new TextBlock{Name="TimedEditIdentity",Text=EditorLocalization.Format("ScriptTimedEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),shape.RemainingKey,string.Join(" / ",new[]{shape.Key,shape.Button?.ToString("D")}.OfType<string>())),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TimedEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="TimedEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="TimedEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="TimedEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptTimedEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        TimedActivationEditValues Draft()=>new(int.TryParse(seconds.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int duration)?duration:0,start.Text??"",end.Text??"",link is null?null:new TimedPuzzleFeedback(link.KeyNode.HasValue?key.SelectedItem as string:null,link.ButtonNode.HasValue&&(button.SelectedItem as ComboBoxItem)?.Tag is Guid id?id:null,hint?.Text??"",success?.Text??""));
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);bool valid=draft.IsValid&&(link is null||draft.Puzzle is {} value&&link.Accepts(value));
            begin.IsEnabled=valid&&remaining==0;tick.IsEnabled=valid&&remaining>0;
            bar.Maximum=Math.Max(1,Math.Max(draft.Seconds,remaining));bar.Value=remaining;
            simulated.Text=!valid?L("ScriptTimedEditInvalid"):EditorLocalization.Format("RecipeTimedRemaining",remaining)+"\n"+
                (remaining>0?draft.StartText:finished?draft.EndText:L("RecipeTimedIdle"));
            linkedState.Text=link is null||draft.Puzzle is not {} p?"":remaining>0?p.Success+"\n"+(link.Gate.Destination?.ToString("D")??L("GraphSwitchPuzzleWin")):
                link.Gate.FailurePrefix(new(1,p.Hint,p.Success))+"0";
            preview.Text=EditorLocalization.Format("ScriptTimedEditPreview",draft.Seconds,draft.StartText,draft.EndText);
            var diff=new List<string>();
            if(draft.Seconds!=original.Seconds)diff.Add(L("ScriptTimedSeconds")+": "+original.Seconds+" → "+draft.Seconds);
            if(draft.StartText!=original.StartText)diff.Add("− "+original.StartText+"\n+ "+draft.StartText);
            if(draft.EndText!=original.EndText)diff.Add("− "+original.EndText+"\n+ "+draft.EndText);
            if(link is not null&&draft.Puzzle is {} feedback)
            {
                preview.Text+="\n\n"+EditorLocalization.Format("GraphTimedPuzzleEditLinked",link.Lamp.ToString("D"),link.Gate.Trigger.ToString("D"),link.Gate.Destination?.ToString("D")??L("GraphSwitchPuzzleWin"),
                    feedback.Key??"—",feedback.Button?.ToString("D")??"—",link.Gate.FailurePrefix(new(1,feedback.Hint,feedback.Success)),feedback.Success);
                if(feedback!=before){count++;diff.Add(L("GraphTimedPuzzleEditLinkedChanged"));}
            }
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;
            status.Text=!valid?L("ScriptTimedEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        begin.Click+=(_,_)=>{if(begin.IsEnabled){remaining=Draft().Seconds;finished=false;}Update();};
        tick.Click+=(_,_)=>{if(tick.IsEnabled){remaining--;finished=remaining==0;}Update();};
        clear.Click+=(_,_)=>{remaining=0;finished=false;Update();};
        foreach(var box in new[]{seconds,start,end})box.TextChanged+=(_,_)=>Update();
        key.SelectionChanged+=(_,_)=>Update();button.SelectionChanged+=(_,_)=>Update();
        if(hint is not null)hint.TextChanged+=(_,_)=>Update();if(success is not null)success.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{seconds.Text=original.Seconds.ToString(CultureInfo.InvariantCulture);start.Text=original.StartText;end.Text=original.EndText;if(before is not null){key.SelectedItem=before.Key;button.SelectedItem=hudChoices.SingleOrDefault(b=>b.Tag is Guid id&&id==before.Button);if(hint is not null)hint.Text=before.Hint;if(success is not null)success.Text=before.Success;}Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(apply.IsEnabled)Close(draft);else Update();};
        Opened+=(_,_)=>seconds.Focus();Update();
    }
}
