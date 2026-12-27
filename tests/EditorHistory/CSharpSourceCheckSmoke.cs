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
            if (noCandidates.Status != CSharpCheckStatus.Success || noCandidates.Behaviours is not { Complete: true, Names.Length: 0 })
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
    }
}
