using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Bounded author settings for a keyboard interaction before any graph nodes are created.</summary>
internal sealed record InteractionScriptSettings(string Key, int Amount, string Prefix)
{
    internal static InteractionScriptSettings Default => new("E", 1, EditorLocalization.Get("ScriptInteractionMessage"));
    internal bool IsValid => Key is not null && GraphInputKeys.IsSupported(Key) &&
        Amount is >= 1 and <= 100 && Prefix is not null && Prefix.Length <= 160 && !string.IsNullOrWhiteSpace(Prefix);
}

internal sealed record TriggerScriptSelection(int Recipe, InteractionScriptSettings? Interaction, CollectibleScriptSettings? Collectible = null, ObjectiveGateSettings? Objective = null, QuestTurnInSettings? Quest = null, LockedPortalSettings? LockedPortal = null, SharedSwitchSettings? SharedSwitch = null, CompositeGateSettings? CompositeGate = null, ProgressZoneSettings? ProgressZone = null, TimedActivationSettings? TimedActivation = null, StagedConversationSettings? StagedConversation = null, BranchConversationSettings? BranchConversation = null, ChoicePortalSettings? ChoicePortal = null,CraftingSettings? Crafting=null,StorageTransferSettings? StorageTransfer=null);

/// <summary>Configure a new visual script in an isolated draft. Closing never edits or saves a scene graph.</summary>
internal sealed class TriggerScriptPickerWindow : Window
{
    internal TriggerScriptPickerWindow(bool canCollect = false, IReadOnlyList<string>? counterKeys = null,
        bool canObjective = false, IReadOnlyList<PortalRepairWindow.Destination>? destinations = null,
        bool canQuest = false, IReadOnlyList<string>? questKeys = null, IReadOnlyList<HudButton>? questButtons = null, IReadOnlySet<string>? occupiedKeys = null,Func<Task<ProjectSharedKeyReport>>? projectKeys=null,int initialRecipe=0,bool lockRecipe=false,ForgeItemDefinition[]? projectItems=null,Guid? storageOwner=null)
    {
        Title = EditorLocalization.Get("AttachScript");
        Width = 550; Height = 530; MinWidth = 400; MinHeight = 340;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 12 };
        var body = new StackPanel { Spacing = 8 };
        ProjectSharedKeyReport? projectKeyReport=null;
        var projectKeyError=new TextBlock{Name="TriggerProjectKeysError",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold,IsVisible=false};
        Button ProjectKeyButton(TextBox field)
        {
            var button=new Button{Name=field.Name+"ProjectKeys",Content=EditorLocalization.Get("ProjectSharedKeysOpen"),IsVisible=projectKeys is not null};
            button.Click+=async(_,_)=>
            {
                if(projectKeys is null||!IsVisible)return;
                button.IsEnabled=false;projectKeyError.IsVisible=false;
                try
                {
                    projectKeyReport??=await projectKeys();
                    if(!IsVisible)return;
                    var value=await new ProjectSharedKeysWindow(projectKeyReport,field.Text??"").ShowDialog<string?>(this);
                    if(value is not null&&IsVisible)field.Text=value;
                }
                catch(Exception error){projectKeyError.Text=error.Message;projectKeyError.IsVisible=true;}
                finally{button.IsEnabled=true;}
            };
            return button;
        }

