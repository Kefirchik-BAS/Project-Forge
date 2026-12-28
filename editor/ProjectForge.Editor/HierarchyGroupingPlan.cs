namespace ProjectForge.Editor;

/// <summary>One reviewed set of sibling branches and the unchanged complete scene.</summary>
internal sealed class HierarchyGroupingPlan
{
    internal ForgeSceneEntity[] Entities { get; }
    internal ForgeSceneEntity[] Roots { get; }
    internal Guid? ParentId { get; }
    private readonly HashSet<Guid> _rootIds;

    private HierarchyGroupingPlan(ForgeSceneEntity[] entities, ForgeSceneEntity[] roots)
    {
        Entities = entities; Roots = roots; ParentId = roots[0].ParentId;
        _rootIds = roots.Select(entity => entity.Id).ToHashSet();
    }

    /// <summary>Group at least two sibling roots; selected descendants stay under their selected ancestor.</summary>
    internal static HierarchyGroupingPlan? Prepare(ForgeSceneEntity[] entities, IReadOnlySet<Guid> selected,
        IReadOnlySet<Guid> locked, out string error)
    {
        error = "HierarchyGroupMinimum";
        if (selected.Count < 2) return null;
        if (selected.Any(locked.Contains)) { error = "ProtectedSelection"; return null; }
        var depths = SceneHierarchy2D.Validate(entities);
        var byId = entities.ToDictionary(entity => entity.Id);
        if (!selected.All(byId.ContainsKey)) { error = "HierarchyParentStale"; return null; }
        var rootIds = SceneHierarchy2D.MoveRoots(entities, selected).ToHashSet();
        var roots = entities.Where(entity => rootIds.Contains(entity.Id)).ToArray();
        if (roots.Length < 2) return null;
        if (roots.Any(root => root.ParentId != roots[0].ParentId)) { error = "HierarchyGroupSiblings"; return null; }
        if (roots[0].ParentId is Guid parent && locked.Contains(parent)) { error = "ProtectedSelection"; return null; }

        // Adding a level affects only the moved branches. Reject depth overflow or any protected member in them.
        foreach (var entity in entities)
        {
            bool protectedOrDeep = locked.Contains(entity.Id) || depths[entity.Id] == SceneHierarchy2D.MaxDepth;
            if (!protectedOrDeep) continue;
            for (Guid? p = entity.Id; p.HasValue; p = byId[p.Value].ParentId)
                if (rootIds.Contains(p.Value))
                {
                    error = locked.Contains(entity.Id) ? "ProtectedSelection" : "HierarchyGroupDepth";
                    return null;
                }
        }
        error = "";
        return new(entities, roots);
    }

    /// <summary>Reject invalid names and a collision with any sibling remaining outside the group.</summary>
    internal string? NameError(string name)
    {
        if (!GroupRenamePlan.ValidName(name)) return "GroupRenameInvalidName";
        if (Entities.Any(entity => entity.ParentId == ParentId && !_rootIds.Contains(entity.Id) &&
            string.Equals(entity.Name, name, StringComparison.OrdinalIgnoreCase))) return "HierarchyGroupNameCollision";
        return null;
    }

    /// <summary>Give a valid nonconflicting starting name without changing existing names.</summary>
    internal string DefaultName(string baseName)
    {
        // Scene IDs and existing names are unchanged; each remaining sibling occupies at most one candidate.
        var names = Entities.Where(entity => entity.ParentId == ParentId && !_rootIds.Contains(entity.Id))
            .Select(entity => entity.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!names.Contains(baseName)) return baseName;
        for (int i = 2; i <= names.Count + 2; i++)
        {
            var name = baseName + " " + i.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (!names.Contains(name)) return name;
        }
        throw new InvalidDataException("A unique group name could not be generated.");
    }

    /// <summary>Add a disabled organizational parent at root centroid, retaining exact child poses and relative stored order.</summary>
    internal ForgeSceneEntity[] Apply(string name, Guid groupId)
    {
        if (NameError(name) is not null || groupId == Guid.Empty || Entities.Any(entity => entity.Id == groupId))
            throw new InvalidDataException("Invalid hierarchy group.");
        var transforms = Roots.Select(ForgeSceneTransform2D.Read).ToArray();
        var group = ForgeSceneTransform2D.Write(new ForgeSceneEntity
        {
            Id = groupId, Name = name, ParentId = ParentId, Enabled = false
        }, new ForgeTransform2D(transforms.Average(t => t.PositionX), transforms.Average(t => t.PositionY), 0, 1, 1));
        var result = new List<ForgeSceneEntity>(Entities.Length + 1);
        bool inserted = false;
        foreach (var entity in Entities)
        {
            if (_rootIds.Contains(entity.Id))
            {
                if (!inserted) { result.Add(group); inserted = true; }
                result.Add(entity with { ParentId = groupId });
            }
            else result.Add(entity);
        }
        return result.ToArray();
    }
}
