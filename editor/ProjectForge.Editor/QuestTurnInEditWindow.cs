using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated editable stock cost, existing reward and success message; mode and references are immutable.</summary>
internal sealed class QuestTurnInEditWindow:Window
{
    internal QuestTurnInEditWindow(QuestTurnInEditShape shape,ForgeSceneEntity entity,ForgeSceneManifest[] targets)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L(shape.Repeatable?"ScriptExchangeEditTitle":"ScriptQuestEditTitle");Width=900;Height=690;MinWidth=550;MinHeight=420;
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
        var required=Input("QuestEditRequired",StockLabel(),Number(original.Required),7,false);
        var reward=shape.RewardKey is not null?Input("QuestEditReward",RewardLabel(),Number(original.RewardAmount),7,false):null;
        var success=Input("QuestEditSuccess",L(shape.Repeatable?"ScriptExchangeSuccessText":"ScriptQuestSuccessText"),original.SuccessText,160,true);
        var preview=new TextBlock{Name="QuestEditPreview",TextWrapping=TextWrapping.Wrap,FontSize=15};
        var changes=new TextBlock{Name="QuestEditChanges",TextWrapping=TextWrapping.Wrap};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        body.Children.Add(new ScrollViewer{Content=fields});
        var right=new ScrollViewer{Content=new StackPanel{Spacing=10,Children={
            new TextBlock{Text=L("ScriptQuestEditPreviewLabel"),FontWeight=FontWeight.Bold},
            new Border{Background=new SolidColorBrush(Color.Parse("#283345")),CornerRadius=new CornerRadius(8),Padding=new Thickness(10),Child=preview},
            new TextBlock{Text=L("ScriptTimedEditChangesLabel"),FontWeight=FontWeight.Bold},changes}}};
        Grid.SetColumn(right,1);body.Children.Add(right);
        string outcome=shape.Action switch
        {
            QuestTurnInAction.Stay=>L("ScriptQuestStay"),QuestTurnInAction.Win=>L("ScriptObjectiveWin"),
            _=>L("ScriptObjectiveTransition")+" · "+PortalRepairWindow.Destination.Safe(targets.Single(s=>s.SceneId==shape.Destination).Name)+" · "+shape.Destination!.Value.ToString("D")
        };
        var header=new TextBlock{Name="QuestEditIdentity",Text=EditorLocalization.Format("ScriptQuestEditIdentity",PortalRepairWindow.Destination.Safe(entity.Name),
            entity.Id.ToString("D"),L(shape.Repeatable?"ScriptExchange":"ScriptQuest"),shape.StockKey,shape.CompletionKey??L("ScriptQuestEditNone"),shape.RewardKey??L("ScriptQuestEditNone"),
            string.Join(" / ",new[]{shape.Key,shape.Button?.ToString("D")}.OfType<string>()),outcome),TextWrapping=TextWrapping.Wrap};
        var help=new TextBlock{Text=L(shape.Repeatable?"ScriptExchangeEditHelp":"ScriptQuestEditHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.9};
        var other=new TextBlock{Name="QuestEditOtherWriters",IsVisible=shape.OtherWrites>0,Text=EditorLocalization.Format("ScriptQuestEditOtherWriters",shape.OtherWrites),
            TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var status=new TextBlock{Name="QuestEditStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var reset=new Button{Name="QuestEditReset",Content=L("ScriptTimedEditResetLabel")};
        var cancel=new Button{Name="QuestEditCancel",Content=L("Cancel")};
        var apply=new Button{Name="QuestEditApply",Content=L("DialogueExistingApplyLabel")};
        var buttons=new WrapPanel{Orientation=Orientation.Horizontal};foreach(var b in new[]{reset,cancel,apply}){b.Margin=new Thickness(0,0,8,4);buttons.Children.Add(b);}
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new StackPanel{Spacing=4,Children={header,help,other}});
        Grid.SetRow(body,1);grid.Children.Add(body);var footer=new StackPanel{Spacing=6,Children={status,buttons}};Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        int Read(TextBox box)=>int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount)?amount:0;
        QuestTurnInEditValues Draft()=>new(Read(required),reward is null?0:Read(reward),success.Text??"");
        void Update()
        {
            var draft=Draft();int count=shape.ChangedCount(draft);
            bool valid=draft.IsValid&&(reward is null||draft.RewardAmount>=1);
            string text=EditorLocalization.Format("ScriptQuestEditPreview",shape.StockKey,draft.Required,outcome,draft.SuccessText,shape.MissingPrefix(draft.Required)+L("ScriptCompositeEditActual"));
            if(reward is not null&&valid)text+="\n"+EditorLocalization.Format("ScriptQuestEditRewardPreview",shape.RewardKey??"",draft.RewardAmount,int.MaxValue-draft.RewardAmount);
            if(!shape.Repeatable)text+="\n"+EditorLocalization.Format("ScriptQuestEditCompletedPreview",shape.CompletionKey??"");
            preview.Text=valid?text:L("ScriptQuestEditInvalid");
            var diff=new List<string>();
            void Change(string label,int before,int after){if(before!=after)diff.Add(label+": "+before+" → "+after);}
            Change(StockLabel(),original.Required,draft.Required);
            if(reward is not null)Change(RewardLabel(),original.RewardAmount,draft.RewardAmount);
            if(original.SuccessText!=draft.SuccessText)diff.Add("− "+original.SuccessText+"\n+ "+draft.SuccessText);
            changes.Text=count==0?L("ScriptTimedEditNoChanges"):string.Join("\n\n",diff);
            apply.IsEnabled=valid&&count>0;
            status.Text=!valid?L("ScriptQuestEditInvalid"):count==0?L("ScriptTimedEditNoChanges"):EditorLocalization.Format("ScriptTimedEditCount",count);
        }
        required.TextChanged+=(_,_)=>Update();success.TextChanged+=(_,_)=>Update();if(reward is not null)reward.TextChanged+=(_,_)=>Update();
        reset.Click+=(_,_)=>{required.Text=Number(original.Required);if(reward is not null)reward.Text=Number(original.RewardAmount);success.Text=original.SuccessText;Update();};
        cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{var draft=Draft();if(draft.IsValid&&(reward is null||draft.RewardAmount>=1)&&shape.ChangedCount(draft)>0)Close(draft);else Update();};
        Opened+=(_,_)=>required.Focus();Update();
    }
}
