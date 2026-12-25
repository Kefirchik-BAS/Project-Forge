using System.Numerics;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Build a reproducible, original animated scene and local model in the staged project.</summary>
    private static async Task<ForgeSceneManifest> Build3DLabAsync(string stage, ForgeSceneManifest scene)
    {
        const string asset = ProjectMeshAssets.Prefix + "Crystal.obj";
        // An original octahedral crystal with explicit triangular faces. No external material or texture.
        const string obj = """
            # Project Forge original laboratory crystal
            v 0 1 0
            v 1 0 0
            v 0 0 1
            v -1 0 0
            v 0 0 -1
            v 0 -1 0
            f 1 2 3
            f 1 3 4
            f 1 4 5
            f 1 5 2
            f 6 3 2
            f 6 4 3
            f 6 5 4
            f 6 2 5
            """;
        await File.WriteAllTextAsync(Path.Combine(stage, asset), obj);
        ScenePrimitive3D Shape(string key, string kind, Vector3 pos, Vector3 rotation, Vector3 scale,
            int rgb, string? resource = null, Vector3 angularVelocity=default, float controlSpeed=0) =>
            new(Guid.NewGuid(), EditorLocalization.Get(key), true, kind, pos, rotation, scale, rgb, resource, angularVelocity, controlSpeed);
        var items = new[]
        {
            Shape("Lab3DGround", "plane", new(0, -.02f, 0), Vector3.Zero, new(10, 1, 10), 0x294154),
            Shape("Lab3DPlatform", "cube", new(0, .35f, 0), Vector3.Zero, new(2.6f, .7f, 2.6f), 0x526B83),
            Shape("Lab3DCrystal", "obj", new(0, 1.8f, 0), new(0, 25, 0), new(.8f, 1.05f, .8f), 0x4BDCCE, asset, new(0,45,0), 2),
            Shape("Lab3DColumn", "cube", new(-2.6f, 1, -1.5f), new(0, 20, 0), new(.7f, 2, .7f), 0xDA9860),
            Shape("Lab3DColumn", "cube", new(2.6f, .65f, -1.5f), new(0, -20, 0), new(.9f, 1.3f, .9f), 0xA897E0),
            Shape("Lab3DCrystal", "obj", new(-2.6f, 2.5f, -1.5f), Vector3.Zero, new(.42f, .5f, .42f), 0xF5C979, asset, new(0,-60,0)),
            Shape("Lab3DCrystal", "obj", new(2.6f, 1.8f, -1.5f), new(0, 45, 0), new(.42f, .5f, .42f), 0xB8B8FF, asset, new(0,30,0)),
        };
        scene = ScenePrimitives3D.Write(scene with { Name = EditorLocalization.Get("Lab3DTitle") }, items);
        scene = SceneCamera3D.Write(scene, new SceneCamera3D(new(7, 5.2f, 9), new(0, .9f, 0), 48, .1f, 60, items[2].Id));
        scene = SceneLighting3D.Write(scene, new SceneLighting3D(.45f,.55f,-35,55));
        scene = SceneHud.Write(scene, new HudDocument
        {
            Version = 1,
            Texts =
            [
                new HudText { Id = Guid.NewGuid(), Text = scene.Name, Anchor = HudAnchor.TopLeft,
                    OffsetX = 20, OffsetY = 16, Width = 480, Height = 42, FontSize = 25, Color = "#DEFAF6" },
                new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("Lab3DHint"), Anchor = HudAnchor.BottomLeft,
                    OffsetX = 20, OffsetY = 16, Width = 480, Height = 34, FontSize = 17, Color = "#C4D7EB" }
            ]
        });
        ProjectMeshAssets.ValidateCatalog(stage, [scene]);
        await File.WriteAllTextAsync(Path.Combine(stage, "README.md"),
            "# " + scene.Name + "\n\n" + EditorLocalization.Get("Lab3DInstructions") + "\n");
        return scene;
    }
}
