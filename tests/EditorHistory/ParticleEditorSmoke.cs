using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.Gameplay;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Actual inspector dialog, validation, history, prefab, native fixed ticks, pause and renderer snapshot.</summary>
    private async Task<Guid> VerifyParticleAuthoringAsync(ForgeProjectManifest project)
    {
        var scene = _currentScene!;
        var source = ForgeSceneTransform2D.Write(CreateSceneEntity("Фонтан частиц"), new ForgeTransform2D(0, -50, 0, 1, 1));
        var settings = new ParticleEmitterSettings(60, 90, 60, -90, 0, 0, 8, 0xFFAA00, 2, 0x0011FF, ParticleShape.Circle);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Append(source).ToArray() };
        RefreshHierarchy(source.Id);
        ForgeSceneEntity Current() => _currentScene!.Entities.Single(e => e.Id == source.Id);
        if (!EditParticleEmitter.IsEnabled || RemoveParticleEmitter.IsEnabled) throw new Exception("Initial particle inspector");
        EditParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Task.Delay(80);
        var dialog = OwnedWindows.OfType<ParticleEmitterWindow>().Single();
        try
        {
            TextBox Field(string name) => dialog.GetVisualDescendants().OfType<TextBox>().Single(c => c.Name == name);
            var apply = dialog.GetVisualDescendants().OfType<Button>().Single(c => c.Name == "ParticleApply");
            Field("ParticleRate").Text = "121";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!dialog.IsVisible || SceneParticleEmitter.Read(Current()).HasValue)
                throw new Exception("Invalid particle form applied");
            Field("ParticleRate").Text = "60";
            Field("ParticleLife").Text = "90";
            Field("ParticleSpeed").Text = "60";
            Field("ParticleDirection").Text = "-90";
            Field("ParticleSpread").Text = "0";
            Field("ParticleGravity").Text = "0";
            Field("ParticleSize").Text = "8";
            Field("ParticleColor").Text = "#FFAA00";
            Field("ParticleEndSize").Text = "65";
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (!dialog.IsVisible || SceneParticleEmitter.Read(Current()).HasValue)
                throw new Exception("Invalid end size applied");
            Field("ParticleEndSize").Text = "2";
            Field("ParticleEndColor").Text = "#0011FF";
            var shape = dialog.GetVisualDescendants().OfType<ComboBox>().Single(c => c.Name == "ParticleShapeInput");
            if (shape.SelectedIndex != 0 || shape.Items.Count != 3) throw new Exception("Particle shape picker defaults");
            shape.SelectedIndex = 1;
            await Task.Delay(60); // Let textbox change notifications clear the previous validation message.
            if (dialog.GetVisualDescendants().OfType<TextBlock>().Any(b => b.Text == EditorLocalization.Get("ParticleInvalid")))
                throw new Exception("Corrected particle form retained stale validation message");
            CaptureTestWindow(dialog, "particle-emitter-authoring");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
        }
        finally { if (dialog.IsVisible) dialog.Close(null); }
        if (SceneParticleEmitter.Read(Current()) != settings || !RemoveParticleEmitter.IsEnabled)
            throw new Exception("Actual particle form did not apply");
        MoveHistory(false);
        if (SceneParticleEmitter.Read(Current()).HasValue) throw new Exception("Particle undo");
        MoveHistory(true);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Particle redo");
        _fixedObjects.Add(source.Id);
        RemoveParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        _fixedObjects.Remove(source.Id);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Protected emitter removed");
        RemoveParticleEmitter.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (SceneParticleEmitter.Read(Current()).HasValue) throw new Exception("Remove emitter");
        MoveHistory(false);
        if (SceneParticleEmitter.Read(Current()) != settings) throw new Exception("Emitter removal undo");
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!;
        if (SceneParticleEmitter.Read(reloaded) != settings ||
            reloaded.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 4) throw new Exception("Particle component round trip");
        var prefab = await _projectService.CreatePrefabAsync(project, "ParticlePrefab", Current());
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (SceneParticleEmitter.Read(instance) != settings || instance.Id == source.Id)
            throw new Exception("Particle prefab identity");
        try { SceneParticleEmitter.Write(Current(), settings with { Spread = 361 }); throw new Exception("Invalid spread accepted"); }
        catch (InvalidDataException) { }
        var invalid = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { SchemaVersion = 5 } : c).ToArray() };
        try { SceneParticleEmitter.Read(invalid); throw new Exception("Invalid particle schema accepted"); } catch (InvalidDataException) { }
        var legacyEvolution = settings with { Shape = ParticleShape.Square };
        var oldEvolution = SceneParticleEmitter.Write(Current(), legacyEvolution);
        if (oldEvolution.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 3 || SceneParticleEmitter.Read(oldEvolution) != legacyEvolution)
            throw new Exception("Legacy appearance v3");
        var originalShape = legacyEvolution with { EndSize = 0, EndRgb = -1 };
        var shapeOnlySettings = originalShape with { Shape = ParticleShape.Diamond };
        var shapeOnly = SceneParticleEmitter.Write(Current(), shapeOnlySettings);
        if (shapeOnly.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 4 ||
            SceneParticleEmitter.Read(shapeOnly) != shapeOnlySettings)
            throw new Exception("Shape-only v4 component round trip");
        var wrongShape = shapeOnly with { Components = shapeOnly.Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { Data = new Dictionary<string, object?>(c.Data) { ["shape"] = 3 } } : c).ToArray() };
        try { SceneParticleEmitter.Read(wrongShape); throw new Exception("Invalid v4 shape accepted"); } catch (InvalidDataException) { }
        var old = SceneParticleEmitter.Write(Current(), originalShape);
        if (old.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 1 ||
            SceneParticleEmitter.Read(old) != originalShape)
            throw new Exception("Legacy constant appearance v1");
        var damaged = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { Data = c.Data.Where(pair => pair.Key != "end_size").ToDictionary(pair => pair.Key, pair => pair.Value) } : c).ToArray() };
        try { SceneParticleEmitter.Read(damaged); throw new Exception("Missing v4 endpoint accepted"); } catch (InvalidDataException) { }
        var burstOnly = SceneParticleEmitter.Write(Current(), originalShape with { Rate = 0 });
        if (burstOnly.Components.Single(c => c.TypeId == SceneParticleEmitter.TypeId).SchemaVersion != 2 ||
            SceneParticleEmitter.Read(burstOnly)?.Rate != 0)
            throw new Exception("Burst-only v2 emitter round trip");
        var oldZero = burstOnly with { Components = burstOnly.Components.Select(c => c.TypeId == SceneParticleEmitter.TypeId
            ? c with { SchemaVersion = 1 } : c).ToArray() };
        try { SceneParticleEmitter.Read(oldZero); throw new Exception("v1 zero rate accepted"); } catch (InvalidDataException) { }
        try
        {
            SceneParticleEmitter.ValidateScene(Enumerable.Range(0, ParticleSimulation.EmitterLimit + 1)
                .Select(_ => Current() with { Id = Guid.NewGuid() }));
            throw new Exception("Excessive particle emitters accepted");
        }
        catch (InvalidDataException) { }

        var directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using (var world = EngineRuntimeService.StartScene(directory, [Current()], null, 100, "WASD"))
        {
            if (world.ParticleCount != 0 || world.ShouldDrawRuntimeSprite(world.CaptureSnapshot().Single()))
                throw new Exception("Emitter should not spawn before tick or show placeholder");
            world.Update(1.0 / 60);
            var first = world.CaptureParticles().Single();
            if (first.Emitter != source.Id || first.X != 0 || first.Y != -50 || first.Size != 8 || first.Rgba != 0xFFAA00FF || first.Shape != ParticleShape.Circle) throw new Exception("Native source pose");
            world.SetPaused(true);
            // The native ABI rejects ordinary frame updates while paused; the preview uses explicit Step.
            try { world.Update(1.0 / 30); throw new Exception("Paused native frame update accepted"); }
            catch (InvalidOperationException) { }
            if (!world.CaptureParticles().SequenceEqual([first])) throw new Exception("Particles advanced while paused");
            world.Step();
            if (world.ParticleCount != 2 || Math.Abs(world.CaptureParticles()[0].Y + 51) > 1e-6)
                throw new Exception("Paused fixed step did not advance particles");
            world.SetPaused(false);
            world.Update(5.0 / 60);
            if (world.ParticleCount != 7) throw new Exception("Catch-up particle fixed steps");
            var aged = world.CaptureParticles()[0];
            if (aged.Rgba == first.Rgba || aged.Rgba >> 8 == first.Rgba >> 8)
                throw new Exception("Live appearance did not evolve");
            var preview = new RuntimePreviewWindow(directory, world, SceneCamera.Default);
            try
            {
                preview.Show();
                await Task.Delay(100);
                preview.Render(world.CaptureSnapshot());
                if (preview.GetVisualDescendants().OfType<ParticleCanvas>().Single().Count != 7)
                    throw new Exception("Actual Avalonia particle layer");
                var unchanged = world.CaptureParticles();
                preview.Render(world.CaptureSnapshot());
                if (!world.CaptureParticles().SequenceEqual(unchanged)) throw new Exception("Rendering advanced effects");
                await Task.Delay(120); // Allow the newly created visual layer to complete layout before capture.
                CaptureTestWindow(preview, "particle-fountain-preview");
            }
            finally { preview.Close(); }
        }
        using (var disabled = EngineRuntimeService.StartScene(directory, [Current() with { Enabled = false }], null, 100, "WASD"))
        {
            disabled.Update(5.0 / 60);
            if (disabled.ParticleCount != 0) throw new Exception("Disabled emitter spawned effects");
        }
        Console.WriteLine("Particle emitter: real RU inspector, strict component, undo/redo, protected selection, prefab, native pose, pause/step, actual Avalonia layer PASS");
        return source.Id;
    }
}
