namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a script tutorial in the private staged copy, reusing original sprite assets.</summary>
    private async Task BuildDecorExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var player = scene.Entities.Single(entity => entity.Id == ScenePlayer.Read(scene).Id);
        var crystals = scene.Entities.Where(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/crystal.png").ToArray();
        var beacon = scene.Entities.Single(entity => ForgeSceneSprite2D.ReadAssetPath(entity) == "Assets/Sprites/beacon.png");
        if (scene.Entities.Length != 4 || crystals.Length != 2)
            throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        var spin = PlaceDecorCrystal(crystals[0], "DecorExampleSpin", -130, -70, new("rotate", 90, 0));
        var bob = PlaceDecorCrystal(crystals[1], "DecorExampleBob", 130, -70, new("bob", 1, 24));
        var orbiter = PlaceDecorCrystal(crystals[0] with { Id = Guid.NewGuid() }, "DecorExampleOrbit", 0, -105, new("orbit", 90, 105));
        var mover = PlaceDecorCrystal(crystals[1] with { Id = Guid.NewGuid() }, "DecorExampleMove", 70, 55, new("input_move", 90, 0));
        beacon = ForgeSceneTransform2D.Write(beacon, ForgeSceneTransform2D.Read(beacon) with { PositionX = 0, PositionY = 130 });
        scene = scene with { Name = EditorLocalization.Get("DecorExampleName"), Entities = [beacon, spin, bob, orbiter, mover, player] };
        await SaveSceneAsync(project, scene);
        // Independent prefab assets let the user extend the tutorial without copying data by hand.
        await CreatePrefabAsync(project, "RotatingCrystal", spin);
        await CreatePrefabAsync(project, "BobbingCrystal", bob);
        await CreatePrefabAsync(project, "OrbitingCrystal", orbiter);
        await CreatePrefabAsync(project, "MovingCrystal", mover);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"), "# " + scene.Name + "\n\n" +
            EditorLocalization.Get("DecorExampleInstructions") + "\n");
    }

    /// <summary>Removes the source collider, preserving its sprite and stable scene UUID before adding behaviour.</summary>
    private static ForgeSceneEntity PlaceDecorCrystal(ForgeSceneEntity source, string key, double x, double y, SceneDecorBehaviour settings)
    {
        var decor = source with { Name = EditorLocalization.Get(key),
            Components = source.Components.Where(component => component.TypeId != SceneBox2D.TypeId).ToArray() };
        return settings.Write(ForgeSceneTransform2D.Write(decor, new ForgeTransform2D(x, y, 0, 1.4, 1.4)));
    }
}
