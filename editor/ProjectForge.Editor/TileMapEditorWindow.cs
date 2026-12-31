using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Bounded independent tile painting draft; each complete brush stroke is atomic and reversible.</summary>
internal sealed class TileMapDraft
{
    private sealed record CellChange((int Layer,int X,int Y) Cell, TileCell? Before, TileCell? After);
    private readonly Dictionary<(int Layer,int X,int Y),TileCell> _cells;
    private readonly List<CellChange[]> _undo = [], _redo = [];
    internal int Count => _cells.Count;
    internal long Revision { get; private set; }
    /// <summary>Inspect the current draft's signed occupied chunks only on explicit overview request.</summary>
    internal TileMapOverviewChunk[] Overview()=>TileMapOverviewPlan.Build(_cells.Values);
    /// <summary>Capture immutable occupied cells only for explicit navigation; a revision guards the result.</summary>
    internal TileCell[] FindSnapshot()=>_cells.Values.ToArray();
    internal bool CanUndo => _undo.Count>0;
    internal bool CanRedo => _redo.Count>0;
    internal TileMapDraft(SceneTileMap source) => _cells=source.Cells.ToDictionary(c=>(c.Layer,c.X,c.Y));
    internal TileCell? ValueAt((int X,int Y) cell,int layer=0) => _cells.GetValueOrDefault((layer,cell.X,cell.Y));
    internal string? At((int X,int Y) cell,int layer=0) => ValueAt(cell,layer)?.AssetPath;
    internal SceneTileMap Finish(int cellSize,int layer=1,int mask=255) => new(cellSize,_cells.Values,layer,mask);

    /// <summary>Preflight every coordinate and resulting count before committing any change.</summary>
    internal bool Apply(IReadOnlyList<(int X,int Y)> cells,string? asset,int cellSize,bool solid=false,int layer=0,TileSourceRect? region=null,TileOrientation orientation=default,bool autoTerrain=false)
    {
        if (layer is <0 or >=SceneTileMap.LayerCount || cells.Count>TileMapPaintStroke.Limit || cells.Any(c=>!SceneTileMap.ValidCell(cellSize,c.X,c.Y)) ||
            (asset is not null && (!orientation.IsValid||region is {IsValid:false} || asset.Length>1024 || !ForgeSceneSprite2D.IsValidAssetPath(asset))))
            throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        var changes=cells.Distinct().Select(cell=>new CellChange((layer,cell.X,cell.Y),ValueAt(cell,layer),asset is null?null:new TileCell(cell.X,cell.Y,asset.Replace('\\','/'),solid,layer,region,orientation,autoTerrain))).Where(c=>c.Before!=c.After).ToArray();
        if(changes.Any(c=>c.After is {} tile&&!TileAutoTerrain.Valid(tile)))
            throw new InvalidDataException(EditorLocalization.Get("TileAutoTerrainInvalid"));
        return Commit(changes,cellSize);
    }

    /// <summary>Copy a layer-local or composite rectangle into an immutable relative stamp; no map history is changed.</summary>
    internal TileMapStamp Copy((int X,int Y) first,(int X,int Y) last,int cellSize,int layer,bool allLayers=false)
    {
        if(layer is <0 or >=SceneTileMap.LayerCount||!SceneTileMap.ValidCell(cellSize,first.X,first.Y)||
            !SceneTileMap.ValidCell(cellSize,last.X,last.Y)) throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        int x=Math.Min(first.X,last.X),y=Math.Min(first.Y,last.Y);
        int width=Math.Abs(first.X-last.X)+1,height=Math.Abs(first.Y-last.Y)+1;
        if(width>TileMapEditorWindow.Columns||height>TileMapEditorWindow.Rows)
            throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        var tiles=new List<TileCell>();
        foreach(int sourceLayer in allLayers?Enumerable.Range(0,SceneTileMap.LayerCount):new[]{layer})
            for(int dy=0;dy<height;dy++)
            for(int dx=0;dx<width;dx++)
                if(ValueAt((x+dx,y+dy),sourceLayer) is {} cell)
                    tiles.Add(cell with{X=dx,Y=dy,Layer=allLayers?sourceLayer:0});
        if(tiles.Count==0) throw new InvalidDataException(EditorLocalization.Get(allLayers?"TileStampAllEmpty":"TileStampEmpty"));
        return new(width,height,Array.AsReadOnly(tiles.ToArray()),allLayers);
    }

    /// <summary>Apply a complete stamp atomically, retaining unoccupied destinations unless holes are enabled.</summary>
    internal bool Stamp(TileMapStamp stamp,(int X,int Y) anchor,int cellSize,int layer,bool holes)
    {
        if(layer is <0 or >=SceneTileMap.LayerCount||!stamp.Fits(anchor,cellSize))
            throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
        var cells=stamp.Tiles.ToDictionary(c=>(c.Layer,c.X,c.Y));
        var changes=new List<CellChange>();
        // Composite placement preserves all four exact authored layer IDs. All changes share one preflight/undo,
        // including erased holes and auto-terrain neighbors, instead of applying four partial edits.
        foreach(int targetLayer in stamp.AllLayers?Enumerable.Range(0,SceneTileMap.LayerCount):new[]{layer})
        for(int dy=0;dy<stamp.Height;dy++)
        for(int dx=0;dx<stamp.Width;dx++)
        {
            var relative=(stamp.AllLayers?targetLayer:0,dx,dy);
            var position=(anchor.X+dx,anchor.Y+dy);
            var before=ValueAt(position,targetLayer);
            var after=cells.TryGetValue(relative,out var tile)?tile with{X=position.Item1,Y=position.Item2,Layer=targetLayer}:null;
            if(after is null&&!holes||before==after) continue;
            changes.Add(new((targetLayer,position.Item1,position.Item2),before,after));
        }
        return Commit(changes.ToArray(),cellSize);
    }

    /// <summary>Build a placement overlay for disjoint complete footprints; no tile is written until the whole batch is reviewed.</summary>
    private CellChange[] StampArrayRaw(TileMapStamp stamp,TileStampArrayRequest request,(int X,int Y)[] anchors)
    {
        var relative=stamp.Tiles.ToDictionary(tile=>(tile.Layer,tile.X,tile.Y));
        var changes=new List<CellChange>();
        foreach(var anchor in anchors)
        foreach(int targetLayer in stamp.AllLayers?Enumerable.Range(0,SceneTileMap.LayerCount):new[]{request.Layer})
        for(int dy=0;dy<stamp.Height;dy++)for(int dx=0;dx<stamp.Width;dx++)
        {
            var position=(anchor.X+dx,anchor.Y+dy);
            var before=ValueAt(position,targetLayer);
            var after=relative.TryGetValue((stamp.AllLayers?targetLayer:0,dx,dy),out var tile)?
                tile with{X=position.Item1,Y=position.Item2,Layer=targetLayer}:null;
            if(after is null&&!request.Holes||before==after)continue;
            changes.Add(new((targetLayer,position.Item1,position.Item2),before,after));
        }
        return changes.ToArray();
    }

    /// <summary>Review the exact final changes, including terrain borders, the resulting capacity and collision rectangle budget.</summary>
    internal TileStampArrayReview ReviewStampArray(TileMapStamp stamp,TileStampArrayRequest request)
    {
        if(request.Revision!=Revision)return new(request,[],[],0,0,0,Count,"TileMoveStale");
        var anchors=TileStampArrayPlan.Anchors(stamp,request);
        var raw=StampArrayRaw(stamp,request,anchors);
        var direct=raw.Select(c=>c.Cell).ToHashSet();
        var normalized=NormalizeChanges(raw);
        var changes=normalized.OrderBy(c=>c.Cell.Layer).ThenBy(c=>c.Cell.Y).ThenBy(c=>c.Cell.X)
            .Select(c=>new TileStampArrayChange(c.Before,c.After,direct.Contains(c.Cell))).ToArray();
        int replaced=changes.Count(c=>c.Direct&&c.Before is not null&&c.After is not null),
            erased=changes.Count(c=>c.Direct&&c.Before is not null&&c.After is null),
            neighbors=changes.Count(c=>!c.Direct);
        int count=Count+changes.Count(c=>c.Before is null&&c.After is not null)-changes.Count(c=>c.Before is not null&&c.After is null);
        string? error=changes.Length==0?"TileLayerNoChange":!request.Overwrite&&(replaced>0||erased>0)?"TileStampArrayConflict":null;
        if(error is null)
        {
            try{_ = PreflightCapacity(normalized);}
            catch(InvalidDataException){error="TileMapLimit";}
            if(error is null)
            {
                try{PreflightCollision(normalized,request.Size);}
                catch(InvalidDataException){error="TileMapCollisionLimit";}
            }
        }
        return new(request,anchors,changes,replaced,erased,neighbors,count,error);
    }

    /// <summary>Recompute the exact reviewed overlay and commit every copy as one local undo record.</summary>
    internal bool ApplyStampArray(TileMapStamp stamp,TileStampArrayReview reviewed)
    {
        var current=ReviewStampArray(stamp,reviewed.Request);
        if(!reviewed.CanApply||!current.CanApply||current.ResultCells!=reviewed.ResultCells||
            !current.Anchors.SequenceEqual(reviewed.Anchors)||!current.Changes.SequenceEqual(reviewed.Changes))
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        return Commit(StampArrayRaw(stamp,reviewed.Request,current.Anchors),reviewed.Request.Size);
    }

    /// <summary>Construct a move from the immutable copied rectangle, clearing only occupied original cells.</summary>
    private CellChange[] MoveChanges(TileMapMoveSource source,(int X,int Y) target,out TileCell[] conflicts)
    {
        if(source.Revision!=Revision||source.Layer is <0 or >=SceneTileMap.LayerCount||
            !source.Stamp.Fits(source.Origin,source.CellSize)||!source.Stamp.Fits(target,source.CellSize))
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        var actual=Copy(source.Origin,(source.Origin.X+source.Stamp.Width-1,source.Origin.Y+source.Stamp.Height-1),
            source.CellSize,source.Layer,source.Stamp.AllLayers);
        if(!actual.Tiles.SequenceEqual(source.Stamp.Tiles))throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        var original=source.Stamp.Tiles.Select(t=>(Layer:source.Stamp.AllLayers?t.Layer:source.Layer,
            X:source.Origin.X+t.X,Y:source.Origin.Y+t.Y)).ToHashSet();
        var overlay=original.ToDictionary(key=>key,_=>(TileCell?)null);
        var overwritten=new List<TileCell>();
        foreach(var tile in source.Stamp.Tiles)
        {
            var key=(Layer:source.Stamp.AllLayers?tile.Layer:source.Layer,X:target.X+tile.X,Y:target.Y+tile.Y);
            if(!original.Contains(key)&&_cells.TryGetValue(key,out var outside))overwritten.Add(outside);
            overlay[key]=tile with{X=key.X,Y=key.Y,Layer=key.Layer};
        }
        conflicts=overwritten.ToArray();
        return overlay.Select(p=>new CellChange(p.Key,_cells.GetValueOrDefault(p.Key),p.Value))
            .Where(change=>change.Before!=change.After).ToArray();
    }

    /// <summary>Review the complete move, including exact outside occupied cells and collision rectangle budget.</summary>
    internal TileMapMoveReview ReviewMove(TileMapMoveSource source,(int X,int Y) target,bool overwrite)
    {
        if(source.Revision!=Revision)return new(target,overwrite,[],0,"TileMoveStale");
        if(!source.Stamp.Fits(target,source.CellSize))return new(target,overwrite,[],0,"TileMoveOutside");
        var changes=MoveChanges(source,target,out var conflicts);
        if(changes.Length==0)return new(target,overwrite,conflicts,0,"TileMoveNoChange");
        if(conflicts.Length>0&&!overwrite)return new(target,overwrite,conflicts,changes.Length,"TileMoveOccupied");
        // Translation cannot grow the number/asset bytes of cells; disjoint/overlapping collisions can still split rectangles.
        if(changes.Any(c=>c.Before?.Solid==true||c.After?.Solid==true))
        {
            var next=new Dictionary<(int Layer,int X,int Y),TileCell>(_cells);
            foreach(var change in changes)
                if(change.After is null)next.Remove(change.Cell);else next[change.Cell]=change.After;
            _=SceneTileMap.BuildCollisionRects(source.CellSize,next.Values);
        }
        return new(target,overwrite,conflicts,changes.Length,null);
    }

    /// <summary>Revalidate the exact reviewed request and commit the original/destination union in one history entry.</summary>
    internal bool Move(TileMapMoveSource source,TileMapMoveReview review)
    {
        var current=ReviewMove(source,review.Target,review.Overwrite);
        if(!review.CanApply||!current.CanApply||current.Changed!=review.Changed||
            !current.Conflicts.SequenceEqual(review.Conflicts))
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        return Commit(MoveChanges(source,review.Target,out _),source.CellSize);
    }

