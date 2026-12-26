using Avalonia;
using Avalonia.Controls;
using Ellipse = Avalonia.Controls.Shapes.Ellipse;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.VisualTree;
using System.Text.Json;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Deterministic mask, actual authoring, validation, history, prefab and live world light overlay.</summary>
    private async Task<Guid> VerifyLightingAuthoringAsync(ForgeProjectManifest project)
    {
        var mask = new LightMap2D();
        var view = new Rect(-320, -200, 640, 400);
        var white = new PointLight2D(120, 100, 0xFFFFFF, 0);
        if (mask.Get(view, 100, []) is not null) throw new Exception("Legacy scene had a lighting overlay");
        byte[] dark = mask.Get(view, 35, [])!;
        if (dark.Length != LightMap2D.Width * LightMap2D.Height * 4 || dark[3] is < 165 or > 167 ||
            dark[0] != 0 || !ReferenceEquals(dark, mask.Get(view, 35, []))) throw new Exception("Ambient intensity/cache");
        var sources = new LightSource2D[] { new(0, 0, white) };
        byte[] lit = mask.Get(view, 35, sources)!;
        int center = (LightMap2D.Height / 2 * LightMap2D.Width + LightMap2D.Width / 2) * 4;
        if (lit[center + 3] > 4 || lit[3] != dark[3] ||
            !ReferenceEquals(lit, mask.Get(view, 35, sources.ToArray())))
            throw new Exception("Smooth light falloff or stable cache");
        byte[] warm = mask.Get(view, 35, [new(0, 0, white with { Rgb = 0xFF8020, Tint = 60 })])!;
        if (warm[center] <= warm[center + 1] || warm[center + 1] <= warm[center + 2] ||
            warm[center + 3] is < 70 or > 83 || ReferenceEquals(warm, lit))
            throw new Exception("Colored light tint");
        if (mask.Get(view, 100, [new(0, 0, white)]) is not null) throw new Exception("Untinted full ambient should skip render pass");

        var baseline = _currentScene!;
        var source = ForgeSceneTransform2D.Write(CreateSceneEntity("Тёплый фонарь"), new ForgeTransform2D(0, -60, 0, 1, 1));
        var settings = new PointLight2D(200, 100, 0xFFB05A, 25);
        RememberScene();
        _currentScene = baseline with { Entities = baseline.Entities.Append(source).ToArray() };
        RefreshHierarchy(source.Id);
        ForgeSceneEntity Current() => _currentScene!.Entities.Single(e => e.Id == source.Id);
        if (!ApplyAmbientLight.IsEnabled || !ApplyPointLight.IsEnabled || RemovePointLight.IsEnabled)
            throw new Exception("Initial light inspector");
        var initial = _currentScene;
        AmbientLightInput.Text = "101";
        OnAmbientLightClick(ApplyAmbientLight, new RoutedEventArgs());
        if (!ReferenceEquals(initial, _currentScene)) throw new Exception("Invalid ambient value accepted");
        AmbientLightInput.Text = "35";
        OnAmbientLightClick(ApplyAmbientLight, new RoutedEventArgs());
        var ambient = _currentScene!;
        if (SceneLighting2D.Ambient(ambient) != 35) throw new Exception("Ambient inspector setting");
        MoveHistory(false);
        if (SceneLighting2D.Ambient(_currentScene) != 100 || AmbientLightInput.Text != "100") throw new Exception("Ambient undo");
        MoveHistory(true);
        if (!ReferenceEquals(ambient, _currentScene) || AmbientLightInput.Text != "35") throw new Exception("Ambient redo");
        LightRadiusInput.Text = "15";
        OnPointLightClick(ApplyPointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Invalid light radius accepted");
        LightRadiusInput.Text = "200"; LightIntensityInput.Text = "100"; LightColorInput.Text = "#FFB05A"; LightTintInput.Text = "25";
        OnPointLightClick(ApplyPointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()) != settings || !RemovePointLight.IsEnabled ||
            !SceneCanvas.Children.OfType<Ellipse>().Any(e => Math.Abs(e.Width - 400 * _cameraZoom) < .001))
            throw new Exception("Light inspector authoring or visible radius");
        MoveHistory(false);
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Point light undo");
        MoveHistory(true);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Point light redo");
        _fixedObjects.Add(source.Id);
        OnPointLightClick(RemovePointLight, new RoutedEventArgs());
        _fixedObjects.Remove(source.Id);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Protected light removed");
        OnPointLightClick(RemovePointLight, new RoutedEventArgs());
        if (SceneLighting2D.Read(Current()).HasValue) throw new Exception("Light removal");
        MoveHistory(false);
        if (SceneLighting2D.Read(Current()) != settings) throw new Exception("Light removal undo");
        var reloaded = JsonSerializer.Deserialize<ForgeSceneEntity>(JsonSerializer.SerializeToUtf8Bytes(Current()))!;
        var prefab = await _projectService.CreatePrefabAsync(project, "PointLightPrefab", Current());
        var instance = await _projectService.InstantiatePrefabAsync(project, prefab);
        if (SceneLighting2D.Read(reloaded) != settings || SceneLighting2D.Read(instance) != settings || instance.Id == source.Id)
            throw new Exception("Light component serialization or prefab");
        try { SceneLighting2D.Write(Current(), settings with { Radius = 2001 }); throw new Exception("Invalid light write accepted"); }
        catch (InvalidDataException) { }
        try { SceneLighting2D.Ambient(_currentScene! with { Settings = new(_currentScene!.Settings) { [SceneLighting2D.AmbientKey] = "35" } }); throw new Exception("Text ambient accepted"); }
        catch (InvalidDataException) { }
        try { SceneLighting2D.Validate(Enumerable.Range(0, 17).Select(_ => Current() with { Id = Guid.NewGuid() })); throw new Exception("Too many lights accepted"); }
        catch (InvalidDataException) { }
        var invalid = Current() with { Components = Current().Components.Select(c => c.TypeId == SceneLighting2D.TypeId
            ? c with { Data = new(c.Data) { ["radius"] = "200" } } : c).ToArray() };
        try { SceneLighting2D.Read(invalid); throw new Exception("Text radius accepted"); } catch (InvalidDataException) { }

        string directory = Path.GetDirectoryName(project.ProjectFilePath)!;
        using var world = EngineRuntimeService.StartScene(directory,
            [Current(), instance with { Enabled = false }], Current(), 180, "WASD", ambientLight: 35);
        world.SetPaused(true);
        var preview = new RuntimePreviewWindow(directory, world, new SceneCamera(source.Id, 1));
        preview.Show();
        try
        {
            await Task.Delay(130);
            preview.SetPlaybackState(true);
            world.SetPreviewFocus(true);
            var snapshot = world.CaptureSnapshot();
            if (world.CaptureLights(snapshot) is not [{ X: 0, Y: -60 }] || world.ShouldDrawRuntimeSprite(snapshot.Single()))
                throw new Exception("Light-only source marker or disabled source");
            preview.Render(snapshot);
            await Task.Delay(40);
            var image = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
            if (image.IsHitTestVisible || image.Source is not WriteableBitmap bitmap ||
                bitmap.PixelSize != new PixelSize(LightMap2D.Width, LightMap2D.Height))
                throw new Exception("Real Avalonia lighting overlay missing");
            world.SetMovementKey(3, true);
            for (int tick = 0; tick < 10; tick++) world.Step();
            world.SetMovementKey(3, false);
            var moved = world.CaptureSnapshot();
            if (world.CaptureLights(moved).Single().X < 25) throw new Exception("Point light did not follow live ECS pose");
            preview.Render(moved);
            await Task.Delay(40);
            var movedImage = preview.GetVisualDescendants().OfType<Image>().Single(i => Equals(i.Tag, "forge.light-overlay"));
            if (!ReferenceEquals(image, movedImage) || !ReferenceEquals(bitmap, movedImage.Source))
                throw new Exception("Light visual or bitmap was recreated per frame");
            CaptureTestWindow(preview, "light-mask-preview");
        }
        finally { preview.Close(); }
        Console.WriteLine("2D lighting: ambient/radial RGBA mask, color, cache, real inspector, history, prefab, strict limits, live ECS source and Avalonia pass PASS");
        return source.Id;
    }
}
