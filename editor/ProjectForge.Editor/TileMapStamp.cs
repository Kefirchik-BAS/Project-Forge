namespace ProjectForge.Editor;

/// <summary>Transform the complete stamp footprint in world axes; reflection follows the renderer's local-then-turn convention.</summary>
internal enum TileStampTransform { Clockwise, Counterclockwise, HalfTurn, MirrorX, MirrorY }

/// <summary>A dialog-local immutable snapshot of one layer or the complete four-layer rectangle, relative to its upper-left cell.</summary>
internal sealed record TileMapStamp(int Width,int Height,IReadOnlyList<TileCell> Tiles,bool AllLayers=false)
{
    /// <summary>Validate the pattern and every corner before translating into the bounded world.</summary>
    internal bool Fits((int X,int Y) anchor,int size)
    {
        if(Width is <1 or >TileMapEditorWindow.Columns||Height is <1 or >TileMapEditorWindow.Rows||
            Tiles.Count is <1||Tiles.Count>Width*Height*(AllLayers?SceneTileMap.LayerCount:1)||!SceneTileMap.ValidCell(size,anchor.X,anchor.Y)||
            Tiles.Any(t=>t is null||t.X<0||t.X>=Width||t.Y<0||t.Y>=Height||(AllLayers?t.Layer is <0 or >=SceneTileMap.LayerCount:t.Layer!=0)||
                !TileAutoTerrain.Valid(t)||!t.Orientation.IsValid||t.Region is {IsValid:false}||t.AssetPath is null||
                t.AssetPath.Length>1024||!ForgeSceneSprite2D.IsValidAssetPath(t.AssetPath))||
            Tiles.Select(t=>(t.Layer,t.X,t.Y)).Distinct().Count()!=Tiles.Count) return false;
        // The valid anchor is already bounded, so the addition cannot overflow.
        return SceneTileMap.ValidCell(size,anchor.X+Width-1,anchor.Y+Height-1);
    }

    /// <summary>Transform every relative coordinate and ordinary tile orientation, retaining all layers, holes, crops and solidity.
    /// Automatic terrain keeps its authored orientation and crop; placement resolves its new neighborhood.</summary>
    internal TileMapStamp Transform(TileStampTransform operation,int size)
    {
        if(!Enum.IsDefined(operation)||!Fits((0,0),size))throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        bool quarter=operation is TileStampTransform.Clockwise or TileStampTransform.Counterclockwise;
        int width=quarter?Height:Width,height=quarter?Width:Height;
        if(width>TileMapEditorWindow.Columns||height>TileMapEditorWindow.Rows)
            throw new InvalidDataException(EditorLocalization.Get("TileStampTransformTooLarge"));
        TileCell Rotate(TileCell cell)
        {
            var (x,y)=operation switch
            {
                TileStampTransform.Clockwise=>(Height-1-cell.Y,cell.X),
                TileStampTransform.Counterclockwise=>(cell.Y,Width-1-cell.X),
                TileStampTransform.HalfTurn=>(Width-1-cell.X,Height-1-cell.Y),
                TileStampTransform.MirrorX=>(Width-1-cell.X,cell.Y),
                _=>(cell.X,Height-1-cell.Y)
            };
            var o=cell.Orientation;
            // A world-axis mirror after rotation is equivalent to the corresponding local reflection
            // before the negated rotation. Never simply toggle a world flag on a rotated texture.
            var orientation=cell.AutoTerrain?default:operation switch
            {
                TileStampTransform.Clockwise=>o with{QuarterTurns=(o.QuarterTurns+1)%4},
                TileStampTransform.Counterclockwise=>o with{QuarterTurns=(o.QuarterTurns+3)%4},
                TileStampTransform.HalfTurn=>o with{QuarterTurns=(o.QuarterTurns+2)%4},
                TileStampTransform.MirrorX=>o with{QuarterTurns=(4-o.QuarterTurns)%4,FlipX=!o.FlipX},
                _=>o with{QuarterTurns=(4-o.QuarterTurns)%4,FlipY=!o.FlipY}
            };
            return cell with{X=x,Y=y,Orientation=orientation};
        }
        var result=new TileMapStamp(width,height,Array.AsReadOnly(Tiles.Select(Rotate)
            .OrderBy(t=>t.Layer).ThenBy(t=>t.Y).ThenBy(t=>t.X).ToArray()),AllLayers);
        if(!result.Fits((0,0),size))throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        return result;
    }

    /// <summary>Compare the exact footprint and tile records independent of incidental input enumeration order.</summary>
    internal bool SamePattern(TileMapStamp other)=>Width==other.Width&&Height==other.Height&&AllLayers==other.AllLayers&&
        Tiles.Count==other.Tiles.Count&&Tiles.OrderBy(t=>t.Layer).ThenBy(t=>t.Y).ThenBy(t=>t.X)
            .SequenceEqual(other.Tiles.OrderBy(t=>t.Layer).ThenBy(t=>t.Y).ThenBy(t=>t.X));

    /// <summary>Keep the complete preview and placement on the currently visible page.</summary>
    internal bool FitsPage((int X,int Y) anchor,(int X,int Y) origin)=>
        anchor.X>=origin.X&&anchor.Y>=origin.Y&&(long)anchor.X+Width<=
            (long)origin.X+TileMapEditorWindow.Columns&&(long)anchor.Y+Height<=
            (long)origin.Y+TileMapEditorWindow.Rows;
}
