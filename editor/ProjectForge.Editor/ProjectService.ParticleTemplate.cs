using ProjectForge.Gameplay;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a playable, entirely editable particle courtyard in a private staged copy of the bundled robot sample.</summary>
    private async Task BuildParticleExampleAsync(ForgeProjectManifest project)
    {
        var scene = await LoadMainSceneAsync(project);
        var player = scene.Entities.Single(e => e.Id == ScenePlayer.Read(scene).Id);
        var crystals = scene.Entities.Where(e => ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/crystal.png").ToArray();
        if (scene.Entities.Length != 4 || crystals.Length != 2)
            throw new InvalidDataException(EditorLocalization.Get("TemplateUnavailable"));
        ForgeSceneEntity Pedestal(ForgeSceneEntity source, string key, double x) =>
            ForgeSceneTransform2D.Write(source with { Name = EditorLocalization.Get(key), ParentId = null,
                Components = source.Components.Where(c => c.TypeId != SceneBox2D.TypeId).ToArray() },
                new ForgeTransform2D(x, 58, 0, 1.3, 1.3));
        ForgeSceneEntity Fountain(string key, double x, ParticleEmitterSettings settings) =>
            SceneParticleEmitter.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {
                Id = Guid.NewGuid(), Name = EditorLocalization.Get(key), Enabled = true
            }, new ForgeTransform2D(x, 35, 0, 1, 1)), settings);

        var water = Fountain("ParticleDemoWater", -155, new(65, 110, 150, -90, 34, 120, 6, 0x47DDEB, 2, 0x266FA9, ParticleShape.Circle));
        var sparks = Fountain("ParticleDemoSparks", 155, new(40, 85, 100, -90, 100, 25, 5, 0xFFB05A, 1, 0xFF5733, ParticleShape.Diamond));
        var burst = Fountain("ParticleDemoBurst", 0, new(0, 48, 180, 0, 360, 20, 7, 0xDD99FF, 2, 0xFFCC66, ParticleShape.Diamond));
        var left = Pedestal(crystals[0], "ParticleDemoWaterBase", -155);
        var right = Pedestal(crystals[1], "ParticleDemoSparksBase", 155);
        player = SceneParticleEmitter.Write(ForgeSceneTransform2D.Write(player,
            ForgeSceneTransform2D.Read(player) with { PositionX = 0, PositionY = 120 }),
            new ParticleEmitterSettings(45, 50, 20, 0, 360, 0, 4, 0xA1EBA7, 1, 0x5E8B4F, ParticleShape.Circle));
        scene = SceneMovementKeys.Write(SceneCamera.Default.Write(scene with
        {
            Name = EditorLocalization.Get("ParticleDemoName"), Entities = [left, right, water, sparks, burst, player]
        }), "WASD");

        var start = new HudButton { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ParticleDemoStart"),
            Anchor = HudAnchor.TopRight, OffsetX = 16, OffsetY = 16, Width = 180, Height = 44, FontSize = 18,
            Background = "#256E6A", Color = "#FFFFFF" };
        var stop = start with { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ParticleDemoStop"),
            OffsetY = 70, Background = "#966240" };
        var burstButton = start with { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ParticleDemoBurstButton"),
            OffsetY = 124, Background = "#7554A6" };
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Buttons = [start, stop, burstButton], Texts = [] });

        var draft = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene), sceneButtons: GraphButtons(scene), sceneEmitters: GraphEmitters(scene));
        var active = draft.AddVariable(EditorLocalization.Get("ParticleDemoActive"), 1);
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(message, EditorLocalization.Get("ParticleDemoHint"), null, 0);
        // F/G and both HUD buttons share the same two independent chains; the player trail remains active.
        void Chain(bool enable, string key, HudButton button, int y)
        {
            var keyNode = draft.AddNode(GraphNodeTypes.KeyDown, 0, y);
            draft.SetProperties(keyNode, key, null, 0);
            var click = draft.AddNode(GraphNodeTypes.UiClick, 0, y + 130);
            draft.SetProperties(click, "", button.Id, 0);
            var first = draft.AddNode(GraphNodeTypes.SetVisible, 270, y + 65);
            draft.SetProperties(first, "", water.Id, 0, visible: enable);
            var second = draft.AddNode(GraphNodeTypes.SetVisible, 550, y + 65);
            draft.SetProperties(second, "", sparks.Id, 0, visible: enable);
            var status = draft.AddNode(GraphNodeTypes.SetInt, 830, y + 65);
            draft.SetProperties(status, "", active, enable ? 1 : 0);
            var end = draft.AddNode(GraphNodeTypes.End, 1100, y + 65);
            draft.Connect(keyNode, "out", first);
            draft.Connect(click, "out", first);
            draft.Connect(first, "out", second);
            draft.Connect(second, "out", status);
            draft.Connect(status, "out", end);
        }
        Chain(true, "F", start, 240);
        Chain(false, "G", stop, 530);
        // Burst-only emitter receives one bounded request from either a key or HUD click.
        var burstKey = draft.AddNode(GraphNodeTypes.KeyDown, 0, 820);
        draft.SetProperties(burstKey, "B", null, 0);
        var burstClick = draft.AddNode(GraphNodeTypes.UiClick, 0, 950);
        draft.SetProperties(burstClick, "", burstButton.Id, 0);
        var burstAction = draft.AddNode(GraphNodeTypes.ParticleBurst, 270, 885);
        draft.SetProperties(burstAction, "", burst.Id, 24);
        var burstEnd = draft.AddNode(GraphNodeTypes.End, 550, 885);
        draft.Connect(burstKey, "out", burstAction);
        draft.Connect(burstClick, "out", burstAction);
        draft.Connect(burstAction, "out", burstEnd);
        scene = SceneHud.Write(scene, new HudDocument
        {
            Version = 1, Buttons = [start, stop, burstButton],
            Texts =
            [
                new HudText { Id = Guid.NewGuid(), Text = scene.Name, Anchor = HudAnchor.TopLeft,
                    OffsetX = 16, OffsetY = 16, Width = 420, Height = 44, FontSize = 24, Color = "#77DFE6" },
                new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ParticleDemoActive") + ": ",
                    Anchor = HudAnchor.TopLeft, OffsetX = 16, OffsetY = 62, Width = 260, Height = 40, FontSize = 20,
                    Color = "#FFFFFF", Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = active } },
                new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("ParticleDemoHint"), Anchor = HudAnchor.BottomLeft,
                    OffsetX = 16, OffsetY = 14, Width = 760, Height = 44, FontSize = 18, Color = "#E8F0F5" }
            ]
        });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await CreatePrefabAsync(project, "WaterParticles", water);
        await CreatePrefabAsync(project, "SparkParticles", sparks);
        await CreatePrefabAsync(project, "BurstParticles", burst);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "README.md"),
            "# " + scene.Name + "\n\n" + EditorLocalization.Get("ParticleDemoInstructions") + "\n");
    }
}
