using Avalonia.Controls;
using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private Guid? _animationOwner, _animationClipId;
    private bool _refreshingAnimation;
    private sealed record TransitionChoice(Guid? Id, string Label) { public override string ToString() => Label; }
    private sealed record AnimationChoice(Guid Id, string Label) { public override string ToString() => Label; }

    /// <summary>Resolve the selected clip for the current entity only, otherwise use its authored default.</summary>
    private NamedSpriteClip? SelectedAnimation(ForgeSceneEntity entity) =>
        ResolveSelectedAnimation(entity, SceneAnimationLibrary.Read(entity));

    /// <summary>Resolve selection from the current operation's already validated library, without another JSON decode.</summary>
    private NamedSpriteClip? ResolveSelectedAnimation(ForgeSceneEntity entity, SceneAnimationLibrary? library) =>
        library is null ? null : (entity.Id == _animationOwner ? library.Find(_animationClipId) : null) ?? library.Default;

    /// <summary>Respect both per-clip and total library frame budgets before importing any image files.</summary>
    private int AnimationCapacity(ForgeSceneEntity entity)
    {
        var library = SceneAnimationLibrary.Read(entity);
        return RemainingAnimationCapacity(library, ResolveSelectedAnimation(entity, library));
    }

    /// <summary>Calculate both capacity limits from one validated local snapshot; no library is retained between edits.</summary>
    private static int RemainingAnimationCapacity(SceneAnimationLibrary? library, NamedSpriteClip? selection) =>
        Math.Min(SceneSpriteAnimation.MaxFrames - (selection?.Clip.Frames.Length ?? 0),
            SceneAnimationLibrary.MaxTotalFrames - (library?.Clips.Sum(item => item.Clip.Frames.Length) ?? 0));

    /// <summary>Shows selected clip identity, authored frame order and playback settings.</summary>
    private void RefreshAnimationInspector(ForgeSceneEntity? entity, int selectedIndex = -1)
    {
        _refreshingAnimation = true;
        try
        {
            var library = entity is null ? null : SceneAnimationLibrary.Read(entity);
            var selection = entity is null ? null : ResolveSelectedAnimation(entity, library);
            RefreshNewAnimationClipAction(entity, library);
            RefreshAnimationReuseAction(entity, library);
            _animationOwner = entity?.Id;
            _animationClipId = selection?.Id;
            var choices = library?.Clips.Select(clip => new AnimationChoice(clip.Id,
                (clip.Id == SceneAnimationLibrary.LegacyId && clip.Name == "Default" ? EditorLocalization.Get("AnimationDefaultName") : clip.Name)
                + (clip.Id == library.DefaultId ? " ★" : "") + (clip.Id == library.MovingId ? " ▶" : ""))).ToArray() ?? [];
            AnimationClipList.ItemsSource = choices;
            AnimationClipList.SelectedIndex = Array.FindIndex(choices, item => item.Id == _animationClipId);
            AnimationTransitionsBoard.IsEnabled=library is not null&&_groupSelection.Length<=1;
            AnimationClipName.Text = selection?.Name ?? "";
            AnimationClipList.IsEnabled = AnimationClipName.IsEnabled = RenameAnimationClip.IsEnabled = selection is not null;
            DuplicateAnimationClip.IsEnabled = library is not null && selection is not null &&
                library.Clips.Length < SceneAnimationLibrary.MaxClips &&
                library.Clips.Sum(item => item.Clip.Frames.Length) + selection.Clip.Frames.Length <= SceneAnimationLibrary.MaxTotalFrames;
            DefaultAnimationClip.IsEnabled = selection is not null && library!.DefaultId != selection.Id;
            MovingAnimationClip.IsEnabled = selection is not null && library!.DefaultId != selection.Id;
            MovingAnimationClip.Content = EditorLocalization.Get(selection is not null && selection.Id == library?.MovingId
                ? "AnimationClearMoving" : "AnimationSetMoving");

            var targets = new[] { new TransitionChoice(null, EditorLocalization.Get("AnimationNoTransition")) }
                .Concat(choices.Where(choice => choice.Id != selection?.Id).Select(choice => new TransitionChoice(choice.Id, choice.Label))).ToArray();
            AnimationFinishTarget.ItemsSource = targets;
            AnimationFinishTarget.SelectedIndex = Array.FindIndex(targets, item => item.Id == selection?.NextId);
            AnimationFinishTarget.IsEnabled = ApplyAnimationFinishTarget.IsEnabled = selection is not null && entity is not null &&
                !_fixedObjects.Contains(entity.Id) && (targets.Length > 1 || selection.NextId.HasValue);

            var animation = selection?.Clip;
            AnimationFrameList.ItemsSource = animation?.VisualFrames.Select((frame,index)=>frame.Label +
                (animation.HoldAt(index)==1?"":$" ×{animation.HoldAt(index)}") +
                (animation.MarkerAt(index) is {} marker?$" ◆ {marker.Name}":"")).ToArray() ?? [];
            AnimationFrameList.SelectedIndex = selectedIndex >= 0 && selectedIndex < AnimationFrameList.Items.Count ? selectedIndex : -1;
            AnimationFps.Text = (animation?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate).ToString();
            AnimationLoop.IsChecked = animation?.Loop ?? true;
            AnimationMotionOnly.IsChecked = animation?.MotionOnly ?? false;
            AnimationPingPong.IsChecked = animation?.PingPong ?? false;
            AnimationReverse.IsChecked = animation?.Reverse ?? false;
            AnimationFps.IsEnabled = AnimationLoop.IsEnabled = AnimationMotionOnly.IsEnabled =
                AnimationPingPong.IsEnabled = AnimationReverse.IsEnabled = ApplyAnimation.IsEnabled =
                ClearAnimation.IsEnabled = PreviewAnimation.IsEnabled = animation is not null;
            EditAnimationTimeline.IsEnabled = animation is not null && entity is not null && !_fixedObjects.Contains(entity.Id);
        }
        finally { _refreshingAnimation = false; }
        UpdateAnimationButtons();
    }

    /// <summary>Changing the inspected clip is a view operation, not a scene edit.</summary>
    private void OnAnimationClipSelectionChanged(object? sender, SelectionChangedEventArgs args)
    {
        if (_refreshingAnimation || AnimationClipList.SelectedItem is not AnimationChoice choice ||
            _currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity) return;
        // A delayed selection event for the already selected clip must not clear an explicitly navigated frame.
        if (_animationOwner==entity.Id && _animationClipId==choice.Id) return;
        _animationOwner = entity.Id; _animationClipId = choice.Id;
        RefreshAnimationInspector(entity);
    }

    /// <summary>Rename, duplicate or select the authored default as one undoable edit.</summary>
    private void OnAnimationLibraryClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving ||
            scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity ||
            SceneAnimationLibrary.Read(entity) is not { } library || SelectedAnimation(entity) is not { } selected) return;
        if (sender == RenameAnimationClip)
        {
            string name = (AnimationClipName.Text ?? "").Trim();
            if (!SceneAnimationLibrary.ValidName(name) || library.Clips.Any(clip => clip.Id != selected.Id && clip.Name.Equals(name, StringComparison.OrdinalIgnoreCase)))
            { SetStatus(EditorLocalization.Get("AnimationClipNameInvalid")); return; }
            if (name == selected.Name) return;
            library = library with { Clips = library.Clips.Select(clip => clip.Id == selected.Id ? clip with { Name = name } : clip).ToArray() };
        }
        else if (sender == DuplicateAnimationClip)
        {
            if (library.Clips.Length >= SceneAnimationLibrary.MaxClips ||
                library.Clips.Sum(item => item.Clip.Frames.Length) + selected.Clip.Frames.Length > SceneAnimationLibrary.MaxTotalFrames)
            { SetStatus(EditorLocalization.Get("AnimationLibraryLimit")); return; }
            string stem = selected.Name[..Math.Min(selected.Name.Length, SceneAnimationLibrary.MaxName - 4)].TrimEnd();
            int suffix = 2;
            string name;
            do { name = stem + " " + suffix++; } while (library.Clips.Any(clip => clip.Name.Equals(name, StringComparison.OrdinalIgnoreCase)));
            var copied = new NamedSpriteClip(Guid.NewGuid(), name, selected.Clip with { Frames = selected.Clip.Frames.ToArray(),Regions=selected.Clip.Regions?.ToArray(),Holds=selected.Clip.Holds?.ToArray(),Markers=selected.Clip.Markers?.Select(m=>m is null?null:m with {Id=Guid.NewGuid()}).ToArray() });
            library = library with { Clips = library.Clips.Append(copied).ToArray() };
            _animationClipId = copied.Id;
        }
        else if (sender == ApplyAnimationFinishTarget)
        {
            if (_fixedObjects.Contains(entity.Id) || _groupSelection.Length > 1 ||
                AnimationFinishTarget.SelectedItem is not TransitionChoice target ||
                target.Id == selected.NextId || target.Id == selected.Id ||
                (target.Id is Guid id && library.Find(id) is null)) return;
            library = library with { Clips = library.Clips.Select(clip => clip.Id == selected.Id
                ? clip with { NextId = target.Id } : clip).ToArray() };
        }
        else if (sender == DefaultAnimationClip)
        {
            if (library.DefaultId == selected.Id) return;
            library = library with { DefaultId = selected.Id, MovingId = library.MovingId == selected.Id ? null : library.MovingId };
        }
        else if (sender == MovingAnimationClip)
        {
            if (library.DefaultId == selected.Id) return;
            library = library with { MovingId = library.MovingId == selected.Id ? null : selected.Id };
        }
        else return;
        CommitAnimationEntity(scene, library.Write(entity), -1);
    }

    /// <summary>Change only the selected clip; removing the final clip removes the component.</summary>
    private ForgeSceneEntity WriteSelectedAnimation(ForgeSceneEntity entity, SceneSpriteAnimation? clip)
    {
        if (entity.Components.Any(component => component.TypeId == SceneSpriteAnimation.TypeId && component.SchemaVersion is 4 or 5 or 6 or 7 or 8 or 9) &&
            SceneAnimationLibrary.Read(entity) is { } library && SelectedAnimation(entity) is { } selected)
        {
            if (clip is not null) return library.Replace(selected.Id, clip).Write(entity);
            var remaining = library.Clips.Where(item => item.Id != selected.Id)
                .Select(item => item.NextId == selected.Id ? item with { NextId = null } : item).ToArray();
            if (remaining.Length != 0)
            {
                var defaultId = library.DefaultId == selected.Id ? remaining[0].Id : library.DefaultId;
                _animationClipId = defaultId;
                return new SceneAnimationLibrary(defaultId, remaining,
                    library.MovingId == selected.Id || library.MovingId == defaultId ? null : library.MovingId).Write(entity);
            }
        }
        return clip is null ? SceneSpriteAnimation.Remove(entity) : clip.Write(entity);
    }

    /// <summary>Apply a single authored snapshot and refresh the selected clip without affecting other entities.</summary>
    private void CommitAnimationEntity(ForgeSceneManifest scene, ForgeSceneEntity updated, int selectedIndex)
    {
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == updated.Id ? updated : item).ToArray() };
        RefreshHierarchy(updated.Id);
        RefreshAnimationInspector(updated, selectedIndex);
        SetStatus(EditorLocalization.Get("AnimationUpdated"));
    }

    /// <summary>Open a separate authored clip preview without starting F5 or modifying the scene.</summary>
    private async void OnAnimationPreviewClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _switching || _saving || _confirming ||
            _currentScene?.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity ||
            SelectedAnimation(entity)?.Clip is not { } clip) return;
        await new AnimationPreviewWindow(Path.GetDirectoryName(project.ProjectFilePath)!, clip).ShowDialog(this);
    }

    /// <summary>Show all authored links, including inactive loop links; apply only routing as one scene history entry.</summary>
    private async void OnAnimationTransitionsBoardClick(object? sender, RoutedEventArgs args)
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming||
            _dragEntityId.HasValue||_marquee is not null||_groupSelection.Length>1||
            scene.Entities.FirstOrDefault(e=>e.Id==_selectedEntityId) is not {} entity||
            SceneAnimationLibrary.Read(entity) is not {} library||SelectedAnimation(entity) is not {} selected) return;
        try
        {
            var result=await new AnimationTransitionsWindow(entity.Name,library,selected.Id,!_fixedObjects.Contains(entity.Id),Path.GetDirectoryName(project.ProjectFilePath)!)
                .ShowDialog<AnimationTransitionsWindow.Result?>(this);
            if(result is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
                _selectedEntityId!=entity.Id||_fixedObjects.Contains(entity.Id)||_groupSelection.Length>1) return;
            result.Library.Validate();
            _animationOwner=entity.Id;_animationClipId=result.Selected;
            CommitAnimationEntity(scene,result.Library.Write(entity),-1);
        }
        catch(Exception error){ReportError(EditorLocalization.Get("AnimationBoardTitle"),error);}
    }

    /// <summary>Check only changes that would remove a graph input or stop an authored completion event.</summary>
    private static bool AnimationNeedsDependencyCheck(NamedSpriteClip selected, SceneSpriteAnimation? next)
    {
        if (next is null || (!selected.Clip.Loop && next.Loop)) return true;
        var retained = next.MarkerValues().OfType<AnimationFrameMarker>().Select(marker => marker.Id).ToHashSet();
        return selected.Clip.MarkerValues().OfType<AnimationFrameMarker>().Any(marker => !retained.Contains(marker.Id));
    }

    /// <summary>Use the exact saved graph, including disconnected nodes; other objects' legacy clip IDs are independent.</summary>
    private static async Task<string?> AnimationDependencyIssueAsync(ForgeProjectManifest project, ForgeSceneManifest scene,
        ForgeSceneEntity entity, NamedSpriteClip selected, SceneSpriteAnimation? next)
    {
        if (!AnimationNeedsDependencyCheck(selected, next)) return null;
        SceneGraphSource? source;
        try
        {
            source = await ProjectService.ReadSceneGraphSourceAsync(project, scene);
            if (source is null)
            {
                // A failed File.Exists is not proof of absence. Reuse the established safe graph absence check.
                var absent = await GroupComponentRemovalGuard.ReadAsync(project, scene);
                return absent.Known && absent.Digest is null ? null : EditorLocalization.Get("AnimationEditGraphUnavailable");
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        { return EditorLocalization.Get("AnimationEditGraphUnavailable"); }

        var retained = next?.MarkerValues().OfType<AnimationFrameMarker>().Select(marker => marker.Id).ToHashSet() ?? [];
        var removedMarkers = selected.Clip.MarkerValues().OfType<AnimationFrameMarker>()
            .Where(marker => !retained.Contains(marker.Id)).ToArray();
        bool removeLibrary = next is null && SceneAnimationLibrary.Read(entity)?.Clips.Length == 1;
        foreach (var node in source.Document.Nodes)
        {
            if (SceneGraphDraft.ReadId(node, "entity_id") != entity.Id) continue;
            if (removedMarkers.FirstOrDefault(candidate => SceneGraphDraft.ReadId(node, "marker_id") == candidate.Id) is {} marker)
                return EditorLocalization.Format("AnimationEditLinkedMarker", marker.Name);
            if (next is null && (SceneGraphDraft.ReadId(node, "clip_id") == selected.Id ||
                removeLibrary && (node.NodeTypeId is GraphNodeTypes.ControlAnimation or GraphNodeTypes.ReadAnimationState)))
                return EditorLocalization.Format("AnimationEditLinkedClip", selected.Name);
            if (next is {Loop:true} && !selected.Clip.Loop && node.NodeTypeId == GraphNodeTypes.AnimationCompleted &&
                SceneGraphDraft.ReadId(node, "clip_id") == selected.Id)
                return EditorLocalization.Format("AnimationEditLinkedCompletion", selected.Name);
        }
        return null;
    }

    /// <summary>Edit a detached frame-order draft and commit the selected clip once, only while its scene and identity are unchanged.</summary>
    private async void OnAnimationTimelineEditClick(object? sender, RoutedEventArgs args)
    {
        if (_currentProject is not { } project || _currentScene is not { } scene || _switching || _saving || _confirming ||
            _dragEntityId.HasValue || _marquee is not null || _groupSelection.Length > 1 ||
            scene.Entities.FirstOrDefault(e => e.Id == _selectedEntityId) is not { } entity || _fixedObjects.Contains(entity.Id) ||
            SelectedAnimation(entity) is not { } selected) return;
        int maxFrames = selected.Clip.Frames.Length + AnimationCapacity(entity);
        try
        {
            bool ScopeValid() => ReferenceEquals(project, _currentProject) && ReferenceEquals(scene, _currentScene) &&
                _selectedEntityId == entity.Id && !_fixedObjects.Contains(entity.Id) && _groupSelection.Length <= 1 &&
                !_switching && !_saving && SelectedAnimation(entity)?.Id == selected.Id;
            async Task<string?> ValidateDraft(SceneSpriteAnimation next)
            {
                if (!ScopeValid()) return EditorLocalization.Get("AnimationEditScopeChanged");
                var issue = await AnimationDependencyIssueAsync(project, scene, entity, selected, next);
                return ScopeValid() ? issue : EditorLocalization.Get("AnimationEditScopeChanged");
            }
            var result = await new AnimationPreviewWindow(Path.GetDirectoryName(project.ProjectFilePath)!, selected.Clip,
                maxFrames, AnimationFrameList.SelectedIndex, ValidateDraft).ShowDialog<AnimationPreviewWindow.EditResult?>(this);
            if (result is null || !ScopeValid() || selected.Clip.SameAuthoredClip(result.Clip)) return;
            result.Clip.Validate();
            if (result.Clip.Frames.Length > maxFrames) throw new InvalidDataException("Animation frame budget exceeded.");
            CommitAnimationEntity(scene, WriteSelectedAnimation(entity, result.Clip), result.AuthoredIndex);
        }
        catch (Exception error) { ReportError(EditorLocalization.Get("AnimationTimelineEdit"), error); }
    }

    /// <summary>Enables frame operations only when the corresponding selection is valid.</summary>
    private void UpdateAnimationButtons()
    {
        if (_refreshingAnimation) return;
        var entity = _currentScene?.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        var library = entity is null ? null : SceneAnimationLibrary.Read(entity);
        var selection = entity is null ? null : ResolveSelectedAnimation(entity, library);
        var count = selection?.Clip.Frames.Length ?? 0;
        var capacity = entity is null ? 0 : RemainingAnimationCapacity(library, selection);
        AddAnimationFrame.IsEnabled = entity is not null && capacity > 0 &&
            _assetPreviewBitmap is not null && SpriteAssetsList.SelectedItem is SpriteAssetEntry;
        AddAtlasFrames.IsEnabled=ImportSheetFrames.IsEnabled = SheetColumns.IsEnabled = SheetRows.IsEnabled =
            entity is not null && capacity >= 2 &&
            _assetPreviewBitmap is not null && SpriteAssetsList.SelectedItem is SpriteAssetEntry;
        var index = AnimationFrameList.SelectedIndex;
        RemoveAnimationFrame.IsEnabled = entity is not null && index >= 0 && index < count;
        MoveAnimationFrameUp.IsEnabled = entity is not null && index > 0 && index < count;
        MoveAnimationFrameDown.IsEnabled = entity is not null && index >= 0 && index < count - 1;
    }

    /// <summary>Updates the frame removal button as the ordered list selection changes.</summary>
    private void OnAnimationFrameSelectionChanged(object? sender, SelectionChangedEventArgs e) => UpdateAnimationButtons();

    /// <summary>Appends, removes, clears, or changes playback options as one undoable edit.</summary>
    private async void OnAnimationClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving)
            return;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null) return;
        var selectedClip = SelectedAnimation(entity);
        var current = selectedClip?.Clip;
        var frames = current?.Frames ?? [];
        var regions=current?.Regions?.ToArray()??new TileSourceRect?[frames.Length];
        var holds=current?.HoldValues()??[];
        var markers=current?.MarkerValues()??[];
        var rate = current?.FramesPerSecond ?? SceneSpriteAnimation.DefaultRate;
        var loop = current?.Loop ?? true;
        var motion = current?.MotionOnly ?? false;
        var pingPong = current?.PingPong ?? false;
        var reverse = current?.Reverse ?? false;
        var selected = AnimationFrameList.SelectedIndex;
        if (sender == AddAnimationFrame)
        {
            if (AnimationCapacity(entity) <= 0 ||
                SpriteAssetsList.SelectedItem is not SpriteAssetEntry entry ||
                !SceneSpriteAnimation.IsFramePath(entry.AssetPath) ||
                !IsUsableSpriteAsset(entry.AssetPath) || GetSpriteBitmap(entry.AssetPath) is null)
            {
                SetStatus(EditorLocalization.Get("SpriteUnavailable"));
                return;
            }
            frames = frames.Append(entry.AssetPath).ToArray();
            regions=regions.Append((TileSourceRect?)null).ToArray();
            holds=holds.Append(1).ToArray();
            markers=markers.Append((AnimationFrameMarker?)null).ToArray();
            selected = frames.Length - 1;
        }
        else if (sender == RemoveAnimationFrame)
        {
            if (selected < 0 || selected >= frames.Length) return;
            frames = frames.Where((_, index) => index != selected).ToArray();
            regions=regions.Where((_,index)=>index!=selected).ToArray();
            holds=holds.Where((_,index)=>index!=selected).ToArray();
            markers=markers.Where((_,index)=>index!=selected).ToArray();
            selected = Math.Min(selected, frames.Length - 1);
        }
        else if (sender == MoveAnimationFrameUp || sender == MoveAnimationFrameDown)
        {
            var next = selected + (sender == MoveAnimationFrameUp ? -1 : 1);
            if (selected < 0 || selected >= frames.Length || next < 0 || next >= frames.Length) return;
            frames = frames.ToArray(); // Undo snapshots retain the original order.
            (frames[selected], frames[next]) = (frames[next], frames[selected]);
            (regions[selected],regions[next])=(regions[next],regions[selected]);
            (holds[selected],holds[next])=(holds[next],holds[selected]);
            (markers[selected],markers[next])=(markers[next],markers[selected]);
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

        var proposedClip = frames.Length == 0 ? null :
            new SceneSpriteAnimation(frames, rate, loop, motion, pingPong, reverse,regions.Any(r=>r.HasValue)?regions:null,SceneSpriteAnimation.NormalizeHolds(holds),SceneSpriteAnimation.NormalizeMarkers(markers));
        if (selectedClip is not null && AnimationNeedsDependencyCheck(selectedClip, proposedClip))
        {
            if (_currentProject is not {} project) return;
            _confirming = true;
            try
            {
                var issue = await AnimationDependencyIssueAsync(project, scene, entity, selectedClip, proposedClip);
                if (!ReferenceEquals(project, _currentProject) || !ReferenceEquals(scene, _currentScene) ||
                    _selectedEntityId != entity.Id || _fixedObjects.Contains(entity.Id) || _groupSelection.Length > 1 ||
                    _switching || _saving || SelectedAnimation(entity)?.Id != selectedClip.Id)
                { SetStatus(EditorLocalization.Get("AnimationEditScopeChanged"), warning:true); return; }
                if (issue is not null) { SetStatus(issue, warning:true); return; }
            }
            finally { _confirming = false; }
        }
        CommitAnimationEntity(scene, WriteSelectedAnimation(entity, proposedClip), selected);
    }
}
