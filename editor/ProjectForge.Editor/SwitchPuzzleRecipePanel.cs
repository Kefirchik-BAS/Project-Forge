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
    private readonly ComboBox _mode,_station,_lamp,_exit,_key,_button,_destination;
    private readonly TextBox _state,_on,_off,_blocked,_seconds,_start,_expired;
    private readonly TextBlock _preview;
    internal event Action? Changed;
    internal bool TimedMode=>_mode.SelectedIndex==1;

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
            if(items is IEnumerable<Choice>)Children.Add(StudioChoiceFilter.Wrap<Choice>(field,name,choice=>choice.Label));
            else Children.Add(field);return field;
        }
        TextBox Input(string name,string label,string value,int maximum,StackPanel? section=null)
        {
            var host=section??this;
            host.Children.Add(new TextBlock{Text=L(label),TextWrapping=TextWrapping.Wrap});
            var field=new TextBox{Name=name,Text=value,MaxLength=maximum};host.Children.Add(field);return field;
        }
        _mode=Pick("SwitchPuzzleMode","GraphPuzzleMode",new[]{L("GraphPuzzleBinary"),L("GraphPuzzleTimed")},0);
        var help=new TextBlock{Text=L("GraphSwitchPuzzleHelp"),TextWrapping=TextWrapping.Wrap};Children.Add(help);
        var zones=SwitchPuzzleSettings.AvailableZones(scene,graph).Select(Entity).ToArray();
        _station=Pick("SwitchPuzzleStation","GraphSwitchPuzzleStation",zones);
        _lamp=Pick("SwitchPuzzleLamp","GraphSwitchPuzzleLamp",StateIndicatorRecipeSettings.AvailableTargets(scene,graph).Select(Entity).ToArray());
        _exit=Pick("SwitchPuzzleExit","GraphSwitchPuzzleExit",zones);
        _state=Input("SwitchPuzzleState","ScriptCollectibleCounter","Puzzle.Enabled",GraphSessionState.MaxKeyLength);
        var keys=new[]{L("GraphConsumableNoKey")}.Concat(QuestTurnInSettings.AvailableKeys(scene,graph)).ToArray();
        _key=Pick("SwitchPuzzleKey","GraphConsumableKey",keys,Math.Max(0,Array.IndexOf(keys,"E")));
        _button=Pick("SwitchPuzzleButton","GraphConsumableButton",new[]{new Choice(Guid.Empty,L("GraphConsumableNoButton"))}.Concat(
            QuestTurnInSettings.AvailableButtons(scene,graph).Select(b=>new Choice(b.Id,PortalRepairWindow.Destination.Safe(b.Text)+" · "+b.Id.ToString("D")))).ToArray(),0);
        var binary=new StackPanel{Spacing=6};Children.Add(binary);
        _on=Input("SwitchPuzzleOn","GraphSwitchPuzzleOn",SharedSwitchSettings.Default.OnText,160,binary);
        _off=Input("SwitchPuzzleOff","GraphSwitchPuzzleOff",SharedSwitchSettings.Default.OffText,160,binary);
        var timed=new StackPanel{Spacing=6,IsVisible=false};Children.Add(timed);
        _seconds=Input("SwitchPuzzleSeconds","GraphTimedPuzzleSeconds","10",3,timed);
        _start=Input("SwitchPuzzleStart","GraphTimedPuzzleStart",TimedActivationSettings.Default.StartText,160,timed);
        _expired=Input("SwitchPuzzleExpired","GraphTimedPuzzleExpired",TimedActivationSettings.Default.EndText,160,timed);
        _blocked=Input("SwitchPuzzleBlocked","ScriptObjectiveBlockedText",L("GraphSwitchPuzzleBlocked"),160);
        _destination=Pick("SwitchPuzzleDestination","GraphSwitchPuzzleDestination",new[]{new Choice(Guid.Empty,L("GraphSwitchPuzzleWin"))}.Concat(
            targets.Where(t=>_destinations.Contains(t.SceneId)).Select(t=>new Choice(t.SceneId,PortalRepairWindow.Destination.Safe(t.Name)+" · "+t.SceneId.ToString("D")))).ToArray(),0);
        _preview=new TextBlock{Name="SwitchPuzzlePreview",TextWrapping=TextWrapping.Wrap};Children.Add(_preview);
        string Guidance()
        {
            if(_station.SelectedItem is not Choice station)return L("RecipeChooseStation");
            if(_lamp.SelectedItem is not Choice lamp)return L("RecipeChooseIndicator");
            if(_exit.SelectedItem is not Choice exit)return L("RecipeChooseExit");
            if(station.Id==exit.Id||station.Id==lamp.Id||lamp.Id==exit.Id)return L("RecipeSeparatePuzzle");
            if(_destination.SelectedItem is not Choice)return L("RecipeChooseDestination");
            if(_key.SelectedIndex<=0&&(_button.SelectedItem is not Choice button||button.Id==Guid.Empty))return L("RecipeChooseInput");
            if(!CollectibleScriptSettings.IsCounterKey(_state.Text))return L("RecipeInvalidSharedKey");
            if(TimedMode&&(!int.TryParse(_seconds.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int seconds)||seconds is <1 or >300))
                return L("RecipeTimerRange");
            if(string.IsNullOrWhiteSpace(_blocked.Text)||(TimedMode?string.IsNullOrWhiteSpace(_start.Text)||string.IsNullOrWhiteSpace(_expired.Text):
                string.IsNullOrWhiteSpace(_on.Text)||string.IsNullOrWhiteSpace(_off.Text)))return L("RecipeMissingCaption");
            return L(TimedMode?"GraphTimedPuzzleInvalid":"GraphSwitchPuzzleInvalid");
        }
        void Update()
        {
            binary.IsVisible=!TimedMode;timed.IsVisible=TimedMode;help.Text=L(TimedMode?"GraphTimedPuzzleHelp":"GraphSwitchPuzzleHelp");
            var station=(_station.SelectedItem as Choice)?.Label??"";var lamp=(_lamp.SelectedItem as Choice)?.Label??"";
            var exit=(_exit.SelectedItem as Choice)?.Label??"";var destination=(_destination.SelectedItem as Choice)?.Label??"";
            string InputName(string? key,Guid? button)=>string.Join(" / ",new[]{key,button?.ToString("D")}.OfType<string>());
            if(TimedMode)
                _preview.Text=ReadTimed() is {} time?EditorLocalization.Format("GraphTimedPuzzlePreview",station,lamp,exit,time.Timer.RemainingKey,
                    InputName(time.Timer.Key,time.Timer.Button),destination,time.Timer.Seconds,time.Timer.StartText,time.Timer.EndText,time.Gate.FailurePrefix):Guidance();
            else
                _preview.Text=Read() is {} options?EditorLocalization.Format("GraphSwitchPuzzlePreview",station,lamp,exit,options.Switch.StateKey,
                    InputName(options.Switch.Key,options.Switch.Button),destination,options.Switch.OnText,options.Switch.OffText,options.Gate.FailurePrefix):Guidance();
            Changed?.Invoke();
        }
        _mode.SelectionChanged+=(_,_)=>{
            if(TimedMode)
            {
                if(_state.Text=="Puzzle.Enabled")_state.Text="Puzzle.Seconds";
                if(_blocked.Text==L("GraphSwitchPuzzleBlocked"))_blocked.Text=L("GraphTimedPuzzleBlocked");
            }
            else
            {
                if(_state.Text=="Puzzle.Seconds")_state.Text="Puzzle.Enabled";
                if(_blocked.Text==L("GraphTimedPuzzleBlocked"))_blocked.Text=L("GraphSwitchPuzzleBlocked");
            }
            Update();
        };
        foreach(var combo in new[]{_station,_lamp,_exit,_key,_button,_destination})combo.SelectionChanged+=(_,_)=>Update();
        foreach(var field in new[]{_state,_on,_off,_blocked,_seconds,_start,_expired})field.TextChanged+=(_,_)=>Update();
        Update();
    }

    /// <summary>Read only explicit existing scene IDs; validate the full puzzle before enabling insertion.</summary>
    internal SwitchPuzzleSettings? Read()
    {
        if(_mode.SelectedIndex!=0||_station.SelectedItem is not Choice station||_lamp.SelectedItem is not Choice lamp||_exit.SelectedItem is not Choice exit||
            _destination.SelectedItem is not Choice destination)return null;
        Guid? button=_button.SelectedItem is Choice b&&b.Id!=Guid.Empty?b.Id:null;
        var options=new SwitchPuzzleSettings(station.Id,lamp.Id,exit.Id,new(_state.Text??"",_on.Text??"",_off.Text??"",
            _key.SelectedIndex>0?_key.SelectedItem as string:null,button),_blocked.Text??"",
            destination.Id==Guid.Empty?ObjectiveGateAction.Win:ObjectiveGateAction.ChangeScene,destination.Id==Guid.Empty?null:destination.Id);
        return options.SourcesAvailable(_scene,_graph,_destinations)?options:null;
    }

    /// <summary>Validate the timed alternative without creating or changing any scene object, graph or HUD.</summary>
    internal TimedPuzzleSettings? ReadTimed()
    {
        if(!TimedMode||_station.SelectedItem is not Choice station||_lamp.SelectedItem is not Choice lamp||_exit.SelectedItem is not Choice exit||
            _destination.SelectedItem is not Choice destination||
            !int.TryParse(_seconds.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out int seconds))return null;
        Guid? button=_button.SelectedItem is Choice b&&b.Id!=Guid.Empty?b.Id:null;
        var options=new TimedPuzzleSettings(station.Id,lamp.Id,exit.Id,new(_state.Text??"",seconds,_start.Text??"",_expired.Text??"",
            _key.SelectedIndex>0?_key.SelectedItem as string:null,button),_blocked.Text??"",
            destination.Id==Guid.Empty?ObjectiveGateAction.Win:ObjectiveGateAction.ChangeScene,destination.Id==Guid.Empty?null:destination.Id);
        return options.SourcesAvailable(_scene,_graph,_destinations)?options:null;
    }
}
