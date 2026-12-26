using ProjectForge.Editor;

/// <summary>Exercises the actual local profile with isolated files; never writes to the editor's profile.</summary>
internal static class InspectorWorkspaceSmoke
{
    /// <summary>Check restart, identity isolation, reset, invalid data, I/O failure and bounded retention.</summary>
    internal static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "forge-inspector-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "inspector.json");
        var key = new InspectorObjectKey(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var otherScene = key with { Scene = Guid.NewGuid() };
        var otherProject = key with { Project = Guid.NewGuid() };
        var otherObject = key with { Entity = Guid.NewGuid() };
        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(path, """{"Version":1,"Objects":[]}""");
            var profile = new InspectorWorkspacePreferences(path);
            if (InspectorWorkspacePreferences.FavoriteSections.Any(profile.IsFavorite) ||
                profile.SetFavorites(["bad-section"]) || !profile.SetFavorites(["HeadingTransform", "LightHeading"]) ||
                profile.SetFavorites(["LightHeading", "HeadingTransform"]))
                throw new Exception("Inspector legacy favorites and validation");
            if (profile.HasOverrides(key) || profile.IsRevealed(key, "LightHeading") ||
                profile.Reveal(default, "LightHeading") || profile.Reveal(key, "HeadingObject") ||
                !profile.Reveal(key, "LightHeading") || !profile.Reveal(key, "ColliderHeader") ||
                profile.Reveal(key, "LightHeading") || !profile.Reveal(otherScene, "ParticleHeading") ||
                !profile.TrySave()) throw new Exception("Inspector reveal or profile write");
            var reloaded = new InspectorWorkspacePreferences(path);
            if (!reloaded.IsFavorite("HeadingTransform") || !reloaded.IsFavorite("LightHeading") || reloaded.IsFavorite("HeadingObject") ||
                !reloaded.IsRevealed(key, "LightHeading") || !reloaded.IsRevealed(key, "ColliderHeader") ||
                !reloaded.IsRevealed(otherScene, "ParticleHeading") || reloaded.HasOverrides(otherProject) ||
                reloaded.HasOverrides(otherObject) || reloaded.IsRevealed(otherScene, "ColliderHeader"))
                throw new Exception("Inspector restart or identity isolation");
            if (!reloaded.Reset(key) || reloaded.Reset(key) || !reloaded.TrySave())
                throw new Exception("Inspector reset");
            reloaded = new(path);
            if (reloaded.HasOverrides(key) || !reloaded.HasOverrides(otherScene) || !reloaded.IsFavorite("LightHeading") ||
                Directory.EnumerateFiles(root).Count() != 1) throw new Exception("Inspector atomic replacement");
            if (!reloaded.SetFavorites([]) || !reloaded.TrySave() || new InspectorWorkspacePreferences(path).IsFavorite("LightHeading"))
                throw new Exception("Inspector favorites clear");
            File.WriteAllText(path, "{broken");
            if (new InspectorWorkspacePreferences(path).HasOverrides(otherScene))
                throw new Exception("Inspector corrupt data");
            File.WriteAllText(path, new string('x', 1024 * 1024 + 1));
            if (new InspectorWorkspacePreferences(path).HasOverrides(otherScene))
                throw new Exception("Inspector oversized data");
            var failure = new InspectorWorkspacePreferences(Path.Combine(path, "impossible.json"));
            if (!failure.Reveal(key, "LightHeading") || !failure.SetFavorites(["HeadingObject"]) || failure.TrySave() ||
                !failure.IsRevealed(key, "LightHeading") || !failure.IsFavorite("HeadingObject"))
                throw new Exception("Inspector unwritable profile");
            var bounded = new InspectorWorkspacePreferences(path);
            if (!bounded.Reveal(key, "LightHeading")) throw new Exception("Inspector bounded initial");
            for (int i = 0; i < InspectorWorkspacePreferences.MaxObjects; i++)
            {
                if (!bounded.Reveal(key with { Entity = Guid.NewGuid() }, "LightHeading"))
                    throw new Exception("Inspector bounded reveal");
            }
            if (bounded.HasOverrides(key) || !bounded.TrySave()) throw new Exception("Inspector retention limit");
        }
        finally { if (Directory.Exists(root)) Directory.Delete(root, true); }
    }
}
