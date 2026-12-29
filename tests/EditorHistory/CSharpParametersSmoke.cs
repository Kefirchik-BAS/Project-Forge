using Avalonia;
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
        await VerifyGroupCSharpParametersAsync(root);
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
        static Grid[] Rows(Window window) => Find<StackPanel>(window, "BoundParameterRows").Children.OfType<Grid>().ToArray();
        static (TextBox Key, TextBox Value, Button Remove) Cells(Grid row)
        {
            var fields = row.Children.OfType<TextBox>().ToArray();
            return (fields[0], fields[1], row.Children.OfType<Button>().Single());
        }
        static void Set(Grid row, string name, string value)
        {
            var cells = Cells(row); cells.Key.Text = name; cells.Value.Text = value;
        }
        static Grid Add(Window window)
        {
            Click(Find<Button>(window, "BoundParameterAdd"));
            return Rows(window).Last();
        }
        async Task AssertValid(Window window, bool valid, string error)
        {
            await Task.Delay(40);
            if (Find<Button>(window, "BoundParametersApply").IsEnabled != valid) throw new Exception(error);
        }

        EditorLocalization.Apply("ru");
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
        var apply = Find<Button>(window, "BoundParametersApply");
        var clear = Find<Button>(window, "BoundParametersClear");
        var add = Find<Button>(window, "BoundParameterAdd");
        if (Rows(window).Length != 0 || !Find<TextBlock>(window, "BoundParameterEmpty").IsVisible || apply.IsEnabled || clear.IsEnabled)
            throw new Exception("Empty v1 was not shown as an unchanged editable table.");
        var row = Add(window);
        await AssertValid(window, false, "Blank name accepted.");
        Set(row, "Speed", "2");
        await AssertValid(window, true, "Valid parameter rejected.");
        var duplicate = Add(window);
        Set(duplicate, "Speed", "3");
        await AssertValid(window, false, "Duplicate parameters accepted.");
        if (!Find<TextBlock>(window, "BoundParameterStatus").Text!.Contains(EditorLocalization.Get("BoundParametersDuplicate")))
            throw new Exception("Duplicate did not explain the error.");
        CaptureTestWindow(window, "csharp-object-parameters-invalid");
        Click(apply);
        if (!window.IsVisible) throw new Exception("Programmatic Apply accepted an invalid draft.");
        Set(duplicate, "speed", "3");
        await AssertValid(window, true, "Case-sensitive distinct names rejected.");
        foreach (string invalidName in new[] { "1Speed", "Имя", "Bad-Name", new string('A', 49), "" })
        {
            Set(duplicate, invalidName, "3");
            await AssertValid(window, false, "Invalid name accepted.");
        }
        foreach (string invalidValue in new[] { "2147483648", "-2147483649", "1.5", "1e2", "1+2", "" })
        {
            Set(duplicate, "_Offset", invalidValue);
            await AssertValid(window, false, "Invalid or overflow Int32 accepted.");
        }
        Set(row, "Speed", "-2147483648");
        Set(duplicate, "_Offset", "+2147483647");
        await AssertValid(window, true, "Int32 endpoint rejected.");
        while (Rows(window).Length < SceneCSharpBehaviour.MaximumParameters)
        {
            int index = Rows(window).Length;
            Set(Add(window), "P" + index, index.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        await AssertValid(window, true, "Maximum distinct rows rejected.");
        if (add.IsEnabled || Find<TextBlock>(window, "BoundParameterCount").Text != "16 / 16")
            throw new Exception("Parameter row limit did not disable Add.");
        Click(add);
        if (Rows(window).Length != SceneCSharpBehaviour.MaximumParameters)
            throw new Exception("Programmatic Add exceeded the row limit.");
        Click(Cells(Rows(window).Last()).Remove);
        if (!add.IsEnabled || Rows(window).Length != SceneCSharpBehaviour.MaximumParameters - 1)
            throw new Exception("Remove did not release a row.");
        Click(clear);
        await AssertValid(window, false, "Clearing an originally empty table produced a change.");
        if (Rows(window).Length != 0 || clear.IsEnabled || !Find<TextBlock>(window, "BoundParameterEmpty").IsVisible)
            throw new Exception("Clear did not restore the empty draft.");
        Set(Add(window), "Speed", "37");
        Set(Add(window), "_Offset", "-4");
        await AssertValid(window, true, "Valid final parameter table rejected.");
        CaptureTestWindow(window, "csharp-object-parameters");
        window.Width = window.MinWidth; window.Height = window.MinHeight;
        await Task.Delay(80);
        if (apply.TranslatePoint(default, window) is not { } position || position.Y < 0 ||
            position.Y + apply.Bounds.Height > window.Bounds.Height + .5 || Find<ScrollViewer>(window, "BoundParameterScroll").Viewport.Height < 40)
            throw new Exception("Compact parameter table clipped the apply action or the rows.");
        CaptureTestWindow(window, "csharp-object-parameters-small");
        Click(apply); await CloseWait();
        if (!HasChanges || !CSharpBindingParameters.Text!.Contains("Speed=37") ||
            SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters?["Speed"] != 37)
            throw new Exception("Parameter draft failed.");
        MoveHistory(false);
        if (HasChanges || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters is not null)
            throw new Exception("Parameter undo failed.");
        MoveHistory(true);
        if (!HasChanges || !CSharpBindingParameters.Text!.Contains("Speed=37")) throw new Exception("Parameter redo failed.");

        var originalDraft = _currentScene;
        window = await Open();
        await AssertValid(window, false, "Opening an unchanged table enabled Apply.");
        Click(Find<Button>(window, "BoundParametersApply"));
        if (!window.IsVisible || !ReferenceEquals(originalDraft, _currentScene)) throw new Exception("No-op applied a scene change.");
        Set(Rows(window).Single(r => Cells(r).Key.Text == "_Offset"), "_Offset", "99");
        Click(Find<Button>(window, "BoundParametersCancel")); await CloseWait();
        if (!ReferenceEquals(originalDraft, _currentScene) || !CSharpBindingParameters.Text!.Contains("Speed=37"))
            throw new Exception("Cancel changed parameters or scene identity.");

        // Both the initial editor route and a stale modal completion respect a newly locked target.
        _fixedObjects.Add(first.Id); RefreshHierarchy(first.Id);
        try
        {
            Click(EditCSharpParameters); await Task.Delay(40);
            if (EditCSharpParameters.IsEnabled || OwnedWindows.OfType<CSharpParametersWindow>().Any(w => w.IsVisible))
                throw new Exception("Locked binding opened its parameter editor.");
        }
        finally { _fixedObjects.Remove(first.Id); RefreshHierarchy(first.Id); }
        window = await Open();
        Set(Rows(window).Single(r => Cells(r).Key.Text == "_Offset"), "_Offset", "77");
        await AssertValid(window, true, "Changed table was not valid.");
        _fixedObjects.Add(first.Id);
        try { Click(Find<Button>(window, "BoundParametersApply")); await CloseWait(); }
        finally { _fixedObjects.Remove(first.Id); RefreshHierarchy(first.Id); }
        if (!ReferenceEquals(originalDraft, _currentScene)) throw new Exception("Locked modal completion changed the scene.");

        RefreshHierarchy(second.Id);
        window = await Open();
        Set(Add(window), "Speed", "-12");
        await AssertValid(window, true, "Second instance parameter rejected.");
        Click(Find<Button>(window, "BoundParametersApply")); await CloseWait();
        if (!await SaveCurrentAsync() || HasChanges || !CSharpBindingState.Text!.Contains(EditorLocalization.Get("BoundInspectorSaved")))
            throw new Exception("Parameters were not saved or value-equivalence failed.");
        var saved = await _projectService.LoadMainSceneAsync(project);
        var a = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == first.Id))!.Value;
        var b = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == second.Id))!.Value;
        if (a.ClassName != b.ClassName || a.Parameters?["Speed"] != 37 || b.Parameters?["Speed"] != -12 ||
            saved.Entities.Single(e => e.Id == first.Id).Components.Single(c => c.TypeId == SceneCSharpBehaviour.TypeId).SchemaVersion != 2)
            throw new Exception("Separate instances lost their authored parameters or v2 storage.");

        RefreshHierarchy(first.Id);
        window = await Open();
        Click(Find<Button>(window, "BoundParametersClear"));
        await AssertValid(window, true, "Clearing a nonempty table did not enable Apply.");
        Click(Find<Button>(window, "BoundParametersApply")); await CloseWait();
        if (!HasChanges || !await SaveCurrentAsync()) throw new Exception("Clear changed nothing or failed to save.");
        var cleared = await _projectService.LoadMainSceneAsync(project);
        var clearedEntity = cleared.Entities.Single(e => e.Id == first.Id);
        if (SceneCSharpBehaviour.Read(clearedEntity) is not { ClassName: "Game.Actor", Parameters: null } ||
            clearedEntity.Components.Single(c => c.TypeId == SceneCSharpBehaviour.TypeId).SchemaVersion != 1)
            throw new Exception("Clear did not round-trip the original v1 class-only binding.");
        MoveHistory(false);
        if (!HasChanges || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters?["Speed"] != 37)
            throw new Exception("Undo of saved clear did not restore v2.");
        MoveHistory(true);
        if (HasChanges || SceneCSharpBehaviour.Read(_currentScene!.Entities.Single(e => e.Id == first.Id))?.Parameters is not null)
            throw new Exception("Redo of saved clear did not restore v1.");
        MoveHistory(false);
        if (!await SaveCurrentAsync() || HasChanges) throw new Exception("Restored v2 could not be saved.");
        saved = await _projectService.LoadMainSceneAsync(project);
        a = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == first.Id))!.Value;
        b = SceneCSharpBehaviour.Read(saved.Entities.Single(e => e.Id == second.Id))!.Value;

        EditorLocalization.Apply("en"); RefreshHierarchy(first.Id);
        window = await Open();
        try
        {
            if (Find<Button>(window, "BoundParameterAdd").Content?.ToString() != "+ Parameter" ||
                Find<Button>(window, "BoundParametersClear").Content?.ToString() != "Clear all" ||
                Rows(window).Length != 2 || !Rows(window).Any(r => Cells(r).Key.Text == "Speed" && Cells(r).Value.Text == "37") ||
                Find<TextBlock>(window, "BoundParameterStatus").Text != "No changes.")
                throw new Exception("English parameter table or restored values were not shown.");
            CaptureTestWindow(window, "csharp-object-parameters-en");
        }
        finally
        {
            Click(Find<Button>(window, "BoundParametersCancel")); await CloseWait();
            EditorLocalization.Apply("ru"); RefreshHierarchy(first.Id);
        }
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
        Console.WriteLine("C# per-object parameter table: live rows, limits, exact Int32 and ordinal names, no-op/cancel/locks, v1/v2 save+undo+redo, RU/EN and separate native SDK identities PASS.");
    }
}
