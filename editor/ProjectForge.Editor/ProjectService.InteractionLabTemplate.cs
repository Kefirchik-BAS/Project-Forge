using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Builds a playable keyboard interaction exercise using the same editable trigger recipes as the catalog.</summary>
    private async Task BuildInteractionLabAsync(ForgeProjectManifest project)
    {
        string L(string key) => EditorLocalization.Get(key);
        var scene = await LoadMainSceneAsync(project);
        ForgeSceneEntity Sprite(string label, string asset, double x, int tint) =>
            new SceneSpritePresentation(100, 100, 100, TintRgb: tint).Write(ForgeSceneSprite2D.Write(
                ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = L(label) },
                    new ForgeTransform2D(x, 0, 0, 1.8, 1.8)), asset));
        var player = SceneBox2D.Write(Sprite("InteractionLabPlayer", "Assets/Sprites/robot-01.png", 0, 0xFFFFFF), new SceneBox2D(14, 14));
        var crystal = SceneBox2D.Write(Sprite("InteractionLabCrystal", "Assets/Sprites/crystal.png", -120, 0x86F5C4),
            new SceneBox2D(56, 56, IsTrigger: true));
        var beacon = SceneBox2D.Write(Sprite("InteractionLabBeacon", "Assets/Sprites/beacon.png", 120, 0xFFD58D),
            new SceneBox2D(56, 56, IsTrigger: true));
        scene = new ScenePlayer(player.Id, 180).Write(SceneCamera.Default.Write(scene with
        { Name = L("TemplateInteractionLab"), Entities = [player, crystal, beacon] }));
        var draft = SceneGraphDraft.Create(scene.Name, GraphTriggers(scene));
        draft.AttachTriggerScript(crystal.Id, 3, new InteractionScriptSettings("E", 1, L("InteractionLabCrystalPrefix")));
        draft.AttachTriggerScript(beacon.Id, 3, new InteractionScriptSettings("R", 5, L("InteractionLabBeaconPrefix")));
        Guid Count(ForgeSceneEntity zone) => draft.Document.Variables.Single(v =>
            v.Name == L("ScriptInteractionCount") + " " + zone.Id.ToString("N")).Id;
        HudText Text(string key, HudAnchor anchor, double x, double y, double width, double height, double font, string color) =>
            new() { Id = Guid.NewGuid(), Text = L(key), Anchor = anchor,
                OffsetX = x, OffsetY = y, Width = width, Height = height, FontSize = font, Color = color };
        var title = Text("TemplateInteractionLab", HudAnchor.TopLeft, 24, 16, 850, 44, 28, "#85F4DB");
        var left = Text("InteractionLabCrystalPrefix", HudAnchor.TopLeft, 24, 68, 420, 42, 23, "#86F5C4") with
            { Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = Count(crystal) } };
        var right = Text("InteractionLabBeaconPrefix", HudAnchor.TopRight, 24, 68, 420, 42, 23, "#FFD58D") with
            { Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = Count(beacon) } };
        var hint = Text("InteractionLabHint", HudAnchor.BottomLeft, 24, 24, 890, 80, 23, "#F2F6FB");
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts = [title, left, right, hint] });
        var startMessage = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(startMessage, L("InteractionLabHint"), null, 0);
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "README.md"),
            "# " + scene.Name + "\n\n" + L("InteractionLabHint") + "\n\n" + L("InteractionLabInstructions") + "\n");
    }
}
