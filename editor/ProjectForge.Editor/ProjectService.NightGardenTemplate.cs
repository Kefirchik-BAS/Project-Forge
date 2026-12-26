using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a dusk variant of the editable crystal garden, with player lantern, rotating spotlight, switchable scene lights and graph-driven light presets.</summary>
    private async Task BuildNightGardenExampleAsync(ForgeProjectManifest project)
    {
        await BuildGardenExampleAsync(project);
        var scene = await LoadMainSceneAsync(project);
        var playerId = ScenePlayer.Read(scene).Id;
        var player = scene.Entities.Single(e => e.Id == playerId);
        var goal = scene.Entities.Single(e => SceneBox2D.Read(e) is { TriggerAction: 3 });
        player = SceneLighting2D.Write(player, new PointLight2D(155, 100, 0xFFE2A4, 12));
        goal = SceneLighting2D.Write(goal, new PointLight2D(145, 90, 0x86F1CC, 28));

        ForgeSceneEntity Lamp(string key, int x, PointLight2D settings) => SceneLighting2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {
                Id = Guid.NewGuid(), Name = EditorLocalization.Get(key), Enabled = true
            }, new ForgeTransform2D(x, 12, 0, 1, 1)), settings);
        ForgeSceneEntity Post(int x) => (SceneSpritePresentation.Default with { SortOffsetY = 9, BlendMode = 1, TintRgb = x < 0 ? 0xFFD49A : 0x9ACBFF }).Write(
            ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity
            {
                Id = Guid.NewGuid(), Name = EditorLocalization.Get("NightPost"), Enabled = true
            }, new ForgeTransform2D(x, 12, 0, .48, .48)), "Assets/Sprites/beacon.png"));

        // The warm source sweeps clockwise; the cool source remains circular for comparison.
        // This is a regular authorable decoration behaviour, independent of physics and the post sprite.
        var left = new SceneDecorBehaviour("rotate", 45, 0).Write(
            Lamp("NightWarmLamp", -80, new PointLight2D(195, 86, 0xFFC17A, 25, 100)));
        var right = Lamp("NightCoolLamp", 80, new PointLight2D(195, 86, 0x7FCBFF, 30));
        var posts = new[] { Post(-80), Post(80) };
        scene = SceneLighting2D.WriteAmbient(scene with
        {
            Name = EditorLocalization.Get("NightGardenName"),
            Entities = scene.Entities.Select(e => e.Id == player.Id ? player : e.Id == goal.Id ? goal :
                ForgeSceneSprite2D.ReadAssetPath(e) == "Assets/Sprites/Garden-Tree.png" ? SceneShadow2D.Write(e, new ShadowBox2D(22, 38, 0, 32)) : e)
                .Concat(posts).Append(left).Append(right).ToArray()
        }, 22);

        var start = new HudButton { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightLightsOn"),
            Anchor = HudAnchor.TopRight, OffsetX = 16, OffsetY = 16, Width = 190, Height = 42, FontSize = 17,
            Background = "#466443", Color = "#FFFFFF" };
        var stop = start with { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightLightsOff"),
            OffsetY = 68, Background = "#514B5B" };
        var coneButton = start with { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightConeToggle"),
            OffsetY = 120, Background = "#755D38" };
        var profileButton = start with { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightProfileToggle"),
            OffsetY = 172, Background = "#625084" };
        var hud = SceneHud.Read(scene);
        scene = SceneHud.Write(scene, hud with { Buttons = [start, stop, coneButton, profileButton],
            Texts = hud.Texts.Select((t, i) => i == 0 ? t with { Text = scene.Name } :
                i == 2 ? t with { Text = EditorLocalization.Get("NightGardenHint") } : t).ToArray() });

        var draft = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene), sceneButtons: GraphButtons(scene), sceneLights: GraphLights(scene));
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(message, EditorLocalization.Get("NightGardenHint"), null, 0);
        var status = draft.AddVariable(EditorLocalization.Get("NightLightsStatus"), 1);
        // F/G and HUD control the two lamps and the independent post colors, never the player or goal.
        void Chain(bool enable, string key, HudButton button, int y)
        {
            var keyNode = draft.AddNode(GraphNodeTypes.KeyDown, 0, y);
            draft.SetProperties(keyNode, key, null, 0);
            var click = draft.AddNode(GraphNodeTypes.UiClick, 0, y + 130);
            draft.SetProperties(click, "", button.Id, 0);
            var a = draft.AddNode(GraphNodeTypes.SetVisible, 270, y + 65);
            draft.SetProperties(a, "", left.Id, 0, visible: enable);
            var b = draft.AddNode(GraphNodeTypes.SetVisible, 550, y + 65);
            draft.SetProperties(b, "", right.Id, 0, visible: enable);
            var tintA = draft.AddNode(GraphNodeTypes.SetTint, 830, y + 65);
            var tintB = draft.AddNode(GraphNodeTypes.SetTint, 1100, y + 65);
            draft.SetProperties(tintA, "", posts[0].Id, enable ? 0xFFD49A : 0x505050);
            draft.SetProperties(tintB, "", posts[1].Id, enable ? 0x9ACBFF : 0x505050);
            var state = draft.AddNode(GraphNodeTypes.SetInt, 1370, y + 65);
            draft.SetProperties(state, "", status, enable ? 1 : 0);
            var end = draft.AddNode(GraphNodeTypes.End, 1640, y + 65);
            draft.Connect(keyNode, "out", a); draft.Connect(click, "out", a); draft.Connect(a, "out", b);
            draft.Connect(b, "out", tintA); draft.Connect(tintA, "out", tintB);
            draft.Connect(tintB, "out", state); draft.Connect(state, "out", end);
        }
        Chain(true, "F", start, 240);
        Chain(false, "G", stop, 530);

        // A single graph-owned angle is both the displayed HUD value and the live cone operand.
        // H and the button share exactly the same event path; switching does not affect intensity or visibility.
        var angle = draft.AddVariable(EditorLocalization.Get("NightConeStatus"), 100);
        var keyCone = draft.AddNode(GraphNodeTypes.KeyDown, 0, 880);
        draft.SetProperties(keyCone, "H", null, 0);
        var clickCone = draft.AddNode(GraphNodeTypes.UiClick, 0, 1030);
        draft.SetProperties(clickCone, "", coneButton.Id, 0);
        var wide = draft.AddNode(GraphNodeTypes.BranchIntGe, 270, 950);
        draft.SetProperties(wide, "", angle, 360);
        var narrow = draft.AddNode(GraphNodeTypes.SetInt, 550, 850);
        draft.SetProperties(narrow, "", angle, 100);
        var circular = draft.AddNode(GraphNodeTypes.SetInt, 550, 1050);
        draft.SetProperties(circular, "", angle, 360);
        var applyCone = draft.AddNode(GraphNodeTypes.SetLightCone, 830, 950);
        draft.SetProperties(applyCone, "", left.Id, 100, operandVariable: angle);
        var coneEnd = draft.AddNode(GraphNodeTypes.End, 1100, 950);
        draft.Connect(keyCone, "out", wide); draft.Connect(clickCone, "out", wide);
        draft.Connect(wide, "true", narrow); draft.Connect(wide, "false", circular);
        draft.Connect(narrow, "out", applyCone); draft.Connect(circular, "out", applyCone);
        draft.Connect(applyCone, "out", coneEnd);

        // A second independent graph route changes radius, RGB and tint, not the cone, pose or light visibility.
        // The HUD shows the same radius variable consumed by the radius command; the profile can be switched while hidden.
        var radius = draft.AddVariable(EditorLocalization.Get("NightRadiusStatus"), 195);
        var keyProfile = draft.AddNode(GraphNodeTypes.KeyDown, 0, 1290);
        draft.SetProperties(keyProfile, "J", null, 0);
        var clickProfile = draft.AddNode(GraphNodeTypes.UiClick, 0, 1450);
        draft.SetProperties(clickProfile, "", profileButton.Id, 0);
        var isWide = draft.AddNode(GraphNodeTypes.BranchIntGe, 270, 1370);
        draft.SetProperties(isWide, "", radius, 280);
        draft.Connect(keyProfile, "out", isWide); draft.Connect(clickProfile, "out", isWide);
        var applyRadius = draft.AddNode(GraphNodeTypes.SetLightRadius, 1370, 1370);
        draft.SetProperties(applyRadius, "", left.Id, 195, operandVariable: radius);
        var profileEnd = draft.AddNode(GraphNodeTypes.End, 1640, 1370);
        draft.Connect(applyRadius, "out", profileEnd);

        // Branches are ordinary editable visual-logic nodes; both converge on the graph-owned radius.
        void Profile(bool wideProfile, int y)
        {
            var setRadius = draft.AddNode(GraphNodeTypes.SetInt, 550, y);
            draft.SetProperties(setRadius, "", radius, wideProfile ? 280 : 195);
            var setColor = draft.AddNode(GraphNodeTypes.SetLightColor, 830, y);
            draft.SetProperties(setColor, "", left.Id, wideProfile ? 0x805CE8 : 0xFFC17A);
            var setTint = draft.AddNode(GraphNodeTypes.SetLightTint, 1100, y);
            draft.SetProperties(setTint, "", left.Id, wideProfile ? 70 : 25);
            draft.Connect(isWide, wideProfile ? "false" : "true", setRadius);
            draft.Connect(setRadius, "out", setColor); draft.Connect(setColor, "out", setTint);
            draft.Connect(setTint, "out", applyRadius);
        }
        Profile(false, 1270);
        Profile(true, 1470);
        hud = SceneHud.Read(scene);
        scene = SceneHud.Write(scene, hud with
        {
            Texts = hud.Texts.Append(new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightLightsStatus") + ": ",
                Anchor = HudAnchor.TopLeft, OffsetX = 16, OffsetY = 100, Width = 300, Height = 36,
                FontSize = 18, Color = "#E8F0DE", Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = status } })
                .Append(new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightConeStatus") + ": ",
                    Anchor = HudAnchor.TopLeft, OffsetX = 16, OffsetY = 140, Width = 300, Height = 36,
                    FontSize = 18, Color = "#FFDC9D", Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = angle } })
                .Append(new HudText { Id = Guid.NewGuid(), Text = EditorLocalization.Get("NightRadiusStatus") + ": ",
                    Anchor = HudAnchor.TopLeft, OffsetX = 16, OffsetY = 180, Width = 300, Height = 36,
                    FontSize = 18, Color = "#DBCCFF", Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = radius } }).ToArray()
        });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await CreatePrefabAsync(project, "NightLamp", left);
        var tree = scene.Entities.First(e => SceneShadow2D.Read(e).HasValue);
        await CreatePrefabAsync(project, "NightTree", tree);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "README.md"),
            "# " + scene.Name + "\n\n" + EditorLocalization.Get("NightGardenInstructions") + "\n");
    }
}
