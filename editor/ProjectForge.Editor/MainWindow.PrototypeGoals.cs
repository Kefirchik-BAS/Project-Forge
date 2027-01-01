using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

/// <summary>Ordinary native scene-local pickup and finish actions; no generated graph or new gameplay schema.</summary>
internal enum PrototypeGoalPreset { Pickup, Finish }

public partial class MainWindow
{
    /// <summary>Require an explicitly assigned enabled player (top-down or configured platformer) with a compatible solid shape.
    /// Both existing controllers feed the same swept trigger dispatcher; never silently alter the player physics.</summary>
    private static bool CanCreatePrototypeGoal(ForgeSceneManifest scene) =>
        ScenePlayer.Read(scene).Id is Guid player &&
        scene.Entities.FirstOrDefault(candidate=>candidate.Id==player&&candidate.Enabled) is {} entity &&
        SceneBox2D.Read(entity) is { IsTrigger:false,Moving:false,OneWay:false } body &&
        (body is {Dynamic:false,Platformer:false} or {Dynamic:true,Platformer:true,FixedRotation:true,Gravity:not 0}) &&
        body.CanCollide(new SceneBox2D(64,64,IsTrigger:true));

    /// <summary>Distinct neutral silhouettes and ordinary editable tint identify the two gameplay roles.</summary>
    private static PrototypeShape PrototypeGoalShape(PrototypeGoalPreset preset) => preset switch
    {
        PrototypeGoalPreset.Pickup=>PrototypeShape.Diamond,
        PrototypeGoalPreset.Finish=>PrototypeShape.Square,
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static Size PrototypeGoalDimensions(PrototypeGoalPreset preset) => preset switch
    {
        PrototypeGoalPreset.Pickup=>new(32,32),
        PrototypeGoalPreset.Finish=>new(64,64),
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static int PrototypeGoalAction(PrototypeGoalPreset preset) => preset switch
    {
        PrototypeGoalPreset.Pickup=>1,
        PrototypeGoalPreset.Finish=>3,
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    };

    private static int PrototypeGoalTint(PrototypeGoalPreset preset) => preset switch
    {
        PrototypeGoalPreset.Pickup=>0xF5C45B,
        PrototypeGoalPreset.Finish=>0x5DD2A0,
        _=>throw new ArgumentOutOfRangeException(nameof(preset))
    };

    /// <summary>Capture the same snapped viewport position as existing shape/obstacle creation.
    /// A disabled, dismissed or changed scene/menu cannot publish an image or trigger.</summary>
    private MenuItem? PrototypeGoalHereMenu(ContextMenu menu,Point point,bool snap)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            !new Rect(SceneCanvas.Bounds.Size).Contains(point)||PlacementTransform(point,snap) is not {} pose)return null;
        bool available=CanCreatePrototypeGoal(scene);
        var heading=new MenuItem{Name="PrototypeGoalHere",IsEnabled=available,
            Header=EditorLocalization.Get(available?"PrototypeGoalHere":"PrototypeGoalNeedPlayer")};
        ToolTip.SetTip(heading,EditorLocalization.Get(available?"PrototypeGoalHelp":"PrototypeGoalNeedPlayerHelp"));
        if(!available)return heading;
        foreach(var preset in Enum.GetValues<PrototypeGoalPreset>())
        {
            var item=new MenuItem{Name="PrototypeGoal"+preset,Header=EditorLocalization.Get("PrototypeGoal"+preset)};
            ToolTip.SetTip(item,EditorLocalization.Get("PrototypeGoalHelp"));
            item.Click+=(_,_) =>
            {
                if(!menu.IsOpen||!heading.IsEnabled)return;
                menu.Close();
                CreatePrototypeShape(PrototypeGoalShape(preset),project,scene,pose,goal:preset);
            };
            heading.Items.Add(item);
        }
        return heading;
    }
}
