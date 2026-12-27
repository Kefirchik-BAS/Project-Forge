using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the actual local C# compiler and the editor's active and inactive snapshot buffers.
    /// The compiled fixture contains a module initializer that would create a test marker if executed.</summary>
    private async Task VerifyCSharpSourceCheckAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string error)
        {
            for (int i = 0; i < 600; ++i) { if (done()) return; await Task.Delay(50); }
            throw new Exception(error);
        }

        // The clickable list accepts only exact checked filenames/positions and keeps mapped/raw
        // diagnostics non-navigable. UTF-16 offsets include CRLF, LF and surrogate pairs.
        var positionFixture = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["A.cs"] = "one\r\ntwo\n😀x\n"
        };
        var locationFixture = CSharpDiagnosticNavigation.Read("""
            A.cs(2,2): error CS1525: token
            A.cs(2,2): error CS1525: token
            A.cs(3,3): warning CS0168: unused
            A.cs(2,9): error CS1525: out of line
            A.cs(999,1): error CS1525: out of file
            ../A.cs(1,1): error CS1525: outside
            B.cs(1,1): error CS1525: unchecked
            A.cs(0,1): error CS1525: invalid
            """, positionFixture);
        if (locationFixture.Length != 2 || locationFixture[0].Offset != 6 || locationFixture[1].Offset != 11 ||
            CSharpDiagnosticNavigation.Read("A.cs(1,1): error CS1525: mapped",
                new Dictionary<string, string> { ["A.cs"] = "#line 1 \"A.cs\"\nclass A {}" }).Length != 0 ||
            CSharpDiagnosticNavigation.Read(string.Join("\n", Enumerable.Range(1, 150)
                .Select(i => $"A.cs(1,1): error CS1525: {i}")), positionFixture).Length != CSharpDiagnosticNavigation.MaxLocations)
            throw new Exception("Compiler diagnostic locations accepted invalid, external, mapped or unbounded positions.");
        string marker = Path.Combine(root.FullName, "compiler-must-not-run.marker");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Check");
        string directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts")).FullName;
        string valid = """
            using ProjectForge.GameSdk;
            namespace Game;
            public abstract class BaseBehaviour : GameBehaviour {}
            public sealed class CheckedBehaviour : BaseBehaviour { protected override void OnStart() { Helper.Run(); } }
            public sealed class SecondBehaviour : GameBehaviour {}
            internal sealed class InternalBehaviour : GameBehaviour {}
            public abstract class AbstractBehaviour : GameBehaviour {}
            public sealed class GenericBehaviour<T> : GameBehaviour {}
            public sealed class NoDefaultBehaviour : GameBehaviour { public NoDefaultBehaviour(int value) {} }
            public sealed class PrivateDefaultBehaviour : GameBehaviour { private PrivateDefaultBehaviour() {} }
            public class Outer { public sealed class NestedBehaviour : GameBehaviour {} }
            public class NotBehaviour {}
            """;
        string helper = "using System.Runtime.CompilerServices;\nnamespace Game { public static class Helper { public static void Run() {} " +
            "[ModuleInitializer] public static void Init() { System.IO.File.WriteAllText(" + System.Text.Json.JsonSerializer.Serialize(marker) + ", \"unexpected\"); } } } " +
            "namespace Other { public sealed class CheckedBehaviour : ProjectForge.GameSdk.GameBehaviour {} }";
        string mainFile = Path.Combine(directory, "CheckedBehaviour.cs"), helperFile = Path.Combine(directory, "Helper.cs");
        File.WriteAllText(mainFile, valid); File.WriteAllText(helperFile, helper);
        if (CSharpSourceCheck.FindCompiler([Path.Combine(root.FullName, "no-sdk")]) is not null ||
            CSharpSourceCheck.ValidSources([new("../Escape.cs", "class Escape {}")]) ||
            CSharpSourceCheck.ValidSources([new("A.cs", ""), new("a.cs", "")]) ||
            CSharpSourceCheck.ValidSources([new("Large.cs", new string('x', CSharpSourceCheck.MaxSourceBytes + 1))]))
            throw new Exception("Compiler source bounds or SDK detection failed.");
        using (var cancellation = new CancellationTokenSource())
        {
            cancellation.Cancel();
            if ((await CSharpSourceCheck.CheckAsync([new("A.cs", "")], cancellation.Token)).Status != CSharpCheckStatus.Cancelled)
                throw new Exception("Cancelled C# check was not cancelled.");
        }

        var window = new ProjectCodeWindow(project, "CheckedBehaviour.cs");
        var task = window.ShowDialog(this);
        try
        {
            var files = Find<ComboBox>(window, "CodeFiles");
            var source = Find<TextBox>(window, "CodeSource");
            var check = Find<Button>(window, "CodeCheckButton");
            var diagnostics = Find<TextBox>(window, "CodeCheckDiagnostics");
            var locations = Find<ComboBox>(window, "CodeDiagnosticLocations");
            var jump = Find<Button>(window, "CodeDiagnosticGo");
            var open = window.GetVisualDescendants().OfType<Button>().Single(b => Equals(b.Content, EditorLocalization.Get("CodeOpen")));
            async Task Check(string expected)
            {
                Click(check);
                for (int i = 0; i < 600; ++i)
                {
                    if (check.IsEnabled && diagnostics.Text?.Contains(expected, StringComparison.Ordinal) == true) return;
                    await Task.Delay(50);
                }
                throw new Exception("Actual compiler did not report " + expected + ": " + diagnostics.Text);
            }
            await Check(EditorLocalization.Get("CodeCheckPass"));
            string[] ExpectedNames = ["Game.CheckedBehaviour", "Game.SecondBehaviour", "Other.CheckedBehaviour"];
            void CheckCatalogue()
            {
                string text = diagnostics.Text ?? "";
                string[] listed = text.Split('\n').Where(line => line.StartsWith("Game.", StringComparison.Ordinal) || line.StartsWith("Other.", StringComparison.Ordinal)).ToArray();
                if (!listed.SequenceEqual(ExpectedNames) || !text.Contains(EditorLocalization.Format("CodeCheckBehaviours", ExpectedNames.Length), StringComparison.Ordinal))
                    throw new Exception("Compiler metadata catalogue returned wrong behaviour candidates: " + text);
            }
            CheckCatalogue();
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Compiler executed code or wrote a project artifact.");
            // The currently edited file and a staged background buffer are checked without saving either.
            files.SelectedItem = "Helper.cs"; Click(open);
            string badHelper = "namespace Game;\r\npublic static class Helper { public static void Run() { int x = ; } }";
            source.Text = badHelper;
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            string unsavedMain = valid + "\n// retained active draft";
            source.Text = unsavedMain;
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("Helper.cs") != true || diagnostics.Text.Contains("CS") != true ||
                diagnostics.Text.Contains("Game.CheckedBehaviour", StringComparison.Ordinal) ||
                File.ReadAllText(mainFile) != valid || File.ReadAllText(helperFile) != helper)
                throw new Exception("Compiler ignored the background draft or changed saved source.");
            var helperLocation = locations.Items.OfType<CSharpDiagnosticLocation>()
                .Single(x => x.FileName == "Helper.cs" && x.Code == "CS1525");
            locations.SelectedItem = helperLocation;
            if (!jump.IsEnabled || helperLocation.Line != 2 ||
                helperLocation.Offset != badHelper.IndexOf(';', badHelper.IndexOf('=')))
                throw new Exception("Actual compiler diagnostic position did not match the inactive buffer.");
            Click(jump);
            if (!Equals(files.SelectedItem, "Helper.cs") || source.Text != badHelper ||
                source.CaretIndex != helperLocation.Offset || File.ReadAllText(helperFile) != helper ||
                File.ReadAllText(mainFile) != valid)
                throw new Exception("Diagnostic jump did not preserve the checked draft/source files.");
            CaptureTestWindow(window, "csharp-diagnostic-navigation");
            source.Text = helper;
            await Until(() => !jump.IsEnabled && diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true,
                "Editing did not disable stale navigation.");
            Click(jump);
            if (source.Text != helper) throw new Exception("Stale diagnostic jump changed the source.");
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            if (source.Text != unsavedMain) throw new Exception("Diagnostic jump lost the active draft.");
            source.Text = valid + "\n#error editor_check_fixture";
            await Until(() => diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true, "Prior compiler result did not become historical after editing.");
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("editor_check_fixture") != true || File.ReadAllText(mainFile) != valid)
                throw new Exception("Compiler ignored the active unsaved buffer.");
            var mainLocation = locations.Items.OfType<CSharpDiagnosticLocation>().First(x => x.FileName == "CheckedBehaviour.cs");
            locations.SelectedItem = mainLocation;
            if (!jump.IsEnabled) throw new Exception("Fresh active-buffer error is not navigable.");
            int caretBefore = source.CaretIndex;
            File.WriteAllText(helperFile, helper + "\n// external modification");
            try
            {
                Click(jump);
                if (jump.IsEnabled || source.CaretIndex != caretBefore || source.Text != valid + "\n#error editor_check_fixture" ||
                    diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) != true)
                    throw new Exception("External source revision did not invalidate navigation.");
            }
            finally { File.WriteAllText(helperFile, helper); }
            source.Text = valid;
            await Check(EditorLocalization.Get("CodeCheckPass"));
            CheckCatalogue();
            await Task.Delay(150);
            if (diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true)
                throw new Exception("Fresh compiler result falsely reports a stale snapshot.");
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Successful recheck executed source or created output in the project.");
            CaptureTestWindow(window, "csharp-source-check");
            // Metadata inspection is bounded and deterministic; a compiled plain class is not a behaviour.
            var noCandidates = await CSharpSourceCheck.CheckAsync([new("Plain.cs", "public class Plain {}")], CancellationToken.None);
            if (noCandidates.Status != CSharpCheckStatus.Success || noCandidates.TrialAssembly is not null || noCandidates.Behaviours is not { Complete: true, Names.Length: 0 })
                throw new Exception("Plain C# was incorrectly catalogued as bindable.");
            var crowded = "using ProjectForge.GameSdk; namespace Lots; " + string.Join("\n", Enumerable.Range(0, CSharpBehaviourCatalog.MaxNames + 2).Reverse()
                .Select(i => $"public class B{i:D3} : GameBehaviour {{}}"));
            var crowdedResult = await CSharpSourceCheck.CheckAsync([new("Lots.cs", crowded)], CancellationToken.None);
            if (crowdedResult.Status != CSharpCheckStatus.Success || crowdedResult.Behaviours is not { Complete: false } bounded ||
                !bounded.Names.SequenceEqual(Enumerable.Range(0, CSharpBehaviourCatalog.MaxNames).Select(i => $"Lots.B{i:D3}")))
                throw new Exception("Metadata catalogue limit or deterministic sorting failed.");
        }
        finally
        {
            if (window.IsVisible)
            {
                // Both drafts have been restored; close normally. In a failed smoke, report the failure
                // without waiting on the editor's ordinary unsaved-draft confirmation.
                window.Close();
            }
            if (!window.IsVisible) await task;
        }
        await VerifyCSharpBehaviourTrialAsync(root);
    }

    /// <summary>Prove the trial requires explicit approval, executes only in a real subprocess,
    /// shares actual graph state, and never modifies normal scene/source files.</summary>
    private async Task VerifyCSharpBehaviourTrialAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(control => control.Name == name);
        static async Task Until(Func<bool> done, string reason)
        {
            for (int attempt = 0; attempt < 600; attempt++) { if (done()) return; await Task.Delay(50); }
            throw new Exception(reason);
        }

        EditorLocalization.Apply("ru");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Trial");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var target = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id = Guid.NewGuid(), Name = "Испытатель" },
            new ForgeTransform2D(10, 20, 0, 1, 1));
        var disabled = target with { Id = Guid.NewGuid(), Name = "Disabled", Enabled = false };
        var body = SceneBox2D.Write(target with { Id = Guid.NewGuid(), Name = "Physical" }, new SceneBox2D(4,4));
        scene = scene with { Entities = [target, disabled, body] };
        await _projectService.SaveSceneAsync(project, scene);
        // Visual graph increments the same shared key each fixed tick. C# independently reads and
        // changes it by two. Starting value 5 is authored by the graph; OnCreate sets it to 8.
        var draft = SceneGraphDraft.Create("Trial shared graph", []);
        Guid count = draft.AddVariable("Count", 5);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Start).Id;
        var message = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == ProjectForge.VisualLogic.GraphNodeTypes.End).Id;
        var store = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.StoreSessionInt, 350, 50);
        draft.SetProperties(store, "Trial.Score", count, 0);
        draft.Connect(start, "out", store); draft.Connect(store, "out", message);
        var timer = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.Timer, 0, 500);
        draft.SetProperties(timer, "", null, 1, repeat: true);
        var load = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.LoadSessionInt, 300, 500);
        draft.SetProperties(load, "Trial.Score", count, 0);
        var add = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.AddInt, 600, 500);
        draft.SetProperties(add, "", count, 1);
        var write = draft.AddNode(ProjectForge.VisualLogic.GraphNodeTypes.StoreSessionInt, 900, 500);
        draft.SetProperties(write, "Trial.Score", count, 0);
        draft.Connect(timer, "out", load); draft.Connect(load, "out", add); draft.Connect(add, "out", write); draft.Connect(write, "out", end);
        await ProjectService.SaveSceneGraphAsync(project, scene, draft.Document, null);
        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        string sourcePath = Path.Combine(directory, "Scripts", "Trial.cs");
        string markerPath = Path.Combine(root.FullName, "explicit-trial-marker.txt");
        string sourceText = """
            using ProjectForge.GameSdk;
            using System.Runtime.CompilerServices;
            namespace Game;
            public static class TrialMarker
            {
                [ModuleInitializer]
                public static void Mark() => System.IO.File.WriteAllText(MARKER_PATH, System.Environment.ProcessId.ToString());
            }
            public sealed class TrialBehaviour : GameBehaviour
            {
                protected override void OnCreate()
                {
                    if (!World.TryReadSessionInt("Trial.Score", out int value) || value != 5 ||
                        !World.TryWriteSessionInt("Trial.Score", 8))
                        throw new System.Exception("graph Start did not run");
                }
                protected override void OnFixedUpdate(float dt)
                {
                    if (!World.TryReadSessionInt("Trial.Score", out int value) ||
                        !World.TryWriteSessionInt("Trial.Score", value + 2))
                        throw new System.Exception("session unavailable");
                    var pose = Entity.Get<Transform2D>();
                    if (!Entity.TrySet(pose with { X = pose.X + 1 }))
                        throw new System.Exception("native transform unavailable");
                }
            }
            public sealed class FaultProbe : GameBehaviour
            {
                protected override void OnStart() => throw new System.Exception("trial callback fixture");
            }
            public sealed class SlowProbe : GameBehaviour
            {
                protected override void OnStart()
                {
                    while (true) System.Threading.Thread.Sleep(20);
                }
            }
            """.Replace("MARKER_PATH", System.Text.Json.JsonSerializer.Serialize(markerPath), StringComparison.Ordinal);
        File.WriteAllText(sourcePath, sourceText);
        var selection = await CSharpTrialScene.LoadAsync(project.ProjectFilePath);
        if (selection.Targets.Select(entity => entity.Id).Single() != target.Id)
            throw new Exception("Trial allowed disabled or physics-owned targets.");
        var savedManifest = File.ReadAllBytes(project.ProjectFilePath);
        var savedScene = File.ReadAllBytes(selection.Scene.SceneFilePath);
        var graphPath = Path.Combine(directory, ProjectService.SceneGraphRelative(scene.SceneId));
        var savedGraph = File.ReadAllBytes(graphPath);
        var code = new ProjectCodeWindow(project, "Trial.cs");
        var codeTask = code.ShowDialog(this);
        CSharpTrialWindow? dialog = null;
        try
        {
            async Task<CSharpTrialWindow> OpenTrial()
            {
                Click(Find<Button>(code, "CodeTrialButton"));
                await Until(() => Avalonia.Application.Current!.ApplicationLifetime is Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop &&
                    desktop.Windows.OfType<CSharpTrialWindow>().Any(w => w.IsVisible), "Trial preparation failed to open the consent window.");
                if (Avalonia.Application.Current?.ApplicationLifetime is not Avalonia.Controls.ApplicationLifetimes.IClassicDesktopStyleApplicationLifetime desktop)
                    throw new Exception("Classic desktop lifetime unavailable.");
                return desktop.Windows.OfType<CSharpTrialWindow>().Single(w => w.IsVisible);
            }
            dialog = await OpenTrial();
            var types = Find<ComboBox>(dialog, "TrialTypes");
            var objects = Find<ComboBox>(dialog, "TrialObjects");
            types.SelectedItem = "Game.TrialBehaviour"; objects.SelectedIndex = 0;
            if (Find<Button>(dialog, "TrialRun").IsEnabled || File.Exists(markerPath))
                throw new Exception("Preparing the trial executed code or bypassed opt-in.");
            CaptureTestWindow(dialog, "csharp-trial-consent");
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Cancelled trial did not return to editor.");
            if (File.Exists(markerPath)) throw new Exception("Cancelling the trial executed source.");

            dialog = await OpenTrial();
            Find<ComboBox>(dialog, "TrialTypes").SelectedItem = "Game.TrialBehaviour";
            Find<ComboBox>(dialog, "TrialObjects").SelectedIndex = 0;
            Find<CheckBox>(dialog, "TrialTrust").IsChecked = true;
            string externalSource = Path.Combine(directory, "Scripts", "External.cs");
            try
            {
                File.WriteAllText(externalSource, "namespace Game; public sealed class External {}");
                Click(Find<Button>(dialog, "TrialRun"));
                if (!Find<TextBox>(dialog, "TrialResult").Text!.Contains(EditorLocalization.Get("TrialStale"), StringComparison.Ordinal) ||
                    File.Exists(markerPath))
                    throw new Exception("A stale source review proceeded to execution.");
            }
            finally { File.Delete(externalSource); }
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Stale trial did not return to editor.");

            dialog = await OpenTrial();
            Find<ComboBox>(dialog, "TrialTypes").SelectedItem = "Game.TrialBehaviour";
            Find<ComboBox>(dialog, "TrialObjects").SelectedIndex = 0;
            Find<CheckBox>(dialog, "TrialTrust").IsChecked = true;
            var run = Find<Button>(dialog, "TrialRun");
            if (!run.IsEnabled) throw new Exception("Explicit class, object and trust did not enable trial.");
            Click(run);
            var resultText = Find<TextBox>(dialog, "TrialResult");
            await Until(() => Equals(Find<Button>(dialog, "TrialClose").Content, EditorLocalization.Get("TrialClose")),
                "Trial worker did not finish: " + resultText.Text);
            string result = resultText.Text ?? "";
            if (!result.Contains(EditorLocalization.Get("TrialSuccess"), StringComparison.Ordinal) ||
                !result.Contains("Trial.Score: 5 → 188", StringComparison.Ordinal) ||
                !result.Contains("X=70, Y=20", StringComparison.Ordinal) ||
                !File.Exists(markerPath) || File.ReadAllText(markerPath) == Environment.ProcessId.ToString())
                throw new Exception("Trial did not execute actual graph, SDK and native world in a child: " + result);
            if (run.IsEnabled) throw new Exception("One-use approval was reusable.");
            CaptureTestWindow(dialog, "csharp-trial-result");
            Click(Find<Button>(dialog, "TrialClose"));
            await Until(() => Find<Button>(code, "CodeTrialButton").IsEnabled, "Trial did not return to code editor.");
        }
        finally
        {
            if (dialog?.IsVisible == true) dialog.Close();
            if (code.IsVisible) code.Close();
            if (!code.IsVisible) await codeTask;
        }
        if (!savedManifest.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)) ||
            !savedScene.SequenceEqual(File.ReadAllBytes(selection.Scene.SceneFilePath)) ||
            !savedGraph.SequenceEqual(File.ReadAllBytes(graphPath)) || File.ReadAllText(sourcePath) != sourceText ||
            Directory.GetFiles(Path.Combine(directory, "Scripts"), "*.dll", SearchOption.AllDirectories).Length != 0)
            throw new Exception("Trial changed project sources, scene, graph, manifest or persisted compiled code.");

        // Test a rejected stale reviewed scene before module initialization, and isolated callback faults.
        var prepared = await CSharpSourceCheck.CheckAsync([new("Trial.cs", sourceText)], CancellationToken.None, prepareTrial: true);
        if (prepared.TrialAssembly is not { } assembly || prepared.Behaviours is not { Complete: true })
            throw new Exception("Trial preparation did not retain the checked artifact.");
        File.Delete(markerPath);
        var oldRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.TrialBehaviour", assembly);
        await _projectService.SaveSceneAsync(project, selection.Scene with { Name = "Externally changed" });
        var rejected = await CSharpBehaviourTrial.RunAsync(oldRequest, assembly, CancellationToken.None);
        if (rejected.Status != CSharpTrialStatus.Rejected || File.Exists(markerPath))
            throw new Exception("Stale scene approval executed code: " + rejected.Status);
        File.WriteAllBytes(selection.Scene.SceneFilePath, savedScene);
        var faultRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.FaultProbe", assembly);
        var fault = await CSharpBehaviourTrial.RunAsync(faultRequest, assembly, CancellationToken.None);
        if (fault.Status != CSharpTrialStatus.Faulted || fault.Diagnostics?.Any(d => d.Contains("trial callback fixture")) != true)
            throw new Exception("Worker failed to isolate an actual callback fault: " + CSharpTrialWindow.Format(fault));
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel(); File.Delete(markerPath);
        var cancelResult = await CSharpBehaviourTrial.RunAsync(oldRequest, assembly, cancelled.Token);
        if (cancelResult.Status != CSharpTrialStatus.Cancelled || File.Exists(markerPath))
            throw new Exception("Cancelled worker ran code.");
        var tampered = assembly.ToArray(); tampered[0] ^= 1;
        if ((await CSharpBehaviourTrial.RunAsync(oldRequest, tampered, CancellationToken.None)).Status != CSharpTrialStatus.Rejected ||
            File.Exists(markerPath))
            throw new Exception("A modified exact trial artifact was accepted.");
        var slowRequest = CSharpBehaviourTrial.CreateRequest(selection, target.Id, "Game.SlowProbe", assembly);
        using var activeCancel = new CancellationTokenSource();
        var slowTrial = CSharpBehaviourTrial.RunAsync(slowRequest, assembly, activeCancel.Token);
        try
        {
            bool SlowMarkerWritten()
            {
                try { return int.TryParse(File.ReadAllText(markerPath), out int pid) && pid != Environment.ProcessId; }
                catch (IOException) { return false; }
            }
            await Until(SlowMarkerWritten, "Slow trial did not begin execution.");
            activeCancel.Cancel();
            if ((await slowTrial.WaitAsync(TimeSpan.FromSeconds(5))).Status != CSharpTrialStatus.Cancelled)
                throw new Exception("Active worker cancellation failed.");
            if (!int.TryParse(File.ReadAllText(markerPath), out int workerId) || workerId == Environment.ProcessId)
                throw new Exception("Active cancellation marker did not identify a separate child.");
            try
            {
                using var worker = System.Diagnostics.Process.GetProcessById(workerId);
                if (!worker.HasExited) throw new Exception("Cancelled worker is still running.");
            }
            catch (ArgumentException) { }
        }
        finally { activeCancel.Cancel(); await slowTrial; }
        Console.WriteLine("C# explicit trial: consent, actual child/native 60 ticks, graph-to-C# shared state, callback isolation, stale scene, digest rejection, active cancellation PASS");
    }
}
