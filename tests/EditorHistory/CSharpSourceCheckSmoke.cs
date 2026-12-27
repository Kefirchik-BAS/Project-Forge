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

        string marker = Path.Combine(root.FullName, "compiler-must-not-run.marker");
        var project = await _projectService.CreateAsync(root.FullName, "CSharp Check");
        string directory = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!, "Scripts")).FullName;
        string valid = "using ProjectForge.GameSdk;\nnamespace Game;\npublic sealed class CheckedBehaviour : GameBehaviour { protected override void OnStart() { Helper.Run(); } }";
        string helper = "using System.Runtime.CompilerServices;\nnamespace Game;\npublic static class Helper { public static void Run() {} " +
            "[ModuleInitializer] public static void Init() { System.IO.File.WriteAllText(" + System.Text.Json.JsonSerializer.Serialize(marker) + ", \"unexpected\"); } }";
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
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Compiler executed code or wrote a project artifact.");
            // The currently edited file and a staged background buffer are checked without saving either.
            files.SelectedItem = "Helper.cs"; Click(open);
            source.Text = "namespace Game; public static class Helper { public static void Run() { int x = ; } }";
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("Helper.cs") != true || diagnostics.Text.Contains("CS") != true ||
                File.ReadAllText(mainFile) != valid || File.ReadAllText(helperFile) != helper)
                throw new Exception("Compiler ignored the background draft or changed saved source.");
            files.SelectedItem = "Helper.cs"; Click(open);
            source.Text = helper;
            files.SelectedItem = "CheckedBehaviour.cs"; Click(open);
            source.Text = valid + "\n#error editor_check_fixture";
            await Until(() => diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true, "Prior compiler result did not become historical after editing.");
            await Check(EditorLocalization.Get("CodeCheckError"));
            if (diagnostics.Text?.Contains("editor_check_fixture") != true || File.ReadAllText(mainFile) != valid)
                throw new Exception("Compiler ignored the active unsaved buffer.");
            source.Text = valid;
            await Check(EditorLocalization.Get("CodeCheckPass"));
            await Task.Delay(150);
            if (diagnostics.Text?.Contains(EditorLocalization.Get("CodeCheckStale")) == true)
                throw new Exception("Fresh compiler result falsely reports a stale snapshot.");
            if (File.Exists(marker) || Directory.GetFiles(directory).Length != 2)
                throw new Exception("Successful recheck executed source or created output in the project.");
            CaptureTestWindow(window, "csharp-source-check");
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