    /// <summary>Transfer only occupied source cells; preserve atlas, orientation, solidity and terrain metadata.</summary>
    private CellChange[] LayerChanges(TileLayerRequest request,out int sourceCount,out int written,out int removed,out TileCell[] conflicts)
    {
        var source=_cells.Values.Where(c=>c.Layer==request.Source&&(request.WholeMap||
            ((long)c.X>=request.X&&(long)c.X< (long)request.X+TileMapEditorWindow.Columns&&
             (long)c.Y>=request.Y&&(long)c.Y< (long)request.Y+TileMapEditorWindow.Rows)))
            .OrderBy(c=>c.Y).ThenBy(c=>c.X).ToArray();
        var changes=new List<CellChange>();var occupied=new List<TileCell>();
        sourceCount=source.Length;written=0;removed=0;
        foreach(var tile in source)
        {
            if(!SceneTileMap.ValidCell(request.CellSize,tile.X,tile.Y))
                throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"));
            var after=tile with{Layer=request.Target};
            var key=(request.Target,tile.X,tile.Y);
            var prior=_cells.GetValueOrDefault(key);
            // Equal authored tiles need not be rewritten or confirmed. All differing occupied targets are explicit conflicts.
            if(prior!=after)
            {
                if(prior is not null)occupied.Add(prior);
                changes.Add(new(key,prior,after));written++;
            }
            if(request.Move){changes.Add(new((request.Source,tile.X,tile.Y),tile,null));removed++;}
        }
        conflicts=occupied.ToArray();return changes.ToArray();
    }

    /// <summary>Read-only preflight of transfer scope, overwrite conflicts, asset quota and resulting collision budget.</summary>
    internal TileLayerReview ReviewLayer(TileLayerRequest request)
    {
        if(request.Revision!=Revision)return new(request,0,0,0,[],"TileMoveStale");
        if(request.Source is <0 or >=SceneTileMap.LayerCount||request.Target is <0 or >=SceneTileMap.LayerCount||
            request.Source==request.Target)return new(request,0,0,0,[],"TileLayerDifferent");
        if(request.CellSize is <SceneTileMap.MinCellSize or >SceneTileMap.MaxCellSize)
            return new(request,0,0,0,[],"TileMapInvalidSize");
        var changes=LayerChanges(request,out int count,out int written,out int removed,out var conflicts);
        TileLayerReview Result(string? error)=>new(request,count,written,removed,conflicts,error);
        if(changes.Length==0)return Result("TileLayerNoChange");
        if(conflicts.Length>0&&!request.Overwrite)return Result("TileMoveOccupied");
        int resultingCount=_cells.Count+changes.Count(c=>c.Before is null&&c.After is not null)-
            changes.Count(c=>c.Before is not null&&c.After is null);
        long resultingChars=_cells.Values.Sum(p=>(long)p.AssetPath.Length)+
            changes.Sum(c=>(long)(c.After?.AssetPath.Length??0)-(c.Before?.AssetPath.Length??0));
        if(resultingCount>SceneTileMap.MaxCells||resultingChars>SceneTileMap.MaxAssetChars)return Result("TileMapLimit");
        if(changes.Any(c=>c.Before?.Solid==true||c.After?.Solid==true))
        {
            var next=new Dictionary<(int Layer,int X,int Y),TileCell>(_cells);
            foreach(var change in changes)
                if(change.After is null)next.Remove(change.Cell);else next[change.Cell]=change.After;
            _=SceneTileMap.BuildCollisionRects(request.CellSize,next.Values);
        }
        return Result(null);
    }

    /// <summary>Revalidate the exact reviewed revision and commit both layers and terrain neighbors in one Undo.</summary>
    internal bool TransferLayer(TileLayerReview review)
    {
        var current=ReviewLayer(review.Request);
        if(!review.CanApply||!current.CanApply||current.SourceCount!=review.SourceCount||
            current.Written!=review.Written||current.Removed!=review.Removed||!current.Conflicts.SequenceEqual(review.Conflicts))
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        return Commit(LayerChanges(review.Request,out _,out _,out _,out _),review.Request.CellSize);
    }

    /// <summary>Inspect the exact signed page or entire scene, optionally restricted to one visual layer.</summary>
    private IEnumerable<TileCell> AssetScope(int layer,bool whole,int x,int y)=>_cells.Values.Where(c=>
        (layer<0||c.Layer==layer)&&(whole||((long)c.X>=x&&(long)c.X<(long)x+TileMapEditorWindow.Columns&&
            (long)c.Y>=y&&(long)c.Y<(long)y+TileMapEditorWindow.Rows)));

    /// <summary>List distinct authored path identities and counts; do not load images or change the brush.</summary>
    internal TileAssetUsage[] AssetUsage(int layer,bool whole,int x,int y)=>AssetScope(layer,whole,x,y)
        .GroupBy(c=>c.AssetPath,StringComparer.Ordinal).Select(g=>new TileAssetUsage(g.Key,g.Count(),
            g.Count(c=>c.Solid),g.Count(c=>c.Region.HasValue),g.Count(c=>c.AutoTerrain)))
        .OrderByDescending(a=>a.Count).ThenBy(a=>a.Path,StringComparer.Ordinal).ToArray();

    /// <summary>Review the exact atlas compatibility and limits before changing any tile path.</summary>
    internal TileReplaceReview ReviewReplacement(TileReplaceRequest request)
    {
        if(request.Revision!=Revision)return new(request,0,0,0,"TileMoveStale");
        if(request.Layer is <-1 or >=SceneTileMap.LayerCount||request.Source==request.Target.Path||
            request.Target.Path.Length>1024||!ForgeSceneSprite2D.IsValidAssetPath(request.Target.Path)||
            request.Target.Path.Contains('\\')||request.Target.Size.Width is <1 or >8192||
            request.Target.Size.Height is <1 or >8192||(long)request.Target.Size.Width*request.Target.Size.Height>64_000_000||request.Size is <SceneTileMap.MinCellSize or >SceneTileMap.MaxCellSize)
            return new(request,0,0,0,"TileMapInvalidStroke");
        var tiles=AssetScope(request.Layer,request.Whole,request.X,request.Y).Where(c=>c.AssetPath==request.Source).ToArray();
        int invalid=tiles.Count(c=>!SceneTileMap.ValidCell(request.Size,c.X,c.Y)||
            c.Region.HasValue&&!TileAutoTerrain.Fits(c,request.Target.Size));
        string? error=tiles.Length==0?"TileLayerNoChange":invalid>0?"TileReplaceIncompatible":
            _cells.Values.Sum(p=>(long)p.AssetPath.Length)+(long)tiles.Length*(request.Target.Path.Length-request.Source.Length)>
                SceneTileMap.MaxAssetChars?"TileMapLimit":null;
        return new(request,tiles.Length,tiles.Count(c=>c.Solid),invalid,error);
    }

    /// <summary>Apply a reviewed path swap, keeping atlas coordinates, orientation, solidity and layer in one Undo.</summary>
    internal bool ReplaceAsset(TileReplaceReview reviewed)
    {
        var current=ReviewReplacement(reviewed.Request);
        if(!reviewed.CanApply||!current.CanApply||current!=reviewed)
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        var r=reviewed.Request;
        var changes=AssetScope(r.Layer,r.Whole,r.X,r.Y).Where(c=>c.AssetPath==r.Source)
            .Select(c=>new CellChange((c.Layer,c.X,c.Y),c,c with{AssetPath=r.Target.Path})).ToArray();
        return Commit(changes,r.Size);
    }

    /// <summary>Compute exact solidity changes on occupied cells without creating or replacing tiles.</summary>
    private CellChange[] CollisionChanges(TileCollisionRequest request,out int matched)
    {
        var source=AssetScope(request.Layer,request.Whole,request.X,request.Y)
            .Where(c=>request.Asset is null||c.AssetPath==request.Asset).ToArray();
        matched=source.Length;
        return source.Select(c=>new CellChange((c.Layer,c.X,c.Y),c,c with{Solid=request.Mode switch
            {0=>true,1=>false,_=>!c.Solid}})).Where(c=>c.Before!=c.After).ToArray();
    }

    /// <summary>Review authored solid tiles, unique world cells and the actual merged collision rectangle budget.</summary>
    internal TileCollisionReview ReviewCollisionEdit(TileCollisionRequest request)
    {
        if(request.Revision!=Revision)return new(request,0,0,0,0,-1,"TileMoveStale");
        if(request.Layer is <-1 or >=SceneTileMap.LayerCount||request.Mode is <0 or >2||
            request.Size is <SceneTileMap.MinCellSize or >SceneTileMap.MaxCellSize)
            return new(request,0,0,0,0,-1,"TileMapInvalidStroke");
        var changes=CollisionChanges(request,out int matched);
        if(changes.Any(c=>!SceneTileMap.ValidCell(request.Size,c.Cell.X,c.Cell.Y)))
            return new(request,matched,changes.Length,0,0,-1,"TileMapInvalidStroke");
        var next=new Dictionary<(int Layer,int X,int Y),TileCell>(_cells);
        foreach(var change in changes)next[change.Cell]=change.After!;
        var solid=next.Values.Where(c=>c.Solid).ToArray();
        int cells=solid.Select(c=>(c.X,c.Y)).Distinct().Count();
        try
        {
            int rectangles=SceneTileMap.BuildCollisionRects(request.Size,solid).Length;
            return new(request,matched,changes.Length,solid.Length,cells,rectangles,changes.Length==0?"TileLayerNoChange":null);
        }
        catch(InvalidDataException){return new(request,matched,changes.Length,solid.Length,cells,-1,"TileMapCollisionLimit");}
    }

    /// <summary>Apply exactly the reviewed collision flags in one undoable operation.</summary>
    internal bool EditCollision(TileCollisionReview reviewed)
    {
        var current=ReviewCollisionEdit(reviewed.Request);
        if(!reviewed.CanApply||!current.CanApply||current!=reviewed)
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        return Commit(CollisionChanges(reviewed.Request,out _),reviewed.Request.Size);
    }

    /// <summary>Review exact existing cells in one layer/page or all layers/map. Automatic terrain owns its orientation.</summary>
    internal TileOrientationReview ReviewOrientation(TileOrientationRequest request)
    {
        if(request.Revision!=Revision)return new(request,0,0,[],"TileMoveStale");
        if(request.Layer is <-1 or >=SceneTileMap.LayerCount||!Enum.IsDefined(request.Operation)||!request.Brush.IsValid||
            request.Size is <SceneTileMap.MinCellSize or >SceneTileMap.MaxCellSize)
            return new(request,0,0,[],"TileMapInvalidStroke");
        var source=AssetScope(request.Layer,request.Whole,request.X,request.Y).Where(c=>request.Asset is null||c.AssetPath==request.Asset)
            .OrderBy(c=>c.Layer).ThenBy(c=>c.Y).ThenBy(c=>c.X).ToArray();
        if(source.Any(c=>!SceneTileMap.ValidCell(request.Size,c.X,c.Y)))
            return new(request,source.Length,0,[],"TileMapInvalidStroke");
        int skipped=source.Count(c=>c.AutoTerrain);
        var changes=source.Where(c=>!c.AutoTerrain).Select(c=>new TileOrientationChange(c,c with{
            Orientation=TileOrientationReview.Transform(c.Orientation,request.Operation,request.Brush)})).Where(row=>row.Before!=row.After).ToArray();
        return new(request,source.Length,skipped,changes,changes.Length==0?"TileLayerNoChange":null);
    }

    /// <summary>Recompute the exact reviewed orientations and publish them as one map undo without changing asset, crop, layer or solidity.</summary>
    internal bool EditOrientation(TileOrientationReview reviewed)
    {
        var current=ReviewOrientation(reviewed.Request);
        if(!reviewed.CanApply||!current.CanApply||current.Matched!=reviewed.Matched||current.Skipped!=reviewed.Skipped||
            !current.Changes.SequenceEqual(reviewed.Changes))
            throw new InvalidDataException(EditorLocalization.Get("TileMoveStale"));
        return Commit(current.Changes.Select(row=>new CellChange((row.Before.Layer,row.Before.X,row.Before.Y),row.Before,row.After)).ToArray(),reviewed.Request.Size);
    }

    /// <summary>Resolve the exact auto-terrain neighborhood once for review or commit, without touching live cells.</summary>
    private CellChange[] NormalizeChanges(CellChange[] changes)
    {
        var overlay=changes.ToDictionary(c=>c.Cell,c=>c.After);
        TileCell? Next((int Layer,int X,int Y) key)=>overlay.TryGetValue(key,out var value)?value:_cells.GetValueOrDefault(key);
        var affected=changes.SelectMany(c=>TileAutoTerrain.Neighbors.Select(n=>(Layer:c.Cell.Layer,X:c.Cell.X+n.X,Y:c.Cell.Y+n.Y)).Append(c.Cell)).Distinct().ToArray();
        foreach(var key in affected)
            if(Next(key) is {AutoTerrain:true} terrain)
                overlay[key]=TileAutoTerrain.Resolve(terrain,(x,y)=>Next((key.Layer,x,y)));
        return overlay.Select(p=>new CellChange(p.Key,_cells.GetValueOrDefault(p.Key),p.Value)).Where(c=>c.Before!=c.After).ToArray();
    }

    /// <summary>Preflight the exact resulting sparse cell and asset-character capacities.</summary>
    private int PreflightCapacity(CellChange[] changes)
    {
        int count=_cells.Count+changes.Count(c=>c.Before is null && c.After is not null)-changes.Count(c=>c.Before is not null && c.After is null);
        if (count>SceneTileMap.MaxCells || _cells.Values.Sum(p=>(long)p.AssetPath.Length) +
            changes.Sum(c=>(long)(c.After?.AssetPath.Length??0)-(c.Before?.AssetPath.Length??0)) > SceneTileMap.MaxAssetChars) throw new InvalidDataException(EditorLocalization.Get("TileMapLimit"));
        return count;
    }

