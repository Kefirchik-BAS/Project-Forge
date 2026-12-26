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
        var segments = new List<string> { entity.Name };
        Guid? parent = entity.ParentId;
        while (parent.HasValue && segments.Count <= SceneHierarchy2D.MaxDepth && byId.TryGetValue(parent.Value, out var item))
        {
            segments.Add(item.Name); parent = item.ParentId;
        }
        segments.Reverse();
        return string.Join("/", segments);
    }
}
