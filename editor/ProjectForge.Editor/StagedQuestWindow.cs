using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Configure a persistent delivery chain and simulate each step without mutating project or game data.</summary>
internal sealed class StagedQuestWindow:Window
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    private sealed record Input(string? Key,Guid? Button,string Label){public override string ToString()=>Label;}
    private sealed record Row(Control Card,TextBox Title,TextBox Stock,TextBox Required,TextBox Reward,TextBox Amount,ComboBox StockPicker,ComboBox RewardPicker);
    private static string L(string key)=>EditorLocalization.Get(key);
    private static string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
    private static TextBlock Caption(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static TextBox Entry(string name,string text,int max)=>new(){Name=name,Text=text,MaxLength=max,MinHeight=32};
    private static ComboBox Pick(string name,object[] items,int selected=-1)=>new(){Name=name,ItemsSource=items,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
    private static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Caption(title),control}};
    private static int Int(TextBox input)=>int.TryParse(input.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int n)?n:int.MinValue;

    internal StagedQuestWindow(ForgeSceneManifest scene,GraphDocument source,ProjectSharedKeyReport report,ForgeSceneManifest[] targets,StagedQuestEditShape? edit=null)
    {
        Name="StagedQuestWindow";Title=L(edit is null?"ScriptStagedQuestTitle":"ScriptStagedQuestEditTitle");Width=1060;Height=740;MinWidth=720;MinHeight=490;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(edit is not null&&!ReferenceEquals(edit.Source,source))throw new InvalidOperationException(L("ScriptStagedQuestEditUnavailable"));
        var availableSource=edit?.Remaining??source;
        var zoneOptions=MultiStepDialogueSettings.AvailableTriggers(scene,availableSource).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        var inputOptions=QuestTurnInSettings.AvailableKeys(scene,availableSource).Select(k=>new Input(k,null,F("ScriptStagedQuestKey",k)))
            .Concat(QuestTurnInSettings.AvailableButtons(scene,availableSource).Select(b=>new Input(null,b.Id,F("ScriptStagedQuestButton",PortalRepairWindow.Destination.Safe(b.Text))+" · "+b.Id.ToString("D")))).ToArray();
        var destinationOptions=targets.Where(t=>t.SceneId!=scene.SceneId).DistinctBy(t=>t.SceneId).Select(t=>new Choice(t.SceneId,PortalRepairWindow.Destination.Safe(t.Name)+" · "+t.SceneId.ToString("D"))).ToArray();
        var destinations=destinationOptions.Select(t=>t.Id).ToHashSet();
        var zone=Pick("StagedQuestZone",zoneOptions,zoneOptions.Length==1?0:-1);
        var input=Pick("StagedQuestInput",inputOptions,Array.FindIndex(inputOptions,i=>i.Key=="E"));
        if(input.SelectedIndex<0&&inputOptions.Length>0)input.SelectedIndex=0;
        string defaultState="Quest.Progress";
        var knownNames=report.Rows.Select(r=>r.Key).ToHashSet(StringComparer.Ordinal);
        for(int i=2;knownNames.Contains(defaultState);i++)defaultState="Quest.Progress."+i.ToString(CultureInfo.InvariantCulture);
        var state=Entry("StagedQuestState",defaultState,GraphSessionState.MaxKeyLength);
        var count=Pick("StagedQuestCount",Enumerable.Range(2,5).Cast<object>().ToArray(),0);
        var action=Pick("StagedQuestOutcome",[L("ScriptStagedQuestStay"),L("ScriptStagedQuestWin"),L("ScriptStagedQuestTransition")],0);
        var destination=Pick("StagedQuestDestination",destinationOptions,destinationOptions.Length==1?0:-1);
        var destinationField=Field(L("ScriptStagedQuestDestination"),destination);
        var complete=Entry("StagedQuestComplete",L("ScriptQuestDefaultSuccess"),160);
        var stageList=new StackPanel{Spacing=8};var rows=new List<Row>();
        string[] known=report.Rows.Select(r=>r.Key).Where(CollectibleScriptSettings.IsCounterKey).Order(StringComparer.Ordinal).ToArray();
        Control KeyField(string label,TextBox entry,string name,out ComboBox picker)
        {
            var knownPicker=Pick(name,new[]{L("ScriptStagedQuestPickKey")}.Concat(known).Cast<object>().ToArray(),0);
            knownPicker.SelectionChanged+=(_,_)=>{if(knownPicker.SelectedIndex>0){entry.Text=known[knownPicker.SelectedIndex-1];knownPicker.SelectedIndex=0;}};
            picker=knownPicker;return Field(label,new StackPanel{Spacing=3,Children={knownPicker,entry}});
        }
        for(int i=0;i<6;i++)
        {
            string suffix=i.ToString(CultureInfo.InvariantCulture);
            var title=Entry("StagedQuestTitle"+suffix,F("ScriptStagedQuestStep",i+1),80);
            var stock=Entry("StagedQuestStock"+suffix,CollectibleScriptSettings.Default.CounterKey,GraphSessionState.MaxKeyLength);
            var required=Entry("StagedQuestRequired"+suffix,"1",7);
            var reward=Entry("StagedQuestReward"+suffix,"",GraphSessionState.MaxKeyLength);
            var amount=Entry("StagedQuestRewardAmount"+suffix,"1",7);
            var card=new StackPanel{Spacing=5,Children={new TextBlock{Text=F("ScriptStagedQuestStep",i+1),FontWeight=FontWeight.Bold},
                Field(L("ScriptStagedQuestName"),title),KeyField(L("ScriptStagedQuestStock"),stock,"StagedQuestStockPick"+suffix,out var stockPicker),
                Field(L("ScriptStagedQuestRequire"),required),KeyField(L("ScriptStagedQuestReward"),reward,"StagedQuestRewardPick"+suffix,out var rewardPicker),
                Field(L("ScriptStagedQuestAward"),amount)}};
            var surface=StudioAssetCatalog.Surface(card);rows.Add(new(surface,title,stock,required,reward,amount,stockPicker,rewardPicker));stageList.Children.Add(surface);
        }
        var previewMessage=new TextBlock{Name="StagedQuestPreviewMessage",FontSize=17,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var previewStock=Entry("StagedQuestPreviewStock","0",11);var previewStockLabel=Caption("");
        var previewReward=Entry("StagedQuestPreviewReward","0",11);var previewRewardLabel=Caption("");
        var rewardPreviewField=new StackPanel{Spacing=3,Children={previewRewardLabel,previewReward}};
        var previewTry=new Button{Name="StagedQuestPreviewTry",Content=L("ScriptStagedQuestTry"),HorizontalAlignment=HorizontalAlignment.Stretch};
        var previewReset=new Button{Name="StagedQuestPreviewReset",Content=L("ScriptStagedQuestReset")};
        var previewStatus=new TextBlock{Name="StagedQuestPreviewStatus",TextWrapping=TextWrapping.Wrap};
        var previewRoute=new SelectableTextBlock{Name="StagedQuestRoute",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="StagedQuestApply",Content=L(edit is null?"ScriptStagedQuestApply":"ScriptStagedQuestEditApply"),HorizontalAlignment=HorizontalAlignment.Right};
        var cancel=new Button{Name="StagedQuestCancel",Content=L("Cancel")};
        var status=new TextBlock{Name="StagedQuestStatus",TextWrapping=TextWrapping.Wrap};
        int stage=0;var balances=new Dictionary<string,int>(StringComparer.Ordinal);
        int Count()=>count.SelectedItem is int n?n:2;
        StagedQuestSettings Values()=>new((zone.SelectedItem as Choice)?.Id??Guid.Empty,state.Text??"",
            rows.Take(Count()).Select(r=>new StagedQuestStep(r.Title.Text??"",r.Stock.Text??"",Int(r.Required),
                string.IsNullOrEmpty(r.Reward.Text)?null:r.Reward.Text,string.IsNullOrEmpty(r.Reward.Text)?0:Int(r.Amount))).ToArray(),
            (input.SelectedItem as Input)?.Key,(input.SelectedItem as Input)?.Button,complete.Text??"",
            (QuestTurnInAction)action.SelectedIndex,action.SelectedIndex==2?(destination.SelectedItem as Choice)?.Id:null);
        bool ProjectAvailable(StagedQuestSettings values)=>edit is null?values.ProjectKeysAvailable(report):
            edit.Accepts(values)&&MultiStepDialogueWindow.KeyAvailable(report,values.StateKey,scene.SceneId,edit.Stages.Length);
        bool Available(StagedQuestSettings values)=>values.SourcesAvailable(scene,availableSource,destinations)&&ProjectAvailable(values);
        string Num(int v)=>v.ToString(CultureInfo.InvariantCulture);
        int Balance(string key)=>balances.GetValueOrDefault(key,report.Rows.FirstOrDefault(r=>r.Key==key)?.InitialValue??0);
        void RenderPreview(StagedQuestSettings values)
        {
            bool valid=Available(values),active=valid&&stage<values.Steps.Length;
            previewMessage.Text=!valid?L("ScriptStagedQuestInvalid"):active?values.Prompt(stage):values.CompletionText;
            previewTry.IsEnabled=active;previewStock.IsVisible=active;previewStockLabel.IsVisible=active;
            rewardPreviewField.IsVisible=active&&values.Steps[stage].RewardKey is not null;
            if(active)
            {
                var step=values.Steps[stage];previewStockLabel.Text=F("ScriptStagedQuestTestBalance",step.StockKey);
                previewStock.Text=Num(Balance(step.StockKey));
                if(step.RewardKey is string key){previewRewardLabel.Text=F("ScriptStagedQuestTestBalance",key);previewReward.Text=Num(Balance(key));}
            }
            previewRoute.Text=valid?string.Join("\n",values.Steps.Select((s,i)=>F("ScriptStagedQuestRouteLine",i+1,s.Title,s.StockKey,s.Required)+
                (s.RewardKey is string k?F("ScriptStagedQuestRouteReward",k,s.RewardAmount):"")))+"\n"+F("ScriptStagedQuestRouteState",values.StateKey,stage,values.Steps.Length)+
                "\n"+L("ScriptStagedQuestOutcome")+": "+(values.Action==QuestTurnInAction.ChangeScene
                    ?destinationOptions.Single(d=>d.Id==values.Destination).Label:L(values.Action==QuestTurnInAction.Win?"ScriptStagedQuestWin":"ScriptStagedQuestStay"))+
                (balances.Count==0?"":"\n"+L("ScriptStagedQuestTestBalances")+": "+string.Join(" · ",balances.OrderBy(x=>x.Key,StringComparer.Ordinal).Select(x=>x.Key+" = "+Num(x.Value)))):"";
        }
        void ResetPreview(){stage=0;balances.Clear();previewStatus.Text="";RenderPreview(Values());}
        void Refresh()
        {
            foreach(var (row,index) in rows.Select((r,i)=>(r,i)))
            {row.Card.IsVisible=index<Count();row.Amount.IsEnabled=!string.IsNullOrEmpty(row.Reward.Text);}
            destinationField.IsVisible=action.SelectedIndex==2;
            var values=Values();apply.IsEnabled=Available(values);
            status.Text=report.Incomplete?L("ScriptMultiDialogueScanIncomplete"):!values.IsValid?L("ScriptStagedQuestInvalid"):
                !ProjectAvailable(values)?L("ScriptMultiDialogueKeyUnavailable"):!apply.IsEnabled?L("ScriptStagedQuestUnavailable"):L(edit is null?"ScriptStagedQuestReady":"ScriptStagedQuestEditReady");
            ResetPreview();
        }
        previewTry.Click+=(_,_)=>{
            var values=Values();if(!Available(values)||stage>=values.Steps.Length)return;
            var step=values.Steps[stage];int stock=Int(previewStock),reward=Int(previewReward);
            if(!int.TryParse(previewStock.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out stock)||
                step.RewardKey is not null&&!int.TryParse(previewReward.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out reward))
            {previewStatus.Text=L("ScriptStagedQuestInvalidBalance");return;}
            if(stock<step.Required){previewStatus.Text=values.Missing(stage)+stock;return;}
            if(step.RewardKey is not null&&reward>int.MaxValue-step.RewardAmount){previewStatus.Text=L("ScriptQuestRewardFull");return;}
            balances[step.StockKey]=stock-step.Required;if(step.RewardKey is string key)balances[key]=reward+step.RewardAmount;
            stage++;RenderPreview(values);previewStatus.Text=F("ScriptStagedQuestPreviewDone",stage,values.Steps.Length);
        };
        previewReset.Click+=(_,_)=>ResetPreview();
        foreach(var picker in new[]{zone,input,count,action,destination})picker.SelectionChanged+=(_,_)=>Refresh();
        foreach(var field in rows.SelectMany(r=>new[]{r.Title,r.Stock,r.Required,r.Reward,r.Amount}).Concat(new[]{state,complete}))field.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Refresh();};
        apply.Click+=(_,_)=>{var values=Values();if(Available(values))Close(values);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);
        var settings=new StackPanel{Spacing=7,Children={Caption(L(edit is null?"ScriptStagedQuestHelp":"ScriptStagedQuestEditHelp")),Field(L("ScriptStagedQuestZone"),zone),Field(L("ScriptStagedQuestInput"),input),
            Field(L("ScriptStagedQuestState"),state),Field(L("ScriptStagedQuestCount"),count),stageList,Field(L("ScriptStagedQuestOutcome"),action),
            destinationField,Field(L("ScriptStagedQuestCompletion"),complete)}};
        var preview=new StackPanel{Spacing=9,Children={Caption(L("ScriptStagedQuestPreviewHelp")),previewMessage,previewStockLabel,previewStock,rewardPreviewField,
            previewTry,previewReset,previewStatus,previewRoute}};
        var grid=new Grid{ColumnDefinitions=new ColumnDefinitions("*,14,*")};
        grid.Children.Add(new ScrollViewer{Content=settings});var right=new ScrollViewer{Content=StudioAssetCatalog.Surface(preview)};Grid.SetColumn(right,2);grid.Children.Add(right);
        var bottom=new StackPanel{Spacing=5,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        var layout=new DockPanel{Margin=new Thickness(14),LastChildFill=true};DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);layout.Children.Add(grid);Content=layout;
        if(edit is not null)
        {
            var initial=edit.Initial;
            zone.SelectedItem=zoneOptions.SingleOrDefault(x=>x.Id==initial.TriggerId);zone.IsEnabled=false;
            input.SelectedItem=inputOptions.SingleOrDefault(x=>x.Key==initial.Key&&x.Button==initial.Button);input.IsEnabled=false;
            state.Text=initial.StateKey;state.IsReadOnly=true;count.SelectedItem=initial.Steps.Length;count.IsEnabled=false;
            action.SelectedIndex=(int)initial.Action;action.IsEnabled=false;
            destination.SelectedItem=destinationOptions.SingleOrDefault(x=>x.Id==initial.Destination);destination.IsEnabled=false;
            complete.Text=initial.CompletionText;
            for(int i=0;i<initial.Steps.Length;i++)
            {
                var step=initial.Steps[i];var row=rows[i];row.Title.Text=step.Title;row.Stock.Text=step.StockKey;row.Required.Text=Num(step.Required);
                row.Reward.Text=step.RewardKey??"";row.Amount.Text=Num(step.RewardAmount);row.Stock.IsReadOnly=true;row.Reward.IsReadOnly=true;
                row.StockPicker.IsEnabled=false;row.RewardPicker.IsEnabled=false;
            }
        }
        Refresh();
    }
}
