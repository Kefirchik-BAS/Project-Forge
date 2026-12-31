namespace ProjectForge.Editor;

/// <summary>Combine the captured current selection and exact complete saved sets only; no authored edits.</summary>
internal enum SelectionSetCombineMode { Replace,Union,Intersect,Subtract,SymmetricDifference,CommonToAll }
internal sealed record SelectionSetCombineChoice(SelectionSetCombineMode Mode,Guid[] Sets,Guid[] Result);
internal sealed record SelectionSetCombineReview(Guid[] Ids,int Added,int Removed,string? Error)
{
    internal bool CanApply=>Error is null&&Ids.Length>0;
}

internal static class SelectionSetCombinePlan
{
    /// <summary>All operations use stable UUID identity in authored scene order. Missing or oversized results fail closed.</summary>
    internal static SelectionSetCombineReview Review(ForgeSceneManifest scene,Guid[] current,SceneSelectionSet[] sets,SelectionSetCombineMode mode)
    {
        if(!Enum.IsDefined(mode)||sets.Length is <1 or >SceneSelectionSetStore.PerSceneLimit||
            sets.Select(s=>s.Id).Distinct().Count()!=sets.Length||sets.Any(s=>s.SceneId!=scene.SceneId||!SceneSelectionSetStore.Valid(s)))
            return new([],0,0,"SelectionCombineInvalid");
        var existing=scene.Entities.Select(e=>e.Id).ToHashSet();
        if(current.Distinct().Count()!=current.Length||!current.All(existing.Contains)||
            sets.Any(set=>set.ObjectIds.Any(id=>!existing.Contains(id))))
            return new([],0,0,"SelectionCombineMissing");
        var selected=current.ToHashSet();var union=sets.SelectMany(set=>set.ObjectIds).ToHashSet();
        HashSet<Guid> result=mode switch
        {
            SelectionSetCombineMode.Replace=>union,
            SelectionSetCombineMode.Union=>selected.Union(union).ToHashSet(),
            SelectionSetCombineMode.Intersect=>selected.Intersect(union).ToHashSet(),
            SelectionSetCombineMode.Subtract=>selected.Except(union).ToHashSet(),
            SelectionSetCombineMode.SymmetricDifference=>selected.Except(union).Concat(union.Except(selected)).ToHashSet(),
            _=>sets.Skip(1).Aggregate(sets[0].ObjectIds.ToHashSet(),(common,set)=>{common.IntersectWith(set.ObjectIds);return common;})
        };
        var ordered=scene.Entities.Where(e=>result.Contains(e.Id)).Select(e=>e.Id).ToArray();
        int added=result.Count(id=>!selected.Contains(id)),removed=selected.Count(id=>!result.Contains(id));
        if(ordered.Length>SceneSelectionSetStore.MaxObjects)return new([],added,removed,"SelectionCombineLimit");
        return new(ordered,added,removed,ordered.Length==0?"SelectionCombineEmpty":null);
    }
}
