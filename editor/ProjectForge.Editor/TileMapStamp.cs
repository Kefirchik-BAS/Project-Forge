namespace ProjectForge.Editor;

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

    /// <summary>Keep the complete preview and placement on the currently visible page.</summary>
    internal bool FitsPage((int X,int Y) anchor,(int X,int Y) origin)=>
        anchor.X>=origin.X&&anchor.Y>=origin.Y&&(long)anchor.X+Width<=
            (long)origin.X+TileMapEditorWindow.Columns&&(long)anchor.Y+Height<=
            (long)origin.Y+TileMapEditorWindow.Rows;
}