    /// <summary>Preflight complete resulting collision rectangles, only if a solid cell changes.</summary>
    private void PreflightCollision(CellChange[] changes,int cellSize)
    {
        // Preflight the complete resulting collision geometry before committing any cell.
        if (changes.Any(c=>c.Before?.Solid==true||c.After?.Solid==true))
        {
            var next=new Dictionary<(int Layer,int X,int Y),TileCell>(_cells);
            foreach(var change in changes)
                if(change.After is null) next.Remove(change.Cell);else next[change.Cell]=change.After;
            _ = SceneTileMap.BuildCollisionRects(cellSize,next.Values);
        }
    }

    /// <summary>Preflight shared limits and collision geometry before committing any heterogeneous or uniform operation.</summary>
    private bool Commit(CellChange[] changes,int cellSize)
    {
        changes=NormalizeChanges(changes);
        _=PreflightCapacity(changes);
        if(changes.Length==0)return false;
        PreflightCollision(changes,cellSize);
        foreach(var change in changes) Set(change.Cell,change.After);
        _undo.Add(changes);
        if (_undo.Count>64) _undo.RemoveAt(0);
        _redo.Clear();
        Revision++;
        return true;
    }

    /// <summary>Restore exact overwritten or erased cells, not merely the last asset selection.</summary>
    internal void Undo(bool redo)
    {
        var from=redo?_redo:_undo;
        var to=redo?_undo:_redo;
        if (from.Count==0) return;
        var changes=from[^1];from.RemoveAt(from.Count-1);
        foreach(var change in changes) Set(change.Cell,redo?change.After:change.Before);
        to.Add(changes);
        Revision++;
    }

    /// <summary>Replace or remove one sparse cell, retaining all unrelated cells.</summary>
    private void Set((int Layer,int X,int Y) cell,TileCell? value)
    {
        if(value is null) _cells.Remove(cell); else _cells[cell]=value;
    }
}

/// <summary>Dedicated scene background tile editor; only a saved result is published to scene history.</summary>
internal sealed class TileMapEditorWindow : Window
{
    internal const int Columns=24,Rows=18,PixelCell=26;
    internal static readonly int[] ZoomLevels=[50,75,100,125,150,200];

    /// <summary>Convert the displayed pixel grid to signed authored coordinates at any supported zoom.</summary>
    internal static (int X,int Y)? CellAt(Point point,(int X,int Y) origin,double pixels)
    {
        if(!double.IsFinite(point.X)||!double.IsFinite(point.Y)||!double.IsFinite(pixels)||pixels<=0||
            point.X<0||point.Y<0||point.X>=Columns*pixels||point.Y>=Rows*pixels)return null;
        return(origin.X+(int)(point.X/pixels),origin.Y+(int)(point.Y/pixels));
    }
    /// <summary>Index a bounded unique stamp into caller-local layer slots; malformed previews retain the old lookup path.</summary>
    internal static bool TryIndexStampPreview(TileMapStamp stamp, Span<int> slots)
    {
        if (stamp.Width is < 1 or > Columns || stamp.Height is < 1 or > Rows ||
            stamp.Tiles.Count < 1 || stamp.Tiles.Count > stamp.Width * stamp.Height * SceneTileMap.LayerCount ||
            slots.Length < stamp.Width * stamp.Height * SceneTileMap.LayerCount) return false;
        slots[..(stamp.Width * stamp.Height * SceneTileMap.LayerCount)].Fill(-1);
        for (int i = 0; i < stamp.Tiles.Count; i++)
        {
            var tile = stamp.Tiles[i];
            if (tile is null || tile.X < 0 || tile.X >= stamp.Width || tile.Y < 0 || tile.Y >= stamp.Height ||
                (stamp.AllLayers ? tile.Layer is < 0 or >= SceneTileMap.LayerCount : tile.Layer != 0)) return false;
            int slot = (tile.Y * stamp.Width + tile.X) * SceneTileMap.LayerCount + tile.Layer;
            if (slots[slot] >= 0) return false;
            slots[slot] = i;
        }
        return true;
    }

    private readonly TileMapDraft _draft;
    private readonly string _directory;
    internal string? LastImportedAsset { get; private set; }
    private readonly ProjectBitmapCache _cache;
    private readonly ComboBox _asset;
    private readonly ComboBox _layer,_mode;
    private readonly CheckBox _otherLayers,_stampHoles,_fullPreview;
    private TileMapStamp? _stamp;
    private int _stampCellSize;
    private ReviewedTileStamp? _loadedStamp;
    private TileMapMoveSource? _moveSource;
    private readonly Button _moveRegion,_transformStamp,_arrayStamp,_useStamp;
    private readonly TextBlock _stampInfo;
    private bool _movingRegion;
    private readonly CheckBox _solid;
    private readonly ComboBox _collisionLayer;
    private readonly CheckBox[] _collisionMask;
    private readonly TextBox _size,_originX,_originY;
    private readonly TextBlock _status,_cellInfo;
    private readonly Button _undo,_redo;
    private readonly TilePaintSurface _surface;
    private readonly TileSwatch _preview;
    private readonly Button _clearRegion,_previousRegion,_nextRegion,_rotate,_terrainExample,_readyTerrain;
    private readonly ComboBox _brushPresets;
    private readonly TextBox _brushName;
    private readonly Button _saveBrush,_applyBrush,_removeBrush;
    private TileBrushSnapshot? _brushSnapshot;
    private string? _brushError;
    private readonly CheckBox _flipX,_flipY;
    private int _turns;
    private TileOrientation CurrentOrientation=>new(_turns,_flipX.IsChecked==true,_flipY.IsChecked==true);
    private readonly Dictionary<string,TileSourceRect> _lastRegions=new(StringComparer.Ordinal);
    private TileSourceRect? _region;
    private int _x=-Columns/2,_y=-Rows/2;
    private sealed record AssetChoice(string Path) { public override string ToString()=>System.IO.Path.GetFileName(Path); }
    private static string T(string key)=>EditorLocalization.Get(key);

