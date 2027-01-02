using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Open a compact workspace settings dialog without modifying the graph.</summary>
    private async Task<GraphWorkspacePreferences?> EditWorkspaceAsync(bool paletteVisible,bool creationVisible,bool canvasVisible)
    {
        var dialog = new Window { Title = T("GraphWorkspaceSettings"), Width = 480, Height = 610,
            MinHeight = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(14) };
        dialog.Content = new ScrollViewer { Content = body };
        body.Children.Add(Label(T("StudioDefaultBars"),true));
        var paletteBar=new CheckBox { Content=T("StudioPalette"), IsChecked=paletteVisible };
        var creationBar=new CheckBox { Content=T("StudioCreation"), IsChecked=creationVisible };
        var canvasBar=new CheckBox { Content=T("GraphMoreTools"), IsChecked=canvasVisible };
        var bars=new WrapPanel { Children={paletteBar,creationBar,canvasBar} };
        body.Children.Add(bars);
        var categories = new CheckBox[PaletteCategories.Length - 2];
        body.Children.Add(Label(T("GraphVisibleCategories"), true));
        for (int i = 0; i < categories.Length; i++)
        {
            categories[i] = new CheckBox { Content = T(PaletteCategories[i + 1]), IsChecked = !_workspace.HiddenCategories.Contains(i + 1) };
            body.Children.Add(categories[i]);
        }
        var favorites = _workspace.Favorites.ToHashSet(StringComparer.Ordinal);
        var layouts = _workspace.PortLayouts.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var types = SceneGraphDraft.Types.Select(t => new PaletteChoice(t, T(PaletteCategories[PaletteCategory(t)]) + " · " + NodeLabel(t))).ToArray();
        var typePicker = new ComboBox { ItemsSource = types, HorizontalAlignment = HorizontalAlignment.Stretch };
        var favorite = new CheckBox { Content = T("GraphFavorite") };
        var ports = new ListBox { Height = 85 };
        var side = new ComboBox { ItemsSource = GraphWorkspacePreferences.Sides.Select(s => new PortSide(s, T("GraphSide" + s))).ToArray(),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var up = new Button { Content = "↑" };
        var down = new Button { Content = "↓" };
        var reset = new Button { Content = T("GraphResetPorts") };
        body.Children.Add(Label(T("GraphNodeType"), true)); body.Children.Add(typePicker); body.Children.Add(favorite);
        body.Children.Add(Label(T("GraphPortLayout"), true)); body.Children.Add(ports); body.Children.Add(side);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        actions.Children.Add(up); actions.Children.Add(down); actions.Children.Add(reset); body.Children.Add(actions);
        string? active = null;
        List<string> current = [];
        bool changing = false;
        void ShowPorts(int index)
        {
            changing = true;
            ports.ItemsSource = current.Select(item =>
            {
                var parts = item.Split(':');
                return new PortSide(item, PortLabel(parts[0]) + " · " + T("GraphSide" + parts[1]));
            }).ToArray();
            ports.SelectedIndex = index >= 0 && index < current.Count ? index : current.Count > 0 ? 0 : -1;
            var selected = ports.SelectedIndex;
            side.SelectedIndex = selected >= 0 ? Array.IndexOf(GraphWorkspacePreferences.Sides, current[selected].Split(':')[1]) : -1;
            side.IsEnabled = up.IsEnabled = down.IsEnabled = selected >= 0;
            changing = false;
        }
        void StorePorts()
        {
            if (active is not null) layouts[active] = current.ToArray();
        }
        typePicker.SelectionChanged += (_, _) =>
        {
            if (changing || typePicker.SelectedItem is not PaletteChoice selected) return;
            StorePorts(); active = selected.Type;
            changing = true; favorite.IsChecked = favorites.Contains(active); changing = false;
            current = (layouts.TryGetValue(active, out var saved) && GraphWorkspacePreferences.ValidLayout(active, saved)
                ? saved : new GraphWorkspacePreferences().Layout(active)).ToList();
            ShowPorts(0);
        };
        favorite.IsCheckedChanged += (_, _) =>
        {
            if (changing || active is null) return;
            if (favorite.IsChecked == true) favorites.Add(active); else favorites.Remove(active);
        };
        ports.SelectionChanged += (_, _) => { if (!changing) ShowSide(); };
        void ShowSide()
        {
            changing = true;
            int index = ports.SelectedIndex;
            side.SelectedIndex = index >= 0 && index < current.Count ? Array.IndexOf(GraphWorkspacePreferences.Sides, current[index].Split(':')[1]) : -1;
            side.IsEnabled = up.IsEnabled = down.IsEnabled = index >= 0;
            changing = false;
        }
        side.SelectionChanged += (_, _) =>
        {
            int index = ports.SelectedIndex;
            if (changing || index < 0 || index >= current.Count || side.SelectedItem is not PortSide chosen) return;
            current[index] = current[index].Split(':')[0] + ":" + chosen.Key;
            StorePorts(); ShowPorts(index);
        };
        void Move(int delta)
        {
            int index = ports.SelectedIndex, next = index + delta;
            if (index < 0 || next < 0 || next >= current.Count) return;
            (current[index], current[next]) = (current[next], current[index]);
            StorePorts(); ShowPorts(next);
        }
        up.Click += (_, _) => Move(-1); down.Click += (_, _) => Move(1);
        reset.Click += (_, _) =>
        {
            if (active is null) return;
            layouts.Remove(active); current = new GraphWorkspacePreferences().Layout(active).ToList(); ShowPorts(0);
        };
        var save = new Button { Content = T("ButtonSave"), HorizontalAlignment = HorizontalAlignment.Right };
        save.Click += (_, _) =>
        {
            // Keep node styles and per-node overrides when changing palette settings.
            dialog.Close(_workspace.WithPalette(paletteBar.IsChecked==true, creationBar.IsChecked==true,
                canvasBar.IsChecked==true,
                Enumerable.Range(1, categories.Length).Where(i => categories[i - 1].IsChecked != true).ToArray(),
                favorites.OrderBy(x => x, StringComparer.Ordinal).ToArray(), layouts));
        };
        body.Children.Add(save);
        typePicker.SelectedIndex = Math.Max(0, Array.FindIndex(types, t => t.Type == (_selected is Guid id ? _draft.Find(id)?.NodeTypeId : null)));
        return await dialog.ShowDialog<GraphWorkspacePreferences?>(this);
    }

    private sealed record PortSide(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    private sealed record GraphRecipeSelection(int Index, string Message, string Variable, int Threshold, ConsumableRecipeSettings? Consumable = null, MissionHudRecipeSettings? Mission = null, ContactSoundRecipeSettings? ContactSound = null, StateIndicatorRecipeSettings? Indicator = null, CollectibleGroupSettings? CollectibleGroup = null,CollectionObjectiveSettings? CollectionObjective=null,CollectionDeliverySettings? CollectionDelivery=null,DecorativeMotionRecipeSettings? DecorativeMotion=null,SwitchPuzzleSettings? SwitchPuzzle=null,TimedPuzzleSettings? TimedPuzzle=null);

    /// <summary>Collect parameters for an editable recipe before inserting any nodes.</summary>
    private async Task<GraphRecipeSelection?> SelectRecipeAsync()
    {
        var dialog = new Window { Title = T("GraphRecipes"), Width = 560, Height = 620, MinHeight = 380, MinWidth = 390,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        // Keep Apply/Cancel visible even when the recipe parameter list and preview require scrolling.
        var layout = new DockPanel();
        var footer = new StackPanel { Margin = new Thickness(14, 4, 14, 14), Spacing = 6 };
        DockPanel.SetDock(footer, Dock.Bottom); layout.Children.Add(footer);
        layout.Children.Add(new ScrollViewer { Content = body, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        dialog.Content = layout;
        var picker = new ComboBox { Name = "GraphRecipeChoice", ItemsSource = new[] { T("GraphRecipeKey"), T("GraphRecipeTimer"),
                T("GraphRecipeCounter"), T("GraphRecipeConsumable"), T("GraphRecipeMissionHud"), T("GraphRecipeContactSound"), T("GraphRecipeStateIndicator"), T("GraphRecipeCollectibleGroup"),T("GraphRecipeCollectionObjective"),T("GraphRecipeCollectionDelivery"),T("GraphRecipeDecorMotion"),T("GraphRecipeSwitchPuzzle") }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var message = new TextBox { Name = "GraphRecipeMessage", Text = T("GraphDefaultMessage"), MaxLength = 280 };
        var variable = new TextBox { Name = "GraphRecipeVariable", Text = T("GraphCounter"), MaxLength = 80 };
        var threshold = new TextBox { Name = "GraphRecipeThresholdInput", Text = "3" };
        var standard = new StackPanel { Spacing = 4 };
        standard.Children.Add(Label(T("GraphMessage"))); standard.Children.Add(message);
        var counter = new StackPanel { Spacing = 4 };
        counter.Children.Add(Label(T("GraphVariableName"))); counter.Children.Add(variable);
        counter.Children.Add(Label(T("GraphRecipeThreshold"))); counter.Children.Add(threshold);
        standard.Children.Add(counter);

        var consumable = new StackPanel { Spacing = 6, IsVisible = false };
        var resource = new TextBox { Name = "GraphConsumableCounter", Text = ConsumableRecipeSettings.DefaultCounter, MaxLength = GraphSessionState.MaxKeyLength };
        var suggestions = new ComboBox { Name = "GraphConsumableSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = T("ScriptCollectibleSuggestions"), ItemsSource = SceneSessionKeyCatalog.Collect(_draft.Document, SceneHud.Read(_scene), _scene.Entities)
                .Select(k => k.Key).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        suggestions.IsVisible = suggestions.Items.Count != 0;
        var cost = new TextBox { Name = "GraphConsumableCost", Text = "1", MaxLength = 3 };
        var heal = new TextBox { Name = "GraphConsumableHealing", Text = "25", MaxLength = 3 };
        var keys = new[] { new KeyOption("", T("GraphConsumableNoKey")) }.Concat(
            ConsumableRecipeSettings.AvailableKeys(_scene, _draft.Document).Select(k => new KeyOption(k, KeyLabel(k)))).ToArray();
        int defaultKey = Array.FindIndex(keys, k => k.Key == "H");
        var key = new ComboBox { Name = "GraphConsumableKey", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = keys,
            SelectedIndex = defaultKey >= 0 ? defaultKey : keys.Length > 1 ? 1 : 0 };
        var buttons = new[] { new Choice(Guid.Empty, T("GraphConsumableNoButton")) }.Concat(
            ConsumableRecipeSettings.AvailableButtons(_scene, _draft.Document).Select(b => new Choice(b.Id,
                PortalRepairWindow.Destination.Safe(b.Text) + " · " + b.Id.ToString("D")))).ToArray();
        var button = new ComboBox { Name = "GraphConsumableButton", HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = buttons, SelectedIndex = 0 };
        var preview = new TextBlock { Name = "GraphConsumablePreview", TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = .8 };
        var itemChoices=ProjectItems.Choices(ProjectItems.List(_project).Where(i=>i.UseMode=="heal"));
        var itemPicker=new ComboBox{Name="GraphConsumableItem",ItemsSource=itemChoices,SelectedIndex=0,IsVisible=itemChoices.Length>1,HorizontalAlignment=HorizontalAlignment.Stretch};
        consumable.Children.Add(itemPicker);
        consumable.Children.Add(Label(T("ScriptCollectibleCounter"))); consumable.Children.Add(resource); consumable.Children.Add(suggestions);
        consumable.Children.Add(Label(T("GraphConsumableCost"))); consumable.Children.Add(cost);
        consumable.Children.Add(Label(T("GraphConsumableHealing"))); consumable.Children.Add(heal);
        consumable.Children.Add(Label(T("GraphConsumableKey"))); consumable.Children.Add(key);
        consumable.Children.Add(Label(T("GraphConsumableButton"))); consumable.Children.Add(button);
        consumable.Children.Add(preview);
        consumable.Children.Add(Label(T("GraphConsumableHelp")));

        // Mission HUD is a graph-only authoring template; the text is created and laid out in the HUD editor first.
        var mission = new StackPanel { Spacing = 5, IsVisible = false };
        var missionKey = new TextBox { Name = "GraphMissionCounter", Text = MissionHudRecipeSettings.DefaultCounter, MaxLength = GraphSessionState.MaxKeyLength };
        var missionSuggestions = new ComboBox { Name = "GraphMissionSuggestions", HorizontalAlignment = HorizontalAlignment.Stretch,
            PlaceholderText = T("ScriptCollectibleSuggestions"), ItemsSource = SceneSessionKeyCatalog.Collect(_draft.Document, SceneHud.Read(_scene), _scene.Entities)
                .Select(k => k.Key).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray() };
        missionSuggestions.IsVisible = missionSuggestions.Items.Count != 0;
        var textTargets = MissionHudRecipeSettings.AvailableTexts(_scene, _draft.Document).Select(text => new Choice(text.Id,
            PortalRepairWindow.Destination.Safe(text.Text) + " · " + text.Id.ToString("D"))).ToArray();
        var missionTarget = new ComboBox { Name = "GraphMissionText", HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = textTargets,
            SelectedIndex = textTargets.Length == 1 ? 0 : -1, PlaceholderText = T("GraphMissionChooseText") };
        var missionThreshold = new TextBox { Name = "GraphMissionThreshold", Text = "3", MaxLength = 7 };
        TextBox Caption(string name,string label) => new() { Name = name, Text = T(label), MaxLength = 300, TextWrapping = Avalonia.Media.TextWrapping.Wrap, AcceptsReturn = true, MinHeight = 34, MaxHeight = 80 };
        var missionMode=new CheckBox{Name="GraphMissionTwoKeys",Content=T("GraphMissionTwoKeys")};
        var missionSecondKey=new TextBox{Name="GraphMissionProgressKey",Text="Inventory.Items",MaxLength=GraphSessionState.MaxKeyLength};
        var missionSecondSuggestions=new ComboBox{Name="GraphMissionProgressSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ScriptCollectibleSuggestions"),ItemsSource=missionSuggestions.ItemsSource};
        missionSecondSuggestions.IsVisible=missionSecondSuggestions.Items.Count!=0;
        var missionSecondThreshold=new TextBox{Name="GraphMissionProgressThreshold",Text="3",MaxLength=7};
        var missionSecondPanel=new StackPanel{Spacing=4,IsVisible=false,Children={Label(T("GraphMissionProgressKey")),missionSecondKey,missionSecondSuggestions,
            Label(T("GraphRecipeThreshold")),missionSecondThreshold}};
        var missionInitial = Caption("GraphMissionInitial", "GraphMissionDefaultInitial");
        var missionProgress = Caption("GraphMissionProgress", "GraphMissionDefaultProgress");
        var missionReady = Caption("GraphMissionReady", "GraphMissionDefaultReady");
        var missionPreview = new TextBlock { Name = "GraphMissionPreview", TextWrapping = Avalonia.Media.TextWrapping.Wrap, Opacity = .8 };
        mission.Children.Add(Label(T("GraphMissionText"))); mission.Children.Add(missionTarget);
        var missionNumbers = new Grid { ColumnDefinitions = new("3*,2*"), ColumnSpacing = 8 };
        var missionKeyPanel = new StackPanel { Spacing = 4, Children = { Label(T("ScriptCollectibleCounter")), missionKey, missionSuggestions } };
        var missionThresholdPanel = new StackPanel { Spacing = 4, Children = { Label(T("GraphRecipeThreshold")), missionThreshold } };
        Grid.SetColumn(missionThresholdPanel, 1); missionNumbers.Children.Add(missionKeyPanel); missionNumbers.Children.Add(missionThresholdPanel);
        mission.Children.Add(missionNumbers);mission.Children.Add(missionMode);mission.Children.Add(missionSecondPanel);
        var missionInitialLabel=Label(T("GraphMissionInitial"));var missionProgressLabel=Label(T("GraphMissionProgress"));
        mission.Children.Add(missionInitialLabel); mission.Children.Add(missionInitial);
        mission.Children.Add(missionProgressLabel); mission.Children.Add(missionProgress);
        mission.Children.Add(Label(T("GraphMissionReady"))); mission.Children.Add(missionReady);
        mission.Children.Add(missionPreview); mission.Children.Add(Label(T("GraphMissionHelp")));

        var indicator=new StackPanel{Spacing=5,IsVisible=false};
        var indicatorKey=new TextBox{Name="GraphIndicatorKey",Text="Switch.Enabled",MaxLength=GraphSessionState.MaxKeyLength};
        var indicatorSuggestions=new ComboBox{Name="GraphIndicatorSuggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ScriptCollectibleSuggestions"),
            ItemsSource=SceneSessionKeyCatalog.Collect(_draft.Document,SceneHud.Read(_scene),_scene.Entities).Select(k=>k.Key).Where(CollectibleScriptSettings.IsCounterKey)
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        indicatorSuggestions.IsVisible=indicatorSuggestions.Items.Count!=0;
        var indicatorTargets=StateIndicatorRecipeSettings.AvailableTargets(_scene,_draft.Document).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        var indicatorTarget=new ComboBox{Name="GraphIndicatorTarget",ItemsSource=indicatorTargets,SelectedIndex=indicatorTargets.Length==1?0:-1,
            HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("GraphIndicatorChooseTarget")};
        var indicatorThreshold=new TextBox{Name="GraphIndicatorThreshold",Text="1",MaxLength=7};
        var indicatorMode=new ComboBox{Name="GraphIndicatorMode",ItemsSource=new[]{T("GraphIndicatorShow"),T("GraphIndicatorHide")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var indicatorPreview=new TextBlock{Name="GraphIndicatorPreview",TextWrapping=Avalonia.Media.TextWrapping.Wrap,Opacity=.8};
        indicator.Children.Add(Label(T("GraphIndicatorTarget")));indicator.Children.Add(indicatorTarget);
        indicator.Children.Add(Label(T("ScriptCollectibleCounter")));indicator.Children.Add(indicatorKey);indicator.Children.Add(indicatorSuggestions);
        indicator.Children.Add(Label(T("GraphRecipeThreshold")));indicator.Children.Add(indicatorThreshold);
        indicator.Children.Add(Label(T("GraphIndicatorMode")));indicator.Children.Add(indicatorMode);
        indicator.Children.Add(indicatorPreview);indicator.Children.Add(Label(T("GraphIndicatorHelp")));
        var collectibleGroup=new CollectibleGroupRecipePanel(_scene,_draft.Document);
        var collectionObjective=new CollectionObjectiveRecipePanel(_scene,_draft.Document);
        var collectionDelivery=new CollectionDeliveryRecipePanel(_scene,_draft.Document);
        var decorMotion=new DecorativeMotionRecipePanel(_scene,_draft.Document);
        var switchPuzzle=new SwitchPuzzleRecipePanel(_scene,_draft.Document,_targets);
        var contactSound = new ContactSoundRecipePanel(_scene,_project.Materials,_draft.Document);
        var error = Label(""); error.Name = "GraphRecipeError"; error.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var insert = new Button { Name = "GraphRecipeInsert", Content = T("GraphAddNode"), HorizontalAlignment = HorizontalAlignment.Right };
        var cancel = new Button { Name = "GraphRecipeCancel", Content = T("Cancel") };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 8,
            Children = { cancel, insert } };
        GraphRecipeSelection? Read()
        {
            int index=picker.SelectedIndex;
            if(index is <0 or >11)return null;
            if(index==11)return switchPuzzle.Read() is {} puzzle?new(index,"","",1,SwitchPuzzle:puzzle):
                switchPuzzle.ReadTimed() is {} timedPuzzle?new(index,"","",1,TimedPuzzle:timedPuzzle):null;
            if(index==10)return decorMotion.Read() is {} motion?new(index,"","",1,DecorativeMotion:motion):null;
            if(index==9)return collectionDelivery.Read() is {} delivery?new(index,"","",1,CollectionDelivery:delivery):null;
            if(index==8)return collectionObjective.Read() is {} objective?new(index,"","",1,CollectionObjective:objective):null;
            if(index==7)return collectibleGroup.Read() is {} group?new(index,"","",1,CollectibleGroup:group):null;
            if(index==6)
            {
                if(indicatorTarget.SelectedItem is not Choice target||indicatorMode.SelectedIndex is <0 or >1||
                    !int.TryParse(indicatorThreshold.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int indicatorLimit))return null;
                var indicatorSettings=new StateIndicatorRecipeSettings(indicatorKey.Text??"",indicatorLimit,target.Id,indicatorMode.SelectedIndex==0);
                return indicatorSettings.TargetAvailable(_scene,_draft.Document)?new(index,"","",1,Indicator:indicatorSettings):null;
            }
            if(index==5)return contactSound.Read() is { } sound?new(index,"","",1,ContactSound:sound):null;
            if(index==4)
            {
                if(missionTarget.SelectedItem is not Choice target ||
                    !int.TryParse(missionThreshold.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int missionLimit))
                    return null;
                bool two=missionMode.IsChecked==true;int progressLimit=1;
                if(two&&!int.TryParse(missionSecondThreshold.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out progressLimit))return null;
                var settings = new MissionHudRecipeSettings(missionKey.Text??"",missionLimit,target.Id,missionInitial.Text??"",
                    missionProgress.Text??"",missionReady.Text??"",two?missionSecondKey.Text??"":null,progressLimit);
                return settings.TargetAvailable(_scene,_draft.Document)?new(index,"","",1,Mission:settings):null;
            }
            if(index==3)
            {
                if(!int.TryParse(cost.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int units) ||
                    !int.TryParse(heal.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int healing))
                    return null;
                string? selectedKey=key.SelectedItem is KeyOption {Key.Length:>0} choice ? choice.Key : null;
                Guid? selectedButton=button.SelectedItem is Choice choiceButton&&choiceButton.Id!=Guid.Empty?choiceButton.Id:null;
                var settings=itemPicker.SelectedItem is ProjectItems.Choice{Item:{ } item}?new ConsumableRecipeSettings(item.QuantityKey,item.Cost,item.Healing,selectedKey,selectedButton):new ConsumableRecipeSettings(resource.Text??"",units,healing,selectedKey,selectedButton);
                return settings.SourcesAvailable(_scene,_draft.Document)?new(index,"","",1,settings):null;
            }
            string msg=message.Text?.Trim()??"",name=variable.Text?.Trim()??"";
            if(msg.Length==0||(index==2&&(name.Length==0||!int.TryParse(threshold.Text,out int limit)||limit is <1 or >1000000)))return null;
            int.TryParse(threshold.Text,out int value);
            return new(index,msg,name,index==2?value:1);
        }
        void Validate()
        {
            standard.IsVisible=picker.SelectedIndex<3;counter.IsVisible=picker.SelectedIndex==2;consumable.IsVisible=picker.SelectedIndex==3;mission.IsVisible=picker.SelectedIndex==4;contactSound.IsVisible=picker.SelectedIndex==5;indicator.IsVisible=picker.SelectedIndex==6;collectibleGroup.IsVisible=picker.SelectedIndex==7;collectionObjective.IsVisible=picker.SelectedIndex==8;collectionDelivery.IsVisible=picker.SelectedIndex==9;decorMotion.IsVisible=picker.SelectedIndex==10;switchPuzzle.IsVisible=picker.SelectedIndex==11;
            bool two=missionMode.IsChecked==true;missionSecondPanel.IsVisible=two;missionInitialLabel.Text=T(two?"GraphMissionTwoInitial":"GraphMissionInitial");missionProgressLabel.Text=T(two?"GraphMissionTwoProgress":"GraphMissionProgress");
            var result=Read(); insert.IsEnabled=result is not null;insert.Content=T(picker.SelectedIndex==11?"GraphSwitchPuzzleApply":picker.SelectedIndex==10?"GraphDecorMotionApply":picker.SelectedIndex==9?"GraphCollectionDeliveryApply":picker.SelectedIndex==8?"GraphCollectionObjectiveApply":picker.SelectedIndex==7?"GraphCollectibleGroupApply":"GraphAddNode");
            preview.Text=result?.Consumable is { } item ? EditorLocalization.Format("GraphConsumablePreview",item.CounterKey,item.Cost,item.Healing,
                string.Join(" / ",new[]{item.Key is string selected?KeyLabel(selected):null,
                    item.Button.HasValue?(button.SelectedItem as Choice)?.Label:null}.OfType<string>())):"";
            missionPreview.Text=result?.Mission is {ProgressCounterKey: not null} twoGoal?EditorLocalization.Format("GraphMissionTwoPreview",
                (missionTarget.SelectedItem as Choice)?.Label??"",twoGoal.CounterKey,twoGoal.Threshold,twoGoal.ReadyText,twoGoal.ProgressCounterKey??"",twoGoal.ProgressThreshold,twoGoal.ProgressText,twoGoal.InitialText):
                result?.Mission is { } goal ? EditorLocalization.Format("GraphMissionPreview",
                (missionTarget.SelectedItem as Choice)?.Label??"", goal.CounterKey,goal.Threshold,goal.InitialText,
                goal.Threshold==1?T("GraphMissionNoProgress"):EditorLocalization.Format("GraphMissionProgressPreview",goal.Threshold-1,goal.ProgressText),goal.ReadyText):"";
            indicatorPreview.Text=result?.Indicator is { } visual?EditorLocalization.Format("GraphIndicatorPreview",(indicatorTarget.SelectedItem as Choice)?.Label??"",
                visual.StateKey,visual.Threshold,T(visual.ShowWhenMet?"GraphIndicatorShow":"GraphIndicatorHide")):"";
            error.Text=insert.IsEnabled?"":T(picker.SelectedIndex==11?(switchPuzzle.TimedMode?"GraphTimedPuzzleInvalid":"GraphSwitchPuzzleInvalid"):picker.SelectedIndex==10?decorMotion.Error():picker.SelectedIndex==9?"GraphCollectionDeliveryInvalid":picker.SelectedIndex==8?"GraphCollectionObjectiveInvalid":picker.SelectedIndex==7?collectibleGroup.Error():picker.SelectedIndex==6?indicatorTargets.Length==0?"GraphIndicatorNeedsTarget":"GraphIndicatorInvalid":picker.SelectedIndex==5?contactSound.Error():picker.SelectedIndex==4
                ? textTargets.Length==0?"GraphMissionNeedsText":"GraphMissionInvalid" : picker.SelectedIndex==3
                ? !ConsumableRecipeSettings.HasPlayer(_scene)?"GraphConsumableNeedsPlayer":"GraphConsumableInvalid" : "GraphRecipeInvalid");
        }
        indicatorKey.TextChanged+=(_,_)=>Validate();indicatorThreshold.TextChanged+=(_,_)=>Validate();
        indicatorTarget.SelectionChanged+=(_,_)=>Validate();indicatorMode.SelectionChanged+=(_,_)=>Validate();
        indicatorSuggestions.SelectionChanged+=(_,_)=>{if(indicatorSuggestions.SelectedItem is string value)indicatorKey.Text=value;};
        contactSound.Changed+=Validate;collectibleGroup.Changed+=Validate;collectionObjective.Changed+=Validate;collectionDelivery.Changed+=Validate;decorMotion.Changed+=Validate;switchPuzzle.Changed+=Validate;
        picker.SelectionChanged+=(_,_)=>Validate();message.TextChanged+=(_,_)=>Validate();variable.TextChanged+=(_,_)=>Validate();threshold.TextChanged+=(_,_)=>Validate();
        resource.TextChanged+=(_,_)=>Validate();cost.TextChanged+=(_,_)=>Validate();heal.TextChanged+=(_,_)=>Validate();
        key.SelectionChanged+=(_,_)=>Validate();button.SelectionChanged+=(_,_)=>Validate();
        suggestions.SelectionChanged+=(_,_)=>{if(suggestions.SelectedItem is string value)resource.Text=value;};
        itemPicker.SelectionChanged+=(_,_)=>{
            bool manual=itemPicker.SelectedItem is not ProjectItems.Choice{Item:not null};
            if(itemPicker.SelectedItem is ProjectItems.Choice{Item:{ } item})
            {resource.Text=item.QuantityKey;cost.Text=item.Cost.ToString(System.Globalization.CultureInfo.InvariantCulture);heal.Text=item.Healing.ToString(System.Globalization.CultureInfo.InvariantCulture);}
            resource.IsReadOnly=!manual;cost.IsReadOnly=!manual;heal.IsReadOnly=!manual;suggestions.IsEnabled=manual;Validate();
        };
        missionMode.IsCheckedChanged+=(_,_)=>Validate();missionSecondKey.TextChanged+=(_,_)=>Validate();missionSecondThreshold.TextChanged+=(_,_)=>Validate();
        missionSecondSuggestions.SelectionChanged+=(_,_)=>{if(missionSecondSuggestions.SelectedItem is string value)missionSecondKey.Text=value;};
        missionKey.TextChanged+=(_,_)=>Validate();missionThreshold.TextChanged+=(_,_)=>Validate();
        missionInitial.TextChanged+=(_,_)=>Validate();missionProgress.TextChanged+=(_,_)=>Validate();missionReady.TextChanged+=(_,_)=>Validate();
        missionTarget.SelectionChanged+=(_,_)=>Validate();
        missionSuggestions.SelectionChanged+=(_,_)=>{if(missionSuggestions.SelectedItem is string value)missionKey.Text=value;};
        cancel.Click+=(_,_)=>dialog.Close();
        insert.Click+=(_,_)=>{if(Read() is { } result)dialog.Close(result);else Validate();};
        body.Children.Add(picker);body.Children.Add(standard);body.Children.Add(consumable);body.Children.Add(mission);body.Children.Add(contactSound);body.Children.Add(indicator);body.Children.Add(collectibleGroup);body.Children.Add(collectionObjective);body.Children.Add(collectionDelivery);body.Children.Add(decorMotion);body.Children.Add(switchPuzzle);footer.Children.Add(error);footer.Children.Add(actions);
        Validate();
        return await dialog.ShowDialog<GraphRecipeSelection?>(this);
    }

}
