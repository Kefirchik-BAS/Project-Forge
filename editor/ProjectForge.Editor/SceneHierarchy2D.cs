namespace ProjectForge.Editor;

/// <summary>One read-only hierarchy row in front-to-back sibling order.</summary>
internal sealed record SceneHierarchyRow(ForgeSceneEntity Entity, int Depth);

/// <summary>Parent relationships are authored organization only: component transforms remain world-space.</summary>
internal static class SceneHierarchy2D
{
    internal const int MaxDepth = 128;

    /// <summary>Resolve depths iteratively, rejecting missing references, self-parenting, cycles and unbounded nesting.</summary>
    internal static Dictionary<Guid, int> Validate(ForgeSceneEntity[] entities)
    {
        var byId = entities.ToDictionary(entity => entity.Id);
        var depths = new Dictionary<Guid, int>();
        if (entities.Length == 0) return depths;
        // The current ancestor walk ends before the next entity starts. Reuse its
        // bounded scratch for this validation only; no previous branch is still active.
        var path = new List<Guid>();
        var active = new HashSet<Guid>();
        foreach (var entity in entities)
        {
            if (depths.ContainsKey(entity.Id)) continue;
            path.Clear();
            active.Clear();
            Guid cursor = entity.Id;
            int depth;
            while (!depths.TryGetValue(cursor, out depth))
            {
                if (!active.Add(cursor)) throw new InvalidDataException("Scene hierarchy contains a parent cycle: " + cursor);
                if (!byId.TryGetValue(cursor, out var item)) throw new InvalidDataException("Scene parent is missing: " + cursor);
                path.Add(cursor);
                if (path.Count > MaxDepth + 1) throw new InvalidDataException("Scene hierarchy exceeds the depth limit.");
                if (item.ParentId is not Guid parent) { depth = -1; break; }
                cursor = parent;
            }
            for (int i = path.Count - 1; i >= 0; i--)
            {
                if (++depth > MaxDepth) throw new InvalidDataException("Scene hierarchy exceeds the depth limit.");
                depths.Add(path[i], depth);
            }
        }
        return depths;
    }

    /// <summary>Build a depth-first view without modifying the stored draw order.</summary>
    internal static SceneHierarchyRow[] TreeRows(ForgeSceneEntity[] entities)
    {
        var depths = Validate(entities);
        var front = entities.Reverse().ToArray();
        var children = front.Where(entity => entity.ParentId.HasValue)
            .GroupBy(entity => entity.ParentId!.Value).ToDictionary(group => group.Key, group => group.ToArray());
        var pending = new Stack<ForgeSceneEntity>(front.Where(entity => entity.ParentId is null).Reverse());
        var rows = new List<SceneHierarchyRow>(entities.Length);
        while (pending.TryPop(out var entity))
        {
            rows.Add(new(entity, depths[entity.Id]));
            if (children.TryGetValue(entity.Id, out var family))
                for (int i = family.Length - 1; i >= 0; i--) pending.Push(family[i]);
        }
        return rows.ToArray();
    }

    /// <summary>Hide only descendants of folded rows; the original depth-first rows and entity records stay unchanged.</summary>
    internal static SceneHierarchyRow[] VisibleTreeRows(SceneHierarchyRow[] rows, IReadOnlySet<Guid> collapsed)
    {
        var visible = new List<SceneHierarchyRow>(rows.Length);
        int hiddenBelow = int.MaxValue;
        foreach (var row in rows)
        {
            if (hiddenBelow != int.MaxValue && row.Depth > hiddenBelow) continue;
            hiddenBelow = collapsed.Contains(row.Entity.Id) ? row.Depth : int.MaxValue;
            visible.Add(row);
        }
        return visible.ToArray();
    }

    /// <summary>Resolve a complete branch in stored order, independent of filters, visibility and activity.</summary>
    internal static ForgeSceneEntity[] Subtree(ForgeSceneEntity[] entities, Guid root)
    {
        var rows = TreeRows(entities);
        var ids = new HashSet<Guid>();
        bool found = false;
        int depth = 0;
        foreach (var row in rows)
        {
            if (!found)
            {
                if (row.Entity.Id != root) continue;
                found = true; depth = row.Depth;
            }
            else if (row.Depth <= depth) break;
            ids.Add(row.Entity.Id);
        }
        if (!found) throw new InvalidDataException("Hierarchy branch root is missing.");
        return entities.Where(entity => ids.Contains(entity.Id)).ToArray();
    }

