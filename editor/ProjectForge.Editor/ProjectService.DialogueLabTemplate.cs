using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Creates a small branching conversation using only authored HUD, sprites and visual logic.</summary>
    private async Task BuildDialogueLabAsync(ForgeProjectManifest project, DialogueLabCopy? copy)
    {
        // Both initial authored HUD and runtime graph nodes resolve the same validated draft.
        string L(string key) => copy?.Resolve(key) ?? EditorLocalization.Get(key);
        var scene = await LoadMainSceneAsync(project);
        // Original bundled sprites are reused; the three actors have no gameplay colliders or scripts.
        ForgeSceneEntity Sprite(string label, string asset, double x, double y, double scale, int tint = 0xFFFFFF) =>
            new SceneSpritePresentation(100, 100, 100, TintRgb: tint).Write(ForgeSceneSprite2D.Write(
                ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = L(label) },
                    new ForgeTransform2D(x, y, 0, scale, scale)), asset));
        var guide = Sprite("DialogueLabGuide", "Assets/Sprites/robot-01.png", 0, -50, 2.8);
        var crystal = Sprite("DialogueLabCrystal", "Assets/Sprites/crystal.png", -145, -35, 2.2, 0x86F5C4);
        var beacon = Sprite("DialogueLabBeacon", "Assets/Sprites/beacon.png", 145, -35, 2.2, 0xFFD58D);
        HudText Text(string key, HudAnchor anchor, double x, double y, double width, double height, double font, string color) =>
            new() { Id = Guid.NewGuid(), Text = L(key), Anchor = anchor,
                OffsetX = x, OffsetY = y, Width = width, Height = height, FontSize = font, Color = color };
        HudButton Button(string key, HudAnchor anchor, double x, double y, double width, string background) =>
            new() { Id = Guid.NewGuid(), Text = L(key), Anchor = anchor,
                OffsetX = x, OffsetY = y, Width = width, Height = 50, FontSize = 21, Color = "#FFFFFF", Background = background };
        var title = Text("TemplateDialogueLab", HudAnchor.TopLeft, 24, 16, 620, 48, 30, "#85F4DB");
        var speaker = Text("DialogueLabGuide", HudAnchor.BottomLeft, 24, copy is null ? 166 : 186, 900, 38, 24, "#85F4DB");
        var caption = Text("DialogueLabWelcome", HudAnchor.BottomLeft, 24, 86, 912, copy is null ? 80 : 100, 24, "#F2F6FB");
        var garden = Button("DialogueLabChooseCrystal", HudAnchor.BottomLeft, 24, 24, 264, "#256E6A");
        var tower = Button("DialogueLabChooseBeacon", HudAnchor.BottomLeft, 302, 24, 264, "#805B2C");
        var next = Button("DialogueLabNext", HudAnchor.BottomLeft, 580, 24, 336, "#456888");
        var restart = Button("DialogueLabRestart", HudAnchor.TopRight, 24, 16, 180, "#4D617B");
        bool proximity=copy?.Proximity==true;
        ForgeSceneEntity? player=null,zone=null;
        if(proximity)
        {
            player=SceneBox2D.Write(Sprite("DialogueProximityPlayer","Assets/Sprites/robot-01.png",-330,70,.85,0xA7D7FF),new SceneBox2D(38,42));
            // Reuse the original geometric sensor artwork generator: the outlined area matches the passive nonblocking collider.
            const string zoneAsset="Assets/Sprites/DialogueProximity-Zone.png";
            WriteContactSensor(Path.GetDirectoryName(project.ProjectFilePath)!,zoneAsset);
            zone=new SceneSpritePresentation(55,100,100,-1).Write(SceneBox2D.Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity{Id=Guid.NewGuid(),Name=EditorLocalization.Get("DialogueProximityZoneName")},
                new ForgeTransform2D(0,55,0,230.0/64,150.0/64)),zoneAsset),new SceneBox2D(64,64,IsTrigger:true)));
            title=title with{Text=EditorLocalization.Get("DialogueProximityTemplate")};
            caption=caption with{Text=DialogueProximitySettings.DefaultText};
        }
        scene = new ScenePlayer(player?.Id, ScenePlayer.DefaultSpeed).Write(SceneCamera.Default.Write(scene with
        { Name = EditorLocalization.Get("TemplateDialogueLab"), Entities = proximity?[guide,crystal,beacon,player!,zone!]:[guide,crystal,beacon] }));
        var hud = new HudDocument { Version = 1, Texts = [title, speaker, caption], Buttons = [garden, tower, next, restart] };
        scene = SceneHud.Write(scene, hud);
        var draft = SceneGraphDraft.Create(scene.Name, GraphTriggers(scene), sceneEntities: GraphEntities(scene), sceneButtons: GraphButtons(scene),
            hudElements: GraphHudElements(scene), hudTexts: GraphHudTexts(scene));
        var state = draft.AddVariable(EditorLocalization.Get("DialogueLabState"), 0);
        // 0 = choice, 1/2 = selected route, 3/4 = corresponding ending.
        // Guards protect independent keyboard events; button availability also gates queued clicks.
        Guid Node(string type, double x, double y, Guid? target = null, int value = 0, string text = "", bool visible = false)
        {
            var id = draft.AddNode(type, x, y);
            if (type != GraphNodeTypes.End) draft.SetProperties(id, text, target, value, visible: visible);
            return id;
        }
        void Link(params Guid[] nodes)
        {
            for (int i = 1; i < nodes.Length; i++) draft.Connect(nodes[i - 1], "out", nodes[i]);
        }
        Guid SetText(string key, double x, double y) => Node(GraphNodeTypes.SetHudText, x, y, caption.Id, text: L(key));
        Guid Enabled(HudButton button, bool enabled, double x, double y) => Node(GraphNodeTypes.SetHudButtonEnabled, x, y, button.Id, visible: enabled);
        Guid ButtonText(HudButton button, string key, double x, double y) => Node(GraphNodeTypes.SetHudButtonText, x, y, button.Id, text: L(key));
        Guid SpriteVisible(ForgeSceneEntity sprite, bool visible, double x, double y) => Node(GraphNodeTypes.SetVisible, x, y, sprite.Id, visible: visible);
        Guid State(int value, double x, double y) => Node(GraphNodeTypes.SetInt, x, y, state, value);
        Guid Guard(int value, double x, double y) => Node(GraphNodeTypes.BranchIntEq, x, y, state, value);
        Guid End(double x, double y) => Node(GraphNodeTypes.End, x, y);
        void Inputs(HudButton button, string key, Guid target, double y)
        {
            Link(Node(GraphNodeTypes.KeyDown, 0, y, text: key), target);
            Link(Node(GraphNodeTypes.UiClick, 0, y + 180, button.Id), target);
        }

        // Initial state and restart use the same commands, independently of any authored HUD changes.
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        draft.SetProperties(message,copy?.InteractionKey is string interactionKey?EditorLocalization.Format("DialogueInteractionControls",interactionKey):EditorLocalization.Get(proximity?"DialogueProximityControls":"DialogueLabHint"), null, 0);
        var initialEnd = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        draft.Move(initialEnd, 3420, 160);
        var reset = State(0, 620, 160);
        Inputs(restart, "R", reset, 220);
        Link(message, reset, SetText("DialogueLabWelcome", 900, 160), Enabled(garden, true, 1180, 160),
            Enabled(tower, true, 1460, 160), Enabled(next, false, 1740, 160),
            ButtonText(garden, "DialogueLabChooseCrystal", 2020, 160), ButtonText(tower, "DialogueLabChooseBeacon", 2300, 160),
            ButtonText(next, "DialogueLabNext", 2580, 160), SpriteVisible(crystal, true, 2860, 160),
            SpriteVisible(beacon, true, 3140, 160), initialEnd);
        // Keep choices visible and explain the selection with captions rather than removing the controls.
        double y1 = 720, y2 = 1160;
        Guid choicesEnd = End(3340, 940);
        var disableGarden = Enabled(garden, false, 2500, 940);
        Link(disableGarden, Enabled(tower, false, 2780, 940), Enabled(next, true, 3060, 940), choicesEnd);
        void Choice(HudButton button, HudButton otherButton, string key, int value, string line, ForgeSceneEntity other, double y)
        {
            var guard = Guard(0, 300, y);
            Inputs(button, key, guard, y - 90);
            draft.Connect(guard, "false", End(620, y + 170));
            var selected = State(value, 620, y);
            draft.Connect(guard, "true", selected);
            Link(selected, SetText(line, 900, y), SpriteVisible(other, false, 1180, y),
                ButtonText(button, value == 1 ? "DialogueLabCrystalSelected" : "DialogueLabBeaconSelected", 1460, y),
                ButtonText(otherButton, value == 1 ? "DialogueLabBeaconOther" : "DialogueLabCrystalOther", 1740, y), disableGarden);
        }
        Choice(garden, tower, "1", 1, "DialogueLabCrystalLine", beacon, y1);
        Choice(tower, garden, "2", 2, "DialogueLabBeaconLine", crystal, y2);

        // Continue responds to the actual selected route. Until a route is chosen, this input is a no-op.
        var isCrystal = Guard(1, 300, 1720);
        Inputs(next, "Enter", isCrystal, 1630);
        var isBeacon = Guard(2, 620, 1920);
        var crystalEnding = State(3, 900, 1620);
        var beaconEnding = State(4, 900, 1920);
        draft.Connect(isCrystal, "true", crystalEnding);
        draft.Connect(isCrystal, "false", isBeacon);
        draft.Connect(isBeacon, "true", beaconEnding);
        draft.Connect(isBeacon, "false", End(900, 2120));
        var disableNext = Enabled(next, false, 1460, 1770);
        Link(crystalEnding, SetText("DialogueLabCrystalEnding", 1180, 1620), disableNext);
        Link(beaconEnding, SetText("DialogueLabBeaconEnding", 1180, 1920), disableNext,
            ButtonText(next, "DialogueLabCompleted", 1740, 1770), End(2020, 1770));

        var meter = Text("DialogueLabStatePrefix", HudAnchor.TopLeft, 26, 66, 420, 36, 18, "#AFC5D8") with
            { Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = state } };
        if(proximity)
        {
            var shape=draft.DialogueText()??throw new InvalidDataException(EditorLocalization.Get("DialogueProximityInvalid"));
            draft.InsertDialogueProximity(scene,shape,new(zone!.Id,DialogueProximitySettings.DefaultText));
            if(copy?.InteractionKey is string key)
            {
                var proximityShape=draft.DialogueText()??throw new InvalidDataException(EditorLocalization.Get("DialogueInteractionInvalid"));
                draft.InsertDialogueInteraction(scene,proximityShape,new(key,DialogueInteractionSettings.DefaultText(key)));
            }
            meter=meter with{Text=EditorLocalization.Get(copy?.InteractionKey is null?"DialogueProximityMeter":"DialogueInteractionMeter")};
        }
        scene = SceneHud.Write(scene,hud with { Texts = [title,meter,speaker,caption] });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, draft.Document, null);
        await File.WriteAllTextAsync(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "README.md"),
            "# " + scene.Name + "\n\n" + (copy?.InteractionKey is string input?EditorLocalization.Format("DialogueInteractionInstructions",input):EditorLocalization.Get(proximity?"DialogueProximityInstructions":copy is null?"DialogueLabInstructions":"DialogueCopyInstructions")) + "\n");
    }
}
