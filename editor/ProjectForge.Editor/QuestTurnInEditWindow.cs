using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated editable stock cost, existing reward and success message; mode and references are immutable.</summary>
internal sealed class QuestTurnInEditWindow:Window
{
    private sealed record HudChoice(MissionHudEditShape? Shape,string Label){public override string ToString()=>Label;}

    internal QuestTurnInEditWindow(QuestTurnInEditShape shape,ForgeSceneEntity entity,ForgeSceneManifest[] targets,
        MissionHudEditShape[]? linkedHuds=null,ForgeSceneManifest? scene=null,CollectionDeliveryEditShape? composition=null)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L(composition is not null?"ScriptCollectionDeliveryEditButton":shape.Repeatable?"ScriptExchangeEditTitle":"ScriptQuestEditTitle");Width=1000;Height=720;MinWidth=660;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var original=shape.Initial;var fields=new StackPanel{Spacing=8};
        TextBox Input(string name,string label,string value,int limit,bool wrap)
        {
            var box=new TextBox{Name=name,Text=value,MaxLength=limit,TextWrapping=wrap?TextWrapping.Wrap:TextWrapping.NoWrap,MinHeight=wrap?54:34};
            fields.Children.Add(new TextBlock{Text=label,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold});fields.Children.Add(box);return box;
        }
        string Number(int n)=>n.ToString(CultureInfo.InvariantCulture);
        string StockLabel()=>EditorLocalization.Format("ScriptQuestEditStock",shape.StockKey);
        string RewardLabel()=>EditorLocalization.Format("ScriptQuestEditReward",shape.RewardKey??"");
        var pickupAmount=composition is not null?Input("CollectionEditPickupAmount",L("ScriptCollectionDeliveryEditAmount"),Number(composition.Amount),3,false):null;
        var pickupPrefix=composition is not null?Input("CollectionEditPickupPrefix",L("ScriptCollectionDeliveryEditPrefix"),composition.Prefix,160,true):null;
        var required=Input("QuestEditRequired",StockLabel(),Number(original.Required),7,false);
        var reward=shape.RewardKey is not null?Input("QuestEditReward",RewardLabel(),Number(original.RewardAmount),7,false):null;
        var success=Input("QuestEditSuccess",L(shape.Repeatable?"ScriptExchangeSuccessText":"ScriptQuestSuccessText"),original.SuccessText,160,true);
        var hudChoices=new[]{new HudChoice(null,L("ScriptQuestEditHudNone"))}.Concat((linkedHuds??[]).Select(h=>
            new HudChoice(h,(scene is null?"":PortalRepairWindow.Destination.Safe(SceneHud.Read(scene).Texts.Single(t=>t.Id==h.Target).Text)+" · ")+h.Target.ToString("D")))).ToArray();
        var hudChoice=new ComboBox{Name="QuestEditHudChoice",ItemsSource=hudChoices,SelectedIndex=composition?.Hud is null?0:1,HorizontalAlignment=HorizontalAlignment.Stretch};
        TextBox HudInput(string name)=>new(){Name=name,MaxLength=300,TextWrapping=TextWrapping.Wrap,AcceptsReturn=true,MinHeight=44};
        var hudInitial=HudInput("QuestEditHudInitial");var hudProgress=HudInput("QuestEditHudProgress");var hudReady=HudInput("QuestEditHudReady");
        var hudFields=new StackPanel{Spacing=5,IsVisible=false,Children={
            new TextBlock{Text=L("GraphMissionTwoInitial"),TextWrapping=TextWrapping.Wrap},hudInitial,
            new TextBlock{Text=L("GraphMissionTwoProgress"),TextWrapping=TextWrapping.Wrap},hudProgress,
            new TextBlock{Text=L("GraphMissionReady"),TextWrapping=TextWrapping.Wrap},hudReady}};
        if(!shape.Repeatable)
        {
            fields.Children.Add(new TextBlock{Text=L("ScriptQuestEditHudLabel"),FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap});
            fields.Children.Add(new TextBlock{Text=L(composition?.Hud is not null?"ScriptCollectionDeliveryEditHud":hudChoices.Length>1?"ScriptQuestEditHudHelp":"ScriptQuestEditHudUnavailable"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
            if(hudChoices.Length>1)
            {
                if(composition is null)fields.Children.Add(hudChoice);
                else fields.Children.Add(new TextBlock{Text=hudChoices[1].Label,TextWrapping=TextWrapping.Wrap});
                fields.Children.Add(hudFields);
            }
            if(composition?.Hud is {} linked)
            {
                var before=linked.Initial;hudInitial.Text=before.InitialText;hudProgress.Text=before.ProgressText;hudReady.Text=before.ReadyText;hudFields.IsVisible=true;
            }
        }
        var preview=new TextBlock{Name="QuestEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="QuestEditChanges",TextWrapping=TextWrapping.Wrap};
        var stock=new TextBox{Name="QuestPreviewStock",Text="0",MaxLength=11};
        var rewardStock=new TextBox{Name="QuestPreviewReward",Text="0",MaxLength=11,IsVisible=shape.RewardKey is not null};
        var near=new CheckBox{Name="QuestPreviewNear",Content=L("RecipePortalNear"),IsChecked=true};
        var completed=new CheckBox{Name="QuestPreviewCompleted",Content=L("RecipeQuestAlready"),IsVisible=!shape.Repeatable};
        var simulated=new TextBlock{Name="QuestPreviewResult",TextWrapping=TextWrapping.Wrap};
        var simulation=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=L("RecipePreviewOnly"),FontSize=11,TextWrapping=TextWrapping.Wrap},near,completed,
            new TextBlock{Text=shape.StockKey},stock,new TextBlock{Text=shape.RewardKey,IsVisible=shape.RewardKey is not null},rewardStock,simulated}});
        var body=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=5};
        body.Children.Add(StudioDialog.Section(L("RecipeEditSettings"),new ScrollViewer{Content=fields}));
        StudioDialog.Divider(body,1,0,"QuestEditDivider");
        var right=StudioDialog.Section(L("RecipeEditPreview"),new ScrollViewer{Content=new StackPanel{Spacing=8,Children={
            simulation,StudioAssetCatalog.Surface(preview),new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}});
        Grid.SetColumn(right,2);body.Children.Add(right);
        string outcome=shape.Action switch
        {
            QuestTurnInAction.Stay=>L("ScriptQuestStay"),QuestTurnInAction.Win=>L("ScriptObjectiveWin"),
            _=>L("ScriptObjectiveTransition")+" · "+PortalRepairWindow.Destination.Safe(targets.Single(s=>s.SceneId==shape.Destination).Name)+" · "+shape.Destination!.Value.ToString("D")
        };
        var header=new TextBlock{Name="QuestEditIdentity",Text=EditorLocalization.Format("ScriptQuestEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),L(shape.Repeatable?"ScriptExchange":"ScriptQuest"),shape.StockKey,shape.CompletionKey??L("ScriptQuestEditNone"),shape.RewardKey??L("ScriptQuestEditNone"),
            string.Join(" / ",new[]{shape.Key,shape.Button?.ToString("D")}.OfType<string>()),outcome),TextWrapping=TextWrapping.Wrap};
        var help=new TextBlock{Text=L(composition is not null?"ScriptCollectionDeliveryEditHelp":shape.Repeatable?"ScriptExchangeEditHelp":"ScriptQuestEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9};
        var other=new TextBlock{Name="QuestEditOtherWriters",IsVisible=shape.OtherWrites>(composition?.Pickups.Length??0),Text=EditorLocalization.Format("ScriptQuestEditOtherWriters",Math.Max(0,shape.OtherWrites-(composition?.Pickups.Length??0))),
            TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var status=new TextBlock{Name="QuestEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="QuestEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="QuestEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="QuestEditApply",Content=L("DialogueExistingApplyLabel")};
        apply.Classes.Add("primary");
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={header,help,other}}));
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount)?amount:0;
        MissionHudEditShape? SelectedHud()=>(hudChoice.SelectedItem as HudChoice)?.Shape;
        QuestTurnInEditValues Draft()=>new(Read(required),reward is null?0:Read(reward),success.Text??"",
            SelectedHud() is {} hud?new(hud.Entry,hudInitial.Text??"",hudProgress.Text??"",hudReady.Text??""):null,
            composition is not null&&pickupAmount is not null&&pickupPrefix is not null?new(composition.Entities,Read(pickupAmount),pickupPrefix.Text??""):null);
        bool Valid(QuestTurnInEditValues draft)=>(composition is null||composition.Accepts(draft))&&draft.IsValid&&(reward is null||draft.RewardAmount>=1)&&
            (draft.Hud is null||SelectedHud() is {} hud&&hud.Accepts(draft.Hud.Apply(hud,draft.Required)));
        int Count(QuestTurnInEditValues draft)=>shape.ChangedCount(draft)+
            (composition is not null&&draft.Pickups is {} p?(p.Amount!=composition.Amount?1:0)+(p.Prefix!=composition.Prefix?1:0):0)+
            (draft.Hud is {} edit&&SelectedHud() is {} hud?hud.Changes(edit.Apply(hud,draft.Required)).Length:0);
        void Update()
        {
            var draft=Draft();int count=Count(draft);
            bool valid=Valid(draft);
            bool stockValid=int.TryParse(stock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int inventory);
            bool rewardValid=int.TryParse(rewardStock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int wallet);
            simulated.Text=!valid?L("ScriptQuestEditInvalid"):!stockValid||shape.RewardKey is not null&&!rewardValid?L("RecipePreviewValueInvalid"):
                near.IsChecked!=true?L("RecipePortalOutside"):!shape.Repeatable&&completed.IsChecked==true?L("ScriptQuestAlready"):
                inventory<draft.Required?shape.MissingPrefix(draft.Required)+inventory.ToString(CultureInfo.CurrentCulture):
                shape.RewardKey is not null&&wallet>int.MaxValue-draft.RewardAmount?L("ScriptQuestRewardFull"):
                draft.SuccessText+"\n"+outcome+"\n"+EditorLocalization.Format("RecipeQuestValue",shape.StockKey,inventory,inventory-draft.Required)+
                (shape.RewardKey is not null?"\n"+EditorLocalization.Format("RecipeQuestValue",shape.RewardKey,wallet,wallet+draft.RewardAmount):"")+
                (!shape.Repeatable?"\n"+shape.CompletionKey+" = 1":"");
            string text=EditorLocalization.Format("ScriptQuestEditPreview",shape.StockKey,draft.Required,outcome,draft.SuccessText,shape.MissingPrefix(draft.Required)+L("ScriptCompositeEditActual"));
            if(reward is not null&&valid)text+="\n"+EditorLocalization.Format("ScriptQuestEditRewardPreview",shape.RewardKey??"",draft.RewardAmount,int.MaxValue-draft.RewardAmount);
            if(!shape.Repeatable)text+="\n"+EditorLocalization.Format("ScriptQuestEditCompletedPreview",shape.CompletionKey??"");
            if(draft.Hud is {} edit&&SelectedHud() is {} hud)
            {
                var values=edit.Apply(hud,draft.Required);
                text+="\n\n"+EditorLocalization.Format("GraphMissionTwoPreview",(hudChoice.SelectedItem as HudChoice)?.Label??"",values.CounterKey,
                    values.Threshold,values.ReadyText,values.ProgressCounterKey??"",values.ProgressThreshold,values.ProgressText,values.InitialText);
            }
            string? balance=null;
            if(composition is not null&&draft.Pickups is {} pickup)
            {
                balance=EditorLocalization.Format("ScriptCollectionDeliveryEditBalance",composition.Pickups.Length,composition.Amount,pickup.Amount,
                    composition.Total,composition.Pickups.Length*Math.Clamp(pickup.Amount,0,100),composition.MaximumRequired(pickup.Amount));
                text=balance+"\n"+EditorLocalization.Format("ScriptCollectionDeliveryEditItems",string.Join("\n",composition.Entities.Select(id=>
                    (scene is null?"":PortalRepairWindow.Destination.Safe(scene.Entities.Single(e=>e.Id==id).Name)+" · ")+id.ToString("D"))))+"\n\n"+text;
            }
            preview.Text=valid?text:balance is null?L("ScriptQuestEditInvalid"):balance+"\n"+L("ScriptCollectionDeliveryEditInvalid");
            var diff=new List<string>();
            void Change(string label,int before,int after){if(before!=after)diff.Add(label+": "+before+" → "+after);}
            if(composition is not null&&draft.Pickups is {} pickupValues)
            {
                Change(L("ScriptCollectionDeliveryEditAmount"),composition.Amount,pickupValues.Amount);
                if(composition.Prefix!=pickupValues.Prefix)diff.Add("− "+composition.Prefix+"\n+ "+pickupValues.Prefix);
            }
            Change(StockLabel(),original.Required,draft.Required);
            if(reward is not null)Change(RewardLabel(),original.RewardAmount,draft.RewardAmount);
            if(original.SuccessText!=draft.SuccessText)diff.Add("− "+original.SuccessText+"\n+ "+draft.SuccessText);
            if(draft.Hud is {} hudEdit&&SelectedHud() is {} selected)
            {
                var changed=selected.Changes(hudEdit.Apply(selected,draft.Required));
                if(changed.Length>0)diff.Add(L("ScriptQuestEditHudLabel")+" · "+selected.Target.ToString("D")+"\n"+
                    string.Join("\n",changed.Select(c=>"− "+c.Before.ToString()+"\n+ "+c.After.ToString())));
            }
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;
            status.Text=!valid?L(composition is not null?"ScriptCollectionDeliveryEditInvalid":"ScriptQuestEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        stock.TextChanged+=(_,_)=>Update();rewardStock.TextChanged+=(_,_)=>Update();
        near.IsCheckedChanged+=(_,_)=>Update();completed.IsCheckedChanged+=(_,_)=>Update();
        if(pickupAmount is not null)pickupAmount.TextChanged+=(_,_)=>Update();if(pickupPrefix is not null)pickupPrefix.TextChanged+=(_,_)=>Update();
        required.TextChanged+=(_,_)=>Update();success.TextChanged+=(_,_)=>Update();if(reward is not null)reward.TextChanged+=(_,_)=>Update();
        hudChoice.SelectionChanged+=(_,_)=>{var selected=SelectedHud();hudFields.IsVisible=selected is not null;if(selected is not null)
            {var before=selected.Initial;hudInitial.Text=before.InitialText;hudProgress.Text=before.ProgressText;hudReady.Text=before.ReadyText;}Update();};
        foreach(var box in new[]{hudInitial,hudProgress,hudReady})box.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{
            hudChoice.SelectedIndex=composition?.Hud is null?0:1;required.Text=Number(original.Required);if(reward is not null)reward.Text=Number(original.RewardAmount);success.Text=original.SuccessText;
            if(composition is not null&&pickupAmount is not null&&pickupPrefix is not null)
            {pickupAmount.Text=Number(composition.Amount);pickupPrefix.Text=composition.Prefix;}
            if(composition?.Hud is {} linked){var before=linked.Initial;hudInitial.Text=before.InitialText;hudProgress.Text=before.ProgressText;hudReady.Text=before.ReadyText;}
            Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(Valid(draft)&&Count(draft)>0)Close(draft);else Update();};
        Opened+=(_,_)=>required.Focus();Update();
    }
}
