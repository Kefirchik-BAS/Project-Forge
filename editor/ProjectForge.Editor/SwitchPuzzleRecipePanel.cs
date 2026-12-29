using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Preview one complete puzzle with explicit independent authored resources and terminal action.</summary>
internal sealed class SwitchPuzzleRecipePanel:StackPanel
{
    private sealed record Choice(Guid Id,string Label){public override string ToString()=>Label;}
    private readonly ForgeSceneManifest _scene;
    private readonly GraphDocument _graph;
    private readonly HashSet<Guid> _destinations;
    private readonly ComboBox _station,_lamp,_exit,_key,_button,_destination;
    private readonly TextBox _state,_on,_off,_blocked;
    private readonly TextBlock _preview;
    internal event Action? Changed;

    internal SwitchPuzzleRecipePanel(ForgeSceneManifest scene,GraphDocument graph,ForgeSceneManifest[] targets)
    {
        _scene=scene;_graph=graph;_destinations=targets.Where(t=>t.SceneId!=scene.SceneId).Select(t=>t.SceneId).ToHashSet();
        Spacing=6;IsVisible=false;
        string L(string key)=>EditorLocalization.Get(key);
        Choice Entity(ForgeSceneEntity e)=>new(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"));
        ComboBox Pick(string name,string label,System.Collections.IEnumerable items,int index=-1)
        {
            Children.Add(new TextBlock{Text=L(label),TextWrapping=TextWrapping.Wrap});
            var field=new ComboBox{Name=name,ItemsSource=items,SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch};
            Children.Add(field);return field;
        }
        TextBox Input(string name,string label,string value,int maximum)
        {
            Children.Add(new TextBlock{Text=L(label),TextWrapping=TextWrapping.Wrap});
            var field=new TextBox{Name=name,Text=value,MaxLength=maximum};Children.Add(field);return field;
        }
        Children.Add(new TextBlock{Text=L("GraphSwitchPuzzleHelp"),TextWrapping=TextWrapping.Wrap});
        var zones=SwitchPuzzleSettings.AvailableZones(scene,graph).Select(Entity).ToArray();
        _station=Pick("SwitchPuzzleStation","GraphSwitchPuzzleStation",zones);
        _lamp=Pick("SwitchPuzzleLamp","GraphSwitchPuzzleLamp",StateIndicatorRecipeSettings.AvailableTargets(scene,graph).Select(Entity).ToArray());
        _exit=Pick("SwitchPuzzleExit","GraphSwitchPuzzleExit",zones);
        _state=Input("SwitchPuzzleState","ScriptCollectibleCounter","Puzzle.Enabled",GraphSessionState.MaxKeyLength);
        var keys=new[]{L("GraphConsumableNoKey")}.Concat(QuestTurnInSettings.AvailableKeys(scene,graph)).ToArray();
        _key=Pick("SwitchPuzzleKey","GraphConsumableKey",keys,Math.Max(0,Array.IndexOf(keys,"E")));
        _button=Pick("SwitchPuzzleButton","GraphConsumableButton",new[]{new Choice(Guid.Empty,L("GraphConsumableNoButton"))}.Concat(
            QuestTurnInSettings.AvailableButtons(scene,graph).Select(b=>new Choice(b.Id,PortalRepairWindow.Destination.Safe(b.Text)+" · "+b.Id.ToString("D")))).ToArray(),0);
        _on=Input("SwitchPuzzleOn","GraphSwitchPuzzleOn",SharedSwitchSettings.Default.OnText,160);
        _off=Input("SwitchPuzzleOff","GraphSwitchPuzzleOff",SharedSwitchSettings.Default.OffText,160);
        _blocked=Input("SwitchPuzzleBlocked","ScriptObjectiveBlockedText",L("GraphSwitchPuzzleBlocked"),160);
        _destination=Pick("SwitchPuzzleDestination","GraphSwitchPuzzleDestination",new[]{new Choice(Guid.Empty,L("GraphSwitchPuzzleWin"))}.Concat(
            targets.Where(t=>_destinations.Contains(t.SceneId)).Select(t=>new Choice(t.SceneId,PortalRepairWindow.Destination.Safe(t.Name)+" · "+t.SceneId.ToString("D")))).ToArray(),0);
        _preview=new TextBlock{Name="SwitchPuzzlePreview",TextWrapping=TextWrapping.Wrap};Children.Add(_preview);
        void Update()
        {
            var options=Read();_preview.Text=options is null?L("GraphSwitchPuzzleInvalid"):EditorLocalization.Format("GraphSwitchPuzzlePreview",
                (_station.SelectedItem as Choice)?.Label??"",(_lamp.SelectedItem as Choice)?.Label??"",(_exit.SelectedItem as Choice)?.Label??"",
                options.Switch.StateKey,string.Join(" / ",new[]{options.Switch.Key,options.Switch.Button?.ToString("D")}.OfType<string>()),
                (_destination.SelectedItem as Choice)?.Label??"",options.Switch.OnText,options.Switch.OffText,options.Gate.FailurePrefix);
            Changed?.Invoke();
        }
        foreach(var combo in new[]{_station,_lamp,_exit,_key,_button,_destination})combo.SelectionChanged+=(_,_)=>Update();
        foreach(var field in new[]{_state,_on,_off,_blocked})field.TextChanged+=(_,_)=>Update();
        Update();
    }

    /// <summary>Read only explicit existing scene IDs; validate the full puzzle before enabling insertion.</summary>
    internal SwitchPuzzleSettings? Read()
    {
        if(_station.SelectedItem is not Choice station||_lamp.SelectedItem is not Choice lamp||_exit.SelectedItem is not Choice exit||
            _destination.SelectedItem is not Choice destination)return null;
        Guid? button=_button.SelectedItem is Choice b&&b.Id!=Guid.Empty?b.Id:null;
        var options=new SwitchPuzzleSettings(station.Id,lamp.Id,exit.Id,new(_state.Text??"",_on.Text??"",_off.Text??"",
            _key.SelectedIndex>0?_key.SelectedItem as string:null,button),_blocked.Text??"",
            destination.Id==Guid.Empty?ObjectiveGateAction.Win:ObjectiveGateAction.ChangeScene,destination.Id==Guid.Empty?null:destination.Id);
        return options.SourcesAvailable(_scene,_graph,_destinations)?options:null;
    }
}