    internal TileMapEditorWindow(SceneTileMap current,string directory,IEnumerable<string> paths,string? selected=null)
    {
        _directory=directory;
        _draft=new(current);
        _cache=new(directory,128L*1024*1024);
        Title=T("TileMapEditor");Width=1140;Height=780;MinWidth=740;MinHeight=570;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        try{_brushSnapshot=TileBrushStore.Read(directory);}
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {_brushError=error.Message;}
        var choices=paths.Concat(current.Assets).Concat(_brushSnapshot?.Brushes.Select(b=>b.AssetPath)??[]).Where(ForgeSceneSprite2D.IsValidAssetPath).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p=>new AssetChoice(p)).ToArray();
        _asset=new ComboBox { Name="TileMapAsset",ItemsSource=choices,SelectedIndex=choices.Length==0?-1:Math.Max(0,Array.FindIndex(choices,c=>c.Path==selected)),MinWidth=170,MaxWidth=260 };
        _layer=new ComboBox {Name="TileMapVisualLayer",ItemsSource=Enumerable.Range(0,SceneTileMap.LayerCount)
            .Select(i=>T("TileMapVisualLayer"+i)).ToArray(),SelectedIndex=0,MinWidth=160};
        _mode=new ComboBox {Name="TileMapPaintMode",ItemsSource=Enum.GetValues<TileMapPaintMode>()
            .Select(mode=>T("TileMapMode"+mode)).ToArray(),SelectedIndex=0,MinWidth=150};
        _otherLayers=new CheckBox {Name="TileMapOtherLayers",Content=T("TileMapOtherLayers"),IsChecked=true,
            VerticalAlignment=VerticalAlignment.Center};
        _fullPreview=new CheckBox{Name="TileMapFullPreview",Content=T("TileViewFull"),VerticalAlignment=VerticalAlignment.Center};
        ToolTip.SetTip(_fullPreview,T("TileViewFullHint"));
        _stampHoles=new CheckBox{Name="TileStampHoles",Content=T("TileStampHoles"),VerticalAlignment=VerticalAlignment.Center};
        _solid=new CheckBox {Name="TileMapSolid",Content=T("TileMapSolid"),IsChecked=false,VerticalAlignment=VerticalAlignment.Center};
        _collisionLayer=new ComboBox {Name="TileMapCollisionLayer",ItemsSource=Enumerable.Range(1,8).ToArray(),
            SelectedIndex=current.CollisionLayer-1,MinWidth=56};
        _collisionMask=Enumerable.Range(0,8).Select(i=>new CheckBox {Name="TileMapMask"+(i+1),Content=(i+1).ToString(),
            IsChecked=(current.CollisionMask&(1<<i))!=0,Margin=new Thickness(3,0)}).ToArray();
        _size=new TextBox { Name="TileMapSize",Text=current.CellSize.ToString(),Width=64,MaxLength=3 };
        _originX=new TextBox { Name="TileMapOriginX",Text=_x.ToString(),Width=66,MaxLength=6 };
        _originY=new TextBox { Name="TileMapOriginY",Text=_y.ToString(),Width=66,MaxLength=6 };
        _status=new TextBlock { Name="TileMapStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold };
        _cellInfo=new TextBlock {Name="TileMapCellInfo",TextWrapping=TextWrapping.Wrap,Text=T("TileViewCellHint")};
        _surface=new TilePaintSurface(_draft,_cache.Get,()=>((_asset.SelectedItem as AssetChoice)?.Path,ReadSize(),_solid.IsChecked==true,_layer.SelectedIndex,(TileMapPaintMode)_mode.SelectedIndex,_region,CurrentOrientation),
            ()=> (_x,_y),()=> (_layer.SelectedIndex,_otherLayers.IsChecked==true,_fullPreview.IsChecked==true),SampleTile,RefreshStatus,RefreshCellInfo,
            ()=> (_stamp,_stampHoles.IsChecked==true,(TileMapPaintMode)_mode.SelectedIndex),CopyStamp,ConfirmLoadedStamp)
            { Name="TileMapSurface",Width=Columns*PixelCell,Height=Rows*PixelCell };
        _layer.SelectionChanged+=(_,_)=>{_surface.Cancel();RefreshStatus(null);};
        _mode.SelectionChanged+=(_,_)=>{_surface.Cancel();RefreshBrush();RefreshPresetActions();RefreshStatus(null);};
        _otherLayers.IsCheckedChanged+=(_,_)=>_surface.InvalidateVisual();
        _fullPreview.IsCheckedChanged+=(_,_)=>RefreshStatus(null);
        _size.PropertyChanged+=(_,change)=>
        {
            if(change.Property!=TextBox.TextProperty)return;
            if(_mode.SelectedIndex==(int)TileMapPaintMode.Route){_surface.Cancel();RefreshStatus(null);}
            else if(_mode.SelectedIndex==(int)TileMapPaintMode.Stamp&&_loadedStamp is {} reviewed)
            {
                _surface.Cancel();
                RefreshStatus(int.TryParse(_size.Text,out int size)&&size==reviewed.Preset.CellSize?null:
                    EditorLocalization.Format("TileStampSizeMismatch",reviewed.Preset.CellSize,_size.Text??""));
            }
            else if(_moveSource is not null){_surface.Cancel();RefreshStatus(null);}
        };
        _stampHoles.IsCheckedChanged+=(_,_)=>{_surface.Cancel();RefreshStatus(null);};
        _preview=new TileSwatch(PreviewBrush)
            {Width=28,Height=28};
        _clearRegion=Button("TileMapWholeSprite",()=>{_surface.Cancel();_region=null;RefreshBrush();RefreshStatus(null);});
        _clearRegion.Name="TileMapWholeSprite";
        _previousRegion=Button("TileMapPreviousRegion",()=>StepRegion(-1));_previousRegion.Name="TileMapPreviousRegion";
        _nextRegion=Button("TileMapNextRegion",()=>StepRegion(1));_nextRegion.Name="TileMapNextRegion";
        _rotate=Button("TileMapRotate",()=>{_surface.Cancel();_turns=(_turns+1)%4;RefreshBrush();RefreshStatus(null);});
        _rotate.Name="TileMapRotate";
        _flipX=new CheckBox{Name="TileMapFlipX",Content="↔",VerticalAlignment=VerticalAlignment.Center};
        _flipY=new CheckBox{Name="TileMapFlipY",Content="↕",VerticalAlignment=VerticalAlignment.Center};
        ToolTip.SetTip(_rotate,T("TileMapRotate"));ToolTip.SetTip(_flipX,T("TileMapFlipX"));ToolTip.SetTip(_flipY,T("TileMapFlipY"));
        _flipX.IsCheckedChanged+=(_,_)=>{_surface.Cancel();RefreshBrush();RefreshStatus(null);};
        _flipY.IsCheckedChanged+=(_,_)=>{_surface.Cancel();RefreshBrush();RefreshStatus(null);};
        _terrainExample=Button("TileTerrainExample",CreateTerrainExample);_terrainExample.Name="TileTerrainExample";
        ToolTip.SetTip(_terrainExample,T("TileTerrainExampleHint"));
        _readyTerrain=new Button{Name="TileReadyTerrain",Content=T("TileReadyTerrainTitle")};
        ToolTip.SetTip(_readyTerrain,T("TileReadyTerrainHelp"));
        _readyTerrain.Click+=async(_,_)=>await OpenReadyTerrainAsync();
        _asset.SelectionChanged+=(_,_)=>{_surface.Cancel();_region=null;RefreshBrush();};
        RefreshBrush();
        _undo=Button("GraphUndo",()=>{_surface.Cancel();_draft.Undo(false);RefreshStatus(null);});_undo.Name="TileMapUndo";
        _redo=Button("GraphRedo",()=>{_surface.Cancel();_draft.Undo(true);RefreshStatus(null);});_redo.Name="TileMapRedo";
        var nav=new WrapPanel { Orientation=Orientation.Horizontal };
        void Nav(Control c){c.Margin=new Thickness(3);nav.Children.Add(c);}
        Nav(Button("TileMapLeft",()=>Navigate(_x-Columns,_y)));
        Nav(Button("TileMapRight",()=>Navigate(_x+Columns,_y)));
        Nav(Button("TileMapUp",()=>Navigate(_x,_y-Rows)));
        Nav(Button("TileMapDown",()=>Navigate(_x,_y+Rows)));
        Nav(Button("GraphHome",()=>Navigate(-Columns/2,-Rows/2)));
        var overview=new Button{Name="TileOverview",Content=T("TileOverviewTitle")};
        ToolTip.SetTip(overview,T("TileOverviewHelp"));overview.Click+=async(_,_)=>await OpenOverviewAsync();Nav(overview);
        var find=new Button{Name="TileMapFind",Content=T("TileFindTitle")};ToolTip.SetTip(find,T("TileFindHelp"));
        find.Click+=async(_,_)=>await OpenTileFindAsync();Nav(find);
        Nav(new TextBlock{Text=T("TileMapOrigin")+" X",VerticalAlignment=VerticalAlignment.Center});Nav(_originX);
        Nav(new TextBlock{Text="Y",VerticalAlignment=VerticalAlignment.Center});Nav(_originY);
        Nav(Button("TileMapGo",()=>{if(int.TryParse(_originX.Text,out int x)&&int.TryParse(_originY.Text,out int y)) Navigate(x,y);else RefreshStatus(T("TileMapInvalidOrigin"));}));
        Nav(_undo);Nav(_redo);
        Nav(new TextBlock{Text=T("TileViewZoom"),VerticalAlignment=VerticalAlignment.Center});
        var zoom=new ComboBox{Name="TileMapZoom",ItemsSource=ZoomLevels.Select(p=>p+"%").ToArray(),SelectedIndex=2,MinWidth=86};
        Avalonia.Automation.AutomationProperties.SetName(zoom,T("TileViewZoom"));
        int zoomIndex=2;
        zoom.SelectionChanged+=(_,_)=>{
            if(zoom.SelectedIndex<0||zoom.SelectedIndex==zoomIndex)return;
            if(_surface.HasActiveGesture||_movingRegion){zoom.SelectedIndex=zoomIndex;return;}
            zoomIndex=zoom.SelectedIndex;_surface.SetZoom(ZoomLevels[zoomIndex]);
        };
        Nav(zoom);
        var filters=new WrapPanel{Orientation=Orientation.Horizontal};
        void Filter(Control c){c.Margin=new Thickness(3);filters.Children.Add(c);}
        Filter(new TextBlock{Text=T("TileMapCollisionLayer"),VerticalAlignment=VerticalAlignment.Center});
        Filter(_collisionLayer);
        Filter(new TextBlock{Text=T("TileMapCollisionMask"),VerticalAlignment=VerticalAlignment.Center});
        foreach(var toggle in _collisionMask) Filter(toggle);
        Filter(Button("TileMapAllLayers",()=>{foreach(var toggle in _collisionMask)toggle.IsChecked=true;}));
        Filter(Button("TileMapNoLayers",()=>{foreach(var toggle in _collisionMask)toggle.IsChecked=false;}));
        var collisionEdit=new Button{Name="TileCollisionEdit",Content=T("TileCollisionEditTitle")};
        ToolTip.SetTip(collisionEdit,T("TileCollisionEditHelp"));collisionEdit.Click+=async(_,_)=>await OpenCollisionEditAsync();
        var orientationEdit=new Button{Name="TileOrientationEdit",Content=T("TileOrientationTitle")};
        ToolTip.SetTip(orientationEdit,T("TileOrientationHelp"));orientationEdit.Click+=async(_,_)=>await OpenOrientationEditAsync();
        var palette=new Button{Name="TileMapPalette",Content=T("TileMapPalette"),Margin=new Thickness(3)};
        palette.Click+=async(_,_)=>await OpenPaletteAsync();
        var atlas=new Button{Name="TileMapAtlas",Content=T("TileAtlasTitle"),Margin=new Thickness(3)};
        atlas.Click+=async(_,_)=>await OpenAtlasAsync();
        var layerTransfer=new Button{Name="TileLayerTransfer",Content=T("TileLayerTitle"),Margin=new Thickness(3)};
        ToolTip.SetTip(layerTransfer,T("TileLayerHelp"));layerTransfer.Click+=async(_,_)=>await OpenLayerTransferAsync();
        var replaceTexture=new Button{Name="TileReplaceTexture",Content=T("TileReplaceTitle"),Margin=new Thickness(3)};
        ToolTip.SetTip(replaceTexture,T("TileReplaceHelp"));replaceTexture.Click+=async(_,_)=>await OpenAssetReplacementAsync();
        var presets=new WrapPanel{Orientation=Orientation.Horizontal};
        void Preset(Control c){c.Margin=new Thickness(3);presets.Children.Add(c);}
        _brushPresets=new ComboBox{Name="TileBrushPresets",MinWidth=180,MaxWidth=260};
        _brushName=new TextBox{Name="TileBrushName",PlaceholderText=T("TileBrushName"),MaxLength=TileBrushStore.MaxName,Width=160};
        _applyBrush=Button("TileBrushApply",ApplyBrush);_applyBrush.Name="TileBrushApply";
        _saveBrush=Button("TileBrushSave",SaveBrush);_saveBrush.Name="TileBrushSave";
        _removeBrush=Button("TileBrushRemove",RemoveBrush);_removeBrush.Name="TileBrushRemove";
        _brushPresets.SelectionChanged+=(_,_)=>RefreshPresetActions();
        ToolTip.SetTip(_saveBrush,T("TileBrushPersistHint"));
        Preset(_brushPresets);Preset(_applyBrush);Preset(_brushName);Preset(_saveBrush);Preset(_removeBrush);
        var stampLibrary = new Button { Name = "TileStampLibrary", Content = T("TileStampLibrary") };
        stampLibrary.Click += async (_, _) => await OpenStampLibraryAsync();
        _transformStamp=new Button{Name="TileStampTransform",Content=T("TileStampTransformTitle"),IsEnabled=false};
        ToolTip.SetTip(_transformStamp,T("TileStampTransformHelp"));_transformStamp.Click+=async(_,_)=>await OpenStampTransformAsync();
        _arrayStamp=new Button{Name="TileStampArray",Content=T("TileStampArrayTitle"),IsEnabled=false};
        ToolTip.SetTip(_arrayStamp,T("TileStampArrayHelp"));_arrayStamp.Click+=async(_,_)=>await OpenStampArrayAsync();
        _moveRegion=new Button{Name="TileMoveRegion",Content=T("TileMoveRegion"),IsEnabled=false};
        ToolTip.SetTip(_moveRegion,T("TileMoveHelp"));
        _moveRegion.Click+=async(_,_)=>await OpenMoveRegionAsync();
        // Keep mode, layer and asset in the primary panel. Separate authoring commands by what they modify,
        // rather than mixing painting, stamp operations and global collision settings in one long toolbar.
        _mode.MinWidth=0;_mode.HorizontalAlignment=HorizontalAlignment.Stretch;
        _layer.MinWidth=0;_layer.HorizontalAlignment=HorizontalAlignment.Stretch;
        _asset.MinWidth=0;_asset.MaxWidth=double.PositiveInfinity;_asset.HorizontalAlignment=HorizontalAlignment.Stretch;
        var imageRow=new Grid{ColumnDefinitions=new("28,*"),ColumnSpacing=6,Children={_preview}};
        Grid.SetColumn(_asset,1);imageRow.Children.Add(_asset);
        var sizeRow=new Grid{ColumnDefinitions=new("*,64"),ColumnSpacing=6};
        sizeRow.Children.Add(new TextBlock{Text=T("TileMapCellSize"),VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
        Grid.SetColumn(_size,1);sizeRow.Children.Add(_size);
        StackPanel Field(string label,Control input)=>new(){Spacing=3,Children={new TextBlock{Text=T(label),FontSize=11,Opacity=.9},input}};
        WrapPanel Commands(params Control[] controls)
        {
            var panel=new WrapPanel{Orientation=Orientation.Horizontal};
            foreach(var item in controls){item.Margin=new Thickness(3);panel.Children.Add(item);}
            return panel;
        }
        var primary=new StackPanel{Spacing=5,Children={Field("TileMapModeLabel",_mode),Field("TileMapVisualLayer",_layer),
            Field("TileMapAssetLabel",imageRow),sizeRow,Commands(_solid,_otherLayers,_fullPreview)}};
        _stampInfo=new TextBlock{Name="TileMapStampInfo",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var copyArea=Button("TileStampCopyArea",()=>_mode.SelectedIndex=(int)TileMapPaintMode.Copy);copyArea.Name="TileStampCopyArea";
        var copyAll=Button("TileStampCopyAllArea",()=>_mode.SelectedIndex=(int)TileMapPaintMode.CopyAll);copyAll.Name="TileStampCopyAllArea";
        _useStamp=Button("TileStampUseArmed",()=>_mode.SelectedIndex=(int)TileMapPaintMode.Stamp);_useStamp.Name="TileStampUseArmed";
        _transformStamp.Content=T("TileStampTransformAction");
        var stampTools=new StackPanel{Spacing=4,Children={_stampInfo,Commands(stampLibrary,copyArea,copyAll),
            Commands(_useStamp,_transformStamp,_arrayStamp,_moveRegion),_stampHoles}};
        var brushTools=Commands(palette,_readyTerrain,atlas,_previousRegion,_nextRegion,_clearRegion,_rotate,_flipX,_flipY,_terrainExample);
        var bulkTools=Commands(layerTransfer,replaceTexture,orientationEdit,collisionEdit);
        RefreshPresets(null);
        // Keep navigation over the painting canvas; all brush and project settings share a separately scrolling inspector.
        var grid=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("*,6,320"),RowDefinitions=new("Auto,*,Auto,Auto"),
            ColumnSpacing=5,RowSpacing=6};
        grid.ColumnDefinitions[0].MinWidth=340;grid.ColumnDefinitions[2].MinWidth=230;
        var navigation=StudioAssetCatalog.Surface(nav);Grid.SetColumnSpan(navigation,3);grid.Children.Add(navigation);
        var view=new ScrollViewer{Name="StudioTileCanvasScroll",Content=_surface,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        var canvas=StudioDialog.Section(T("TileMapEditor"),view);canvas.Name="StudioTileCanvas";Grid.SetRow(canvas,1);grid.Children.Add(canvas);
        var divider=StudioDialog.Divider(grid,1,1,"StudioTileDivider");
        Control ToolSection(string name,string title,Control content)
        {
            var section=StudioDialog.Section(T(title),content);section.Name=name;return section;
        }
        var inspector=new StackPanel{Spacing=7,Children={
            ToolSection("TileMapPrimaryTools","TileMapPrimaryTools",primary),
            ToolSection("TileMapStampTools","TileMapStampTools",stampTools),
            ToolSection("TileMapBrushTools","TileMapBrushTools",brushTools),
            ToolSection("TileMapBulkTools","TileMapBulkTools",bulkTools),
            ToolSection("TileMapPhysicsTools","TileMapPhysicsTools",filters),
            ToolSection("TileMapPresetTools","TileBrushPresets",presets)}};
        var settings=new ScrollViewer{Name="StudioTileInspectorScroll",Content=inspector,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
            VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
        Grid.SetRow(settings,1);Grid.SetColumn(settings,2);grid.Children.Add(settings);
        Nav(StudioPaneFocus.Create(this,grid,divider,settings,"StudioTileFocus",()=>!_surface.HasActiveGesture));
        var status=StudioAssetCatalog.Surface(new StackPanel{Spacing=3,Children={_cellInfo,_status}});
        Grid.SetRow(status,2);Grid.SetColumnSpan(status,3);grid.Children.Add(status);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        var save=Button("SaveNow",()=>{
            try
            {
                int mask=0;
                for(int i=0;i<8;i++) if(_collisionMask[i].IsChecked==true) mask|=1<<i;
                Close(_draft.Finish(ReadSize(),_collisionLayer.SelectedIndex+1,mask));
            }
            catch(Exception error) when(error is InvalidDataException or ArgumentException) { RefreshStatus(error.Message); }
        });save.Name="TileMapSave";save.Classes.Add("primary");actions.Children.Add(save);
        actions.Children.Add(Button("Cancel",()=>Close(null)));
        Grid.SetRow(actions,3);Grid.SetColumnSpan(actions,3);grid.Children.Add(actions);
        Content=grid;
        Closed+=(_,_)=>_cache.Dispose();
        RefreshStatus(_brushError);
    }

    /// <summary>Refresh the authoring-only catalog without changing the map draft.</summary>
    private void RefreshPresets(string? selection)
    {
        _brushPresets.ItemsSource=_brushSnapshot?.Brushes??[];
        _brushPresets.SelectedItem=_brushSnapshot?.Brushes.FirstOrDefault(b=>b.Name==selection);
        RefreshPresetActions();
    }

    /// <summary>Unavailable catalogs cannot be overwritten; missing individual assets can still be removed.</summary>
    private void RefreshPresetActions()
    {
        bool terrain=_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain;
        _saveBrush.IsEnabled=!terrain&&_brushSnapshot is not null&&_brushSnapshot.Brushes.Count<TileBrushStore.Limit;
        _removeBrush.IsEnabled=_brushSnapshot is not null&&_brushPresets.SelectedItem is TileBrushPreset;
        _applyBrush.IsEnabled=!terrain&&_removeBrush.IsEnabled;
    }

    /// <summary>Persist only an explicitly named brush; the scene remains untouched even when cancelling the map.</summary>
    private void SaveBrush()
    {
        if(_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain||_brushSnapshot is not {} snapshot) return;
        _surface.Cancel();
        try
        {
            var name=_brushName.Text?.Trim()??"";
            if(name.Length==0){RefreshStatus(T("TileBrushEnterName"));return;}
            if(snapshot.Brushes.Any(b=>string.Equals(b.Name,name,StringComparison.OrdinalIgnoreCase)))
            {RefreshStatus(T("TileBrushDuplicate"));return;}
            if(_asset.SelectedItem is not AssetChoice asset||_cache.Get(asset.Path) is not {} image||
                _region is {} crop&&!crop.Fits(image.PixelSize)){RefreshStatus(T("TileRegionInvalid"));return;}
            var brush=new TileBrushPreset(name,asset.Path,_solid.IsChecked==true,_layer.SelectedIndex,_region,CurrentOrientation);
            _brushSnapshot=TileBrushStore.Save(_directory,snapshot,snapshot.Brushes.Append(brush));
            _brushName.Text="";RefreshPresets(name);RefreshStatus(EditorLocalization.Format("TileBrushSaved",name));
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Restore texture, crop, orientation, solidity and visual layer atomically into the current brush.</summary>
    private void ApplyBrush()
    {
        if(_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain||_brushPresets.SelectedItem is not TileBrushPreset brush) return;
        var asset=_asset.Items.OfType<AssetChoice>().FirstOrDefault(c=>c.Path==brush.AssetPath);
        if(asset is null||_cache.Get(brush.AssetPath) is not {} image||brush.Region is {} crop&&!crop.Fits(image.PixelSize))
        {RefreshStatus(T("TileBrushSourceMissing"));return;}
        _surface.Cancel();
        _asset.SelectedItem=asset;_region=brush.Region;_solid.IsChecked=brush.Solid;_layer.SelectedIndex=brush.Layer;
        if(_region is {} region) _lastRegions[brush.AssetPath]=region;
        _turns=brush.Orientation.QuarterTurns;_flipX.IsChecked=brush.Orientation.FlipX;_flipY.IsChecked=brush.Orientation.FlipY;
        RefreshBrush();RefreshStatus(EditorLocalization.Format("TileBrushApplied",brush.Name));
    }

    /// <summary>Remove only the selected preset; no source image or painted cell is removed.</summary>
    private void RemoveBrush()
    {
        if(_brushSnapshot is not {} snapshot||_brushPresets.SelectedItem is not TileBrushPreset brush) return;
        _surface.Cancel();
        try
        {
            _brushSnapshot=TileBrushStore.Save(_directory,snapshot,snapshot.Brushes.Where(b=>b!=brush));
            RefreshPresets(null);RefreshStatus(EditorLocalization.Format("TileBrushRemoved",brush.Name));
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Pick a known asset visually; the palette owns only small decoded thumbnails.</summary>
    private async Task OpenPaletteAsync()
    {
        _surface.Cancel();
        var paths=_asset.Items.OfType<AssetChoice>().Select(c=>c.Path).ToArray();
        var dialog=new TileAssetPaletteWindow(_directory,paths,(_asset.SelectedItem as AssetChoice)?.Path);
        var selected=await dialog.ShowDialog<string?>(this);
        if(selected is not null)
        {
            _asset.SelectedItem=_asset.Items.OfType<AssetChoice>().Single(c=>c.Path==selected);
            _region=null;RefreshBrush();RefreshStatus(null);
        }
    }

    /// <summary>Choose an original terrain brush visually; only confirmation imports or reuses the atlas and selects an exact cell.</summary>
    private async Task OpenReadyTerrainAsync()
    {
        bool auto=_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain;
        var result=await new PrototypeSpriteGalleryWindow(terrainBrushOnly:true,connectedTerrain:auto).ShowDialog<PrototypeSpriteGalleryWindow.Result?>(this);
        if(!IsVisible||result is null||!PrototypeShapeAsset.IsTerrain(result.Shape)||auto!=(_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain))return;
        try
        {
            string[] old=_asset.Items.OfType<AssetChoice>().Select(c=>c.Path).ToArray();
            string path=auto?PrototypeTerrainAsset.FindOrCreateConnectedAtlas(_directory,old,result.Shape):PrototypeTerrainAsset.FindOrCreateAtlas(_directory,old);
            // Revalidate the exact on-disk atlas from a fresh cache instead of trusting an old preview.
            _surface.Cancel();_cache.Dispose();
            if(_cache.Get(path) is not {} image||image.PixelSize!=new PixelSize(256,auto?256:192))
                throw new InvalidDataException(T("TileRegionInvalid"));
            LastImportedAsset=path;
            var choices=old.Append(path).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).Select(p=>new AssetChoice(p)).ToArray();
            _asset.ItemsSource=choices;_asset.SelectedItem=choices.Single(c=>c.Path==path);
            if(!auto)_mode.SelectedIndex=(int)TileMapPaintMode.Brush;
            _region=auto?TileAutoTerrain.First(image.PixelSize):PrototypeTerrainAsset.Region(result.Shape);_lastRegions[path]=_region.Value;
            RefreshBrush();RefreshStatus(EditorLocalization.Format("TileReadyTerrainSelected",T(PrototypeShapeAsset.NameKey(result.Shape))));
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Explicitly create independent PNG resources from the selected sheet, without editing the map.</summary>
    private async Task OpenAtlasAsync()
    {
        _surface.Cancel();
        if(_asset.SelectedItem is not AssetChoice chosen||_cache.Get(chosen.Path) is not {} image)
        {RefreshStatus(T("SpriteUnavailable"));return;}
        var dialog=new TileAtlasWindow(_directory,chosen.Path,image,_region??(_lastRegions.TryGetValue(chosen.Path,out var previous)?previous:null));
        var result=await dialog.ShowDialog<TileAtlasResult?>(this);
        if(result?.Region is {} region)
        {
            _region=region;_lastRegions[chosen.Path]=region;RefreshBrush();RefreshStatus(null);return;
        }
        var paths=result?.Files;
        if(paths is not {Length:>0}) return;
        LastImportedAsset=paths[0];
        var old=_asset.Items.OfType<AssetChoice>().Select(c=>c.Path).ToArray();
        var all=old.Concat(paths).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)
            .Select(path=>new AssetChoice(path)).ToArray();
        _asset.ItemsSource=all;
        _asset.SelectedItem=all.Single(c=>c.Path==LastImportedAsset);
        RefreshStatus(EditorLocalization.Format("TileAtlasCreated",paths.Length));
    }

    /// <summary>Explicitly create original sample artwork and select it; this does not change a map cell.</summary>
    private void CreateTerrainExample()
    {
        if(_mode.SelectedIndex!=(int)TileMapPaintMode.AutoTerrain)return;
        _surface.Cancel();
        try
        {
            string path=TileTerrainExample.Create(_directory);
            LastImportedAsset=path;
            _asset.ItemsSource=_asset.Items.OfType<AssetChoice>().Append(new(path)).OrderBy(c=>c.Path,StringComparer.Ordinal).ToArray();
            _asset.SelectedItem=_asset.Items.OfType<AssetChoice>().Single(c=>c.Path==path);
            RefreshBrush();RefreshStatus(EditorLocalization.Format("TileTerrainExampleCreated",path));
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Sample the active layer's exact texture and solidity without changing map history.</summary>
    private void SampleTile((int X,int Y) cell)
    {
        var tile=_draft.ValueAt(cell,_layer.SelectedIndex);
        if(tile is null){RefreshStatus(T("TileMapPickEmpty"));return;}
        var match=_asset.Items.OfType<AssetChoice>().FirstOrDefault(c=>c.Path==tile.AssetPath);
        if(match is null){RefreshStatus(T("SpriteUnavailable"));return;}
        _asset.SelectedItem=match;_solid.IsChecked=tile.Solid;_region=tile.Region;
        if(_region is {} region) _lastRegions[tile.AssetPath]=region;
        _turns=tile.Orientation.QuarterTurns;_flipX.IsChecked=tile.Orientation.FlipX;_flipY.IsChecked=tile.Orientation.FlipY;
        RefreshBrush();
        RefreshStatus(EditorLocalization.Format("TileMapPicked",match.ToString()));
    }

    /// <summary>Display variant zero for terrain, independently of the ordinary atlas/rotation controls.</summary>
    private (Bitmap? Image,TileSourceRect? Region,TileOrientation Orientation) PreviewBrush()
    {
        var image=(_asset.SelectedItem as AssetChoice)?.Path is string path?_cache.Get(path):null;
        if(_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain)
        {
            if(image is null||!SpriteSheetImporter.IsValidGrid(image.PixelSize,4,4,16))return(null,null,default);
            return(image,TileAutoTerrain.First(image.PixelSize),default);
        }
        return(image,_region,CurrentOrientation);
    }

    /// <summary>Reflect the exact selected image or source region in the brush swatch.</summary>
    private void RefreshBrush()
    {
        _preview.InvalidateVisual();
        _rotate.Content="↻ "+CurrentOrientation.Degrees+"°";
        bool terrain=_mode.SelectedIndex==(int)TileMapPaintMode.AutoTerrain;
        _terrainExample.IsVisible=terrain;
        _readyTerrain.Content=T(terrain?"TileReadyAutoTerrainTitle":"TileReadyTerrainTitle");
        ToolTip.SetTip(_readyTerrain,T(terrain?"TileReadyAutoTerrainHelp":"TileReadyTerrainHelp"));
        _clearRegion.IsEnabled=!terrain&&_region.HasValue;
        _previousRegion.IsEnabled=_nextRegion.IsEnabled=!terrain&&TryCurrentAtlas(out _,out _);
        _rotate.IsEnabled=_flipX.IsEnabled=_flipY.IsEnabled=!terrain;
        _preview.SetValue(ToolTip.TipProperty,terrain?T("TileAutoTerrainHint"):_region is {} r?EditorLocalization.Format("TileRegionInfo",r.X,r.Y,r.Width,r.Height):null);
    }

    /// <summary>Resolve the current aligned atlas for fast next/previous brush selection.</summary>
    private bool TryCurrentAtlas(out string path,out PixelSize pixels)
    {
        path="";pixels=default;
        if(_region is not {} region||_asset.SelectedItem is not AssetChoice chosen||
            _cache.Get(chosen.Path) is not {} image||!region.TryGetGrid(image.PixelSize,out _)) return false;
        path=chosen.Path;pixels=image.PixelSize;return true;
    }

    /// <summary>Change only the active brush, without adding a scene history entry.</summary>
    private void StepRegion(int direction)
    {
        if(!TryCurrentAtlas(out var path,out var pixels)||_region is not {} region) return;
        _surface.Cancel();_region=region.Step(pixels,direction);_lastRegions[path]=_region.Value;
        RefreshBrush();RefreshStatus(null);
    }

    /// <summary>Keep the copied rectangle in this dialog only; switch directly to reusable placement mode.</summary>
    private void CopyStamp((int X,int Y) first,(int X,int Y) last,int size,int layer,bool allLayers)
    {
        _moveSource=null;
        var stamp=_draft.Copy(first,last,size,layer,allLayers);
        ReviewedTileStamp? reviewed=null;
        // A composite operation can affect four layers. Review exact source asset bytes even for a
        // dialog-local copy; a missing/changed sprite cannot authorize a broader edit from a stale cache.
        if(allLayers)
        {
            try
            {
                var preset=new TileStampPreset("Composite",size,0,false,stamp.Width,stamp.Height,stamp.Tiles.ToArray(),true);
                var assets=TileStampStore.ReviewAssets(_directory,preset);
                _cache.Dispose();
                foreach(var asset in assets)
                    if(_cache.Get(asset.Path) is not {} image||image.PixelSize!=asset.Size)
                        throw new InvalidDataException(T("TileStampSourceInvalid")+": "+asset.Path);
                TileStampStore.ConfirmAssets(_directory,assets);
                reviewed=new(preset,assets);
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {throw new InvalidDataException(T("TileStampSourceInvalid"),error);}
        }
        bool resetHoles=allLayers||_stamp?.AllLayers==true;
        _stamp=stamp;
        if(resetHoles)_stampHoles.IsChecked=false; // Never inherit an all-layer erase policy across copied scopes.
        _stampCellSize=size; _loadedStamp=reviewed;
        _moveSource=new((Math.Min(first.X,last.X),Math.Min(first.Y,last.Y)),size,layer,_draft.Revision,stamp);
        _mode.SelectedIndex=(int)TileMapPaintMode.Stamp;
        RefreshStatus(null);
    }

    /// <summary>Open the project library without altering the map. A loaded stamp restores explicit placement defaults.</summary>
    private async Task OpenStampLibraryAsync()
    {
        _surface.Cancel();
        try
        {
            int size=ReadSize();
            TileStampPreset? candidate=_stamp is {} stamp
                ? new("",_stampCellSize,stamp.AllLayers?0:_layer.SelectedIndex,_stampHoles.IsChecked==true,stamp.Width,stamp.Height,stamp.Tiles.ToArray(),stamp.AllLayers) : null;
            var reviewed=await new TileStampLibraryWindow(_directory,size,candidate).ShowDialog<ReviewedTileStamp?>(this);
            if(reviewed is null)return;
            if(ReadSize()!=reviewed.Preset.CellSize) throw new InvalidDataException(EditorLocalization.Format("TileStampSizeMismatch",reviewed.Preset.CellSize,ReadSize()));
            TileStampStore.ConfirmAssets(_directory,reviewed.Assets);
            // The old brush cache may have a previous revision. Re-decode the reviewed textures before arming.
            _cache.Dispose();
            foreach(var asset in reviewed.Assets)
                if(_cache.Get(asset.Path) is not {} image||image.PixelSize!=asset.Size)
                    throw new InvalidDataException(T("TileStampSourceInvalid")+": "+asset.Path);
            TileStampStore.ConfirmAssets(_directory,reviewed.Assets);
            _moveSource=null;
            _stamp=reviewed.Preset.ToStamp();_stampCellSize=reviewed.Preset.CellSize;_loadedStamp=reviewed;
            if(!reviewed.Preset.AllLayers)_layer.SelectedIndex=reviewed.Preset.Layer;
            // All-layer deletion must be re-armed explicitly on each load, even if a preset remembers it.
            _stampHoles.IsChecked=!reviewed.Preset.AllLayers&&reviewed.Preset.Holes;
            _mode.SelectedIndex=(int)TileMapPaintMode.Stamp;RefreshBrush();
            RefreshStatus(reviewed.Preset.AllLayers&&reviewed.Preset.Holes?T("TileStampAllHolesRearm"):null);
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Transform the armed pattern without changing map cells or the original saved preset.</summary>
    private bool CanTransformStamp()=>!_movingRegion&&!_surface.HasActiveGesture&&_stamp is not null&&
        _mode.SelectedIndex==(int)TileMapPaintMode.Stamp&&int.TryParse(_size.Text,out int size)&&size==_stampCellSize;
    private async Task OpenStampTransformAsync()
    {
        if(!CanTransformStamp()||_stamp is not {} original)return;
        _surface.Cancel();
        try
        {
            int size=ReadSize(),layer=_layer.SelectedIndex;bool holes=_stampHoles.IsChecked==true;
            long revision=_draft.Revision;
            ConfirmLoadedStamp(original,size);
            var preset=new TileStampPreset("Transform",size,original.AllLayers?0:layer,holes,
                original.Width,original.Height,original.Tiles.ToArray(),original.AllLayers);
            var assets=TileStampStore.ReviewAssets(_directory,preset);
            if(_loadedStamp is {} prior&&!prior.Assets.OrderBy(a=>a.Path,StringComparer.Ordinal)
                .SequenceEqual(assets.OrderBy(a=>a.Path,StringComparer.Ordinal)))
                throw new InvalidDataException(T("TileStampSourceInvalid"));
            _cache.Dispose();
            foreach(var asset in assets)
                if(_cache.Get(asset.Path) is not {} image||image.PixelSize!=asset.Size)
                    throw new InvalidDataException(T("TileStampSourceInvalid")+": "+asset.Path);
            TileStampStore.ConfirmAssets(_directory,assets);
            var transformed=await new TileStampTransformWindow(original,size,_cache.Get).ShowDialog<TileMapStamp?>(this);
            if(transformed is null)return;
            if(!CanTransformStamp()||!ReferenceEquals(_stamp,original)||revision!=_draft.Revision||ReadSize()!=size||
                _layer.SelectedIndex!=layer||(_stampHoles.IsChecked==true)!=holes||!transformed.Fits((0,0),size))
                throw new InvalidDataException(T("TileMoveStale"));
            if(transformed.SamePattern(original))return;
            TileStampStore.ConfirmAssets(_directory,assets);
            // No transform changes source paths or crops; the reviewed bytes remain authoritative.
            var result=preset with{Width=transformed.Width,Height=transformed.Height,Tiles=transformed.Tiles.ToArray()};
            _stamp=transformed;_loadedStamp=new(result,assets);
            // A transformed footprint is not the original cut source and must never be treated as a move.
            _moveSource=null;
            RefreshStatus(EditorLocalization.Format("TileStampTransformDone",transformed.Width,transformed.Height));
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Review every repeated stamp destination and publish the exact batch only after confirming image bytes and draft revision.</summary>
    private async Task OpenStampArrayAsync()
    {
        if(!CanTransformStamp()||_stamp is not {} stamp)return;
        _surface.Cancel();
        try
        {
            int size=ReadSize(),layer=_layer.SelectedIndex;bool holes=_stampHoles.IsChecked==true;
            long revision=_draft.Revision;
            ConfirmLoadedStamp(stamp,size);
            var preset=new TileStampPreset("Array",size,stamp.AllLayers?0:layer,holes,stamp.Width,stamp.Height,stamp.Tiles.ToArray(),stamp.AllLayers);
            var assets=TileStampStore.ReviewAssets(_directory,preset);
            if(_loadedStamp is {} prior&&!prior.Assets.OrderBy(a=>a.Path,StringComparer.Ordinal)
                .SequenceEqual(assets.OrderBy(a=>a.Path,StringComparer.Ordinal)))
                throw new InvalidDataException(T("TileStampSourceInvalid"));
            var review=await new TileStampArrayWindow(_draft,stamp,size,layer,holes,_x,_y).ShowDialog<TileStampArrayReview?>(this);
            if(review is null)return;
            if(!CanTransformStamp()||!ReferenceEquals(stamp,_stamp)||revision!=_draft.Revision||ReadSize()!=size||
                _layer.SelectedIndex!=layer||(_stampHoles.IsChecked==true)!=holes)
                throw new InvalidDataException(T("TileMoveStale"));
            TileStampStore.ConfirmAssets(_directory,assets);
            if(_draft.ApplyStampArray(stamp,review))
            {
                _moveSource=null;
                var first=review.Anchors[0];
                if(!stamp.FitsPage(first,(_x,_y)))Navigate(first.X-(Columns-stamp.Width)/2,first.Y-(Rows-stamp.Height)/2);
                RefreshStatus(EditorLocalization.Format("TileStampArrayDone",review.Anchors.Length,review.Changes.Length));
            }
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Only a local copy of the exact current draft and cell size can be moved; library stamps cannot be removed.</summary>
    private bool CanMoveRegion()=>!_movingRegion&&_moveSource is {} source&&ReferenceEquals(_stamp,source.Stamp)&&
        source.Revision==_draft.Revision&&int.TryParse(_size.Text,out int size)&&size==source.CellSize;

    /// <summary>Read-only review first, then one complete overlap-safe move into the local map draft.</summary>
    private async Task OpenMoveRegionAsync()
    {
        if(!CanMoveRegion()||_moveSource is not {} source)return;
        _surface.Cancel();_movingRegion=true;
        try
        {
            ConfirmLoadedStamp(source.Stamp,source.CellSize);
            var review=await new TileMapMoveWindow(source,_draft).ShowDialog<TileMapMoveReview?>(this);
            if(review is null)return;
            if(!ReferenceEquals(source,_moveSource)||!ReferenceEquals(source.Stamp,_stamp)||
                source.Revision!=_draft.Revision||ReadSize()!=source.CellSize)
                throw new InvalidDataException(T("TileMoveStale"));
            ConfirmLoadedStamp(source.Stamp,source.CellSize);
            if(_draft.Move(source,review))
            {
                _moveSource=null;
                if(!source.Stamp.FitsPage(review.Target,(_x,_y)))
                    Navigate(review.Target.X-(Columns-source.Stamp.Width)/2,review.Target.Y-(Rows-source.Stamp.Height)/2);
                RefreshStatus(EditorLocalization.Format("TileMoveDone",source.Stamp.Tiles.Count,review.Target.X,review.Target.Y));
                return;
            }
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);return;}
        finally
        {
            _movingRegion=false;
            _moveRegion.IsEnabled=CanMoveRegion();
        }
        RefreshStatus(null);
    }

    /// <summary>A reviewed library or composite stamp keeps its exact cell size and asset revisions through each placement.</summary>
    private void ConfirmLoadedStamp(TileMapStamp stamp,int size)
    {
        if(!ReferenceEquals(_stamp,stamp)||_loadedStamp is not {} reviewed)return;
        if(size!=reviewed.Preset.CellSize)throw new InvalidDataException(EditorLocalization.Format("TileStampSizeMismatch",reviewed.Preset.CellSize,size));
        try{TileStampStore.ConfirmAssets(_directory,reviewed.Assets);}
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {throw new InvalidDataException(T("TileStampSourceInvalid"),error);}
    }

    /// <summary>Round-trippable bounded integer world cell size.</summary>
    private int ReadSize()=>int.TryParse(_size.Text,out int size)&&size is >=SceneTileMap.MinCellSize and <=SceneTileMap.MaxCellSize
        ? size : throw new InvalidDataException(T("TileMapInvalidSize"));

    /// <summary>Review mass solidity authoring independently of the visual brush before applying it.</summary>
    private async Task OpenCollisionEditAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion)return;
        try
        {
            int size=ReadSize();
            string? brush=(_asset.SelectedItem as AssetChoice)?.Path;
            var review=await new TileMapCollisionEditWindow(_draft,_x,_y,size,_layer.SelectedIndex,brush).ShowDialog<TileCollisionReview?>(this);
            if(review is null||_surface.HasActiveGesture||_movingRegion)return;
            if(ReadSize()!=size)throw new InvalidDataException(T("TileMoveStale"));
            if(_draft.EditCollision(review)){_moveSource=null;RefreshStatus(EditorLocalization.Format("TileCollisionEditDone",review.Changed));}
        }
        catch(InvalidDataException error){RefreshStatus(error.Message);}
    }

    /// <summary>Open a scoped orientation review without painting any cells or changing the active brush.</summary>
    private async Task OpenOrientationEditAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion)return;
        try
        {
            int size=ReadSize();string? brush=(_asset.SelectedItem as AssetChoice)?.Path;var orientation=CurrentOrientation;
            var review=await new TileMapOrientationWindow(_draft,_cache.Get,_x,_y,size,_layer.SelectedIndex,brush,orientation)
                .ShowDialog<TileOrientationReview?>(this);
            if(review is null||_surface.HasActiveGesture||_movingRegion)return;
            if(ReadSize()!=size||CurrentOrientation!=orientation||(_asset.SelectedItem as AssetChoice)?.Path!=brush||
                _x!=review.Request.X||_y!=review.Request.Y)throw new InvalidDataException(T("TileMoveStale"));
            if(_draft.EditOrientation(review)){_moveSource=null;RefreshStatus(EditorLocalization.Format("TileOrientationDone",review.Changes.Length));}
        }
        catch(InvalidDataException error){RefreshStatus(error.Message);}
    }

    /// <summary>Use the current brush's exact image as a replacement; retain every existing tile's other properties.</summary>
    private async Task OpenAssetReplacementAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion||_asset.SelectedItem is not AssetChoice asset)return;
        try
        {
            int size=ReadSize();
            // The one-cell transient preset invokes the existing bounded project-local image/hash review;
            // it is never saved to the stamp library and does not change the brush.
            var target=TileStampStore.ReviewAssets(_directory,new TileStampPreset("replacement",size,0,false,1,1,
                [new TileCell(0,0,asset.Path)])).Single();
            var review=await new TileMapAssetReplaceWindow(_draft,target,_x,_y,size,_layer.SelectedIndex).ShowDialog<TileReplaceReview?>(this);
            if(review is null||_surface.HasActiveGesture||_movingRegion)return;
            if(ReadSize()!=size||(_asset.SelectedItem as AssetChoice)?.Path!=target.Path)
                throw new InvalidDataException(T("TileMoveStale"));
            TileStampStore.ConfirmAssets(_directory,[target]);
            if(_draft.ReplaceAsset(review)){_moveSource=null;RefreshStatus(EditorLocalization.Format("TileReplaceDone",review.Count));}
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {RefreshStatus(error.Message);}
    }

    /// <summary>Show a layer transfer review without altering the map until the exact request is confirmed.</summary>
    private async Task OpenLayerTransferAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion)return;
        try
        {
            int size=ReadSize();
            var reviewed=await new TileMapLayerWindow(_draft,_x,_y,size,_layer.SelectedIndex).ShowDialog<TileLayerReview?>(this);
            if(reviewed is null||_surface.HasActiveGesture||_movingRegion)return;
            if(ReadSize()!=size)throw new InvalidDataException(T("TileMoveStale"));
            if(_draft.TransferLayer(reviewed)){_moveSource=null;_layer.SelectedIndex=reviewed.Request.Target;RefreshStatus(null);}
        }
        catch(InvalidDataException error){RefreshStatus(error.Message);}
    }

    /// <summary>Review the current unsaved draft and navigate only when the exact revision still matches.</summary>
    private async Task OpenOverviewAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion)return;
        long revision=_draft.Revision;
        var choice=await new TileMapOverviewWindow(_draft.Overview(),_x,_y).ShowDialog<TileMapOverviewRow?>(this);
        if(choice is null||_draft.Revision!=revision||_surface.HasActiveGesture||_movingRegion)return;
        var target=choice.Chunk.ViewOrigin;
        Navigate(target.X,target.Y);
    }

    /// <summary>Find and focus a reviewed exact cell without changing brush texture, scene data, or draft history.</summary>
    private async Task OpenTileFindAsync()
    {
        if(_surface.HasActiveGesture||_movingRegion)return;
        long revision=_draft.Revision;
        int size;
        try{size=ReadSize();}catch(InvalidDataException error){RefreshStatus(error.Message);return;}
        var choice=await new TileMapFindWindow(_draft.FindSnapshot(),_cache.Get,_layer.SelectedIndex,(_asset.SelectedItem as AssetChoice)?.Path)
            .ShowDialog<TileCell?>(this);
        if(choice is null||_surface.HasActiveGesture||_movingRegion)return;
        try
        {
            if(_draft.Revision!=revision||ReadSize()!=size||!SceneTileMap.ValidCell(size,choice.X,choice.Y)||_draft.ValueAt((choice.X,choice.Y),choice.Layer)!=choice)
                throw new InvalidDataException(T("TileMoveStale"));
            Navigate(choice.X-Columns/2,choice.Y-Rows/2);_layer.SelectedIndex=choice.Layer;
            _surface.FocusCell((choice.X,choice.Y));
            RefreshStatus(EditorLocalization.Format("TileFindFocused",choice.X,choice.Y,T("TileMapVisualLayer"+choice.Layer)));
        }
        catch(InvalidDataException error){RefreshStatus(error.Message);}
    }

    /// <summary>Move the fixed-size paint viewport without changing authored coordinates or history.</summary>
    private void Navigate(int x,int y)
    {
        _surface.Cancel();
        _x=Math.Clamp(x,-1250,1250-Columns);_y=Math.Clamp(y,-1250,1250-Rows);
        _originX.Text=_x.ToString();_originY.Text=_y.ToString();RefreshStatus(null);
    }

    /// <summary>Show count and current operation errors; invalidate only the single paint surface.</summary>
    private void RefreshStatus(string? error)
    {
        var mode=(TileMapPaintMode)_mode.SelectedIndex;
        bool composite=mode==TileMapPaintMode.CopyAll||mode==TileMapPaintMode.Stamp&&_stamp?.AllLayers==true;
        _layer.IsEnabled=!composite;_otherLayers.IsEnabled=!composite&&_fullPreview.IsChecked!=true;
        _fullPreview.IsEnabled=!composite;
        _stampHoles.IsEnabled=mode==TileMapPaintMode.Stamp;
        _stampHoles.Content=T(composite?"TileStampAllHoles":"TileStampHoles");
        ToolTip.SetTip(_stampHoles,composite?T("TileStampAllHolesHint"):null);
        string hint=mode switch{TileMapPaintMode.Copy=>T("TileStampCopyHint"),TileMapPaintMode.CopyAll=>T("TileStampAllCopyHint"),
            TileMapPaintMode.Stamp=>T(composite?"TileStampAllPlaceHint":"TileStampPlaceHint"),TileMapPaintMode.Route=>_surface.RouteStatus,TileMapPaintMode.AutoTerrain=>T("TileAutoTerrainHint"),_=>T("TileMapHint")};
        _status.Text=error??EditorLocalization.Format("TileMapCount",_draft.Count,SceneTileMap.MaxCells)+
            (mode is TileMapPaintMode.Stamp or TileMapPaintMode.Copy or TileMapPaintMode.CopyAll
                ?_stamp is {} stamp?" · "+EditorLocalization.Format("TileStampSize",stamp.Width,stamp.Height,stamp.Tiles.Count)+
                    (stamp.AllLayers?" · "+CompositeLayerCounts(stamp.Tiles):""):""
                :mode!=TileMapPaintMode.AutoTerrain&&_region is {} r?" · "+EditorLocalization.Format("TileRegionInfo",r.X,r.Y,r.Width,r.Height):"")+" · "+hint;
        if(_stampInfo is not null)
        {
            _stampInfo.Text=_stamp is {} armed?EditorLocalization.Format("TileStampSize",armed.Width,armed.Height,armed.Tiles.Count)+
                " · "+T(armed.AllLayers?"TileStampAllScope":"TileStampSingleScope")+
                (mode==TileMapPaintMode.Stamp?" · "+T("TileStampArmed"):""):T("TileStampNotArmed");
            _useStamp.IsEnabled=_stamp is not null&&mode!=TileMapPaintMode.Stamp&&
                int.TryParse(_size.Text,out int stampSize)&&stampSize==_stampCellSize;
        }
        if(_transformStamp is not null)_transformStamp.IsEnabled=CanTransformStamp();
        if(_arrayStamp is not null)_arrayStamp.IsEnabled=CanTransformStamp();
        if(_moveRegion is not null)
        {
            _moveRegion.IsEnabled=CanMoveRegion();
            if(error is null&&_moveRegion.IsEnabled)_status.Text+=" · "+T("TileMoveReady");
        }
        _undo.IsEnabled=_draft.CanUndo;_redo.IsEnabled=_draft.CanRedo;RefreshCellInfo(_surface.PointerCell);_surface.InvalidateVisual();
    }

    /// <summary>Show the addressed cell and selected visual layer without affecting the brush or history.</summary>
    private void RefreshCellInfo((int X,int Y)? cell)
    {
        if(cell is not {} position||_layer.SelectedIndex<0)
        {_cellInfo.Text=T("TileViewCellHint");ToolTip.SetTip(_cellInfo,null);return;}
        int layer=_layer.SelectedIndex,occupied=0;
        var paths=new List<string>();
        for(int i=0;i<SceneTileMap.LayerCount;i++)
            if(_draft.ValueAt(position,i) is {} member)
            {occupied++;paths.Add(T("TileMapVisualLayer"+i)+": "+member.AssetPath);}
        var tile=_draft.ValueAt(position,layer);
        var caption=tile is null?T("TileViewEmpty"):EditorLocalization.Format("TileViewTile",
            System.IO.Path.GetFileName(tile.AssetPath),T(tile.Solid?"TileViewSolid":"TileViewNonSolid"));
        _cellInfo.Text=EditorLocalization.Format("TileViewCell",position.X,position.Y,T("TileMapVisualLayer"+layer),
            caption,occupied,SceneTileMap.LayerCount);
        ToolTip.SetTip(_cellInfo,paths.Count==0?null:string.Join(Environment.NewLine,paths));
    }

    internal static string CompositeLayerCounts(IEnumerable<TileCell> tiles)
    {
        var counts=new int[SceneTileMap.LayerCount];
        foreach(var tile in tiles)if(tile.Layer>=0&&tile.Layer<counts.Length)counts[tile.Layer]++;
        return EditorLocalization.Format("TileStampLayerCounts",counts[0],counts[1],counts[2],counts[3]);
    }

    /// <summary>Build a localized ordinary navigation/edit control.</summary>
    private static Button Button(string key,Action action)
    {
        var button=new Button{Content=T(key)};
        button.Click+=(_,_)=>action();return button;
    }

    /// <summary>Render the current brush using the same crop as the actual map.</summary>
    private sealed class TileSwatch(Func<(Bitmap? Image,TileSourceRect? Region,TileOrientation Orientation)> brush):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);var (image,region,orientation)=brush();
            if(image is not null) TileMapCanvas.DrawTile(context,image,new Rect(Bounds.Size),region,orientation);
        }
    }

    /// <summary>Paints one fixed view of a sparse map and accumulates captured freehand strokes.</summary>
    private sealed class TilePaintSurface(TileMapDraft draft,Func<string,Bitmap?> bitmap,
        Func<(string? Asset,int Size,bool Solid,int Layer,TileMapPaintMode Mode,TileSourceRect? Region,TileOrientation Orientation)> selection,Func<(int X,int Y)> origin,
        Func<(int Layer,bool Other,bool Full)> display,Action<(int X,int Y)> pick,Action<string?> refresh,
        Action<(int X,int Y)?> hoverInfo,
        Func<(TileMapStamp? Stamp,bool Holes,TileMapPaintMode Mode)> stampSelection, Action<(int X,int Y),(int X,int Y),int,int,bool> copyStamp, Action<TileMapStamp,int> confirmStamp):Control
    {
        private TileMapPaintStroke? _stroke;
        private string? _paint;
        private TileSourceRect? _strokeRegion;
        private TileOrientation _strokeOrientation;
        private int _size,_strokeLayer;
        private bool _solid;
        private IPointer? _pointer;
        // Resizing the painting viewport during an active stroke would change its coordinate frame.
        internal bool HasActiveGesture => _pointer is not null;
        private TileMapPaintMode _gestureMode;
        private (int X,int Y)? _copyStart,_hover,_focusCell;
        internal (int X,int Y)? PointerCell {get;private set;}
        private double _pixels=PixelCell;

        /// <summary>Change presentation scale only; never alter page coordinates, cell size or map history.</summary>
        internal void SetZoom(int percent)
        {
            if(HasActiveGesture||!ZoomLevels.Contains(percent))return;
            _hover=null;SetPointerCell(null);_pixels=PixelCell*percent/100.0;
            Width=Columns*_pixels;Height=Rows*_pixels;InvalidateVisual();
        }

        /// <summary>Refresh the hover readout only when its addressed cell actually changes.</summary>
        private void SetPointerCell((int X,int Y)? cell)
        {
            if(PointerCell==cell)return;
            PointerCell=cell;hoverInfo(cell);
        }
        /// <summary>Draw a persistent navigation outline until a new gesture or page navigation; never place a brush.</summary>
        internal void FocusCell((int X,int Y) cell)
        {
            _focusCell=cell;SetPointerCell(cell);InvalidateVisual();
        }
        private TileMapStamp? _placingStamp;
        private bool _placeHoles;
        private NavigationCell? _routeStart,_routeGoal;
        private GridPathResult? _routeResult;

        internal string RouteStatus => _routeResult switch
        {
            {Status:GridPathStatus.Found} found=>EditorLocalization.Format("TileRouteFound",found.Cells.Length-1),
            {Status:GridPathStatus.BlockedStart}=>T("TileRouteBlockedStart"),
            {Status:GridPathStatus.BlockedGoal}=>T("TileRouteBlockedGoal"),
            {Status:GridPathStatus.Unreachable}=>T("TileRouteUnreachable"),
            {Status:GridPathStatus.OutsideBounds}=>T("TileRouteOutside"),
            _=>_routeStart.HasValue?T("TileRouteChooseGoal"):T("TileRouteHint")
        };

        /// <summary>All solid visual layers are blocked; empty and non-solid cells are walkable in this page-only test.</summary>
        private bool AnySolid(int x,int y)
        {
            for(int layer=0;layer<SceneTileMap.LayerCount;layer++)
                if(draft.ValueAt((x,y),layer)?.Solid==true)return true;
            return false;
        }
        private bool IsRouteBlocked(int x,int y,int size)=>!SceneTileMap.ValidCell(size,x,y)||AnySolid(x,y);

        /// <summary>Pick two cells, then compute an isolated route on the current draft. No brush or history changes.</summary>
        private void SelectRoute((int X,int Y) cell,int size)
        {
            var point=new NavigationCell(cell.X,cell.Y);
            if(_routeStart is null||_routeGoal is not null)
            {
                _routeStart=point;_routeGoal=null;_routeResult=null;
                if(IsRouteBlocked(cell.X,cell.Y,size))_routeResult=new(GridPathStatus.BlockedStart,[],0);
                return;
            }
            _routeGoal=point;
            var (ox,oy)=origin();
            var blocked=new bool[Columns*Rows];
            for(int y=0;y<Rows;y++)for(int x=0;x<Columns;x++)blocked[y*Columns+x]=IsRouteBlocked(ox+x,oy+y,size);
            _routeResult=GridNavigation2D.Find(new(ox,oy),Columns,Rows,blocked,_routeStart.Value,point);
        }

        /// <summary>Draw visible grid and immediate stroke feedback without changing the draft.</summary>
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            var (ox,oy)=origin();
            var (layer,other,full)=display();
            var stampChoice=stampSelection();
            bool route=stampChoice.Mode==TileMapPaintMode.Route;
            bool composite=stampChoice.Mode==TileMapPaintMode.CopyAll||stampChoice.Mode==TileMapPaintMode.Stamp&&stampChoice.Stamp?.AllLayers==true;
            var gridPen=new Pen(new SolidColorBrush(Color.Parse("#465064")),1);
            var axisPen=new Pen(new SolidColorBrush(Color.Parse("#91A6CD")),1.5);
            var solidPen=new Pen(Brushes.Orange,2);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#171C25")),null,new Rect(Bounds.Size));
            for(int y=0;y<Rows;y++)
            for(int x=0;x<Columns;x++)
            {
                var rect=new Rect(x*_pixels,y*_pixels,_pixels,_pixels);
                if(composite||full)
                {
                    // Show the actual complete authored layer composition even if normal layer ghosting was off.
                    bool anySolid=false;
                    for(int i=0;i<SceneTileMap.LayerCount;i++)
                        if(draft.ValueAt((ox+x,oy+y),i) is {} member)
                        {
                            TileMapCanvas.DrawTile(context,bitmap(member.AssetPath),rect,member.Region,member.Orientation);
                            anySolid|=member.Solid;
                        }
                    if(anySolid)context.DrawRectangle(null,solidPen,rect.Deflate(2));
                }
                else
                {
                    if(other)
                        for(int i=0;i<SceneTileMap.LayerCount;i++)
                            if(i!=layer&&draft.ValueAt((ox+x,oy+y),i) is {} ghost)
                                using(context.PushOpacity(.35)) TileMapCanvas.DrawTile(context,bitmap(ghost.AssetPath),rect,ghost.Region,ghost.Orientation);
                    if(draft.ValueAt((ox+x,oy+y),layer) is {} tile)
                    {
                        TileMapCanvas.DrawTile(context,bitmap(tile.AssetPath),rect,tile.Region,tile.Orientation);
                        if(tile.Solid) context.DrawRectangle(null,solidPen,rect.Deflate(2));
                    }
                }
                context.DrawRectangle(null,gridPen,rect);
                if(route&&AnySolid(ox+x,oy+y))
                    context.DrawRectangle(null,solidPen,rect.Deflate(2));
                if (ox+x==0 || oy+y==0)
                    context.DrawRectangle(null,axisPen,rect);
            }
            if (_stroke is not null)
                foreach(var cell in _stroke.Cells)
                {
                    var rect=new Rect((cell.X-ox)*_pixels,(cell.Y-oy)*_pixels,_pixels,_pixels);
                    if (_gestureMode is not (TileMapPaintMode.Copy or TileMapPaintMode.CopyAll)&&_paint is not null)
                    {
                        TileMapCanvas.DrawTile(context,bitmap(_paint),rect,_strokeRegion,_strokeOrientation);
                        if(_solid) context.DrawRectangle(null,solidPen,rect.Deflate(2));
                    }
                    context.DrawRectangle(new SolidColorBrush(Color.Parse(_stroke.Exceeded?"#60FF3333":"#408AA9FF")),null,rect);
                }
            if(stampChoice.Mode==TileMapPaintMode.Stamp&&stampChoice.Stamp is {} stamp&&_hover is {} anchor)
            {
                bool fits=stamp.FitsPage(anchor,(ox,oy));
                try{fits&=stamp.Fits(anchor,selection().Size);}catch(InvalidDataException){fits=false;}
                Span<int> slots = stackalloc int[Columns * Rows * SceneTileMap.LayerCount];
                bool indexed = true;
#if FORGE_EDITOR_TEST
                indexed = Environment.GetEnvironmentVariable("FORGE_DISABLE_TILE_STAMP_PREVIEW_INDEX") != "1";
#endif
                indexed = indexed && TryIndexStampPreview(stamp, slots);
                var tiles = indexed ? null : stamp.Tiles.OrderBy(t=>t.Layer).ToLookup(t=>(t.X,t.Y));
                for(int dy=0;dy<stamp.Height;dy++)
                for(int dx=0;dx<stamp.Width;dx++)
                {
                    int x=anchor.X-ox+dx,y=anchor.Y-oy+dy;
                    if(x<0||x>=Columns||y<0||y>=Rows) continue;
                    var rect=new Rect(x*_pixels,y*_pixels,_pixels,_pixels);
                    bool occupied=false,solid=false;int count=0;
                    if(indexed)
                    {
                        int first=(dy*stamp.Width+dx)*SceneTileMap.LayerCount;
                        for(int layerIndex=0;layerIndex<SceneTileMap.LayerCount;layerIndex++)
                        {
                            int member=slots[first+layerIndex];
                            if(member<0)continue;
                            var tile=stamp.Tiles[member];
                            using(context.PushOpacity(.65)) TileMapCanvas.DrawTile(context,bitmap(tile.AssetPath),rect,tile.Region,tile.Orientation);
                            occupied=true;solid|=tile.Solid;count++;
                        }
                    }
                    else
                    {
                        foreach(var tile in tiles![(dx,dy)])
                        {
                            using(context.PushOpacity(.65)) TileMapCanvas.DrawTile(context,bitmap(tile.AssetPath),rect,tile.Region,tile.Orientation);
                            occupied=true;solid|=tile.Solid;count++;
                        }
                    }
                    if(solid)context.DrawRectangle(null,solidPen,rect.Deflate(2));
                    bool erasesHoles=stampChoice.Holes&&count<(stamp.AllLayers?SceneTileMap.LayerCount:1);
                    var color=!fits?"#70FF3333":erasesHoles?"#60F5BC61":occupied?"#4098E6AF":"#203FD9DB";
                    context.DrawRectangle(new SolidColorBrush(Color.Parse(color)),null,rect);
                }
            }
            if(_focusCell is {} focus&&focus.X>=ox&&focus.X<ox+Columns&&focus.Y>=oy&&focus.Y<oy+Rows)
            {
                var outline=new Rect((focus.X-ox)*_pixels,(focus.Y-oy)*_pixels,_pixels,_pixels).Deflate(2);
                context.DrawRectangle(null,new Pen(Brushes.Gold,3),outline);
            }
            if(route)
            {
                Point Center(NavigationCell cell)=>new((cell.X-ox+.5)*_pixels,(cell.Y-oy+.5)*_pixels);
                if(_routeResult is {Status:GridPathStatus.Found} result)
                {
                    var routePen=new Pen(Brushes.MediumAquamarine,3);
                    for(int i=1;i<result.Cells.Length;i++)context.DrawLine(routePen,Center(result.Cells[i-1]),Center(result.Cells[i]));
                }
                if(_routeStart is {} start)context.DrawEllipse(_routeResult?.Status==GridPathStatus.BlockedStart?Brushes.IndianRed:Brushes.LimeGreen,null,Center(start),6,6);
                if(_routeGoal is {} goal)context.DrawEllipse(_routeResult?.Status==GridPathStatus.Found?Brushes.Gold:Brushes.IndianRed,null,Center(goal),6,6);
            }
        }

        /// <summary>Resolve pointer in the displayed page to a signed world cell.</summary>
        private (int X,int Y)? Cell(Point p)=>CellAt(p,origin(),_pixels);

        /// <summary>Capture either paint or erase gesture with a fixed asset and cell size.</summary>
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if(_pointer is not null || Cell(e.GetPosition(this)) is not {} cell) return;
            _focusCell=null;SetPointerCell(cell);InvalidateVisual();
            var props=e.GetCurrentPoint(this).Properties;
            if(stampSelection().Mode==TileMapPaintMode.Route)
            {
                try
                {
                    if(props.IsRightButtonPressed){_routeStart=null;_routeGoal=null;_routeResult=null;}
                    else if(props.IsLeftButtonPressed)SelectRoute(cell,selection().Size);
                    else return;
                    refresh(null);e.Handled=true;
                }
                catch(InvalidDataException error){refresh(error.Message);}
                return;
            }
            if(props.IsMiddleButtonPressed){pick(cell);e.Handled=true;return;}
            if(!props.IsLeftButtonPressed&&!props.IsRightButtonPressed) return;
            try
            {
                var chosen=selection();_size=chosen.Size;_solid=chosen.Solid;_strokeLayer=chosen.Layer;_gestureMode=chosen.Mode;
                if(chosen.Mode is TileMapPaintMode.Copy or TileMapPaintMode.CopyAll or TileMapPaintMode.Stamp)
                {
                    if(!props.IsLeftButtonPressed) return;
                    if(chosen.Mode is TileMapPaintMode.Copy or TileMapPaintMode.CopyAll)
                    {
                        _copyStart=cell;_paint=null;_stroke=new TileMapPaintStroke(TileMapPaintMode.Rectangle,origin(),draft,_strokeLayer);
                        _stroke.Extend(cell);
                    }
                    else
                    {
                        var stamp=stampSelection();
                        _placingStamp=stamp.Stamp??throw new InvalidDataException(T("TileStampEmpty"));
                        _placeHoles=stamp.Holes;_hover=cell;
                    }
                    _pointer=e.Pointer;e.Pointer.Capture(this);InvalidateVisual();e.Handled=true;return;
                }
                _paint=props.IsRightButtonPressed?null:chosen.Asset;
                _strokeRegion=_paint is null?null:chosen.Region;_strokeOrientation=_paint is null?default:chosen.Orientation;
                if(!props.IsRightButtonPressed&&(_paint is null||bitmap(_paint) is null))
                    throw new InvalidDataException(T("SpriteUnavailable"));
                if(_paint is not null&&chosen.Mode==TileMapPaintMode.AutoTerrain)
                {
                    _strokeRegion=TileAutoTerrain.First(bitmap(_paint)!.PixelSize);_strokeOrientation=default;
                }
                if(_paint is not null&&_strokeRegion is {} crop&&!crop.Fits(bitmap(_paint)!.PixelSize))
                    throw new InvalidDataException(T("TileRegionInvalid"));
                _stroke=new TileMapPaintStroke(chosen.Mode,origin(),draft,_strokeLayer);_stroke.Extend(cell);_pointer=e.Pointer;e.Pointer.Capture(this);
                InvalidateVisual();e.Handled=true;
            }
            catch(InvalidDataException error){refresh(error.Message);}
        }

        /// <summary>Join coalesced pointer samples so fast drags leave no holes.</summary>
        protected override void OnPointerMoved(PointerEventArgs e)
        {
            base.OnPointerMoved(e);
            var cell=Cell(e.GetPosition(this));SetPointerCell(cell);
            if(stampSelection().Mode==TileMapPaintMode.Stamp){_hover=cell;InvalidateVisual();}
            if(_pointer==e.Pointer&&_stroke is {} stroke&&cell is {} next)
            {stroke.Extend(next);InvalidateVisual();e.Handled=true;}
        }

        /// <summary>Remove the transient placement preview when the pointer leaves the grid.</summary>
        protected override void OnPointerExited(PointerEventArgs e)
        {base.OnPointerExited(e);_hover=null;SetPointerCell(null);InvalidateVisual();}

        /// <summary>Commit a complete stroke once, or leave all cells untouched on a rejected stroke.</summary>
        protected override void OnPointerReleased(PointerReleasedEventArgs e)
        {
            base.OnPointerReleased(e);
            if(_pointer!=e.Pointer) return;
            var end=Cell(e.GetPosition(this));
            if(_gestureMode is TileMapPaintMode.Copy or TileMapPaintMode.CopyAll or TileMapPaintMode.Stamp)
            {
                var mode=_gestureMode;var first=_copyStart;var stamp=_placingStamp;int chosenSize=_size,chosenLayer=_strokeLayer;bool holes=_placeHoles;
                Cancel();
                try
                {
                    if(end is not {} target) return;
                    if((mode is TileMapPaintMode.Copy or TileMapPaintMode.CopyAll)&&first is {} start) copyStamp(start,target,chosenSize,chosenLayer,mode==TileMapPaintMode.CopyAll);
                    else if(mode==TileMapPaintMode.Stamp&&stamp is not null)
                    {
                        if(!stamp.FitsPage(target,origin())) throw new InvalidDataException(T("TileStampOutsidePage"));
                        confirmStamp(stamp,chosenSize);
                        foreach(var group in stamp.Tiles.GroupBy(t=>t.AssetPath,StringComparer.Ordinal))
                        {
                            var image=bitmap(group.Key)??throw new InvalidDataException(T("SpriteUnavailable")+": "+group.Key);
                            if(group.Any(t=>t.Region.HasValue&&!TileAutoTerrain.Fits(t,image.PixelSize))) throw new InvalidDataException(T("TileRegionInvalid"));
                        }
                        draft.Stamp(stamp,target,chosenSize,chosenLayer,holes);
                        _hover=target;SetPointerCell(target);refresh(null);
                    }
                }
                catch(InvalidDataException error){refresh(error.Message);}
                e.Handled=true;return;
            }
            if(_stroke is not {} stroke){Cancel();return;}
            if(end is {} cell) stroke.Extend(cell);
            var asset=_paint;int size=_size;bool solid=_solid;int layer=_strokeLayer;var region=_strokeRegion;var orientation=_strokeOrientation;bool autoTerrain=_gestureMode==TileMapPaintMode.AutoTerrain;Cancel();
            try
            {
                if(stroke.Exceeded) throw new InvalidDataException(T("TileMapInvalidStroke"));
                draft.Apply(stroke.Cells,asset,size,solid,layer,region,orientation,autoTerrain);SetPointerCell(end);refresh(null);
            }
            catch(InvalidDataException error){refresh(error.Message);}
            e.Handled=true;
        }

        /// <summary>Never commit cancelled or lost pointer capture.</summary>
        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e){base.OnPointerCaptureLost(e);Cancel();}
        internal void Cancel()
        {
            var pointer=_pointer;_pointer=null;_stroke=null;_copyStart=null;_placingStamp=null;_hover=null;_focusCell=null;
            _routeStart=null;_routeGoal=null;_routeResult=null;SetPointerCell(null);
            if(pointer?.Captured==this) pointer.Capture(null);
            InvalidateVisual();
        }
    }
}

public partial class MainWindow
{
    /// <summary>Open a scene-local paint draft and publish the saved map as one scene undo entry.</summary>
    private async void OnTileMapClick(object? sender, Avalonia.Interactivity.RoutedEventArgs args)
    {
        if(_currentScene is not {} scene||_currentProject is not {} project||_switching||_saving||_confirming||_dragEntityId.HasValue) return;
        CancelSpritePlacement();
        try
        {
            var old=SceneTileMap.Read(scene);
            var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
            var dialog=new TileMapEditorWindow(old,directory,_allSpriteAssets.Select(asset=>asset.AssetPath),(SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath);
            var result=await dialog.ShowDialog<SceneTileMap?>(this);
            if(dialog.LastImportedAsset is {} imported) RefreshSpriteAssets(imported);
            PublishTileMap(scene,result);
        }
        catch(Exception error) when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException){SetStatus(error.Message);}
    }

    /// <summary>Commit only an updated snapshot of the still-active scene as a single undo entry.</summary>
    private void PublishTileMap(ForgeSceneManifest scene, SceneTileMap? result)
    {
        if(result is null||!ReferenceEquals(scene,_currentScene)) return;
        var old=SceneTileMap.Read(scene);
        if(result.CellSize==old.CellSize&&result.CollisionLayer==old.CollisionLayer&&result.CollisionMask==old.CollisionMask&&
            result.Cells.SequenceEqual(old.Cells)) return;
        RememberScene();
        _currentScene=result.Write(scene);
        RenderScene();
        SetStatus(EditorLocalization.Format("TileMapCount",result.Cells.Count,SceneTileMap.MaxCells));
    }
}

