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
        var current = SceneSpriteAnimation.Read(entity);
        var count = current?.Frames.Length ?? 0;
        var bitmap = GetSpriteBitmap(sheet.AssetPath);
        if (bitmap is null || !int.TryParse(SheetColumns.Text, out var columns) ||
            !int.TryParse(SheetRows.Text, out var rows) ||
            !SpriteSheetImporter.IsValidGrid(bitmap.PixelSize, columns, rows, SceneSpriteAnimation.MaxFrames - count))
        {
            SetStatus(EditorLocalization.Get("SheetGridError"));
            return;
        }
        try
        {
            var frames = SpriteSheetImporter.Extract(Path.GetDirectoryName(project.ProjectFilePath)!,
                sheet.AssetPath, columns, rows, SceneSpriteAnimation.MaxFrames - count);
            var clip = new SceneSpriteAnimation((current?.Frames ?? []).Concat(frames).ToArray(),
                current?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate, current?.Loop ?? true, current?.MotionOnly ?? false,
                current?.PingPong ?? false, current?.Reverse ?? false);
            var updated = clip.Write(entity);
            RememberScene();
            _currentScene = scene with { Entities = scene.Entities.Select(e => e.Id == updated.Id ? updated : e).ToArray() };
            RefreshSpriteAssets(frames[0]);
            RefreshHierarchy(updated.Id);
            RefreshAnimationInspector(updated, count);
            SetStatus(EditorLocalization.Format("SheetImported", frames.Length));
        }
        catch (Exception error)
        {
            Log(error.Message);
            SetStatus(EditorLocalization.Get("SheetImportError"));
        }
    }
}