    /// <summary>Keep only selected roots; a selected descendant travels with any selected ancestor.</summary>
    internal static Guid[] MoveRoots(ForgeSceneEntity[] entities, IReadOnlySet<Guid> selected)
    {
        _ = Validate(entities);
        var byId = entities.ToDictionary(entity => entity.Id);
        if (selected.Count == 0 || !selected.All(byId.ContainsKey)) throw new InvalidDataException("Invalid hierarchy selection.");
        return entities.Where(entity => selected.Contains(entity.Id) && !HasSelectedAncestor(entity, byId, selected))
            .Select(entity => entity.Id).ToArray();
    }

    /// <summary>Check only ancestors, since validation already proves a bounded acyclic forest.</summary>
    private static bool HasSelectedAncestor(ForgeSceneEntity entity, IReadOnlyDictionary<Guid, ForgeSceneEntity> byId,
        IReadOnlySet<Guid> selected)
    {
        for (Guid? p = entity.ParentId; p.HasValue; p = byId[p.Value].ParentId)
            if (selected.Contains(p.Value)) return true;
        return false;
    }

#if FORGE_EDITOR_TEST
    internal static bool PreviousParentChoicesForSmoke { get; set; }
#endif

    /// <summary>Exclude all moved subtrees from possible parents, irrespective of filtering or draw order.</summary>
    internal static SceneHierarchyRow[] ParentChoices(ForgeSceneEntity[] entities, IReadOnlySet<Guid> roots,
        IReadOnlySet<Guid> locked)
    {
        bool linear=entities.Length>=128;
#if FORGE_EDITOR_TEST
        linear &= !PreviousParentChoicesForSmoke;
#endif
        return linear?ParentChoicesLinear(entities,roots,locked):ParentChoicesPrevious(entities,roots,locked);
    }

    /// <summary>Use validated depth-first order to track the nearest moved root, including nested selected roots.
    /// No ancestor lookup is needed after a row exits a root's subtree; the maximum height still uses the nearest root.</summary>
    private static SceneHierarchyRow[] ParentChoicesLinear(ForgeSceneEntity[] entities,IReadOnlySet<Guid> roots,
        IReadOnlySet<Guid> locked)
    {
        var rows=TreeRows(entities);
        var excluded=new bool[rows.Length];
        Span<int> rootDepths=stackalloc int[MaxDepth+1];
        int active=0,height=0;
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            while(active>0&&row.Depth<=rootDepths[active-1])active--;
            if(roots.Contains(row.Entity.Id))rootDepths[active++]=row.Depth;
            if(active==0)continue;
            excluded[i]=true;
            height=Math.Max(height,row.Depth-rootDepths[active-1]);
        }
        var result=new List<SceneHierarchyRow>();
        for(int i=0;i<rows.Length;i++)
        {
            var row=rows[i];
            if(!excluded[i]&&row.Depth+1+height<=MaxDepth&&!locked.Contains(row.Entity.Id))
                result.Add(row);
        }
        return result.ToArray();
    }

    /// <summary>Keep the original ancestor walk for small scenes and controlled comparisons.</summary>
    private static SceneHierarchyRow[] ParentChoicesPrevious(ForgeSceneEntity[] entities,IReadOnlySet<Guid> roots,
        IReadOnlySet<Guid> locked)
    {
        var byId = entities.ToDictionary(entity => entity.Id);
        var rows = TreeRows(entities);
        var depths = rows.ToDictionary(row => row.Entity.Id, row => row.Depth);
        int height = 0;
        foreach (var row in rows)
            for (Guid? p = row.Entity.Id; p.HasValue; p = byId[p.Value].ParentId)
                if (roots.Contains(p.Value))
                {
                    height = Math.Max(height, row.Depth - depths[p.Value]);
                    break;
                }
        return rows.Where(row => row.Depth + 1 + height <= MaxDepth && !roots.Contains(row.Entity.Id) &&
            !HasSelectedAncestor(row.Entity, byId, roots) && !locked.Contains(row.Entity.Id)).ToArray();
    }

    /// <summary>Reparent only the roots, preserving all components, names, flags, links, world poses and array order.</summary>
    internal static ForgeSceneEntity[] Reparent(ForgeSceneEntity[] entities, IReadOnlySet<Guid> selected, Guid? parent,
        IReadOnlySet<Guid> locked)
    {
        if (selected.Any(locked.Contains)) throw new InvalidDataException("A selected object is locked.");
        var roots = MoveRoots(entities, selected).ToHashSet();
        if (parent.HasValue && !ParentChoices(entities, roots, locked).Any(row => row.Entity.Id == parent.Value))
            throw new InvalidDataException("Invalid hierarchy destination.");
        if (entities.All(entity => !roots.Contains(entity.Id) || entity.ParentId == parent)) return entities;
        var updated = entities.Select(entity => roots.Contains(entity.Id) && entity.ParentId != parent ?
            entity with { ParentId = parent } : entity).ToArray();
        _ = Validate(updated);
        return updated;
    }
}
