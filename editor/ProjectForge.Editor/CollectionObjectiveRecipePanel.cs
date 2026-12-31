using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Preview the complete group, finish and optional authored HUD before graph insertion.</summary>
internal sealed class CollectionObjectiveRecipePanel:StackPanel
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    private readonly CollectibleGroupRecipePanel _group;
    private readonly ComboBox _exit,_hud;
    private readonly TextBox _threshold,_blocked,_initial,_progress,_ready;
    private readonly TextBlock _preview;
    private readonly ForgeSceneManifest _scene;
    private readonly GraphDocument _graph;
    internal event Action? Changed;

    internal CollectionObjectiveRecipePanel(ForgeSceneManifest scene,GraphDocument graph)
    {
        _scene=scene;_graph=graph;Spacing=6;IsVisible=false;
        string L(string key)=>EditorLocalization.Get(key);
        _group=new CollectibleGroupRecipePanel(scene,graph,"CollectionObjectiveGroup"){IsVisible=true};
        _exit=new ComboBox{Name="CollectionObjectiveExit",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L("GraphCollectionObjectiveChooseExit"),
            ItemsSource=CollectionObjectiveSettings.AvailableExits(scene,graph).Select(e=>new Choice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray()};
        _hud=new ComboBox{Name="CollectionObjectiveHud",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{new Choice(Guid.Empty,L("GraphCollectionObjectiveNoHud"))}.Concat(
            MissionHudRecipeSettings.AvailableTexts(scene,graph).Select(t=>new Choice(t.Id,PortalRepairWindow.Destination.Safe(t.Text)+" · "+t.Id.ToString("D")))).ToArray(),SelectedIndex=0};
        _threshold=new TextBox{Name="CollectionObjectiveThreshold",Text="2",MaxLength=4};
        _blocked=new TextBox{Name="CollectionObjectiveBlocked",Text=L("ScriptObjectiveBlocked"),MaxLength=160};
        _initial=new TextBox{Name="CollectionObjectiveInitial",Text=L("GraphMissionDefaultInitial"),MaxLength=280};
        _progress=new TextBox{Name="CollectionObjectiveProgress",Text=L("GraphMissionDefaultProgress"),MaxLength=280};
        _ready=new TextBox{Name="CollectionObjectiveReady",Text=L("GraphMissionDefaultReady"),MaxLength=280};
        _preview=new TextBlock{Name="CollectionObjectivePreview",TextWrapping=TextWrapping.Wrap};
        var captions=new StackPanel{Spacing=6,Children={new TextBlock{Text=L("GraphMissionInitial")},_initial,new TextBlock{Text=L("GraphMissionProgress")},_progress,new TextBlock{Text=L("GraphMissionReady")},_ready}};
        Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveHelp"),TextWrapping=TextWrapping.Wrap});Children.Add(_group);
        Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveChooseExit")});Children.Add(StudioChoiceFilter.Wrap<Choice>(_exit,"CollectionObjectiveExit",choice=>choice.Label));
        Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveThreshold")});Children.Add(_threshold);
        Children.Add(new TextBlock{Text=L("ScriptObjectiveBlockedText"),TextWrapping=TextWrapping.Wrap});Children.Add(_blocked);
        Children.Add(new TextBlock{Text=L("GraphCollectionObjectiveHud")});Children.Add(StudioChoiceFilter.Wrap<Choice>(_hud,"CollectionObjectiveHud",choice=>choice.Label));Children.Add(captions);Children.Add(_preview);
        string Guidance()
        {
            if(_group.Read() is not {} group)return L("RecipeChoosePickupsFirst");
            if(_exit.SelectedItem is not Choice selected)return L("RecipeChooseExit");
            if(group.Entities.Contains(selected.Id))return L("RecipeSeparateExit");
            int maximum=group.Entities.Length*group.Item.Amount;
            if(!int.TryParse(_threshold.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int threshold)||threshold<1||threshold>maximum)
                return EditorLocalization.Format("RecipeAchievableLimit",maximum);
            if(string.IsNullOrWhiteSpace(_blocked.Text))return L("RecipeMissingCaption");
            if(_hud.SelectedItem is Choice h&&h.Id!=Guid.Empty&&
                (!GraphNodeTypes.ValidHudText(_initial.Text)||!GraphNodeTypes.ValidHudText(_progress.Text)||!GraphNodeTypes.ValidHudText(_ready.Text)))return L("RecipeMissingHudCaptions");
            return L("GraphCollectionObjectiveInvalid");
        }
        void Update()
        {
            captions.IsVisible=_hud.SelectedItem is Choice choice&&choice.Id!=Guid.Empty;
            var options=Read();_preview.Text=options is null?Guidance():
                EditorLocalization.Format("GraphCollectionObjectivePreview",options.Group.Item.CounterKey,options.Group.Entities.Length*options.Group.Item.Amount,
                    options.Threshold,(_exit.SelectedItem as Choice)?.Label??"",(_hud.SelectedItem as Choice)?.Label??"");
            Changed?.Invoke();
        }
        _group.Changed+=Update;_exit.SelectionChanged+=(_,_)=>Update();_hud.SelectionChanged+=(_,_)=>Update();
        foreach(var box in new[]{_threshold,_blocked,_initial,_progress,_ready})box.TextChanged+=(_,_)=>Update();
        Update();
    }

    /// <summary>Capture exact existing scene identities and validate the achievable target and free HUD.</summary>
    internal CollectionObjectiveSettings? Read()
    {
        if(_group.Read() is not {} group||_exit.SelectedItem is not Choice exit||
            !int.TryParse(_threshold.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int threshold))return null;
        var mission=_hud.SelectedItem is Choice choice&&choice.Id!=Guid.Empty?
            new MissionHudRecipeSettings(group.Item.CounterKey,threshold,choice.Id,_initial.Text??"",_progress.Text??"",_ready.Text??""):null;
        var options=new CollectionObjectiveSettings(group,exit.Id,threshold,_blocked.Text??"",mission);
        return options.SourcesAvailable(_scene,_graph)?options:null;
    }
}
