using System.Globalization;
using Avalonia;
using Avalonia.Controls.Shapes;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private readonly SpriteShadowGuide _spriteShadowGuide = new();
    /// <summary>Shows the authored shadow box without modifying a light or a physical collider.</summary>
    private void RefreshShadowBox(ForgeSceneEntity? entity)
    {
        var existing = entity is null ? null : SceneShadow2D.Read(entity);
        SetShadowFields(existing ?? ShadowBox2D.Default);
        bool enabled = entity is not null;
        ShadowQualityInput.IsEnabled = ShadowWidthInput.IsEnabled = ShadowHeightInput.IsEnabled = ShadowOffsetXInput.IsEnabled =
            ShadowOffsetYInput.IsEnabled = ApplyShadowBox.IsEnabled = enabled;
        RemoveShadowBox.IsEnabled = existing.HasValue;
        ShadowFromCollider.IsEnabled = entity is not null && SceneBox2D.Read(entity).HasValue;
        ShadowStatus.Text = EditorLocalization.Get(existing.HasValue ?
            SceneSpriteAnimation.EditorSprite(entity!) is null ? "ShadowConfigured" : "ShadowSpriteConfigured" : "ShadowNone");
    }

    /// <summary>Writes invariant integer draft fields; the caller explicitly applies changes separately.</summary>
    private void SetShadowFields(ShadowBox2D box)
    {
        ShadowQualityInput.SelectedIndex=box.Quality;
        ShadowWidthInput.Text = box.Width.ToString(CultureInfo.InvariantCulture);
        ShadowHeightInput.Text = box.Height.ToString(CultureInfo.InvariantCulture);
        ShadowOffsetXInput.Text = box.OffsetX.ToString(CultureInfo.InvariantCulture);
        ShadowOffsetYInput.Text = box.OffsetY.ToString(CultureInfo.InvariantCulture);
    }

    /// <summary>Copies the collider's outer rectangle as a shadow draft, never modifying physics or masking holes.</summary>
    private void OnShadowFromColliderClick(object? sender, RoutedEventArgs e)
    {
        var entity = _currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (entity is null || SceneBox2D.Read(entity) is not { } box) return;
        var draft = new ShadowBox2D((int)Math.Round(box.Width), (int)Math.Round(box.Height),
            (int)Math.Round(box.OffsetX), (int)Math.Round(box.OffsetY), Math.Max(0,ShadowQualityInput.SelectedIndex));
        if (!draft.IsValid) { SetStatus(EditorLocalization.Get("ShadowInvalid")); return; }
        SetShadowFields(draft);
        SetStatus(EditorLocalization.Get("ShadowDraftCopied"));
    }

    /// <summary>Applies/removes an independent bounded caster as one undoable edit; invalid drafts leave no changes.</summary>
    private void OnShadowBoxClick(object? sender, RoutedEventArgs e)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            _groupSelection.Length > 1 || ProtectedSelection()) return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (entity is null) return;
        ShadowBox2D? next = null;
        if (sender != RemoveShadowBox)
        {
            if (!int.TryParse(ShadowWidthInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int width) ||
                !int.TryParse(ShadowHeightInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int height) ||
                !int.TryParse(ShadowOffsetXInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int x) ||
                !int.TryParse(ShadowOffsetYInput.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out int y) ||
                !(next = new ShadowBox2D(width, height, x, y, ShadowQualityInput.SelectedIndex)).Value.IsValid)
            { SetStatus(EditorLocalization.Get("ShadowInvalid")); return; }
        }
        if (SceneShadow2D.Read(entity) == next) return;
        var updated = scene.Entities.Select(e => e.Id == entity.Id ? SceneShadow2D.Write(e, next) : e).ToArray();
        try { SceneShadow2D.Validate(updated); }
        catch (InvalidDataException error) { SetStatus(error.Message); return; }
        RememberScene();
        _currentScene = scene with { Entities = updated };
        RefreshHierarchy(entity.Id);
        SetStatus(EditorLocalization.Get("LightUpdated"));
    }

    /// <summary>Shows the actual sprite silhouette, or the authored fallback rectangle for a spriteless light blocker.</summary>
    private void DrawShadowGuide(ForgeSceneEntity entity)
    {
        if (_hiddenObjects.Contains(entity.Id) || SceneShadow2D.Read(entity) is not { } local) return;
        var pose=ForgeSceneTransform2D.Read(entity);
        if(SceneSpriteAnimation.EditorSprite(entity) is {} asset)
        {
            var bitmap=GetSpriteBitmap(asset);
            var region=SceneSpriteRegion.Displayed(entity);
            if(!SceneSpriteRegion.Pixels(bitmap,region).HasValue)return;
            var appearance=SceneSpritePresentation.Read(entity)??SceneSpritePresentation.Default;
            double radians=pose.RotationDegrees%360*Math.PI/180, cos=Math.Cos(radians),sin=Math.Sin(radians);
            // The authoring viewport intentionally displays sprites at their authored transform, not
            // runtime parallax positions. Match its clamped marker and actual image inset (border and margin).
            var marker=MarkerSize(entity,pose);
            double width=Math.Max(0,marker.Width-8),height=Math.Max(0,marker.Height-8);
            if(width<=0||height<=0)return;
            Point center=ScreenCenter(pose);
            Point Project(double u,double v)
            {
                double x=(u-.5)*width,y=(v-.5)*height;
                return new(center.X+x*cos-y*sin,center.Y+x*sin+y*cos);
            }
            if(_spriteShadowGuide.Create(bitmap!,region,local.Quality,appearance,Project) is {} geometry)
                SceneCanvas.Children.Add(SpriteShadowGuide.Visual(geometry,new SolidColorBrush(Color.Parse("#D9AFFC")),
                    SceneCanvas.Bounds.Size,"forge.shadow-silhouette-guide"));
            return;
        }
        var box = local.ToWorld(pose);
        Point Corner(double x, double y) => new(
            SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + (box.X + x * box.Cos - y * box.Sin) * _cameraZoom,
            SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + (box.Y + x * box.Sin + y * box.Cos) * _cameraZoom);
        SceneCanvas.Children.Add(new Polygon
        {
            Tag = "forge.shadow-guide",
            Points = new Avalonia.Collections.AvaloniaList<Point>(
                Corner(-box.HalfWidth, -box.HalfHeight), Corner(box.HalfWidth, -box.HalfHeight),
                Corner(box.HalfWidth, box.HalfHeight), Corner(-box.HalfWidth, box.HalfHeight)),
            Stroke = new SolidColorBrush(Color.Parse("#D9AFFC")),
            StrokeThickness = 2,
            StrokeDashArray = new Avalonia.Collections.AvaloniaList<double>(3, 3),
            Fill = new SolidColorBrush(Color.FromArgb(22, 201, 140, 255)),
            IsHitTestVisible = false
        });
    }
}
