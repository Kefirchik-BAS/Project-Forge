using Avalonia;
using Avalonia.Controls;

namespace ProjectForge.Editor;

/// <summary>Three ordinary fixed rectangles for quickly authoring a top-down level; no new component schema.</summary>
internal enum PrototypeObstaclePreset { Block, Horizontal, Vertical }

public partial class MainWindow
{
    /// <summary>Nominal world dimensions presented verbatim in the existing canvas context menu.</summary>
    private static Size PrototypeObstacleDimensions(PrototypeObstaclePreset preset) => preset switch
    {
        PrototypeObstaclePreset.Block => new(64,64),
        PrototypeObstaclePreset.Horizontal => new(192,32),
        PrototypeObstaclePreset.Vertical => new(32,192),
        _ => throw new ArgumentOutOfRangeException(nameof(preset))
    };

    /// <summary>Capture one exact world placement from the blank viewport; dismissing or a stale menu writes nothing.</summary>
    private MenuItem? PrototypeObstacleHereMenu(ContextMenu menu,Point point,bool snap)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene||
            !new Rect(SceneCanvas.Bounds.Size).Contains(point)||PlacementTransform(point,snap) is not {} pose)return null;
        var heading=new MenuItem{Name="PrototypeObstacleHere",Header=EditorLocalization.Get("PrototypeObstacleHere")};
        ToolTip.SetTip(heading,EditorLocalization.Get("PrototypeObstacleHelp"));
        foreach(var preset in Enum.GetValues<PrototypeObstaclePreset>())
        {
            var item=new MenuItem{Name="PrototypeObstacle"+preset,Header=EditorLocalization.Get("PrototypeObstacle"+preset)};
            ToolTip.SetTip(item,EditorLocalization.Get("PrototypeObstacleHelp"));
            item.Click+=(_,_) =>
            {
                if(!menu.IsOpen)return;
                menu.Close();
                CreatePrototypeShape(PrototypeShape.Square,project,scene,pose,obstacle:preset);
            };
            heading.Items.Add(item);
        }
        return heading;
    }
}
