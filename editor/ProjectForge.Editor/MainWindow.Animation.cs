using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Shows authored frame order and playback settings for the selected entity.</summary>
    private void RefreshAnimationInspector(ForgeSceneEntity? entity, int selectedIndex = -1)
    {
        var animation = entity is null ? null : SceneSpriteAnimation.Read(entity);
        AnimationFrameList.ItemsSource = animation?.Frames.Select(Path.GetFileName).ToArray() ?? [];
        AnimationFrameList.SelectedIndex = selectedIndex >= 0 && selectedIndex < AnimationFrameList.Items.Count
            ? selectedIndex : -1;
        AnimationFps.Text = (animation?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate).ToString();
        AnimationLoop.IsChecked = animation?.Loop ?? true;
        AnimationMotionOnly.IsChecked = animation?.MotionOnly ?? false;
        AnimationPingPong.IsChecked = animation?.PingPong ?? false;
        AnimationReverse.IsChecked = animation?.Reverse ?? false;
        AnimationFps.IsEnabled = AnimationLoop.IsEnabled = AnimationMotionOnly.IsEnabled =
            AnimationPingPong.IsEnabled = AnimationReverse.IsEnabled = ApplyAnimation.IsEnabled =
            ClearAnimation.IsEnabled = PreviewAnimation.IsEnabled = animation is not null;
        UpdateAnimationButtons();
    }

    /// <summary>Open a separate authored clip preview without starting F5 or modifying the scene.</summary>
    private async void OnAnimationPreviewClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming ||
            _currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity ||
            SceneSpriteAnimation.Read(entity) is not { } clip) return;
        await new AnimationPreviewWindow(Path.GetDirectoryName(project.ProjectFilePath)!, clip).ShowDialog(this);
    }

    /// <summary>Enables frame operations only when the corresponding selection is valid.</summary>
    private void UpdateAnimationButtons()
    {
        var entity = _currentScene?.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        var count = entity is null ? 0 : SceneSpriteAnimation.Read(entity)?.Frames.Length ?? 0;
        AddAnimationFrame.IsEnabled = entity is not null && count < SceneSpriteAnimation.MaxFrames &&
            _assetPreviewBitmap is not null && SpriteAssetsList.SelectedItem is SpriteAssetEntry;
        ImportSheetFrames.IsEnabled = SheetColumns.IsEnabled = SheetRows.IsEnabled =
            entity is not null && count <= SceneSpriteAnimation.MaxFrames - 2 &&
            _assetPreviewBitmap is not null && SpriteAssetsList.SelectedItem is SpriteAssetEntry;
        var index = AnimationFrameList.SelectedIndex;
        RemoveAnimationFrame.IsEnabled = entity is not null && index >= 0 && index < count;
        MoveAnimationFrameUp.IsEnabled = entity is not null && index > 0 && index < count;
        MoveAnimationFrameDown.IsEnabled = entity is not null && index >= 0 && index < count - 1;
    }

    /// <summary>Updates the frame removal button as the ordered list selection changes.</summary>
    private void OnAnimationFrameSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateAnimationButtons();

    /// <summary>Appends, removes, clears, or changes playback options as one undoable edit.</summary>
    private void OnAnimationClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving)
            return;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null) return;
        var current = SceneSpriteAnimation.Read(entity);
        var frames = current?.Frames ?? [];
        var rate = current?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate;
        var loop = current?.Loop ?? true;
        var motion = current?.MotionOnly ?? false;
        var pingPong = current?.PingPong ?? false;
        var reverse = current?.Reverse ?? false;
        var selected = AnimationFrameList.SelectedIndex;
        if (sender == AddAnimationFrame)
        {
            if (frames.Length >= SceneSpriteAnimation.MaxFrames ||
                SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
                !SceneSpriteAnimation.IsFramePath(entry.AssetPath) ||
                !IsUsableSpriteAsset(entry.AssetPath) || GetSpriteBitmap(entry.AssetPath) is null)
            {
                SetStatus(EditorLocalization.Get("SpriteUnavailable"));
                return;
            }
            frames = frames.Append(entry.AssetPath).ToArray();
            selected = frames.Length - 1;
        }
        else if (sender == RemoveAnimationFrame)
        {
            if (selected < 0 || selected >= frames.Length) return;
            frames = frames.Where((_, index) => index != selected).ToArray();
            selected = Math.Min(selected, frames.Length - 1);
        }
        else if (sender == MoveAnimationFrameUp || sender == MoveAnimationFrameDown)
        {
            var next = selected + (sender == MoveAnimationFrameUp ? -1 : 1);
            if (selected < 0 || selected >= frames.Length || next < 0 || next >= frames.Length) return;
            frames = frames.ToArray(); // Undo snapshots retain the original order.
            (frames[selected], frames[next]) = (frames[next], frames[selected]);
            selected = next;
        }
        else if (sender == ClearAnimation)
        {
            if (current is null) return;
            frames = [];
        }
        else if (sender == ApplyAnimation)
        {
            if (current is null) return;
            if (!int.TryParse(AnimationFps.Text, out rate) || rate is < 1 or > 60)
            {
                SetStatus(EditorLocalization.Get("AnimationRateError"));
                return;
            }
            loop = AnimationLoop.IsChecked == true;
            motion = AnimationMotionOnly.IsChecked == true;
            pingPong = AnimationPingPong.IsChecked == true;
            reverse = AnimationReverse.IsChecked == true;
            if (rate == current.FramesPerSecond && loop == current.Loop && motion == current.MotionOnly &&
                pingPong == current.PingPong && reverse == current.Reverse) return;
        }
        else return;

        var updated = frames.Length == 0 ? SceneSpriteAnimation.Remove(entity) :
            new SceneSpriteAnimation(frames, rate, loop, motion, pingPong, reverse).Write(entity);
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == updated.Id ? updated : item).ToArray() };
        RefreshHierarchy(updated.Id);
        RefreshAnimationInspector(updated, selected);
        SetStatus(EditorLocalization.Get("AnimationUpdated"));
    }
}