        body.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptHelp"), TextWrapping = TextWrapping.Wrap });
        var recipes = new ComboBox
        {
            Name = "TriggerScriptRecipe", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ScriptCustom"), EditorLocalization.Get("ScriptLoot"),
                EditorLocalization.Get("ScriptLevel"), EditorLocalization.Get("ScriptInteraction"),
                EditorLocalization.Get("ScriptCollectible"), EditorLocalization.Get("ScriptObjective"), EditorLocalization.Get("ScriptQuest"), EditorLocalization.Get("ScriptLockedPortal"), EditorLocalization.Get("ScriptExchange"), EditorLocalization.Get("ScriptSharedSwitch"), EditorLocalization.Get("ScriptCompositeGate"), EditorLocalization.Get("ScriptProgressZone"), EditorLocalization.Get("ScriptTimedActivation"), EditorLocalization.Get("ScriptStagedConversation"), EditorLocalization.Get("ScriptBranchConversation"), EditorLocalization.Get("ScriptChoicePortal"),EditorLocalization.Get("ScriptCraft"),EditorLocalization.Get("ScriptStorage") }, SelectedIndex = Math.Clamp(initialRecipe,0,17),IsEnabled=!lockRecipe
        };
        if(lockRecipe)body.Children.Add(new TextBlock{Text=EditorLocalization.Get("PresetGuidedRecipeLocked"),TextWrapping=TextWrapping.Wrap});
        body.Children.Add(recipes);
        var options = new StackPanel { Spacing = 6, IsVisible = false };
        var defaults = InteractionScriptSettings.Default;
        var keys = GraphInputKeys.All.ToArray();
        var key = new ComboBox { Name = "TriggerScriptKey", ItemsSource = keys, SelectedIndex = Array.IndexOf(keys, defaults.Key),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var amount = new TextBox { Name = "TriggerScriptAmount", Text = defaults.Amount.ToString(CultureInfo.InvariantCulture), MaxLength = 6 };
        var prefix = new TextBox { Name = "TriggerScriptPrefix", Text = defaults.Prefix, MaxLength = 160 };
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("GraphKeyPhysical") });
        options.Children.Add(key);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionStep") });
        options.Children.Add(amount);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionPrefix") });
        options.Children.Add(prefix);
        options.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionKeyHint"), TextWrapping = TextWrapping.Wrap, Opacity = .8 });
        body.Children.Add(options);
        var collect = new StackPanel { Spacing = 6, IsVisible = false };
        var collectDefaults = CollectibleScriptSettings.Default;
        var counter = new TextBox { Name = "TriggerCollectibleCounter", Text = collectDefaults.CounterKey, MaxLength = GraphSessionState.MaxKeyLength };
        var collectAmount = new TextBox { Name = "TriggerCollectibleAmount", Text = collectDefaults.Amount.ToString(CultureInfo.InvariantCulture), MaxLength = 6 };
        var collectPrefix = new TextBox { Name = "TriggerCollectiblePrefix", Text = collectDefaults.Prefix, MaxLength = 160 };
        var limitEnabled=new CheckBox{Name="TriggerCollectibleLimitEnabled",Content=EditorLocalization.Get("ScriptCollectibleLimitEnabled")};
        var capacity=new TextBox{Name="TriggerCollectibleCapacity",Text="10",MaxLength=7};
        var capacityPanel=new StackPanel{Spacing=5,IsVisible=false,Children={new TextBlock{Text=EditorLocalization.Get("ScriptCollectibleLimit"),TextWrapping=TextWrapping.Wrap},capacity,
            new TextBlock{Text=EditorLocalization.Get("ScriptCollectibleLimitHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8}}};
        var suggestions = new ComboBox { Name = "TriggerCollectibleSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptCollectibleSuggestions"), ItemsSource = (counterKeys ?? [])
                .Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        suggestions.IsVisible = suggestions.Items.Count != 0;
        var preview = new TextBlock { Name = "TriggerCollectiblePreview", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        var itemChoices=ProjectItems.Choices(projectItems??[]);
        var itemPicker=new ComboBox{Name="TriggerCollectibleItem",ItemsSource=itemChoices,SelectedIndex=0,IsVisible=itemChoices.Length>1,HorizontalAlignment=HorizontalAlignment.Stretch};
        collect.Children.Add(itemPicker);
        if(itemChoices.Length==1)collect.Children.Add(new TextBlock{Text=ProjectItems.L("Готовые предметы настраиваются в библиотеке предметов проекта.","Configure reusable items in the project item library."),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleCounter") });
        var counterProjectButton=ProjectKeyButton(counter);
        collect.Children.Add(counter); collect.Children.Add(suggestions);collect.Children.Add(counterProjectButton);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionStep") }); collect.Children.Add(collectAmount);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptInteractionPrefix") }); collect.Children.Add(collectPrefix);
        collect.Children.Add(limitEnabled);collect.Children.Add(capacityPanel);collect.Children.Add(preview);
        collect.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .8 });
        body.Children.Add(collect);
        var objective = new StackPanel { Spacing = 6, IsVisible = false };
        var goalDefaults = ObjectiveGateSettings.Default;
        var goalKey = new TextBox { Name = "TriggerObjectiveCounter", Text = goalDefaults.CounterKey, MaxLength = GraphSessionState.MaxKeyLength };
        var goalSuggestions = new ComboBox { Name = "TriggerObjectiveSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptCollectibleSuggestions"), ItemsSource = (counterKeys ?? [])
                .Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        goalSuggestions.IsVisible = goalSuggestions.Items.Count != 0;
        var threshold = new TextBox { Name = "TriggerObjectiveThreshold", Text = goalDefaults.Threshold.ToString(CultureInfo.InvariantCulture), MaxLength = 7 };
        var blockedText = new TextBox { Name = "TriggerObjectiveBlockedText", Text = goalDefaults.BlockMessage, MaxLength = 160 };
        var outcome = new ComboBox { Name = "TriggerObjectiveOutcome", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = new[] { EditorLocalization.Get("ScriptObjectiveWin"), EditorLocalization.Get("ScriptObjectiveTransition") }, SelectedIndex = 0 };
        var destination = new ComboBox { Name = "TriggerObjectiveDestination", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptObjectiveChooseScene"), ItemsSource = (destinations ?? []).ToArray(), SelectedIndex = -1 };
        var goalPreview = new TextBlock { Name = "TriggerObjectivePreview", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptCollectibleCounter") });
        objective.Children.Add(goalKey); objective.Children.Add(goalSuggestions);objective.Children.Add(ProjectKeyButton(goalKey));
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveThreshold") }); objective.Children.Add(threshold);
        var secondKey=new TextBox{Name="TriggerCompositeKey",Text="Switch.Enabled",MaxLength=GraphSessionState.MaxKeyLength};
        var secondSuggestions=new ComboBox{Name="TriggerCompositeSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,
            PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),ItemsSource=(counterKeys??[]).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        secondSuggestions.IsVisible=secondSuggestions.Items.Count!=0;
        var secondThreshold=new TextBox{Name="TriggerCompositeThreshold",Text="1",MaxLength=7};
        var conditionMode=new ComboBox{Name="TriggerCompositeMode",ItemsSource=new[]{EditorLocalization.Get("ScriptCompositeAll"),EditorLocalization.Get("ScriptCompositeAny")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var secondPanel=new StackPanel{Spacing=6,IsVisible=false,Children={
            new TextBlock{Text=EditorLocalization.Get("ScriptCompositeSecondKey")},secondKey,secondSuggestions,ProjectKeyButton(secondKey),
            new TextBlock{Text=EditorLocalization.Get("ScriptObjectiveThreshold")},secondThreshold,
            new TextBlock{Text=EditorLocalization.Get("ScriptCompositeMode")},conditionMode}};
        objective.Children.Add(secondPanel);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveBlockedText") }); objective.Children.Add(blockedText);
        objective.Children.Add(new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveOutcome") }); objective.Children.Add(outcome);
        objective.Children.Add(destination); objective.Children.Add(goalPreview);
        var objectiveHelp=new TextBlock { Text = EditorLocalization.Get("ScriptObjectiveHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        objective.Children.Add(objectiveHelp);
        body.Children.Add(objective);
        var quest = new StackPanel { Spacing = 6, IsVisible = false };
        var questDefaults = QuestTurnInSettings.Default;
        var questCounter = new TextBox { Name = "TriggerQuestCounter", Text = questDefaults.CounterKey, MaxLength = GraphSessionState.MaxKeyLength };
        var questSuggestions = new ComboBox { Name = "TriggerQuestSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = EditorLocalization.Get("ScriptCollectibleSuggestions"), ItemsSource = (counterKeys ?? [])
                .Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        questSuggestions.IsVisible = questSuggestions.Items.Count != 0;
        var requiredAmount = new TextBox { Name = "TriggerQuestRequired", Text = questDefaults.Required.ToString(CultureInfo.InvariantCulture), MaxLength = 7 };
        var completion = new TextBox { Name = "TriggerQuestCompletion", Text = questDefaults.CompletionKey, MaxLength = GraphSessionState.MaxKeyLength };
        var successText = new TextBox { Name = "TriggerQuestSuccess", Text = questDefaults.SuccessText, MaxLength = 160 };
        var freeKeys = new[] { new QuestKeyChoice(null,EditorLocalization.Get("GraphConsumableNoKey")) }.Concat(
            (questKeys??[]).Select(value=>new QuestKeyChoice(value,value))).ToArray();
        int eIndex=Array.FindIndex(freeKeys,choice=>choice.Key=="E");
        var questKey = new ComboBox { Name = "TriggerQuestKey", ItemsSource = freeKeys, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = eIndex>=0?eIndex:freeKeys.Length>1?1:0 };
        var freeButtons = new[] { new QuestButtonChoice(null,EditorLocalization.Get("GraphConsumableNoButton")) }.Concat(
            (questButtons??[]).Select(button=>new QuestButtonChoice(button.Id,PortalRepairWindow.Destination.Safe(button.Text)+" · "+button.Id.ToString("D")))).ToArray();
        var questButton = new ComboBox { Name = "TriggerQuestButton", ItemsSource = freeButtons, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = freeKeys.Length==1&&freeButtons.Length>1?1:0 };
        var questOutcome = new ComboBox { Name = "TriggerQuestOutcome", ItemsSource = new[] { EditorLocalization.Get("ScriptQuestStay"),
            EditorLocalization.Get("ScriptObjectiveWin"),EditorLocalization.Get("ScriptObjectiveTransition") }, SelectedIndex = 0,
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var questDestination = new ComboBox { Name = "TriggerQuestDestination", ItemsSource = (destinations??[]).ToArray(), SelectedIndex = -1,
            PlaceholderText = EditorLocalization.Get("ScriptObjectiveChooseScene"), HorizontalAlignment = HorizontalAlignment.Stretch };
        var questPreview = new TextBlock { Name = "TriggerQuestPreview", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        var numbers = new Grid { ColumnDefinitions = new("3*,2*"), ColumnSpacing = 8 };
        var counterPanel = new StackPanel { Spacing = 4, Children = { Label("ScriptCollectibleCounter"),questCounter,questSuggestions,ProjectKeyButton(questCounter) } };
        var amountLabel=Label("ScriptQuestRequired");
        var amountPanel = new StackPanel { Spacing = 4, Children = { amountLabel,requiredAmount } };
        Grid.SetColumn(amountPanel,1);numbers.Children.Add(counterPanel);numbers.Children.Add(amountPanel);quest.Children.Add(numbers);
        var completionLabel=Label("ScriptQuestCompletion");quest.Children.Add(completionLabel);quest.Children.Add(completion);
        var inputs = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 8 };
        var keyPanel = new StackPanel { Spacing = 4, Children = { Label("GraphConsumableKey"),questKey } };
        var buttonPanel = new StackPanel { Spacing = 4, Children = { Label("GraphConsumableButton"),questButton } };
        Grid.SetColumn(buttonPanel,1);inputs.Children.Add(keyPanel);inputs.Children.Add(buttonPanel);quest.Children.Add(inputs);
        var rewardPanel=new Grid { ColumnDefinitions=new("3*,2*"), ColumnSpacing=8 };
        var rewardKey=new TextBox { Name="TriggerQuestRewardKey", MaxLength=GraphSessionState.MaxKeyLength,
            PlaceholderText=EditorLocalization.Get("ScriptQuestRewardOptional") };
        var rewardAmount=new TextBox { Name="TriggerQuestRewardAmount", Text="1", MaxLength=7 };
        var rewardKeyLabel=Label("ScriptQuestRewardKey");
        var rewardKeyColumn=new StackPanel { Spacing=4, Children={rewardKeyLabel,rewardKey,ProjectKeyButton(rewardKey)} };
        var rewardAmountColumn=new StackPanel { Spacing=4, Children={Label("ScriptQuestRewardAmount"),rewardAmount} };
        Grid.SetColumn(rewardAmountColumn,1);rewardPanel.Children.Add(rewardKeyColumn);rewardPanel.Children.Add(rewardAmountColumn);
        quest.Children.Add(rewardPanel);
        var successLabel=Label("ScriptQuestSuccessText");quest.Children.Add(successLabel);quest.Children.Add(successText);
        var exchangeSuccess=new TextBox{Name="TriggerExchangeSuccess",Text=EditorLocalization.Get("ScriptExchangeDefaultSuccess"),MaxLength=160};
        quest.Children.Add(exchangeSuccess);
        var portalBlockLabel=Label("ScriptObjectiveBlockedText");
        var portalBlock=new TextBox{Name="TriggerLockedPortalBlockedText",Text=EditorLocalization.Get("ScriptLockedPortalBlocked"),MaxLength=160};
        quest.Children.Add(portalBlockLabel);quest.Children.Add(portalBlock);
        var outcomeLabel=Label("ScriptQuestOutcome");quest.Children.Add(outcomeLabel);quest.Children.Add(questOutcome);
        var portalDestinationLabel=Label("ScriptObjectiveTransition");quest.Children.Add(portalDestinationLabel);quest.Children.Add(questDestination);
        quest.Children.Add(questPreview);var questHelp=Label("ScriptQuestHelp");quest.Children.Add(questHelp);body.Children.Add(quest);
        var switchDefaults=SharedSwitchSettings.Default;
        var switchState=new TextBox{Name="TriggerSwitchState",Text=switchDefaults.StateKey,MaxLength=GraphSessionState.MaxKeyLength};
        var switchSuggestions=new ComboBox{Name="TriggerSwitchSuggestions",ItemsSource=(counterKeys??[]).Where(CollectibleScriptSettings.IsCounterKey)
            .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions")};
        switchSuggestions.IsVisible=switchSuggestions.Items.Count!=0;
        var switchKey=new ComboBox{Name="TriggerSwitchKey",ItemsSource=freeKeys,SelectedIndex=eIndex>=0?eIndex:freeKeys.Length>1?1:0};
        var switchButton=new ComboBox{Name="TriggerSwitchButton",ItemsSource=freeButtons,SelectedIndex=freeKeys.Length==1&&freeButtons.Length>1?1:0};
        var switchOn=new TextBox{Name="TriggerSwitchOn",Text=switchDefaults.OnText,MaxLength=160};
        var switchOff=new TextBox{Name="TriggerSwitchOff",Text=switchDefaults.OffText,MaxLength=160};
        var switchPreview=new TextBlock{Name="TriggerSwitchPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var switchPanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptSwitchState"),switchState,switchSuggestions,ProjectKeyButton(switchState),
            Label("GraphConsumableKey"),switchKey,Label("GraphConsumableButton"),switchButton,Label("ScriptSwitchOnText"),switchOn,
            Label("ScriptSwitchOffText"),switchOff,switchPreview,Label("ScriptSwitchHelp")}};
        body.Children.Add(switchPanel);
        var defaultsProgress=ProgressZoneSettings.Default;
        var progressKey=new TextBox{Name="TriggerProgressKey",Text=defaultsProgress.CounterKey,MaxLength=GraphSessionState.MaxKeyLength};
        var progressSuggestions=new ComboBox{Name="TriggerProgressSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),
            ItemsSource=(counterKeys??[]).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        progressSuggestions.IsVisible=progressSuggestions.Items.Count!=0;
        var progressTarget=new TextBox{Name="TriggerProgressTarget",Text=defaultsProgress.Target.ToString(CultureInfo.InvariantCulture),MaxLength=7};
        var progressGain=new TextBox{Name="TriggerProgressGain",Text=defaultsProgress.Gain.ToString(CultureInfo.InvariantCulture),MaxLength=7};
        var progressInterval=new TextBox{Name="TriggerProgressInterval",Text=defaultsProgress.IntervalTicks.ToString(CultureInfo.InvariantCulture),MaxLength=4};
        var progressEnter=new TextBox{Name="TriggerProgressEnter",Text=defaultsProgress.EnterText,MaxLength=160};
        var progressComplete=new TextBox{Name="TriggerProgressComplete",Text=defaultsProgress.CompleteText,MaxLength=160};
        var progressPreview=new TextBlock{Name="TriggerProgressPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var progressPanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptCollectibleCounter"),progressKey,progressSuggestions,ProjectKeyButton(progressKey),
            Label("ScriptProgressTarget"),progressTarget,Label("ScriptProgressGain"),progressGain,Label("ScriptProgressInterval"),progressInterval,
            Label("ScriptProgressEnter"),progressEnter,Label("ScriptProgressComplete"),progressComplete,progressPreview,Label("ScriptProgressHelp")}};
        body.Children.Add(progressPanel);
        var timedDefaults=TimedActivationSettings.Default;
        var timedKey=new TextBox{Name="TriggerTimedKey",Text=timedDefaults.RemainingKey,MaxLength=GraphSessionState.MaxKeyLength};
        var timedSuggestions=new ComboBox{Name="TriggerTimedSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),
            ItemsSource=(counterKeys??[]).Where(key=>CollectibleScriptSettings.IsCounterKey(key)&&occupiedKeys?.Contains(key)!=true).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        timedSuggestions.IsVisible=timedSuggestions.Items.Count!=0;
        var timedSeconds=new TextBox{Name="TriggerTimedSeconds",Text=timedDefaults.Seconds.ToString(CultureInfo.InvariantCulture),MaxLength=3};
        var timedInput=new ComboBox{Name="TriggerTimedInput",ItemsSource=freeKeys,SelectedIndex=eIndex>=0?eIndex:freeKeys.Length>1?1:0};
        var timedButton=new ComboBox{Name="TriggerTimedButton",ItemsSource=freeButtons,SelectedIndex=freeKeys.Length==1&&freeButtons.Length>1?1:0};
        var timedStart=new TextBox{Name="TriggerTimedStart",Text=timedDefaults.StartText,MaxLength=160};
        var timedEnd=new TextBox{Name="TriggerTimedEnd",Text=timedDefaults.EndText,MaxLength=160};
        var timedPreview=new TextBlock{Name="TriggerTimedPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var timedPanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptTimedKey"),timedKey,timedSuggestions,Label("ScriptTimedSeconds"),timedSeconds,
            Label("GraphConsumableKey"),timedInput,Label("GraphConsumableButton"),timedButton,Label("ScriptTimedStart"),timedStart,
            Label("ScriptTimedEnd"),timedEnd,timedPreview,Label("ScriptTimedHelp")}};
        body.Children.Add(timedPanel);
        var stagedDefaults=StagedConversationSettings.Default;
        var stagesKey=new TextBox{Name="TriggerStagesKey",Text=stagedDefaults.ProgressKey,MaxLength=GraphSessionState.MaxKeyLength};
        var stagesSuggestions=new ComboBox{Name="TriggerStagesSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),
            ItemsSource=(counterKeys??[]).Where(key=>CollectibleScriptSettings.IsCounterKey(key)&&occupiedKeys?.Contains(key)!=true).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        stagesSuggestions.IsVisible=stagesSuggestions.Items.Count!=0;
        var stagesCount=new ComboBox{Name="TriggerStagesCount",ItemsSource=new[]{2,3,4},SelectedIndex=1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var stagesInput=new ComboBox{Name="TriggerStagesInput",ItemsSource=freeKeys,SelectedIndex=eIndex>=0?eIndex:freeKeys.Length>1?1:0};
        var stagesButton=new ComboBox{Name="TriggerStagesButton",ItemsSource=freeButtons,SelectedIndex=freeKeys.Length==1&&freeButtons.Length>1?1:0};
        var stagesLines=Enumerable.Range(0,4).Select(i=>new TextBox{Name="TriggerStagesLine"+(i+1),Text=i<stagedDefaults.Lines.Length?stagedDefaults.Lines[i]:EditorLocalization.Get("ScriptStagesDefault4"),
            MaxLength=160}).ToArray();
        var stagesLinePanels=stagesLines.Select((line,i)=>new StackPanel{Spacing=4,Children={new TextBlock{Text=EditorLocalization.Format("ScriptStagesLine",i+1)},line}}).ToArray();
        var stagesRevisit=new TextBox{Name="TriggerStagesRevisit",Text=stagedDefaults.RevisitText,MaxLength=160};
        var stagesPreview=new TextBlock{Name="TriggerStagesPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var stagesPanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptStagesKey"),stagesKey,stagesSuggestions,Label("ScriptStagesCount"),stagesCount,
            Label("GraphConsumableKey"),stagesInput,Label("GraphConsumableButton"),stagesButton}};
        foreach(var linePanel in stagesLinePanels)stagesPanel.Children.Add(linePanel);
        stagesPanel.Children.Add(Label("ScriptStagesRevisit"));stagesPanel.Children.Add(stagesRevisit);stagesPanel.Children.Add(stagesPreview);stagesPanel.Children.Add(Label("ScriptStagesHelp"));
        body.Children.Add(stagesPanel);
        var branchDefaults=BranchConversationSettings.Default;
        var branchState=new TextBox{Name="TriggerBranchState",Text=branchDefaults.StateKey,MaxLength=GraphSessionState.MaxKeyLength};
        var branchPrompt=new TextBox{Name="TriggerBranchPrompt",Text=branchDefaults.Prompt,MaxLength=160};
        var branchFirst=new TextBox{Name="TriggerBranchFirst",Text=branchDefaults.FirstText,MaxLength=160};
        var branchSecond=new TextBox{Name="TriggerBranchSecond",Text=branchDefaults.SecondText,MaxLength=160};
        ComboBox BranchKey(string name,string preferred)=>new(){Name=name,ItemsSource=freeKeys,HorizontalAlignment=HorizontalAlignment.Stretch,
            SelectedIndex=Math.Max(0,Array.FindIndex(freeKeys,k=>k.Key==preferred))};
        var branchKey1=BranchKey("TriggerBranchKey1","1");var branchKey2=BranchKey("TriggerBranchKey2","2");
        var branchButton1=new ComboBox{Name="TriggerBranchButton1",ItemsSource=freeButtons,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var branchButton2=new ComboBox{Name="TriggerBranchButton2",ItemsSource=freeButtons,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var branchPreview=new TextBlock{Name="TriggerBranchPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var branchPanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptBranchState"),branchState,Label("ScriptBranchPromptLabel"),branchPrompt,
            Label("ScriptBranchFirst"),branchFirst,Label("GraphConsumableKey"),branchKey1,Label("GraphConsumableButton"),branchButton1,
            Label("ScriptBranchSecond"),branchSecond,Label("GraphConsumableKey"),branchKey2,Label("GraphConsumableButton"),branchButton2,
            branchPreview,Label("ScriptBranchHelp")}};
        body.Children.Add(branchPanel);
        var routeDefaults=ChoicePortalSettings.Default;
        var routeKey=new TextBox{Name="TriggerChoicePortalKey",Text=routeDefaults.ChoiceKey,MaxLength=GraphSessionState.MaxKeyLength};
        var routeSuggestions=new ComboBox{Name="TriggerChoicePortalSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),
            ItemsSource=(counterKeys??[]).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        routeSuggestions.IsVisible=routeSuggestions.Items.Count!=0;
        var routeFirst=new ComboBox{Name="TriggerChoicePortalFirst",ItemsSource=(destinations??[]).ToArray(),SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var routeSecond=new ComboBox{Name="TriggerChoicePortalSecond",ItemsSource=(destinations??[]).ToArray(),SelectedIndex=-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var routeBlock=new TextBox{Name="TriggerChoicePortalBlocked",Text=routeDefaults.BlockMessage,MaxLength=160};
        var routePreview=new TextBlock{Name="TriggerChoicePortalPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var routePanel=new StackPanel{Spacing=6,IsVisible=false,Children={Label("ScriptBranchState"),routeKey,routeSuggestions,ProjectKeyButton(routeKey),
            Label("ScriptChoicePortalFirst"),routeFirst,Label("ScriptChoicePortalSecond"),routeSecond,Label("ScriptChoicePortalBlockLabel"),routeBlock,routePreview,Label("ScriptChoicePortalHelp")}};
        body.Children.Add(routePanel);
        var craftDefaults=CraftingSettings.Default;
        TextBox CraftField(string name,string value,int maximum)=>new(){Name=name,Text=value,MaxLength=maximum};
        var craftFirst=CraftField("TriggerCraftFirstKey",craftDefaults.FirstKey,GraphSessionState.MaxKeyLength);
        var craftSecond=CraftField("TriggerCraftSecondKey",craftDefaults.SecondKey,GraphSessionState.MaxKeyLength);
        var craftOutput=CraftField("TriggerCraftOutputKey",craftDefaults.OutputKey,GraphSessionState.MaxKeyLength);
        var craftFirstAmount=CraftField("TriggerCraftFirstAmount",craftDefaults.FirstAmount.ToString(CultureInfo.InvariantCulture),7);
        var craftSecondAmount=CraftField("TriggerCraftSecondAmount",craftDefaults.SecondAmount.ToString(CultureInfo.InvariantCulture),7);
        var craftOutputAmount=CraftField("TriggerCraftOutputAmount",craftDefaults.OutputAmount.ToString(CultureInfo.InvariantCulture),7);
        var craftSuccess=CraftField("TriggerCraftSuccess",craftDefaults.SuccessText,160);
        var craftKey=new ComboBox{Name="TriggerCraftKey",ItemsSource=freeKeys,HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=eIndex>=0?eIndex:freeKeys.Length>1?1:0};
        var craftButton=new ComboBox{Name="TriggerCraftButton",ItemsSource=freeButtons,HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=freeKeys.Length==1&&freeButtons.Length>1?1:0};
        var craftPreview=new TextBlock{Name="TriggerCraftPreview",TextWrapping=TextWrapping.Wrap,Opacity=.8};
        var craftPanel=new StackPanel{Spacing=6,IsVisible=false};
        void CraftResource(string label,TextBox field,TextBox amountField,string pickerName)
        {
            craftPanel.Children.Add(Label(label));
            var catalogItem=new ComboBox{Name=pickerName,ItemsSource=itemChoices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=itemChoices.Length>1};
            craftPanel.Children.Add(catalogItem);
            var row=new Grid{ColumnDefinitions=new("*,82,Auto"),ColumnSpacing=6};
            row.Children.Add(field);Grid.SetColumn(amountField,1);row.Children.Add(amountField);
            var projectButton=ProjectKeyButton(field);Grid.SetColumn(projectButton,2);row.Children.Add(projectButton);craftPanel.Children.Add(row);
            var available=new ComboBox{ItemsSource=(counterKeys??[]).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                PlaceholderText=EditorLocalization.Get("ScriptCollectibleSuggestions"),HorizontalAlignment=HorizontalAlignment.Stretch};
            available.IsVisible=available.Items.Count>0;
            available.SelectionChanged+=(_,_)=>{if(!field.IsReadOnly&&available.SelectedItem is string value)field.Text=value;};
            craftPanel.Children.Add(available);
            catalogItem.SelectionChanged+=(_,_)=>{
                var item=(catalogItem.SelectedItem as ProjectItems.Choice)?.Item;
                field.IsReadOnly=item is not null;projectButton.IsEnabled=available.IsEnabled=item is null;
                if(item is not null)field.Text=item.QuantityKey;
                Validate();
            };
        }
        body.Children.Add(craftPanel);
        var storageDefaults=StorageTransferSettings.Default;
        var carryKey=CraftField("TriggerStorageCarry",storageDefaults.CarryKey,GraphSessionState.MaxKeyLength);
        var storedKey=CraftField("TriggerStorageStored",storageDefaults.StoredKey,GraphSessionState.MaxKeyLength);
        var carryCap=CraftField("TriggerStorageCarryCap","",7);carryCap.PlaceholderText=EditorLocalization.Get("ScriptStorageUnlimited");
        var storedCap=CraftField("TriggerStorageStoredCap","",7);storedCap.PlaceholderText=EditorLocalization.Get("ScriptStorageUnlimited");
        var storageAmount=CraftField("TriggerStorageAmount","1",7);
        var depositKey=BranchKey("TriggerStorageDepositKey","E");var withdrawKey=BranchKey("TriggerStorageWithdrawKey","Q");
        var depositButton=new ComboBox{Name="TriggerStorageDepositButton",ItemsSource=freeButtons,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var withdrawButton=new ComboBox{Name="TriggerStorageWithdrawButton",ItemsSource=freeButtons,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var storagePreview=new TextBlock{Name="TriggerStoragePreview",TextWrapping=TextWrapping.Wrap,Opacity=.9};
        var storagePanel=new StackPanel{Spacing=6,IsVisible=false};
        var storageItem=new ComboBox{Name="TriggerStorageItem",ItemsSource=itemChoices,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=itemChoices.Length>1};
        Button Stock(string label,TextBox field,TextBox cap)
        {
            storagePanel.Children.Add(Label(label));var row=new Grid{ColumnDefinitions=new("*,110,Auto"),ColumnSpacing=6};
            row.Children.Add(field);Grid.SetColumn(cap,1);row.Children.Add(cap);
            var projectButton=ProjectKeyButton(field);Grid.SetColumn(projectButton,2);row.Children.Add(projectButton);storagePanel.Children.Add(row);return projectButton;
        }
        void InputRow(string resource,ComboBox keyChoice,ComboBox buttonChoice)
        {
            storagePanel.Children.Add(Label(resource));
            var row=new Grid{ColumnDefinitions=new("120,*"),ColumnSpacing=6};row.Children.Add(keyChoice);Grid.SetColumn(buttonChoice,1);row.Children.Add(buttonChoice);storagePanel.Children.Add(row);
        }
        if(storageItem.IsVisible){storagePanel.Children.Add(new TextBlock{Text=ProjectItems.L("Предмет из библиотеки (необязательно)","Catalogue item (optional)")});storagePanel.Children.Add(storageItem);}
        var carryProjectButton=Stock("ScriptStorageCarry",carryKey,carryCap);Stock("ScriptStorageStored",storedKey,storedCap);
        storagePanel.Children.Add(Label("ScriptStorageAmount"));storagePanel.Children.Add(storageAmount);
        InputRow("ScriptStorageDepositInput",depositKey,depositButton);InputRow("ScriptStorageWithdrawInput",withdrawKey,withdrawButton);
        storagePanel.Children.Add(storagePreview);storagePanel.Children.Add(Label("ScriptStorageHelp"));body.Children.Add(storagePanel);
        static TextBlock Label(string resource)=>new(){Text=EditorLocalization.Get(resource),TextWrapping=TextWrapping.Wrap};

        var status = new TextBlock { Name = "TriggerScriptStatus", Foreground = Brushes.Gold, TextWrapping = TextWrapping.Wrap };
        body.Children.Add(projectKeyError);body.Children.Add(status);
        grid.Children.Add(new ScrollViewer { Content = body });
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8 };
        var cancel = new Button { Name = "TriggerScriptCancel", Content = EditorLocalization.Get("Cancel") };
        var apply = new Button { Name = "TriggerScriptApply", Content = EditorLocalization.Get("GraphEditor") };
        buttons.Children.Add(cancel); buttons.Children.Add(apply); Grid.SetRow(buttons, 1); grid.Children.Add(buttons);
        // Connect catalogue selection only after every control captured by Validate has been initialized.
        CraftResource("ScriptCraftFirst",craftFirst,craftFirstAmount,"TriggerCraftFirstItem");
        CraftResource("ScriptCraftSecond",craftSecond,craftSecondAmount,"TriggerCraftSecondItem");
        CraftResource("ScriptCraftOutput",craftOutput,craftOutputAmount,"TriggerCraftOutputItem");
        foreach(var control in new Control[]{Label("ScriptCraftSuccessText"),craftSuccess,Label("GraphConsumableKey"),craftKey,
            Label("GraphConsumableButton"),craftButton,craftPreview,Label("ScriptCraftHelp")})craftPanel.Children.Add(control);
        TriggerScriptSelection? Read()
        {
            int recipe = recipes.SelectedIndex;
            if(lockRecipe&&recipe!=initialRecipe)return null;
            if (recipe is < 0 or > 17) return null;
            if(recipe==17)
            {
                if(!canQuest||!int.TryParse(storageAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units))return null;
                bool Limit(TextBox box,out int? limit)
                {
                    limit=null;if(string.IsNullOrWhiteSpace(box.Text))return true;
                    if(!int.TryParse(box.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int parsed))return false;
                    limit=parsed;return true;
                }
                if(!Limit(carryCap,out int? carried)||!Limit(storedCap,out int? stored))return null;
                var storage=new StorageTransferSettings(carryKey.Text??"",storedKey.Text??"",units,carried,stored,
                    (depositKey.SelectedItem as QuestKeyChoice)?.Key,(depositButton.SelectedItem as QuestButtonChoice)?.Id,
                    (withdrawKey.SelectedItem as QuestKeyChoice)?.Key,(withdrawButton.SelectedItem as QuestButtonChoice)?.Id);
                if(storageItem.SelectedItem is ProjectItems.Choice{Item:{ } selected}&&
                    (storage.CarryKey!=selected.QuantityKey||storage.CarryCapacity!=selected.Capacity||
                     (projectItems??[]).Any(i=>i.QuantityKey==storage.StoredKey)))return null;
                return storage.IsValid&&storage.CatalogCapacityAllowed(projectItems??[])?new(recipe,null,StorageTransfer:storage):null;
            }
            if(recipe==16)
            {
                if(!canQuest||!int.TryParse(craftFirstAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int first)||
                    !int.TryParse(craftSecondAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int second)||
                    !int.TryParse(craftOutputAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int output))return null;
                ForgeItemDefinition? Item(string? key)=>(projectItems??[]).FirstOrDefault(i=>i.QuantityKey==key);
                var input1=Item(craftFirst.Text);var input2=Item(craftSecond.Text);var resultItem=Item(craftOutput.Text);
                if(input1?.Capacity is int cap1&&first>cap1||input2?.Capacity is int cap2&&second>cap2)return null;
                var craft=new CraftingSettings(craftFirst.Text??"",first,craftSecond.Text??"",second,craftOutput.Text??"",output,craftSuccess.Text??"",
                    (craftKey.SelectedItem as QuestKeyChoice)?.Key,(craftButton.SelectedItem as QuestButtonChoice)?.Id,
                    resultItem is null?null:resultItem.Capacity??int.MaxValue);
                return craft.IsValid?new(recipe,null,Crafting:craft):null;
            }
            if(recipe==15)
            {
                if(!canObjective||routeFirst.SelectedItem is not PortalRepairWindow.Destination first||routeSecond.SelectedItem is not PortalRepairWindow.Destination second)return null;
                var route=new ChoicePortalSettings(routeKey.Text??"",first.Id,second.Id,routeBlock.Text??"");
                return route.IsValid?new(recipe,null,ChoicePortal:route):null;
            }
            if(recipe==14)
            {
                if(!canQuest||occupiedKeys?.Contains(branchState.Text??"")==true)return null;
                var branch=new BranchConversationSettings(branchState.Text??"",branchPrompt.Text??"",branchFirst.Text??"",branchSecond.Text??"",
                    (branchKey1.SelectedItem as QuestKeyChoice)?.Key,(branchButton1.SelectedItem as QuestButtonChoice)?.Id,
                    (branchKey2.SelectedItem as QuestKeyChoice)?.Key,(branchButton2.SelectedItem as QuestButtonChoice)?.Id);
                return branch.IsValid?new(recipe,null,BranchConversation:branch):null;
            }
            if(recipe==13)
            {
                if(!canQuest||occupiedKeys?.Contains(stagesKey.Text??"")==true||stagesCount.SelectedItem is not int count||count is <2 or >4)return null;
                var staged=new StagedConversationSettings(stagesKey.Text??"",stagesLines.Take(count).Select(t=>t.Text??"").ToArray(),stagesRevisit.Text??"",
                    (stagesInput.SelectedItem as QuestKeyChoice)?.Key,(stagesButton.SelectedItem as QuestButtonChoice)?.Id);
                return staged.IsValid?new(recipe,null,StagedConversation:staged):null;
            }
            if(recipe==12)
            {
                if(!canQuest||occupiedKeys?.Contains(timedKey.Text??"")==true||
                    !int.TryParse(timedSeconds.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int seconds))return null;
                var timed=new TimedActivationSettings(timedKey.Text??"",seconds,timedStart.Text??"",timedEnd.Text??"",
                    (timedInput.SelectedItem as QuestKeyChoice)?.Key,(timedButton.SelectedItem as QuestButtonChoice)?.Id);
                return timed.IsValid?new(recipe,null,TimedActivation:timed):null;
            }
            if(recipe==11)
            {
                if(!canQuest||!int.TryParse(progressTarget.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int cap)||
                    !int.TryParse(progressGain.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int gain)||
                    !int.TryParse(progressInterval.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int ticks))return null;
                var progress=new ProgressZoneSettings(progressKey.Text??"",cap,gain,ticks,progressEnter.Text??"",progressComplete.Text??"");
                return progress.IsValid?new(recipe,null,ProgressZone:progress):null;
            }
            if(recipe==9)
            {
                var toggle=new SharedSwitchSettings(switchState.Text??"",switchOn.Text??"",switchOff.Text??"",
                    (switchKey.SelectedItem as QuestKeyChoice)?.Key,(switchButton.SelectedItem as QuestButtonChoice)?.Id);
                return canQuest&&toggle.IsValid?new(recipe,null,SharedSwitch:toggle):null;
            }
            if(recipe==7)
            {
                if(!canQuest||!int.TryParse(requiredAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units)||
                    questDestination.SelectedItem is not PortalRepairWindow.Destination target)return null;
                var portal=new LockedPortalSettings(questCounter.Text??"",units,portalBlock.Text??"",
                    (questKey.SelectedItem as QuestKeyChoice)?.Key,(questButton.SelectedItem as QuestButtonChoice)?.Id,target.Id);
                return portal.IsValid?new(recipe,null,LockedPortal:portal):null;
            }
            if (recipe is 6 or 8)
            {
                if(!canQuest||!int.TryParse(requiredAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int units)||
                    recipe==6&&(questOutcome.SelectedIndex is <0 or >2))return null;
                bool exchange=recipe==8;
                var action=exchange?QuestTurnInAction.Stay:(QuestTurnInAction)questOutcome.SelectedIndex;
                var target=action==QuestTurnInAction.ChangeScene?(questDestination.SelectedItem as PortalRepairWindow.Destination)?.Id:null;
                string? reward=string.IsNullOrEmpty(rewardKey.Text)?null:rewardKey.Text;
                int award=0;
                if(reward is not null&&!int.TryParse(rewardAmount.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out award))return null;
                var delivery=new QuestTurnInSettings(questCounter.Text??"",units,exchange?"":completion.Text??"",exchange?exchangeSuccess.Text??"":successText.Text??"",
                    (questKey.SelectedItem as QuestKeyChoice)?.Key,(questButton.SelectedItem as QuestButtonChoice)?.Id,action,target,reward,award,exchange);
                return delivery.IsValid?new(recipe,null,Quest:delivery):null;
            }
            if (recipe is 5 or 10)
            {
                if (!canObjective || !int.TryParse(threshold.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int required)
                    || outcome.SelectedIndex is < 0 or > 1) return null;
                var action = outcome.SelectedIndex == 0 ? ObjectiveGateAction.Win : ObjectiveGateAction.ChangeScene;
                var target = action == ObjectiveGateAction.ChangeScene ? (destination.SelectedItem as PortalRepairWindow.Destination)?.Id : null;
                if(recipe==10)
                {
                    if(!int.TryParse(secondThreshold.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int secondRequired)||conditionMode.SelectedIndex is <0 or >1)return null;
                    var composite=new CompositeGateSettings(goalKey.Text??"",required,secondKey.Text??"",secondRequired,blockedText.Text??"",action,target,conditionMode.SelectedIndex==0);
                    return composite.IsValid?new(recipe,null,CompositeGate:composite):null;
                }
                var gate = new ObjectiveGateSettings(goalKey.Text ?? "", required, blockedText.Text ?? "", action, target);
                return gate.IsValid ? new(recipe, null, null, gate) : null;
            }
            if (recipe == 4)
            {
                if (!canCollect || !int.TryParse(collectAmount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int add))
                    return null;
                int? limit=null;
                if(limitEnabled.IsChecked==true)
                {
                    if(!int.TryParse(capacity.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int parsed))return null;
                    limit=parsed;
                }
                var collectible = itemPicker.SelectedItem is ProjectItems.Choice{Item:{ } linked}?linked.Pickup():new CollectibleScriptSettings(counter.Text ?? "", add, collectPrefix.Text ?? "",limit);
                return collectible.IsValid ? new(recipe, null, collectible) : null;
            }
            if (recipe != 3) return new(recipe, null);
            if (key.SelectedItem is not string value || !int.TryParse(amount.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int step))
                return null;
            var settings = new InteractionScriptSettings(value, step, prefix.Text ?? "");
            return settings.IsValid ? new(recipe, settings) : null;
        }
        void Validate()
        {
            options.IsVisible = recipes.SelectedIndex == 3;
            collect.IsVisible = recipes.SelectedIndex == 4;capacityPanel.IsVisible=limitEnabled.IsChecked==true;
            objective.IsVisible = recipes.SelectedIndex is 5 or 10;
            bool composite=recipes.SelectedIndex==10;
            secondPanel.IsVisible=composite;
            objectiveHelp.Text=EditorLocalization.Get(composite?(conditionMode.SelectedIndex==1?"ScriptCompositeAnyHelp":"ScriptCompositeHelp"):"ScriptObjectiveHelp");
            switchPanel.IsVisible=recipes.SelectedIndex==9;
            progressPanel.IsVisible=recipes.SelectedIndex==11;
            timedPanel.IsVisible=recipes.SelectedIndex==12;
            stagesPanel.IsVisible=recipes.SelectedIndex==13;
            branchPanel.IsVisible=recipes.SelectedIndex==14;
            routePanel.IsVisible=recipes.SelectedIndex==15;
            craftPanel.IsVisible=recipes.SelectedIndex==16;storagePanel.IsVisible=recipes.SelectedIndex==17;
            for(int i=0;i<stagesLinePanels.Length;i++)stagesLinePanels[i].IsVisible=stagesCount.SelectedItem is int lineCount&&i<lineCount;
            bool portal=recipes.SelectedIndex==7;
            bool exchange=recipes.SelectedIndex==8;
            quest.IsVisible=recipes.SelectedIndex is 6 or 7 or 8;
            completionLabel.IsVisible=completion.IsVisible=successText.IsVisible=outcomeLabel.IsVisible=questOutcome.IsVisible=!portal&&!exchange;
            successLabel.IsVisible=!portal;
            exchangeSuccess.IsVisible=exchange;
            successLabel.Text=EditorLocalization.Get(exchange?"ScriptExchangeSuccessText":"ScriptQuestSuccessText");
            rewardKey.PlaceholderText=EditorLocalization.Get(exchange?"ScriptExchangeRewardRequired":"ScriptQuestRewardOptional");
            rewardKeyLabel.Text=EditorLocalization.Get(exchange?"ScriptExchangeRewardKey":"ScriptQuestRewardKey");
            portalBlockLabel.IsVisible=portalBlock.IsVisible=portalDestinationLabel.IsVisible=portal;
            rewardPanel.IsVisible=!portal;
            rewardAmount.IsEnabled=!string.IsNullOrEmpty(rewardKey.Text);
            amountLabel.Text=EditorLocalization.Get(portal?"ScriptLockedPortalRequired":exchange?"ScriptExchangePrice":"ScriptQuestRequired");
            questHelp.Text=EditorLocalization.Get(portal?"ScriptLockedPortalHelp":exchange?"ScriptExchangeHelp":"ScriptQuestHelp");
            questDestination.IsVisible=quest.IsVisible&&(portal||!exchange&&questOutcome.SelectedIndex==2);
            destination.IsVisible = objective.IsVisible && outcome.SelectedIndex == 1;
            var result = Read();
            apply.IsEnabled = result is not null;
            preview.Text = result?.Collectible is { } item
                ? EditorLocalization.Format("ScriptCollectiblePreview", item.Amount, item.CounterKey)+(item.Capacity is int cap?"\n"+EditorLocalization.Format("ScriptCollectibleLimitPreview",cap,cap-item.Amount):"") : "";
            goalPreview.Text = result?.CompositeGate is { } both
                ? EditorLocalization.Format(both.RequireBoth?"ScriptCompositePreview":"ScriptCompositeAnyPreview",both.FirstKey,both.FirstThreshold,both.SecondKey,both.SecondThreshold,
                    both.Action==ObjectiveGateAction.Win?EditorLocalization.Get("ScriptObjectiveWin"):(destination.SelectedItem as PortalRepairWindow.Destination)?.ToString()??"",
                    both.BlockMessage)
                : result?.Objective is { } gate
                ? EditorLocalization.Format("ScriptObjectivePreview", gate.CounterKey, gate.Threshold,
                    gate.Action == ObjectiveGateAction.Win ? EditorLocalization.Get("ScriptObjectiveWin") :
                    (destination.SelectedItem as PortalRepairWindow.Destination)?.ToString() ?? "",
                    gate.FailurePrefix) : "";
            questPreview.Text = result?.Quest is {Repeatable:true} trade ? EditorLocalization.Format("ScriptExchangePreview",
                string.Join(" / ",new[]{trade.Key,trade.Button.HasValue?(questButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                trade.CounterKey,trade.Required,trade.RewardKey ?? "",trade.RewardAmount,trade.SuccessText)
                : result?.Quest is { } delivery ? EditorLocalization.Format("ScriptQuestPreview",
                string.Join(" / ",new[]{delivery.Key,delivery.Button.HasValue?(questButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                delivery.CounterKey,delivery.Required,delivery.CompletionKey,
                delivery.Action switch { QuestTurnInAction.Stay=>EditorLocalization.Get("ScriptQuestStay"),
                    QuestTurnInAction.Win=>EditorLocalization.Get("ScriptObjectiveWin"),_=>questDestination.SelectedItem?.ToString()??"" },
                delivery.SuccessText)+(delivery.RewardKey is { } reward ? "\n"+EditorLocalization.Format("ScriptQuestRewardPreview",reward,delivery.RewardAmount):""): result?.LockedPortal is { } access ? EditorLocalization.Format("ScriptLockedPortalPreview",
                string.Join(" / ",new[]{access.Key,access.Button.HasValue?(questButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                access.CounterKey,access.Required,questDestination.SelectedItem?.ToString()??"",access.BlockMessage):"";
            switchPreview.Text=result?.SharedSwitch is { } toggle?EditorLocalization.Format("ScriptSwitchPreview",
                string.Join(" / ",new[]{toggle.Key,toggle.Button.HasValue?(switchButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                toggle.StateKey,toggle.OnText,toggle.OffText):"";
            progressPreview.Text=result?.ProgressZone is { } progress?EditorLocalization.Format("ScriptProgressPreview",progress.CounterKey,progress.Gain,progress.Target,
                progress.IntervalTicks,(progress.IntervalTicks/60d).ToString("0.##",CultureInfo.CurrentCulture),progress.EnterText,progress.CompleteText):"";
            timedPreview.Text=result?.TimedActivation is { } timed?EditorLocalization.Format("ScriptTimedPreview",
                string.Join(" / ",new[]{timed.Key,timed.Button.HasValue?(timedButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                timed.RemainingKey,timed.Seconds,timed.StartText,timed.EndText):"";
            stagesPreview.Text=result?.StagedConversation is { } staged?EditorLocalization.Format("ScriptStagesPreview",
                string.Join(" / ",new[]{staged.Key,staged.Button.HasValue?(stagesButton.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>()),
                staged.ProgressKey,staged.Lines.Length,staged.RevisitText)+"\n"+string.Join("\n",staged.Lines.Select((line,i)=>(i+1)+". "+line)):"";
            string BranchInput(string? key,ComboBox button)=>string.Join(" / ",new[]{key,(button.SelectedItem as QuestButtonChoice)?.Id is not null?(button.SelectedItem as QuestButtonChoice)?.Label:null}.OfType<string>());
            branchPreview.Text=result?.BranchConversation is {} branch?EditorLocalization.Format("ScriptBranchPreview",branch.StateKey,branch.Prompt,
                BranchInput(branch.FirstKey,branchButton1),branch.FirstText,BranchInput(branch.SecondKey,branchButton2),branch.SecondText):"";
            routePreview.Text=result?.ChoicePortal is {} route?EditorLocalization.Format("ScriptChoicePortalPreview",route.ChoiceKey,
                routeFirst.SelectedItem?.ToString()??"",routeSecond.SelectedItem?.ToString()??"",route.BlockMessage):"";
            craftPreview.Text=result?.Crafting is {} craft?EditorLocalization.Format("ScriptCraftPreview",
                BranchInput(craft.Key,craftButton),craft.FirstKey,craft.FirstAmount,craft.SecondKey,craft.SecondAmount,
                craft.OutputKey,craft.OutputAmount,craft.SuccessText)+(craft.OutputCapacity.HasValue?
                    "\n"+ProjectItems.L("Вместимость результата: ","Output capacity: ")+(craft.Capacity==int.MaxValue?"∞":craft.Capacity.ToString(CultureInfo.InvariantCulture)):""):"";
            storagePreview.Text=result?.StorageTransfer is {} storage?EditorLocalization.Format("ScriptStoragePreview",storage.Amount,storage.CarryKey,storage.StoredKey,
                storage.Input(true,true),storage.Input(false,true),storage.Limit(true)-storage.Amount,storage.Limit(false)-storage.Amount)+
                (storageItem.SelectedItem is ProjectItems.Choice{Item:{ } selectedItem}?"\n"+ProjectItems.L("Предмет: ","Item: ")+selectedItem.Name:""):"";
            status.Text = apply.IsEnabled ? "" : EditorLocalization.Get(recipes.SelectedIndex switch
            {
                17 => !canQuest?"ScriptQuestUnavailable":"ScriptStorageInvalid",
                16 => !canQuest?"ScriptQuestUnavailable":"ScriptCraftInvalid",
                4 => canCollect ? limitEnabled.IsChecked==true?"ScriptCollectibleLimitInvalid":"ScriptCollectibleInvalid" : "ScriptCollectibleIneligible",
                5 => !canObjective ? "ScriptObjectiveIneligible" : outcome.SelectedIndex == 1 && destination.SelectedItem is null
                    ? "ScriptObjectiveChooseScene" : "ScriptObjectiveInvalid",
                6 => !canQuest ? "ScriptQuestUnavailable" : questOutcome.SelectedIndex==2&&questDestination.SelectedItem is null
                    ? "ScriptObjectiveChooseScene" : "ScriptQuestInvalid",
                15 => !canObjective?"ScriptObjectiveIneligible":"ScriptChoicePortalInvalid",
                14 => !canQuest||occupiedKeys?.Contains(branchState.Text??"")==true?"ScriptBranchUnavailable":"ScriptBranchInvalid",
                13 => !canQuest||occupiedKeys?.Contains(stagesKey.Text??"")==true?"ScriptStagesUnavailable":"ScriptStagesInvalid",
                12 => !canQuest||occupiedKeys?.Contains(timedKey.Text??"")==true?"ScriptTimedUnavailable":"ScriptTimedInvalid",
                11 => !canQuest?"ScriptQuestUnavailable":"ScriptProgressInvalid",
                10 => !canObjective?"ScriptObjectiveIneligible":outcome.SelectedIndex==1&&destination.SelectedItem is null?"ScriptObjectiveChooseScene":"ScriptCompositeInvalid",
                9 => !canQuest?"ScriptQuestUnavailable":"ScriptSwitchInvalid",
                8 => !canQuest?"ScriptQuestUnavailable":"ScriptExchangeInvalid",
                7 => !canQuest?"ScriptQuestUnavailable":questDestination.SelectedItem is null?"ScriptObjectiveChooseScene":"ScriptLockedPortalInvalid",
                _ => "ScriptInteractionInvalid"
            });
        }
        recipes.SelectionChanged += (_, _) => Validate(); key.SelectionChanged += (_, _) => Validate();
        amount.TextChanged += (_, _) => Validate(); prefix.TextChanged += (_, _) => Validate();
        counter.TextChanged += (_, _) => Validate(); collectAmount.TextChanged += (_, _) => Validate(); collectPrefix.TextChanged += (_, _) => Validate();limitEnabled.IsCheckedChanged+=(_,_)=>{if(limitEnabled.IsChecked==true&&Height<600)Height=600;Validate();};capacity.TextChanged+=(_,_)=>Validate();
        suggestions.SelectionChanged += (_, _) => { if (suggestions.SelectedItem is string value) counter.Text = value; };
        itemPicker.SelectionChanged+=(_,_)=>
        {
            bool manual=itemPicker.SelectedItem is not ProjectItems.Choice{Item:not null};
            if(itemPicker.SelectedItem is ProjectItems.Choice{Item:{ } item})
            {
                var pick=item.Pickup();counter.Text=pick.CounterKey;collectAmount.Text=pick.Amount.ToString(CultureInfo.InvariantCulture);
                collectPrefix.Text=pick.Prefix;limitEnabled.IsChecked=pick.Capacity.HasValue;capacity.Text=(pick.Capacity??10).ToString(CultureInfo.InvariantCulture);
            }
            counter.IsReadOnly=!manual;collectAmount.IsReadOnly=!manual;collectPrefix.IsReadOnly=!manual;
            suggestions.IsEnabled=manual;counterProjectButton.IsEnabled=manual;limitEnabled.IsEnabled=manual;capacity.IsReadOnly=!manual;Validate();
        };
        goalSuggestions.SelectionChanged += (_, _) => { if (goalSuggestions.SelectedItem is string value) goalKey.Text = value; };
        secondSuggestions.SelectionChanged+=(_,_)=>{if(secondSuggestions.SelectedItem is string value)secondKey.Text=value;};
        secondKey.TextChanged+=(_,_)=>Validate();secondThreshold.TextChanged+=(_,_)=>Validate();conditionMode.SelectionChanged+=(_,_)=>Validate();
        goalKey.TextChanged += (_, _) => Validate(); threshold.TextChanged += (_, _) => Validate(); blockedText.TextChanged += (_, _) => Validate();
        outcome.SelectionChanged += (_, _) => Validate(); destination.SelectionChanged += (_, _) => Validate();
        questSuggestions.SelectionChanged+=(_,_)=>{if(questSuggestions.SelectedItem is string value)questCounter.Text=value;};
        questCounter.TextChanged+=(_,_)=>Validate();requiredAmount.TextChanged+=(_,_)=>Validate();completion.TextChanged+=(_,_)=>Validate();successText.TextChanged+=(_,_)=>Validate();
        routeSuggestions.SelectionChanged+=(_,_)=>{if(routeSuggestions.SelectedItem is string value)routeKey.Text=value;};
        routeKey.TextChanged+=(_,_)=>Validate();routeBlock.TextChanged+=(_,_)=>Validate();
        routeFirst.SelectionChanged+=(_,_)=>Validate();routeSecond.SelectionChanged+=(_,_)=>Validate();
        foreach(var field in new[]{branchState,branchPrompt,branchFirst,branchSecond})field.TextChanged+=(_,_)=>Validate();
        foreach(var field in new[]{branchKey1,branchKey2,branchButton1,branchButton2})field.SelectionChanged+=(_,_)=>Validate();
        stagesSuggestions.SelectionChanged+=(_,_)=>{if(stagesSuggestions.SelectedItem is string value)stagesKey.Text=value;};
        stagesKey.TextChanged+=(_,_)=>Validate();stagesCount.SelectionChanged+=(_,_)=>Validate();stagesRevisit.TextChanged+=(_,_)=>Validate();
        stagesInput.SelectionChanged+=(_,_)=>Validate();stagesButton.SelectionChanged+=(_,_)=>Validate();
        foreach(var line in stagesLines)line.TextChanged+=(_,_)=>Validate();
        timedSuggestions.SelectionChanged+=(_,_)=>{if(timedSuggestions.SelectedItem is string value)timedKey.Text=value;};
        timedKey.TextChanged+=(_,_)=>Validate();timedSeconds.TextChanged+=(_,_)=>Validate();timedStart.TextChanged+=(_,_)=>Validate();timedEnd.TextChanged+=(_,_)=>Validate();
        timedInput.SelectionChanged+=(_,_)=>Validate();timedButton.SelectionChanged+=(_,_)=>Validate();
        progressSuggestions.SelectionChanged+=(_,_)=>{if(progressSuggestions.SelectedItem is string value)progressKey.Text=value;};
        progressKey.TextChanged+=(_,_)=>Validate();progressTarget.TextChanged+=(_,_)=>Validate();progressGain.TextChanged+=(_,_)=>Validate();
        progressInterval.TextChanged+=(_,_)=>Validate();progressEnter.TextChanged+=(_,_)=>Validate();progressComplete.TextChanged+=(_,_)=>Validate();
        switchSuggestions.SelectionChanged+=(_,_)=>{if(switchSuggestions.SelectedItem is string value)switchState.Text=value;};
        switchState.TextChanged+=(_,_)=>Validate();switchOn.TextChanged+=(_,_)=>Validate();switchOff.TextChanged+=(_,_)=>Validate();
        switchKey.SelectionChanged+=(_,_)=>Validate();switchButton.SelectionChanged+=(_,_)=>Validate();
        foreach(var field in new[]{craftFirst,craftSecond,craftOutput,craftFirstAmount,craftSecondAmount,craftOutputAmount,craftSuccess})
            field.TextChanged+=(_,_)=>Validate();
        craftKey.SelectionChanged+=(_,_)=>Validate();craftButton.SelectionChanged+=(_,_)=>Validate();
        bool linkedStorage=false;string? manualCarry=null,manualCapacity=null,manualStored=null;
        storageItem.SelectionChanged+=(_,_)=>{
            var item=(storageItem.SelectedItem as ProjectItems.Choice)?.Item;
            carryKey.IsReadOnly=carryCap.IsReadOnly=item is not null;carryProjectButton.IsEnabled=item is null;
            if(item is not null){
                if(!linkedStorage){manualCarry=carryKey.Text;manualCapacity=carryCap.Text;manualStored=storedKey.Text;}
                linkedStorage=true;carryKey.Text=item.QuantityKey;carryCap.Text=item.Capacity?.ToString(CultureInfo.InvariantCulture)??"";
                if(storageOwner is Guid owner&&storedKey.Text==storageDefaults.StoredKey)storedKey.Text="Storage."+owner.ToString("N");
            }else if(linkedStorage){linkedStorage=false;carryKey.Text=manualCarry;carryCap.Text=manualCapacity;storedKey.Text=manualStored;}

            Validate();
        };
        foreach(var field in new[]{carryKey,storedKey,carryCap,storedCap,storageAmount})field.TextChanged+=(_,_)=>Validate();
        foreach(var control in new[]{depositKey,depositButton,withdrawKey,withdrawButton})control.SelectionChanged+=(_,_)=>Validate();
        exchangeSuccess.TextChanged+=(_,_)=>Validate();rewardKey.TextChanged+=(_,_)=>Validate();rewardAmount.TextChanged+=(_,_)=>Validate();
        portalBlock.TextChanged+=(_,_)=>Validate();questKey.SelectionChanged+=(_,_)=>Validate();questButton.SelectionChanged+=(_,_)=>Validate();
        questOutcome.SelectionChanged+=(_,_)=>Validate();questDestination.SelectionChanged+=(_,_)=>Validate();
        recipes.SelectionChanged+=(_,_)=>{if((recipes.SelectedIndex is 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 16 or 17)&&Height<650)Height=650;};
        cancel.Click += (_, _) => Close();
        apply.Click += (_, _) => { if (Read() is { } result) Close(result); };
        if(initialRecipe is 6 or 7 or 8 or 9 or 10 or 11 or 12 or 13 or 16 or 17)Height=Math.Max(Height,650);
        Content = grid; Validate();
    }

    private sealed record QuestKeyChoice(string? Key,string Label){public override string ToString()=>Label;}
    private sealed record QuestButtonChoice(Guid? Id,string Label){public override string ToString()=>Label;}
}
