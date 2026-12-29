using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Read-only, bounded player help. Only physical input bindings and visible live HUD captions are described.</summary>
internal sealed class GameControlsWindow : Window
{
    internal sealed record Section(string Heading,bool Live,string MovementKeys,bool HasMovement,bool Platform,bool Jump,
        string[] Press,string[] Release,(string Caption,bool Enabled)[] Buttons,IReadOnlyDictionary<(string Key,bool Pressed),string>? Labels=null,SceneGameBriefing? Briefing=null);

    internal GameControlsWindow(params Section[] sections)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("GameControlsTitle");Width=540;Height=410;MinWidth=360;MinHeight=270;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var body=new StackPanel{Spacing=8};
        void Row(string name,string text,bool heading=false)=>body.Children.Add(new TextBlock
        {Name=name,Text=text,TextWrapping=TextWrapping.Wrap,FontWeight=heading?FontWeight.Bold:FontWeight.Normal});
        Row("GameControlsShortcuts",L("GameControlsShortcuts"),true);
        foreach(var (section,index) in sections.Select((value,index)=>(value,index)))
        {
            string suffix=index.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Row("GameControlsHeading"+suffix,section.Heading,true);
            if(!section.Live)Row("GameControlsAuthored"+suffix,L("GameControlsAuthored"));
            if(section.Briefing is {HasContent:true} briefing)Row("GameControlsBriefing"+suffix,briefing.Describe());
            string keys=section.MovementKeys;
            string movement=!section.HasMovement?L("GameControlsNoMovement"):section.Platform
                ? EditorLocalization.Format("GameControlsPlatform",keys[1],keys[3],keys[2])
                : EditorLocalization.Format("GameControlsMovement",keys[0],keys[1],keys[2],keys[3]);
            if(section.Jump)movement+="\n"+L("JumpHint");
            Row("GameControlsMovement"+suffix,movement);
            string Keys(string[] values,bool pressed)=>values.Length==0?L("GameControlsNone"):string.Join(", ",values.Select(value=>
                section.Labels is {} labels&&labels.TryGetValue((value,pressed),out var caption)?PlayerKeyLabel(value)+" — "+caption:PlayerKeyLabel(value)));
            Row("GameControlsPress"+suffix,EditorLocalization.Format("GameControlsPress",Keys(section.Press,true)));
            Row("GameControlsRelease"+suffix,EditorLocalization.Format("GameControlsRelease",Keys(section.Release,false)));
            Row("GameControlsKeyNote"+suffix,L("GameControlsKeyNote"));
            if(section.Live)
            {
                var captions=section.Buttons.Take(16).Select(button=>button.Caption+(button.Enabled?"":L("GameControlsUnavailableButton")));
                string text=section.Buttons.Length==0?L("GameControlsNone"):string.Join(" · ",captions);
                if(section.Buttons.Length>16)text+=" "+EditorLocalization.Format("GameControlsMore",section.Buttons.Length-16);
                Row("GameControlsHud"+suffix,EditorLocalization.Format("GameControlsHud",text));
            }
            else Row("GameControlsHud"+suffix,L("GameControlsAuthoredHud"));
        }
        var close=new Button{Name="GameControlsClose",Content=L("TrialClose"),IsCancel=true,HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();Opened+=(_,_)=>close.Focus();
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(close,Dock.Bottom);layout.Children.Add(close);layout.Children.Add(new ScrollViewer{Content=body});
        Content=layout;
        KeyDown+=(_,e)=>{if(e.Key==Key.Escape){Close();e.Handled=true;}};
    }

    /// <summary>Shared label for the exact physical key in the author preview and player help.</summary>
    internal static string PlayerKeyLabel(string value)=>value switch
    {"Space"=>EditorLocalization.Get("GameControlsSpace"),"Enter"=>"Enter","Up"=>"↑","Left"=>"←","Down"=>"↓","Right"=>"→",_=>value};

    /// <summary>Safe caption for a player-visible row, with no identity, asset path or code added.</summary>
    internal static string Caption(string value)
    {
        string text=PortalRepairWindow.Destination.Safe(value).Trim();
        if(text.Length==0)return EditorLocalization.Get("GameControlsUnnamed");
        return text.Length>80?text[..80]+"…":text;
    }

    /// <summary>Before launch only the validated authored movement and registered keyboard events are available.</summary>
    internal static Section FromScene(string heading,ForgeSceneManifest scene,SceneGraphAsset? graph)
    {
        var player=scene.Entities.SingleOrDefault(e=>e.Id==ScenePlayer.Read(scene).Id&&e.Enabled);
        var shape=player is null?(SceneBox2D?)null:SceneBox2D.Read(player);
        var moving3d=ScenePrimitives3D.Read(scene).Where(e=>e.Enabled&&(e.ControlSpeed>0||e.Character.HasValue)).ToArray();
        string[] Bound(string kind)=>graph is null?[]:GraphInputKeys.All.Where(key=>graph.Document.Events.Any(e=>e.EventTypeId==kind&&
            graph.Document.Nodes.Any(node=>node.Id==e.EntryNodeId&&SceneGraphDraft.ReadValue(node,"key")==key))).ToArray();
        bool jump=shape is {Dynamic:true,Gravity:not 0}||moving3d.Any(e=>e.Character is {JumpSpeed:>0});
        return new(heading,false,SceneMovementKeys.Read(scene),player is not null||moving3d.Length>0,shape is {Dynamic:true,Platformer:true,Gravity:not 0},
            jump,Bound(GraphNodeTypes.KeyDown),Bound(GraphNodeTypes.KeyUp),[],GameInputLabels.ForHelp(scene,graph?.Document),SceneGameBriefing.Read(scene));
    }
}
