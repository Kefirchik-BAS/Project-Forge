namespace ProjectForge.Editor;

/// <summary>One reviewed authored reference. This metadata never grants C# execution or resolves a file by name.</summary>
internal sealed record CSharpBindingUsage(Guid SceneId, string SceneName, string SceneFile, string? SourceRevision,
    bool Current, Guid EntityId, string EntityName, bool Enabled, SceneCSharpBehaviour Binding)
{
    /// <summary>Require the same saved revision, exact identity and exact reviewed binding before navigation.</summary>
    internal bool Matches(ForgeSceneManifest scene) => scene.SceneId == SceneId && scene.Name == SceneName &&
        string.Equals(Path.GetFileName(scene.SceneFilePath), SceneFile, StringComparison.Ordinal) &&
        scene.SourceRevision == SourceRevision && scene.Entities.SingleOrDefault(e => e.Id == EntityId) is { } entity &&
        entity.Name == EntityName && entity.Enabled == Enabled && SceneCSharpBehaviour.Equivalent(SceneCSharpBehaviour.Read(entity), Binding);

    public override string ToString() => SceneName + " · " + EntityName + " [" + EntityId.ToString("D")[..8] + "]";
}

/// <summary>Find exact case-sensitive metadata declarations across bounded, validated live scenes, including the active draft.</summary>
internal static class CSharpBindingUsages
{
    internal const int MaximumDisplayed = 2048;

    internal static CSharpBindingUsage[] Collect(IEnumerable<ForgeSceneManifest> scenes, Guid currentScene, string className)
    {
        if (!SceneCSharpBehaviour.IsValidName(className)) throw new ArgumentException("Invalid C# class name.", nameof(className));
        var result = new List<CSharpBindingUsage>();
        foreach (var scene in scenes.OrderByDescending(s => s.SceneId == currentScene).ThenBy(s => s.Name, StringComparer.Ordinal).ThenBy(s => s.SceneId))
            foreach (var entity in scene.Entities)
                if (SceneCSharpBehaviour.Read(entity) is { } binding && string.Equals(binding.ClassName, className, StringComparison.Ordinal))
                    result.Add(new(scene.SceneId, scene.Name, Path.GetFileName(scene.SceneFilePath), scene.SourceRevision,
                        scene.SceneId == currentScene, entity.Id, entity.Name, entity.Enabled, binding));
        return result.ToArray();
    }
}
