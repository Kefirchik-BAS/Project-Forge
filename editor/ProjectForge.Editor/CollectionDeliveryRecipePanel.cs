using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Preview a complete one-time quest and its exact inventory, receiver, input and HUD identities.</summary>
internal sealed class CollectionDeliveryRecipePanel:StackPanel
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    private sealed record KeyChoice(string? Key,string Label){public override string ToString()=>Label;}
    private readonly CollectibleGroupRecipePanel _group;
    private readonly ComboBox _receiver,_key,_button,_outcome,_hud;
    private readonly TextBox _required,_completion,_success,_rewardKey,_rewardAmount,_initial,_progress,_ready;
    private readonly CheckBox _rewardEnabled;
    private readonly TextBlock _preview;
    private readonly ForgeSceneManifest _scene;
    private readonly GraphDocument _graph;
    internal event Action? Changed;

    internal CollectionDeliveryRecipePanel(ForgeSceneManifest scene,GraphDocument graph)
    {
        _scene=scene;_graph=graph;Spacing=6;IsVisible=false;
        string L(string key)=>EditorLocalization.Get(key);
        TextBlock Label(string key)=>new(){Text=L(key),TextWrapping=TextWrapping.Wrap};
        ComboBox Pick(string name,object[] options,int selected=-1)=>new(){Name=name,ItemsSource=options,SelectedIndex=selected,HorizontalAlignment=HorizontalAlignment.Stretch};
        TextBox Input(string name,string text,int max)=>new(){Name=name,Text=text,MaxLength=max};
        _group=new CollectibleGroupRecipePanel(scene,graph,"CollectionDeliveryGroup"){IsVisible=true};
        _receiver=Pick("CollectionDeliveryReceiver",CollectionDeliverySettings.AvailableReceivers(scene,graph).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray());
        var keys=new[]{new KeyChoice(null,L("GraphCollectionDeliveryNone"))}.Concat(QuestTurnInSettings.AvailableKeys(scene,graph).Select(k=>new KeyChoice(k,k))).ToArray();
        _key=Pick("CollectionDeliveryKey",keys,Math.Max(0,Array.FindIndex(keys,k=>k.Key=="E")));
        _button=Pick("CollectionDeliveryButton",new[]{new Choice(Guid.Empty,L("GraphCollectionDeliveryNone"))}.Concat(QuestTurnInSettings.AvailableButtons(scene,graph).Select(b=>new Choice(b.Id,PortalRepairWindow.Destination.Safe(b.Text)+" · "+b.Id.ToString("D")))).ToArray(),0);
        _required=Input("CollectionDeliveryRequired","2",4);
        _completion=Input("CollectionDeliveryCompletion","Quest.Delivered",GraphSessionState.MaxKeyLength);
        _success=Input("CollectionDeliverySuccess",L("ScriptQuestDefaultSuccess"),160);
        _outcome=Pick("CollectionDeliveryOutcome",[L("ScriptQuestStay"),L("ScriptObjectiveWin")],0);
        _rewardEnabled=new CheckBox{Name="CollectionDeliveryRewardEnabled",Content=L("GraphCollectionDeliveryReward")};
        _rewardKey=Input("CollectionDeliveryRewardKey","Inventory.Reward",GraphSessionState.MaxKeyLength);_rewardAmount=Input("CollectionDeliveryRewardAmount","1",7);
        var rewards=new StackPanel{Spacing=5,Children={Label("GraphCollectionDeliveryRewardKey"),_rewardKey,Label("GraphCollectionDeliveryRewardAmount"),_rewardAmount}};
        _hud=Pick("CollectionDeliveryHud",new[]{new Choice(Guid.Empty,L("GraphCollectionObjectiveNoHud"))}.Concat(MissionHudRecipeSettings.AvailableTexts(scene,graph).Select(t=>new Choice(t.Id,PortalRepairWindow.Destination.Safe(t.Text)+" · "+t.Id.ToString("D")))).ToArray(),0);
        _initial=Input("CollectionDeliveryInitial",L("GraphMissionDefaultInitial"),280);
        _progress=Input("CollectionDeliveryProgress",L("GraphCollectionDeliveryReadyToDeliver"),280);
        _ready=Input("CollectionDeliveryReady",L("ScriptQuestDefaultSuccess"),280);
        var captions=new StackPanel{Spacing=5,Children={Label("GraphMissionTwoInitial"),_initial,Label("GraphMissionTwoProgress"),_progress,Label("GraphMissionReady"),_ready}};
        _preview=new TextBlock{Name="CollectionDeliveryPreview",TextWrapping=TextWrapping.Wrap};
        Children.Add(Label("GraphCollectionDeliveryHelp"));Children.Add(_group);
        Children.Add(Label("GraphCollectionDeliveryReceiver"));Children.Add(StudioChoiceFilter.Wrap<Choice>(_receiver,"CollectionDeliveryReceiver",choice=>choice.Label));Children.Add(Label("GraphCollectionDeliveryKey"));Children.Add(_key);Children.Add(Label("GraphCollectionDeliveryButton"));Children.Add(StudioChoiceFilter.Wrap<Choice>(_button,"CollectionDeliveryButton",choice=>choice.Label));
        Children.Add(Label("GraphCollectionObjectiveThreshold"));Children.Add(_required);Children.Add(Label("GraphCollectionDeliveryCompletion"));Children.Add(_completion);Children.Add(Label("GraphCollectionDeliverySuccess"));Children.Add(_success);
        Children.Add(Label("GraphCollectionDeliveryOutcome"));Children.Add(_outcome);Children.Add(_rewardEnabled);Children.Add(rewards);
        Children.Add(Label("GraphCollectionObjectiveHud"));Children.Add(StudioChoiceFilter.Wrap<Choice>(_hud,"CollectionDeliveryHud",choice=>choice.Label));Children.Add(captions);Children.Add(_preview);
        string Guidance()
        {
            if(_group.Read() is not {} group)return L("RecipeChoosePickupsFirst");
            if(_receiver.SelectedItem is not Choice receiver)return L("RecipeChooseReceiver");
            if(group.Entities.Contains(receiver.Id))return L("RecipeSeparateReceiver");
            if((_key.SelectedItem as KeyChoice)?.Key is null&&(_button.SelectedItem is not Choice button||button.Id==Guid.Empty))return L("RecipeChooseInput");
            int maximum=group.Entities.Length*group.Item.Amount;
            if(!int.TryParse(_required.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int required)||required<1||required>maximum)
                return EditorLocalization.Format("RecipeAchievableLimit",maximum);
            if(!CollectibleScriptSettings.IsCounterKey(_completion.Text)||_completion.Text==group.Item.CounterKey)return L("RecipeDistinctCompletionKey");
            if(string.IsNullOrWhiteSpace(_success.Text))return L("RecipeMissingCaption");
            if(_rewardEnabled.IsChecked==true&&(!CollectibleScriptSettings.IsCounterKey(_rewardKey.Text)||_rewardKey.Text==group.Item.CounterKey||
                _rewardKey.Text==_completion.Text||!int.TryParse(_rewardAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int reward)||reward is <1 or >1_000_000))
                return L("RecipeDistinctReward");
            if(_hud.SelectedItem is Choice h&&h.Id!=Guid.Empty&&
                (!GraphNodeTypes.ValidHudText(_initial.Text)||!GraphNodeTypes.ValidHudText(_progress.Text)||!GraphNodeTypes.ValidHudText(_ready.Text)))return L("RecipeMissingHudCaptions");
            return L("GraphCollectionDeliveryInvalid");
        }
        void Update()
        {
            rewards.IsVisible=_rewardEnabled.IsChecked==true;captions.IsVisible=_hud.SelectedItem is Choice choice&&choice.Id!=Guid.Empty;
            var options=Read();
            _preview.Text=options is null?Guidance():EditorLocalization.Format("GraphCollectionDeliveryPreview",options.Group.Item.CounterKey,
                options.Group.Entities.Length*options.Group.Item.Amount,options.Delivery.Required,(_receiver.SelectedItem as Choice)?.Label??"",
                options.Delivery.Key??L("GraphCollectionDeliveryNone"),(_button.SelectedItem as Choice)?.Label??"",options.Delivery.CompletionKey,
                options.Delivery.RewardKey is null?L("GraphCollectionDeliveryNone"):options.Delivery.RewardKey+" +"+options.Delivery.RewardAmount,
                _outcome.SelectedItem?.ToString()??"",(_hud.SelectedItem as Choice)?.Label??"");
            Changed?.Invoke();
        }
        _group.Changed+=Update;foreach(var combo in new[]{_receiver,_key,_button,_outcome,_hud})combo.SelectionChanged+=(_,_)=>Update();
        foreach(var box in new[]{_required,_completion,_success,_rewardKey,_rewardAmount,_initial,_progress,_ready})box.TextChanged+=(_,_)=>Update();
        _rewardEnabled.IsCheckedChanged+=(_,_)=>Update();Update();
    }

    /// <summary>Capture one complete valid proposal. All graph writes remain deferred until Apply.</summary>
    internal CollectionDeliverySettings? Read()
    {
        if(_group.Read() is not {} group||_receiver.SelectedItem is not Choice receiver||_outcome.SelectedIndex is <0 or >1||
            !int.TryParse(_required.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int required))return null;
        bool reward=_rewardEnabled.IsChecked==true;int rewardAmount=0;
        if(reward&&!int.TryParse(_rewardAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out rewardAmount))return null;
        var delivery=new QuestTurnInSettings(group.Item.CounterKey,required,_completion.Text??"",_success.Text??"",(_key.SelectedItem as KeyChoice)?.Key,
            _button.SelectedItem is Choice button&&button.Id!=Guid.Empty?button.Id:null,_outcome.SelectedIndex==0?QuestTurnInAction.Stay:QuestTurnInAction.Win,
            RewardKey:reward?_rewardKey.Text??"":null,RewardAmount:rewardAmount);
        var mission=_hud.SelectedItem is Choice hud&&hud.Id!=Guid.Empty?new MissionHudRecipeSettings(delivery.CompletionKey,1,hud.Id,_initial.Text??"",_progress.Text??"",_ready.Text??"",delivery.CounterKey,delivery.Required):null;
        var options=new CollectionDeliverySettings(group,receiver.Id,delivery,mission);
        return options.SourcesAvailable(_scene,_graph,new HashSet<Guid>())?options:null;
    }
}
