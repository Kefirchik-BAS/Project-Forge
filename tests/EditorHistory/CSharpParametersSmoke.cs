using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameSdk;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed class ParameterProbe : GameBehaviour
    {
        internal int Initial;
        protected override void OnCreate() => Initial = TryReadIntParameter("Speed", out int value) ? value : int.MinValue;
        internal bool Read(string name, out int value) => TryReadIntParameter(name, out value);
    }

    /// <summary>Exercise the actual authored parameter dialog, saved v2 round trip, and independent real SDK bindings.</summary>
    private async Task VerifyCSharpParametersAsync(DirectoryInfo root)
    {
        static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window, string name) where T : Control =>
            window.GetVisualDescendants().OfType<T>().Single(x => x.Name == name);
        async Task<CSharpParametersWindow> Open()
        {
            Click(EditCSharpParameters);
            for (int i = 0; i < 100; i++)
            {
                if (OwnedWindows.OfType<CSharpParametersWindow>().SingleOrDefault(w => w.IsVisible) is { } window) return window;
                await Task.Delay(20);
            }
            throw new Exception("C# parameters dialog did not open.");
        }
        async Task CloseWait()
        {
            for (int i = 0; i < 100 && _bindingBusy; i++) await Task.Delay(20);
            if (_bindingBusy) throw new Exception("C# parameters dialog did not finish.");
        }
        var project = await _projectService.CreateAsync(root.FullName, "CSharp per-object parameters");
        var scene = await _projectService.LoadMainSceneAsync(project);
        var first = SceneCSharpBehaviour.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="A", Enabled=true },
            new ForgeTransform2D(0,0,0,1,1)), new("Game.Actor"));
        var second = first with { Id = Guid.NewGuid(), Name = "B" };
        await _projectService.SaveSceneAsync(project, scene with { Entities = [first, second] });
        project = await _projectService.OpenAsync(project.ProjectFilePath);
        await ShowProjectAsync(project);
        RefreshHierarchy(first.Id);
        if (!EditCSharpParameters.IsEnabled) throw new Exception("Bound object did not expose parameter editing.");
        var window = await Open();
        var input = Find<TextBox>(window,"BoundParameterValues");
        var apply = Find<Button>(window,"BoundParametersApply");
        input.Text = "Speed=2\nSpeed=3"; await Task.Delay(40);
        if (apply.IsEnabled) throw new Exception("Duplicate parameters accepted.");
        input.Text = "Speed=2147483648"; await Task.Delay(40);
        if (apply.IsEnabled) throw new Exception("Overflow parameter accepted.");
        input.Text = "Speed=37\n_Offset=-4"; await Task.Delay(40);
        if (!apply.IsEnabled) throw new Exception("Valid parameters rejected.");
        CaptureTestWindow(window, "csharp-object-parameters");
        Click(apply); await CloseWait();
        if (!HasChanges || !CSharpBindingParameters.Text!.Contains("Speed=37") ||
            SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters?["Speed"] != 37)
            throw new Exception("Parameter draft failed.");
        MoveHistory(false);
        if (HasChanges || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters is not null)
            throw new Exception("Parameter undo failed.");
        MoveHistory(true);
        if (!HasChanges || !CSharpBindingParameters.Text!.Contains("Speed=37")) throw new Exception("Parameter redo failed.");
        window = await Open();
        Find<TextBox>(window, "BoundParameterValues").Text = "Speed=99";
        Click(Find<Button>(window, "BoundParametersCancel")); await CloseWait();
        if (!CSharpBindingParameters.Text!.Contains("Speed=37")) throw new Exception("Cancel changed parameters.");
        RefreshHierarchy(second.Id);
        window = await Open();
        Find<TextBox>(window,"BoundParameterValues").Text = "Speed=-12"; await Task.Delay(40);
        Click(Find<Button>(window,"BoundParametersApply")); await CloseWait();
        if (!await SaveCurrentAsync() || HasChanges || !CSharpBindingState.Text!.Contains(EditorLocalization.Get("BoundInspectorSaved")))
            throw new Exception("Parameters were not saved or value-equivalence failed.");
        var saved = await _projectService.LoadMainSceneAsync(project);
        var a = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == first.Id))!.Value;
        var b = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == second.Id))!.Value;
        if (a.ClassName != b.ClassName || a.Parameters?["Speed"] != 37 || b.Parameters?["Speed"] != -12)
            throw new Exception("Separate instances lost their authored parameters.");
        using (var runtime = new EngineRuntimeService(Path.GetDirectoryName(project.ProjectFilePath)!, saved.Entities))
        {
            var x = new ParameterProbe(); var y = new ParameterProbe();
            var mutable = a.Parameters!.ToDictionary(p => p.Key, p => p.Value);
            runtime.AttachTrustedBehaviour(first.Id, x, authoringParameters: mutable);
            runtime.AttachTrustedBehaviour(second.Id, y, authoringParameters: b.Parameters);
            mutable["Speed"] = 432;
            if (x.Initial != 37 || y.Initial != -12 || !x.Read("Speed", out int value) || value != 37 ||
                x.Read("speed", out _) || y.Read("_Offset", out _) || Task.Run(() => x.Read("Speed", out _)).Result)
                throw new Exception("SDK parameter isolation, case, owner thread or defensive copy failed.");
        }
        // Reject malformed v2 data even if it reached the runtime through an in-memory object.
        var component = first.Components.Single(c => c.TypeId == SceneCSharpBehaviour.TypeId);
        using var malformed = JsonDocument.Parse("""{"Speed":1,"Speed":2}""");
        var invalid = first with { Components = [component with { SchemaVersion=2,
            Data = new() { ["class_name"]="Game.Actor", ["parameters"]=malformed.RootElement.Clone() } }] };
        bool refused = false;
        try { _ = SceneCSharpBehaviour.Read(invalid); } catch (InvalidDataException) { refused = true; }
        if (!refused) throw new Exception("Duplicate JSON member accepted.");
        Console.WriteLine("C# per-object parameters: actual inspector, undo/redo/cancel, saved v2, duplicate rejection and separate native SDK identities PASS.");
    }
}
