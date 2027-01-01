namespace ProjectForge.Editor;

/// <summary>Assign a ready/explicit layer, translate existing layer numbers, or move the entire block beyond others.</summary>
internal enum GroupDrawOrderMode { Assign, Shift, Behind, Front }

internal sealed record GroupDrawOrderRequest(GroupDrawOrderMode Mode,int Value)
{
    internal bool IsValid=>Enum.IsDefined(Mode)&&(Mode switch
    {
        GroupDrawOrderMode.Assign=>Value is >=-1000 and <=1000,
        GroupDrawOrderMode.Shift=>Value is >=-2000 and <=2000,
        _=>Value==0
    });
}

internal sealed record GroupDrawOrderRow(Guid Id,string Name,bool Selected,bool Hidden,bool Enabled,Guid? Material,
    int AuthoredIndex,int BeforeLayer,int AfterLayer,int SortOffset,double Depth,int BeforeRank,int AfterRank,
    int? BeforeVisibleRank,int? AfterVisibleRank,string? Blocked)
{
    internal bool LayerChanged=>BeforeLayer!=AfterLayer;
    internal bool RankChanged=>BeforeRank!=AfterRank||BeforeVisibleRank!=AfterVisibleRank;
}

internal sealed record GroupDrawOrderReview(GroupDrawOrderRequest Request,bool DepthSort,GroupDrawOrderRow[] Rows,
    Dictionary<Guid,ForgeSceneEntity> Changes,string? Error)
{
    internal bool CanApply=>Error is null&&Changes.Count>0;
}

/// <summary>Preview the exact shared authoring painter order and edit render layers, not scene entity order or material assignments.</summary>
internal static class GroupDrawOrderPlan
{
    internal const int Limit=256,SceneLimit=4096;

    /// <summary>Preserve the existing presentation schema/slot whenever possible; only add the render-layer field if schema 1 needs an upgrade.</summary>
    private static ForgeSceneEntity WriteLayer(ForgeSceneEntity entity,int layer)
    {
        var before=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
        var after=before with{RenderLayer=layer};
        if(!after.IsValid)throw new InvalidDataException(EditorLocalization.Get("GroupDrawOrderRange"));
        if(before==after)return entity;
        var old=entity.Components.SingleOrDefault(c=>c.TypeId==SceneSpritePresentation.TypeId);
        if(old is null)return after.Write(entity);
        var data=new Dictionary<string,object?>(old.Data){["render_layer"]=layer};
        var component=old with{SchemaVersion=old.SchemaVersion==1?2:old.SchemaVersion,Data=data};
        var edited=entity with{Components=entity.Components.Select(c=>ReferenceEquals(c,old)?component:c).ToArray()};
        if(SceneSpritePresentation.Read(edited)!=after||SceneMaterials.Read(edited)!=SceneMaterials.Read(entity))
            throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
        return edited;
    }

