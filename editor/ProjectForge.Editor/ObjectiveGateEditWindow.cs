using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Review the exact original gate and optionally synchronize one matching status caption.</summary>
internal sealed class ObjectiveGateEditWindow:Window
{
    private sealed record PickupChoice(Guid Id,string Label){public override string ToString()=>Label;}
    private sealed record HudChoice(MissionHudEditShape? Shape,string Label){public override string ToString()=>Label;}

    internal ObjectiveGateEditWindow(ObjectiveGateEditShape shape,ForgeSceneManifest scene,MissionHudEditShape[] huds,ForgeSceneManifest[] targets,CollectionObjectiveEditShape? collection=null)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("ScriptObjectiveEditTitle");Width=980;Height=690;MinWidth=650;MinHeight=420;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=TextWrapping.Wrap};
            fields.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        var threshold=Input("ObjectiveEditThreshold",L("ScriptObjectiveEditThreshold"),original.Threshold.ToString(CultureInfo.InvariantCulture),7);
        var hint=Input("ObjectiveEditHint",L("ScriptObjectiveBlockedText"),original.Hint,160);
        var success=Input("ObjectiveEditSuccess",L("ScriptObjectiveEditSuccess"),original.Success,280);
        TextBox? amount=null,prefix=null;ListBox? extras=null;
        if(collection is not null)
        {
            fields.Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveExpandHelp"),TextWrapping=TextWrapping.Wrap});
            amount=Input("ObjectiveEditPickupAmount",L("ScriptCollectionPortalAmount"),collection.Amount.ToString(CultureInfo.InvariantCulture),3);
            prefix=Input("ObjectiveEditPickupPrefix",L("ScriptCollectionPortalPrefix"),collection.Prefix,160);
            fields.Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveExpandItems"),TextWrapping=TextWrapping.Wrap});
            extras=new ListBox{Name="ObjectiveEditPickupExtras",SelectionMode=SelectionMode.Multiple,MaxHeight=130,ItemsSource=collection.Available.Select(id=>new PickupChoice(id,
                PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==id).Name)+" · "+id.ToString("D"))).ToArray()};
            fields.Children.Add(extras);
        }
        var choices=new[]{new HudChoice(null,L("ScriptQuestEditHudNone"))}.Concat(huds.Select(h=>new HudChoice(h,
            PortalRepairWindow.Destination.Safe(SceneHud.Read(scene).Texts.Single(t=>t.Id==h.Target).Text)+" · "+h.Target.ToString("D")))).ToArray();
        var hud=new ComboBox{Name="ObjectiveEditHud",ItemsSource=choices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        TextBox Caption(string name)=>new(){Name=name,MaxLength=300,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=44};
        var initial=Caption("ObjectiveEditHudInitial");var progress=Caption("ObjectiveEditHudProgress");var ready=Caption("ObjectiveEditHudReady");
        var captions=new StackPanel{Spacing=5,IsVisible=false,Children={new TextBlock{Text=L("GraphMissionInitial")},initial,new TextBlock{Text=L("GraphMissionProgress")},progress,new TextBlock{Text=L("GraphMissionReady")},ready}};
        fields.Children.Add(new TextBlock{Text=L("ScriptObjectiveEditHudHelp"),TextWrapping=TextWrapping.Wrap});
        if(huds.Length>0){fields.Children.Add(hud);fields.Children.Add(captions);}
        var preview=new TextBlock{Name="ObjectiveEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="ObjectiveEditChanges",TextWrapping=TextWrapping.Wrap};
        var stock=new TextBox{Name="ObjectivePreviewValue",Text="0",MaxLength=11};
        var simulated=new TextBlock{Name="ObjectivePreviewResult",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=shape.Key},stock,simulated}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"ObjectiveEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptBranchEditChanges"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        var entity=scene.Entities.Single(e=>e.Id==shape.Trigger);
        string outcome=shape.Action==ObjectiveGateAction.Win?L("ScriptObjectiveWin"):L("ScriptObjectiveTransition")+" · "+PortalRepairWindow.Destination.Safe(targets.Single(s=>s.SceneId==shape.Destination).Name)+" · "+shape.Destination!.Value.ToString("D");
        var header=new TextBlock{Text=EditorLocalization.Format("ScriptObjectiveEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),entity.Id.ToString("D"),shape.Key,outcome),TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="ObjectiveEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="ObjectiveEditReset",Content=L("ScriptTimedEditResetLabel")};var cancel=new Button{Name="ObjectiveEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="ObjectiveEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={reset,cancel,apply}};foreach(var b in new[]{reset,cancel,apply})b.Margin=new Thickness(0,0,8,4);
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,new TextBlock{Text=L("ScriptObjectiveEditHelp"),TextWrapping=TextWrapping.Wrap}}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=5,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        MissionHudEditShape? Selected()=>(hud.SelectedItem as HudChoice)?.Shape;
        ObjectiveGateEditValues Draft()=>new(int.TryParse(threshold.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:0,hint.Text??"",success.Text??"",
            Selected() is {} selected?new(selected.Entry,initial.Text??"",progress.Text??"",ready.Text??""):null,
            collection is null?null:new CollectionObjectiveEditValues(collection.Entities,extras?.SelectedItems?.OfType<PickupChoice>().Select(p=>p.Id).Order().ToArray()??[],
                int.TryParse(amount?.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int award)?award:0,prefix?.Text??""));
        bool Valid(ObjectiveGateEditValues value)=>value.IsValid&&(collection is null||collection.Accepts(value))&&(value.Hud is null||Selected() is {} selected&&selected.Accepts(value.Hud.Apply(selected,value.Threshold)));
        void Update()
        {
            var value=Draft();bool valid=Valid(value);int count=shape.ChangedCount(value);
            simulated.Text=!valid?L("ScriptObjectiveEditInvalid"):
                !int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int current)?L("RecipePreviewValueInvalid"):
                current>=value.Threshold?value.Success+"\n"+outcome+"\n"+EditorLocalization.Format("RecipeQuestValue",shape.Key,current,current):
                shape.FailurePrefix(value)+current.ToString(CultureInfo.CurrentCulture);
            string text=EditorLocalization.Format("ScriptObjectiveEditPreview",shape.Key,value.Threshold,outcome,shape.FailurePrefix(value)+L("ScriptCompositeEditActual"),value.Success);
            var diff=new List<string>();
            if(value.Threshold!=original.Threshold)diff.Add(original.Threshold+" → "+value.Threshold);
            if(value.Hint!=original.Hint)diff.Add("− "+original.Hint+"\n+ "+value.Hint);
            if(value.Success!=original.Success)diff.Add("− "+original.Success+"\n+ "+value.Success);
            if(value.Hud is {} edit&&Selected() is {} selected)
            {
                var desired=edit.Apply(selected,value.Threshold);var patch=selected.Changes(desired);count+=patch.Length;
                text+="\n\n"+EditorLocalization.Format("ScriptObjectiveEditHudPreview",(hud.SelectedItem as HudChoice)?.Label??"",value.Threshold,desired.InitialText,desired.ProgressText,desired.ReadyText);
                diff.AddRange(patch.Select(p=>"− "+p.Before.ToString()+"\n+ "+p.After.ToString()));
            }
            if(collection is not null&&value.Collection is {} group)
            {
                if(group.Amount!=collection.Amount||group.Prefix!=collection.Prefix||group.Added.Length>0){count++;diff.Add(L("GraphCollectionObjectiveExpandItems"));}
                text+="\n\n"+EditorLocalization.Format("GraphCollectionObjectiveExpandPreview",collection.Entities.Length,group.Added.Length,collection.Amount,group.Amount,collection.MaximumRequired(group.Amount,group.Added.Length))+
                    "\n"+string.Join("\n",collection.Entities.Concat(group.Added).Select(id=>PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==id).Name)+" · "+id.ToString("D")));
            }
            preview.Text=valid?text:collection is not null?L("GraphCollectionObjectiveExpandInvalid")+"\n\n"+text:L("ScriptObjectiveEditInvalid");changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;status.Text=!valid?L(collection is not null?"GraphCollectionObjectiveExpandInvalid":"ScriptObjectiveEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        stock.TextChanged+=(_,_)=>Update();
        foreach(var box in new[]{threshold,hint,success,initial,progress,ready})box.TextChanged+=(_,_)=>Update();
        hud.SelectionChanged+=(_,_)=>{var selected=Selected();captions.IsVisible=selected is not null;if(selected is not null){var before=selected.Initial;initial.Text=before.InitialText;progress.Text=before.ProgressText;ready.Text=before.ReadyText;}Update();};
        if(amount is not null)amount.TextChanged+=(_,_)=>Update();if(prefix is not null)prefix.TextChanged+=(_,_)=>Update();if(extras is not null)extras.SelectionChanged+=(_,_)=>Update();
        var fixedHud=collection?.Hud;
        if(fixedHud is not null){hud.SelectedItem=choices.Single(c=>c.Shape?.Entry==fixedHud.Entry);hud.IsEnabled=false;}
        reset.Click+=(_,_)=>{hud.SelectedIndex=fixedHud is null?0:1;if(amount is not null)amount.Text=collection!.Amount.ToString(CultureInfo.InvariantCulture);if(prefix is not null)prefix.Text=collection!.Prefix;extras?.SelectedItems?.Clear();if(fixedHud is not null){initial.Text=fixedHud.Initial.InitialText;progress.Text=fixedHud.Initial.ProgressText;ready.Text=fixedHud.Initial.ReadyText;}threshold.Text=original.Threshold.ToString(CultureInfo.InvariantCulture);hint.Text=original.Hint;success.Text=original.Success;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(Valid(Draft())&&apply.IsEnabled)Close(Draft());else Update();};Opened+=(_,_)=>threshold.Focus();Update();
    }
}
