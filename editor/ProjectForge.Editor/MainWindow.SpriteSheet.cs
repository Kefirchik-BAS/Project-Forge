using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Appends a selected sprite sheet's grid to the selected object's clip as a single undoable scene edit.</summary>
    private void OnSpriteSheetClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene ||
            _dragEntityId.HasValue || _switching || _confirming || _saving ||
            SpriteAssetsList.SelectedItem is not SpriteAssetEntry sheet)
            return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId);
        if (entity is null) return;
        var current = SelectedAnimation(entity)?.Clip;
        var count = current?.Frames.Length ?? 0;
        var bitmap = GetSpriteBitmap(sheet.AssetPath);
        if (bitmap is null || !int.TryParse(SheetColumns.Text, out var columns) ||
            !int.TryParse(SheetRows.Text, out var rows) ||
            !SpriteSheetImporter.IsValidGrid(bitmap.PixelSize, columns, rows, AnimationCapacity(entity)))
        {
            SetStatus(EditorLocalization.Get("SheetGridError"));
            return;
        }
        try
        {
            bool direct=sender==AddAtlasFrames;
            if(!SceneSpriteAnimation.IsFramePath(sheet.AssetPath)) throw new InvalidDataException("Invalid atlas source.");
            var frames=direct?Enumerable.Repeat(sheet.AssetPath,columns*rows).ToArray():
                SpriteSheetImporter.Extract(Path.GetDirectoryName(project.ProjectFilePath)!,
                    sheet.AssetPath, columns, rows, AnimationCapacity(entity));
            var newRegions=direct?Enumerable.Range(0,frames.Length).Select(i=>(TileSourceRect?)TileSourceRect.FromGrid(
                bitmap.PixelSize,columns,rows,i%columns,i/columns)).ToArray():new TileSourceRect?[frames.Length];
            var regions=(current?.Regions??new TileSourceRect?[count]).Concat(newRegions).ToArray();
            var holds=(current?.HoldValues()??[]).Concat(Enumerable.Repeat(1,frames.Length)).ToArray();
            var markers=(current?.MarkerValues()??[]).Concat(new AnimationFrameMarker?[frames.Length]).ToArray();
            var clip = new SceneSpriteAnimation((current?.Frames ?? []).Concat(frames).ToArray(),
                current?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate, current?.Loop ?? true, current?.MotionOnly ?? false,
                current?.PingPong ?? false, current?.Reverse ?? false,regions.Any(r=>r.HasValue)?regions:null,SceneSpriteAnimation.NormalizeHolds(holds),SceneSpriteAnimation.NormalizeMarkers(markers));
            var updated = WriteSelectedAnimation(entity, clip);
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == updated.Id ? updated : e).ToArray() };
            RefreshSpriteAssets(frames[0]);
            RefreshHierarchy(updated.Id);
            RefreshAnimationInspector(updated, count);
            SetStatus(EditorLocalization.Format(direct?"AtlasFramesAdded":"SheetImported", frames.Length));
        }
        catch (Exception error)
        {
            Log(error.Message);
            SetStatus(EditorLocalization.Get("SheetImportError"));
        }
    }
}
