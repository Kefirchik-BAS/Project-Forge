namespace ProjectForge.Editor;

/// <summary>Host-owned one-shot proposal for a single new 2D root object; no authoritative ID exists until explicit Apply.</summary>
internal sealed class LocalAiCreateProposal
{
    private readonly ForgeSceneManifest _snapshot;
    internal LocalAiCreateDraft Draft { get; }
    private LocalAiCreateProposal(ForgeSceneManifest scene,LocalAiCreateDraft draft){_snapshot=scene;Draft=draft;}

    /// <summary>Bind the checked draft to the current editor scene only if insertion is possible.</summary>
    internal static LocalAiCreateProposal? Create(ForgeSceneManifest scene,LocalAiCreateDraft draft)=>
        CanInsert(scene,[draft])?new(scene,draft):null;

    /// <summary>Recheck the current snapshot and all constraints. Mint a trusted ID and use existing 2D component writers.</summary>
    internal bool TryPlan(ForgeSceneManifest current,out ForgeSceneManifest result,out Guid id)
    {
        result=current;id=Guid.Empty;
        if(!ReferenceEquals(current,_snapshot)||!TryBuild(current,[Draft],out result,out var ids))return false;
        id=ids[0];return true;
    }

    /// <summary>Shared atomic insertion: validate all names/identities/limits, stage all entities, then return one new scene.</summary>
    internal static bool TryBuild(ForgeSceneManifest current,IReadOnlyList<LocalAiCreateDraft> drafts,out ForgeSceneManifest result,out Guid[] ids)
    {
        result=current;ids=[];
        if(!CanInsert(current,drafts))return false;
        var reserved=current.Entities.Select(e=>e.Id).ToHashSet();
        var created=new List<ForgeSceneEntity>(drafts.Count);
        foreach(var draft in drafts)
        {
            var newId=Guid.NewGuid();if(!reserved.Add(newId))return false;
            var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=newId,Name=draft.Name},new(draft.X,draft.Y,0,1,1));
            if(draft.Kind!=LocalAiObjectKind.Empty)
                entity=SceneBox2D.Write(entity,new(draft.Width!.Value,draft.Height!.Value,IsTrigger:draft.Kind==LocalAiObjectKind.Trigger));
            created.Add(entity);
        }
        result=current with{Entities=current.Entities.Concat(created).ToArray()};ids=created.Select(e=>e.Id).ToArray();return true;
    }

    /// <summary>Reject oversized scenes, duplicate/empty identities and conflicting visible names without exposing the entity list.</summary>
    internal static bool CanInsert(ForgeSceneManifest scene,IReadOnlyList<LocalAiCreateDraft> drafts)
    {
        if(drafts.Count is <1 or >LocalAiLayoutDraft.MaxObjects||scene.Entities is null||
            scene.Entities.Length>LocalAiCreateDraft.MaxEntities-drafts.Count)return false;
        var ids=new HashSet<Guid>();var names=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var entity in scene.Entities)
        {
            if(entity is null||entity.Id==Guid.Empty||!ids.Add(entity.Id))return false;
            if(entity.Name is { } name)names.Add(name.Trim());
        }
        foreach(var draft in drafts)if(!draft.Valid||!names.Add(draft.Name))return false;
        return true;
    }
}
