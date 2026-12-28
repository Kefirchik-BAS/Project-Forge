namespace ProjectForge.Editor;

/// <summary>One consistent selection filter for the hierarchy and viewport marquee.</summary>
internal static class HierarchySearch2D
{
    /// <summary>Plain text matches object names; explicit uuid: and path: (путь:) modes disambiguate duplicate names.</summary>
    internal static Func<ForgeSceneEntity, bool> Create(ForgeSceneEntity[] entities, string query)
    {
        query = query.Trim();
        if (query.StartsWith("uuid:", StringComparison.OrdinalIgnoreCase))
        {
            string key = query[5..].Trim().Trim('{', '}').Replace("-", "", StringComparison.Ordinal);
            return entity => entity.Id.ToString("N").StartsWith(key, StringComparison.OrdinalIgnoreCase);
        }
        if (query.StartsWith("path:", StringComparison.OrdinalIgnoreCase) || query.StartsWith("путь:", StringComparison.OrdinalIgnoreCase))
        {
            string key = NormalizePath(query[5..]);
            if (key.Length == 0) return _ => true;
            var byId = entities.ToDictionary(entity => entity.Id);
            return entity => PathOf(entity, byId).Contains(key, StringComparison.OrdinalIgnoreCase);
        }
        return entity => entity.Name.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Normalize spacing around hierarchy separators, preserving spaces inside each name.</summary>
    private static string NormalizePath(string path) => string.Join("/", path.Split('/').Select(segment => segment.Trim()));

    /// <summary>Resolve the bounded root-to-object path; validated scenes are acyclic.</summary>
    internal static string PathOf(ForgeSceneEntity entity, IReadOnlyDictionary<Guid, ForgeSceneEntity> byId)
    {
        // The usual root object needs no temporary list or new string.
        if (entity.ParentId is not Guid parent || !byId.TryGetValue(parent, out var item))
            return entity.Name ?? string.Empty;
        return JoinAncestors(entity, item, byId);
    }

    [System.Runtime.CompilerServices.InlineArray(SceneHierarchy2D.MaxDepth + 1)]
    private struct PathSegments
    {
        private string? _element0;
    }

    /// <summary>Build the same bounded path into local storage in root-to-child order, allocating only the result.</summary>
    private static string JoinAncestors(ForgeSceneEntity entity, ForgeSceneEntity item,
        IReadOnlyDictionary<Guid, ForgeSceneEntity> byId)
    {
        PathSegments segments = default;
        Span<string?> path = segments;
        int start = path.Length - 1;
        path[start] = entity.Name;
        while (true)
        {
            path[--start] = item.Name;
            if (start == 0 || item.ParentId is not Guid parent || !byId.TryGetValue(parent, out var next))
                break;
            item = next;
        }
        return string.Join('/', path[start..]);
    }
}
