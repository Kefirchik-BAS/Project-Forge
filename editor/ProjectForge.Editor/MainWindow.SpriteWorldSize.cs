using System.Globalization;
using Avalonia;
using Avalonia.Interactivity;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed record SpriteSizeScope(InspectorObjectKey Identity, ForgeSceneManifest Scene, ForgeSceneEntity Entity,
        string Asset, TileSourceRect? Crop, PixelSize SourcePixels, Size Basis, long CacheRevision);

    private SpriteSizeScope? _spriteSizeScope;

    /// <summary>Show nominal world-size editing only for a normal static sprite. Leave animation and linked instances alone.</summary>
    private bool StaticSizeCandidate(ForgeSceneEntity? entity, out string asset)
    {
        asset = "";
        if (entity is null || entity.PrefabInstance is not null || SceneAnimationLibrary.Read(entity) is not null ||
            ForgeSceneSprite2D.ReadAssetPath(entity) is not { } path || !ForgeSceneSprite2D.IsValidAssetPath(path))
            return false;
        asset = path;
        return true;
    }

    /// <summary>Read exact project-local source dimensions, not a possibly case-aliased bitmap cache.
    /// No pixel buffer is decoded while reviewing dimensions; the actual image is checked on Apply.</summary>
    private bool TrySpriteSizeBasis(ForgeSceneEntity entity, string asset, out PixelSize pixels, out Size basis)
    {
        basis=default;
        if(!TrySpriteSourcePixels(asset,out pixels))return false;
        var crop=SceneSpriteRegion.Read(entity);
        if(crop is {} region&&!region.Fits(pixels))return false;
        basis=SpritePreviewGeometry.BaseSize(crop is {} cell?new PixelSize(cell.Width,cell.Height):pixels);
        return true;
    }

    /// <summary>Resolve and read a source image header from the actual project path; no retained pixel buffer.</summary>
    private bool TrySpriteSourcePixels(string asset,out PixelSize pixels)
    {
        pixels=default;
        if (_currentProject is not { } project ||
            ProjectSpritePath.Resolve(Path.GetDirectoryName(project.ProjectFilePath)!, asset) is not { } path)
            return false;
        try
        {
            long length = new FileInfo(path).Length;
            if (length <= 0 || length > SpriteImageValidation.MaxRuntimeFileBytes) return false;
            using var codec = SKCodec.Create(path);
            if (codec is null || codec.Info.Width is <= 0 or > 8192 || codec.Info.Height is <= 0 or > 8192 ||
                (long)codec.Info.Width * codec.Info.Height > 64_000_000) return false;
            pixels = new PixelSize(codec.Info.Width, codec.Info.Height);
            return ProjectSpritePath.Resolve(Path.GetDirectoryName(project.ProjectFilePath)!, asset) == path &&
                new FileInfo(path).Length == length;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        { return false; }
    }

    /// <summary>Keep the ordinary collapsed inspector cheap. Exact file metadata is read only after expanding this section.</summary>
    private void RefreshSpriteWorldSize(ForgeSceneEntity? entity)
    {
        if (SpriteWorldSizeExpander is null) return;
        var previous = _spriteSizeScope;
        _spriteSizeScope = null;
        SpriteWorldSizeExpander.IsVisible = StaticSizeCandidate(entity, out string asset);
        SpriteWorldSizeExpander.Header = EditorLocalization.Get("SpriteWorldSizeTitle");
        SpriteWorldSizeStatus.IsVisible = false;
        SetSpriteWorldSizeEditable(false);
        if (!SpriteWorldSizeExpander.IsVisible || entity is null || _currentScene is not { } scene ||
            InspectorIdentity(entity.Id) is not { } identity)
            return;

        PixelSize pixels; Size basis;
        var crop = SceneSpriteRegion.Read(entity);
        if (!SpriteWorldSizeExpander.IsExpanded)
        {
            // Retain a previously reviewed summary only for the same static sprite reference.
            if (previous is null || previous.Identity != identity || previous.Asset != asset || previous.Crop != crop || previous.CacheRevision != _spriteCacheRevision)
                return;
            pixels = previous.SourcePixels; basis = previous.Basis;
        }
        else if (!TrySpriteSizeBasis(entity, asset, out pixels, out basis))
        {
            SpriteWorldWidthInput.Text = SpriteWorldHeightInput.Text = "";
            SpriteWorldSizeStatus.IsVisible = true;
            return;
        }

        var pose = ForgeSceneTransform2D.Read(entity);
        double width = basis.Width * pose.ScaleX, height = basis.Height * pose.ScaleY;
        _spriteSizeScope = new(identity, scene, entity, asset, crop, pixels, basis, _spriteCacheRevision);
        SpriteWorldSizeExpander.Header = EditorLocalization.Format("SpriteWorldSizeSummary",
            width.ToString("0.##", CultureInfo.CurrentCulture), height.ToString("0.##", CultureInfo.CurrentCulture));
        SpriteWorldWidthInput.Text = width.ToString("R", CultureInfo.InvariantCulture);
        SpriteWorldHeightInput.Text = height.ToString("R", CultureInfo.InvariantCulture);
        SetSpriteWorldSizeEditable(true);
    }

    private void OnSpriteWorldSizeExpanded(object? sender, RoutedEventArgs args) =>
        RefreshSpriteWorldSize(_currentScene?.Entities.FirstOrDefault(entity => entity.Id == _selectedEntityId));

    /// <summary>Respect the same single-object transform protections and prevent edits while dragging.</summary>
    private void SetSpriteWorldSizeEditable(bool enabled)
    {
        if (ApplySpriteWorldSize is null) return;
        bool editable = enabled && _spriteSizeScope is { } scope && !_dragEntityId.HasValue &&
            !_fixedObjects.Contains(scope.Identity.Entity) && !_hiddenObjects.Contains(scope.Identity.Entity);
        SpriteWorldWidthInput.IsEnabled = SpriteWorldHeightInput.IsEnabled = ApplySpriteWorldSize.IsEnabled = editable;
    }

    /// <summary>Convert the reviewed physical sprite/crop basis into the existing scale transaction; no source or collider fields are written.</summary>
    private void OnApplySpriteWorldSizeClick(object? sender, RoutedEventArgs args)
    {
        if (_spriteSizeScope is not { } reviewed || !SpriteWorldSizeExpander.IsExpanded ||
            !SpriteWorldSizeExpander.IsEffectivelyVisible || !ApplySpriteWorldSize.IsEnabled ||
            !CanUseSceneSelectionSets() || _bindingBusy || _importingSprites ||
            !TryInspectorTransformTarget(true, out var scene, out var entity, out var identity) ||
            _hiddenObjects.Contains(identity.Entity)) return;

        if (!ReferenceEquals(reviewed.Scene, scene) || !ReferenceEquals(reviewed.Entity, entity) ||
            reviewed.Identity != identity || !StaticSizeCandidate(entity, out string asset) || reviewed.Asset != asset ||
            reviewed.Crop != SceneSpriteRegion.Read(entity) || !TrySpriteSizeBasis(entity, asset, out var pixels, out var basis) ||
            reviewed.SourcePixels != pixels || reviewed.Basis != basis || GetSpriteBitmap(asset)?.PixelSize != pixels)
        {
            RefreshSpriteWorldSize(entity);
            SetStatus(EditorLocalization.Get("SpriteWorldSizeChanged"), warning: true); return;
        }

        static bool Number(string? text, out double value) =>
            double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
            double.IsFinite(value) && value > 0;
        var before = ForgeSceneTransform2D.Read(entity);
        if (!Number(SpriteWorldWidthInput.Text, out double width) || !Number(SpriteWorldHeightInput.Text, out double height))
        { SetStatus(EditorLocalization.Get("SpriteWorldSizeInvalid"), warning: true); return; }
        var pose = before with { ScaleX = width / basis.Width, ScaleY = height / basis.Height };
        if (!InspectorTransformRules.IsValid(pose))
        { SetStatus(EditorLocalization.Get("SpriteWorldSizeInvalid"), warning: true); return; }
        ApplyInspectorTransform(identity, pose, InspectorTransformPart.Scale);
        if (pose == before) RefreshSpriteWorldSize(entity);
    }
}