    /// <summary>Use DrawOrder directly on full before/after objects; filtering is a view operation, not a sorting shortcut.</summary>
    internal static GroupDrawOrderReview Review(ForgeSceneManifest scene,ForgeSceneEntity[] selected,
        GroupDrawOrderRequest request,IReadOnlySet<Guid> locked,IReadOnlySet<Guid> hidden)
    {
        if(!request.IsValid||selected.Length is <2 or >Limit||scene.Entities.Length>SceneLimit||
            selected.Select(e=>e.Id).Distinct().Count()!=selected.Length)
            throw new InvalidDataException(EditorLocalization.Get("GroupDrawOrderInvalid"));
        var actual=scene.Entities.ToDictionary(e=>e.Id);
        if(selected.Any(e=>!actual.TryGetValue(e.Id,out var original)||!ReferenceEquals(e,original)))
            throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
        var ids=selected.Select(e=>e.Id).ToHashSet();
        var layers=scene.Entities.ToDictionary(e=>e.Id,e=>(SceneSpritePresentation.Read(e)??SceneSpritePresentation.Default));
        bool depth=SceneDepthSort.Read(scene);
        string? error=null;
        var blocked=selected.Where(e=>locked.Contains(e.Id)||hidden.Contains(e.Id)||e.PrefabInstance is not null).ToDictionary(e=>e.Id,
            e=>locked.Contains(e.Id)||hidden.Contains(e.Id)?"GroupDrawOrderProtected":"GroupDrawOrderLinked");
        if(blocked.Count>0)error="GroupDrawOrderBlocked";
        int shift=request.Value;
        if(error is null&&(request.Mode is GroupDrawOrderMode.Behind or GroupDrawOrderMode.Front))
        {
            var others=scene.Entities.Where(e=>!ids.Contains(e.Id)).Select(e=>layers[e.Id].RenderLayer).ToArray();
            if(others.Length==0)error="GroupDrawOrderNoOthers";
            else
            {
                int selectedMin=selected.Min(e=>layers[e.Id].RenderLayer),selectedMax=selected.Max(e=>layers[e.Id].RenderLayer);
                // Move only as far as necessary, preserving every intra-group layer difference and Y/index tie.
                shift=request.Mode==GroupDrawOrderMode.Behind?Math.Min(0,others.Min()-1-selectedMax):Math.Max(0,others.Max()+1-selectedMin);
            }
        }
        var changes=new Dictionary<Guid,ForgeSceneEntity>();
        if(error is null)
        {
            foreach(var entity in selected)
            {
                int layer=request.Mode==GroupDrawOrderMode.Assign?request.Value:layers[entity.Id].RenderLayer+shift;
                if(layer is <-1000 or >1000){blocked[entity.Id]="GroupDrawOrderRange";error="GroupDrawOrderRange";continue;}
                var updated=WriteLayer(entity,layer);
                if(!ReferenceEquals(entity,updated))changes.Add(entity.Id,updated);
            }
        }
        // Never show or return a partial applicable proposal when one member would exceed the layer range.
        if(error is not null)changes.Clear();
        var after=scene.Entities.Select(e=>changes.TryGetValue(e.Id,out var edit)?edit:e).ToArray();
        Dictionary<Guid,(int Rank,int? VisibleRank)> Ranks(IEnumerable<ForgeSceneEntity> entities)
        {
            int rank=0,visible=0;var result=new Dictionary<Guid,(int,int?)>();
            foreach(var entity in SceneSpritePresentation.DrawOrder(entities,depth))
            {
                rank++;int? visibleRank=hidden.Contains(entity.Id)?null:++visible;
                result.Add(entity.Id,(rank,visibleRank));
            }
            return result;
        }
        var beforeRanks=Ranks(scene.Entities);var afterRanks=Ranks(after);
        var rows=scene.Entities.Select((e,index)=>
        {
            var before=layers[e.Id];var next=SceneSpritePresentation.Read(after[index])??SceneSpritePresentation.Default;
            var oldRank=beforeRanks[e.Id];var newRank=afterRanks[e.Id];
            return new GroupDrawOrderRow(e.Id,e.Name,ids.Contains(e.Id),hidden.Contains(e.Id),e.Enabled,SceneMaterials.Read(e),
                index+1,before.RenderLayer,next.RenderLayer,before.SortOffsetY,before.Depth(ForgeSceneTransform2D.Read(e)),
                oldRank.Rank,newRank.Rank,oldRank.VisibleRank,newRank.VisibleRank,blocked.GetValueOrDefault(e.Id));
        }).ToArray();
        return new(request,depth,rows,changes,error);
    }

    /// <summary>Keep the authored entity sequence and every non-target reference; commit only one previously revalidated plan.</summary>
    internal static ForgeSceneManifest Apply(ForgeSceneManifest scene,GroupDrawOrderReview review)
    {
        if(!review.CanApply)return scene;
        if(scene.Entities.Count(e=>review.Changes.TryGetValue(e.Id,out var next)&&next.Id==e.Id)==review.Changes.Count)
            return scene with{Entities=scene.Entities.Select(e=>review.Changes.GetValueOrDefault(e.Id)??e).ToArray()};
        throw new InvalidDataException(EditorLocalization.Get("GroupTransformStale"));
    }
}
