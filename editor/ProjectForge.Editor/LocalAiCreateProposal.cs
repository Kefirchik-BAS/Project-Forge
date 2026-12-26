namespace ProjectForge.Editor;

/// <summary>Host-owned one-shot proposal for a single new 2D root object; no authoritative ID exists until explicit Apply.</summary>
internal sealed class LocalAiCreateProposal
{
    private readonly ForgeSceneManifest _snapshot;
    internal LocalAiCreateDraft Draft { get; }
    private LocalAiCreateProposal(ForgeSceneManifest scene,LocalAiCreateDraft draft){_snapshot=scene;Draft=draft;}

    /// <summary>Bind the checked draft to the current editor scene only if insertion is possible.</summary>
    internal static LocalAiCreateProposal? Create(ForgeSceneManifest scene,LocalAiCreateDraft draft)=>
        CanInsert(scene,draft)?new(scene,draft):null;

    /// <summary>Recheck the current snapshot and all constraints. Mint a trusted ID and use existing 2D component writers.</summary>
    internal bool TryPlan(ForgeSceneManifest current,out ForgeSceneManifest result,out Guid id)
    {
        result=current;id=Guid.Empty;
        if(!ReferenceEquals(current,_snapshot)||!CanInsert(current,Draft))return false;
        var newId=Guid.NewGuid();
        if(current.Entities.Any(e=>e.Id==newId))return false;
        var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=newId,Name=Draft.Name},new(Draft.X,Draft.Y,0,1,1));
        if(Draft.Kind!=LocalAiObjectKind.Empty)
            entity=SceneBox2D.Write(entity,new(Draft.Width!.Value,Draft.Height!.Value,IsTrigger:Draft.Kind==LocalAiObjectKind.Trigger));
        result=current with{Entities=current.Entities.Append(entity).ToArray()};id=newId;return true;
    }

    /// <summary>Reject oversized scenes, duplicate/empty identities and conflicting visible names without exposing the entity list.</summary>
    private static bool CanInsert(ForgeSceneManifest scene,LocalAiCreateDraft draft)
    {
        if(!draft.Valid||scene.Entities is null||scene.Entities.Length>=LocalAiCreateDraft.MaxEntities)return false;
        var ids=new HashSet<Guid>();
        foreach(var entity in scene.Entities)
            if(entity is null||entity.Id==Guid.Empty||!ids.Add(entity.Id)||string.Equals(entity.Name?.Trim(),draft.Name,StringComparison.OrdinalIgnoreCase))return false;
        return true;
    }
}
