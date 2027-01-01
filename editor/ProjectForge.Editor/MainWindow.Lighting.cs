using Avalonia;
using System.Globalization;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Displays the scene ambient and selected source independently; no changes occur on selection.</summary>
    private void RefreshLighting(ForgeSceneEntity? entity)
    {
        var value = entity is null ? null : SceneLighting2D.Read(entity);
        var light = value ?? PointLight2D.Default;
        AmbientLightInput.Text = SceneLighting2D.Ambient(_currentScene).ToString(CultureInfo.InvariantCulture);
        AmbientLightInput.IsEnabled = ApplyAmbientLight.IsEnabled = _currentScene is not null;
        LightRadiusInput.Text = light.Radius.ToString(CultureInfo.InvariantCulture);
        LightIntensityInput.Text = light.Intensity.ToString(CultureInfo.InvariantCulture);
        LightColorInput.Text = light.Rgb.ToString("X6", CultureInfo.InvariantCulture);
        LightTintInput.Text = light.Tint.ToString(CultureInfo.InvariantCulture);
        LightConeInput.Text = light.ConeDegrees.ToString(CultureInfo.InvariantCulture);
        LightQualityInput.SelectedIndex=light.Quality;
        LightRadiusInput.IsEnabled = LightQualityInput.IsEnabled = LightIntensityInput.IsEnabled = LightColorInput.IsEnabled =
            LightTintInput.IsEnabled = LightConeInput.IsEnabled = ApplyPointLight.IsEnabled = entity is not null;
        ReadyPointLightButton.IsEnabled=entity is not null&&_groupSelection.Length<=1&&!ProtectedSelection();
        RemovePointLight.IsEnabled = value.HasValue;
        LightStatus.Text = value.HasValue ? EditorLocalization.Get("LightConfigured") : EditorLocalization.Get("LightNone");
        RefreshShadowBox(entity);
        RefreshSpriteLightFit(entity);
    }

    /// <summary>Applies an ambient-only scene change as one undoable operation.</summary>
    private void OnAmbientLightClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving) return;
        if (!int.TryParse(AmbientLightInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int ambient) ||
            ambient is < 0 or > 100) { SetStatus(EditorLocalization.Get("LightInvalid")); return; }
        if (ambient == SceneLighting2D.Ambient(scene)) return;
        RememberScene();
        _currentScene = SceneLighting2D.WriteAmbient(scene, ambient);
        RefreshLighting(scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId));
        SetStatus(EditorLocalization.Get("LightUpdated"));
    }

    /// <summary>Choose a ready effect for the exact object, then use the normal validated one-Undo inspector apply.</summary>
    private async void OnPointLightPresetClick(object? sender,RoutedEventArgs e)
    {
        if(_currentScene is not {} scene||_dragEntityId.HasValue||_switching||_confirming||_saving||
            _groupSelection.Length>1||ProtectedSelection()||scene.Entities.FirstOrDefault(e=>e.Id==_selectedEntityId) is not {} entity)return;
        var pose=ForgeSceneTransform2D.Read(entity);
        var dialog=new PointLightPresetWindow(SceneLighting2D.Ambient(scene),pose.RotationDegrees,SceneLighting2D.Read(entity));
        var selected=await dialog.ShowDialog<PointLight2D?>(this);
        if(selected is not {} light||!ReferenceEquals(_currentScene,scene)||_selectedEntityId!=entity.Id||
            _dragEntityId.HasValue||_switching||_confirming||_saving||_groupSelection.Length>1||ProtectedSelection())return;
        LightRadiusInput.Text=light.Radius.ToString(CultureInfo.InvariantCulture);
        LightIntensityInput.Text=light.Intensity.ToString(CultureInfo.InvariantCulture);
        LightColorInput.Text=light.Rgb.ToString("X6",CultureInfo.InvariantCulture);
        LightTintInput.Text=light.Tint.ToString(CultureInfo.InvariantCulture);
        LightConeInput.Text=light.ConeDegrees.ToString(CultureInfo.InvariantCulture);
        LightQualityInput.SelectedIndex=SceneLighting2D.Read(entity)?.Quality??light.Quality;
        OnPointLightClick(ApplyPointLight,new RoutedEventArgs());
    }

    /// <summary>Validates an independent light component, protecting groups, fixed objects and scene budget.</summary>
    private void OnPointLightClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            _groupSelection.Length > 1 || ProtectedSelection()) return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (entity is null) return;
        PointLight2D? next = null;
        if (sender != RemovePointLight)
        {
            if (!int.TryParse(LightRadiusInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int radius) ||
                !int.TryParse(LightIntensityInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int intensity) ||
                !int.TryParse(LightTintInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int tint) ||
                !int.TryParse(LightConeInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int cone) ||
                !int.TryParse(LightColorInput.Text?.Trim().TrimStart('#'), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int rgb) ||
                !(next = new PointLight2D(radius, intensity, rgb, tint, cone, LightQualityInput.SelectedIndex)).Value.IsValid)
            { SetStatus(EditorLocalization.Get("LightInvalid")); return; }
        }
        if (SceneLighting2D.Read(entity) == next) return;
        var updated = scene.Entities.Select(e => e.Id == entity.Id ? SceneLighting2D.Write(e, next) : e).ToArray();
        try { SceneLighting2D.Validate(updated); }
        catch (InvalidDataException error) { SetStatus(error.Message); return; }
        RememberScene();
        _currentScene = scene with { Entities = updated };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("LightUpdated"));
    }

    /// <summary>Draws the selected source's world-space radius or live authored cone as a noninteractive editor-only guide.</summary>
    private void DrawLightGuide(ForgeSceneEntity? entity)
    {
        if (entity is null || SceneLighting2D.Read(entity) is not { } light || _hiddenObjects.Contains(entity.Id)) return;
        var pose = ForgeSceneTransform2D.Read(entity);
        double diameter = light.Radius * 2 * _cameraZoom;
        var color = Color.FromRgb((byte)(light.Rgb >> 16), (byte)(light.Rgb >> 8), (byte)light.Rgb);
        if (light.ConeDegrees < 360)
        {
            var center = new Point(SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + pose.PositionX * _cameraZoom,
                SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + pose.PositionY * _cameraZoom);
            var brush = new SolidColorBrush(color);
            double radius = diameter / 2, start = pose.RotationDegrees - light.ConeDegrees / 2.0;
            Point Edge(double angle) => new(center.X + radius * Math.Cos(angle * Math.PI / 180),
                center.Y + radius * Math.Sin(angle * Math.PI / 180));
            void Segment(Point a, Point b) => SceneCanvas.Children.Add(new Line
            {
                Name = "LightConeGuide", StartPoint = a, EndPoint = b, Stroke = brush, StrokeThickness = 1.5,
                StrokeDashArray = new Avalonia.Collections.AvaloniaList<double>(5, 3), IsHitTestVisible = false, Opacity = .8
            });
            Point last = Edge(start); Segment(center, last);
            int segments = 24 * (light.Quality + 1);
            for (int i = 1; i <= segments; i++)
            {
                Point next = Edge(start + light.ConeDegrees * i / (double)segments);
                Segment(last, next); last = next;
            }
            Segment(last, center);
            return;
        }
        var ring = new Ellipse
        {
            Width = diameter, Height = diameter, Stroke = new SolidColorBrush(color), StrokeThickness = 1.5,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double>(5, 3), IsHitTestVisible = false,
            Opacity = .8
        };
        Canvas.SetLeft(ring, SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + pose.PositionX * _cameraZoom - diameter / 2);
        Canvas.SetTop(ring, SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + pose.PositionY * _cameraZoom - diameter / 2);
        SceneCanvas.Children.Add(ring);
    }
}
