using System.Collections.Frozen;
using ProjectForge.GameUI;
using ProjectForge.GameSdk;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Create an editable local SDK project with a graph-to-C#-to-HUD round trip; never compile or execute here.</summary>
    private async Task BuildUserCSharpLabAsync(ForgeProjectManifest project)
    {
        const string speedKey = "UserDemo.Speed", angleKey = "UserDemo.Angle";
        string L(string key) => EditorLocalization.Get(key);
        var scene = await LoadMainSceneAsync(project);
        var rotor = SceneCSharpBehaviour.Write(ForgeSceneSprite2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = L("SessionLabRotor") },
                new ForgeTransform2D(0, 0, 0, 2.8, 2.8)), "Assets/Sprites/crystal.png"), new("Game.UserRotor", new Dictionary<string, int> { ["SpeedLimit"] = 180 }.ToFrozenDictionary(StringComparer.Ordinal), GraphBridge: true));
        scene = new ScenePlayer(null, ScenePlayer.DefaultSpeed).Write(SceneCamera.Default.Write(scene with
        { Name = L("TemplateUserCSharpLab"), Entities = [rotor] }));
        HudButton Button(string key, double x, string color) => new()
        { Id = Guid.NewGuid(), Text = L(key), Anchor = HudAnchor.BottomLeft, OffsetX = x, OffsetY = 16,
            Width = 140, Height = 44, FontSize = 17, Color = "#FFFFFF", Background = color };
        HudText Text(string key, double y, double font, string color) => new()
        { Id = Guid.NewGuid(), Text = L(key), Anchor = HudAnchor.TopLeft, OffsetX = 16, OffsetY = y,
            Width = 600, Height = 32, FontSize = font, Color = color };
        var forward = Button("SessionLabClockwise", 16, "#256E6A");
        var backward = Button("SessionLabCounterclockwise", 164, "#805B2C");
        var stop = Button("SessionLabStop", 312, "#456888");
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Texts = [], Buttons = [forward, backward, stop] });
        var graph = SceneGraphDraft.Create(scene.Name, [], sceneEntities: GraphEntities(scene), sceneButtons: GraphButtons(scene), behaviourKinds: GraphBehaviourKinds(scene));
        var angle = graph.AddVariable("MeasuredAngle", 0);
        var observed = graph.AddVariable("MeasuredSpeed", 0);
        Guid Node(string type, double x, double y, string text = "", Guid? target = null, int value = 0)
        {
            var id = graph.AddNode(type, x, y);
            if (type != GraphNodeTypes.End) graph.SetProperties(id, text, target, value,
                sessionOperation: type == GraphNodeTypes.CommandSessionInt ? "set" : null);
            return id;
        }
        void Link(params Guid[] nodes)
        { for (int i = 1; i < nodes.Length; i++) graph.Connect(nodes[i - 1], "out", nodes[i]); }
        var start = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var message = graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        graph.SetProperties(message, L("UserCSharpHint"), null, 0);
        graph.Move(message, 840, 40);
        graph.Move(graph.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id, 1120, 40);
        Link(start, Node(GraphNodeTypes.CommandSessionInt, 280, 40, speedKey, value: 90),
            Node(GraphNodeTypes.SendBehaviourInt, 560, 40, GraphIntEndpointCatalog.UserCommand, rotor.Id, 90), message);
        void Command(HudButton button, string key, int value, double y)
        {
            var set = Node(GraphNodeTypes.CommandSessionInt, 300, y + 80, speedKey, value: value);
            Link(Node(GraphNodeTypes.KeyDown, 20, y, key), set);
            Link(Node(GraphNodeTypes.UiClick, 20, y + 165, target: button.Id), set);
            Link(set, Node(GraphNodeTypes.SendBehaviourInt, 580, y + 80, GraphIntEndpointCatalog.UserCommand, rotor.Id, value),
                Node(GraphNodeTypes.End, 860, y + 80));
        }
        Command(forward, "1", 90, 280);
        Command(backward, "2", -90, 630);
        Command(stop, "3", 0, 980);
        Link(Node(GraphNodeTypes.Timer, 20, 1370, value: 6),
            Node(GraphNodeTypes.LoadSessionInt, 300, 1370, angleKey, angle),
            Node(GraphNodeTypes.End, 580, 1370));
        var receive = graph.AddNode(GraphNodeTypes.BehaviourIntEvent, 20, 1620);
        graph.SetProperties(receive, GraphIntEndpointCatalog.UserEvent, rotor.Id, 0, otherEntity: observed);
        Link(receive, Node(GraphNodeTypes.End, 300, 1620));
        scene = SceneHud.Write(scene, new HudDocument { Version = 1, Buttons = [forward, backward, stop], Texts = [
            Text("TemplateUserCSharpLab", 12, 24, "#85F4DB"),
            Text("UserCSharpDesiredSpeed", 48, 19, "#FFD58D") with
                { Binding = new HudBinding { Source = HudValueSource.SessionInt, SessionKey = speedKey } },
            Text("UserCSharpObservedSpeed", 80, 19, "#B7A8F5") with
                { Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = observed } },
            Text("UserCSharpAngle", 112, 19, "#86F5C4") with
                { Binding = new HudBinding { Source = HudValueSource.GraphInt, VariableId = angle } },
            Text("UserCSharpHint", 0, 17, "#F2F6FB") with { Anchor = HudAnchor.BottomLeft, OffsetY = 65, Height = 40 }
        ] });
        await SaveSceneAsync(project, scene);
        await SaveSceneGraphAsync(project, scene, graph.Document, null);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        // The source is intentionally editable and has no IO, reflection, downloads or extra dependencies.
        await File.WriteAllTextAsync(Path.Combine(directory, "Scripts", "UserRotor.cs"), """
            using System;
            using ProjectForge.GameSdk;
            namespace Game;

            public sealed class UserRotor : GameBehaviour, IGraphIntSignalReceiver
            {
                private int requested;
                private int? reported;
                /// <summary>Точный адресный сигнал от графа, отдельный для каждого экземпляра.</summary>
                public bool ReceiveGraphIntSignal(string signal, int value)
                {
                    if (signal != GraphIntEndpointCatalog.UserCommand) return false;
                    requested = value;
                    return true;
                }

                /// <summary>Изменяем реальную позу и возвращаем фактическую скорость через событие C#.</summary>
                protected override void OnFixedUpdate(float seconds)
                {
                    if (!Entity.TryGet<Transform2D>(out var pose)) return;
                    int limit = TryReadIntParameter("SpeedLimit", out int configured) ? Math.Clamp(configured, 1, 360) : 360;
                    int speed = Math.Clamp(requested, -limit, limit);
                    double next = Math.IEEERemainder(Math.IEEERemainder(pose.RotationDegrees, 360) + speed * seconds, 360);
                    if (speed != 0 && (!Entity.TrySet(pose with { RotationDegrees = next }) ||
                        !Entity.TryGet(out pose))) return;
                    int angle = ((int)Math.Round(Math.IEEERemainder(pose.RotationDegrees, 360)) + 360) % 360;
                    World.TryWriteSessionInt("UserDemo.Angle", angle);
                    if (reported != speed && TryEmitGraphIntEvent(GraphIntEndpointCatalog.UserEvent, speed)) reported = speed;
                }
            }
            """);
        await File.WriteAllTextAsync(Path.Combine(directory, "README.md"),
            "# " + scene.Name + "\n\n" + L("UserCSharpInstructions") + "\n");
    }
}
