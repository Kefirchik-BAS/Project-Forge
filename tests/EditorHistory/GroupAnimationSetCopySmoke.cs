using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Exercise the existing group animation dialog's whole-set mode, exact assets and per-target internal remaps.</summary>
    private async Task VerifyGroupAnimationSetCopyAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Group animation set");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string frame="Assets/Sprites/group-set-frame.png",targetBase="Assets/Sprites/group-set-base.png",
            unavailable="Assets/Sprites/group-set-missing.png";
        void Image(string path,SKColor color)
        {
            using var bitmap=new SKBitmap(32,16);bitmap.Erase(color);
            using var image=SKImage.FromBitmap(bitmap);using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,path),data.ToArray());
        }
        Image(frame,SKColors.Blue);Image(targetBase,SKColors.Green);
        byte[] baseBytes=File.ReadAllBytes(Path.Combine(directory,targetBase)),frameBytes=File.ReadAllBytes(Path.Combine(directory,frame));
        ForgeSceneEntity Sprite(string name,string path=frame)=>ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},path);
        var idle=Guid.NewGuid();var pulse=Guid.NewGuid();
        var marker=new AnimationFrameMarker(Guid.NewGuid(),"Flash");
        var original=new SceneAnimationLibrary(idle,
        [
            new(pulse,"Pulse",new([frame,frame],17,false,MotionOnly:true,Reverse:true,
                Regions:[new TileSourceRect(0,0,16,16),new TileSourceRect(16,0,16,16)],Holds:[2,3],Markers:[marker,null]),idle),
            new(idle,"Idle",new([frame],8,true))
        ],pulse);
        var source=original.Write(Sprite("Source"));
        var a=Sprite("Target A",targetBase);var b=Sprite("Target B",targetBase);
        var existing=original.Write(Sprite("Has animation"));var missing=Sprite("Missing base",unavailable);
        var hidden=Sprite("Hidden");var locked=Sprite("Locked");
        string prefab=await _projectService.CreatePrefabAsync(project,"Linked set target",Sprite("Linked"));
        var linked=await _projectService.InstantiateLinkedPrefabAsync(project,prefab);
        // Playback review updates only eligible exact clip IDs; a completion transition cannot become an accidental loop.
        var timing=GroupAnimationPlaybackPlan.Review([source,existing,a],new(GroupAnimationPlaybackScope.All,PercentRate:200,Loop:true),new HashSet<Guid>());
        if(timing.Changes.Count!=2||timing.ChangedClips!=2||timing.Skipped!=3||
            timing.Changes.Values.Any(entity=>SceneAnimationLibrary.Read(entity) is not {} revised||revised.DefaultId!=idle||
                revised.MovingId!=pulse||revised.Default.Clip.FramesPerSecond!=16||
                revised.Find(pulse)!.NextId!=idle||!revised.Find(pulse)!.Clip.SameAuthoredClip(original.Find(pulse)!.Clip)))
            throw new Exception("Group playback changed transition, marker, or an incompatible clip.");
        var moving=GroupAnimationPlaybackPlan.Review([source,existing],new(GroupAnimationPlaybackScope.Moving,AbsoluteRate:9,Reverse:false),new HashSet<Guid>());
        foreach(var entity in moving.Changes.Values)
        {
            var revised=SceneAnimationLibrary.Read(entity)!;var changed=revised.Find(pulse)!;
            if(revised.DefaultId!=idle||revised.MovingId!=pulse||changed.NextId!=idle||changed.Clip.FramesPerSecond!=9||changed.Clip.Reverse||
                !changed.Clip.HoldValues().SequenceEqual(new[]{2,3})||changed.Clip.MarkerAt(0)?.Id!=marker.Id||
                !changed.Clip.VisualFrames.SequenceEqual(original.Find(pulse)!.Clip.VisualFrames)||revised.Default.Clip.FramesPerSecond!=8)
                throw new Exception("Moving playback edit lost exact library state.");
        }
        var legacySource=new SceneSpriteAnimation([frame],10,true).Write(Sprite("Legacy"));
        var legacyEdit=GroupAnimationPlaybackPlan.Review([legacySource,source],new(GroupAnimationPlaybackScope.Default,AbsoluteRate:11),new HashSet<Guid>());
        if(legacyEdit.Changes[legacySource.Id].Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion!=1||
           SceneSpriteAnimation.Read(legacyEdit.Changes[legacySource.Id])?.FramesPerSecond!=11||
           !SceneAnimationLibrary.Read(source)!.Find(pulse)!.Clip.SameAuthoredClip(original.Find(pulse)!.Clip))
            throw new Exception("Group playback silently migrated legacy storage or modified source.");
        await _projectService.SaveSceneAsync(project,scene with{Entities=[source,a,b,existing,missing,hidden,locked,linked]});
        await ShowProjectAsync(project);
        var baseline=_currentScene!;
        byte[] sceneBytes=File.ReadAllBytes(baseline.SceneFilePath);
        var ids=new[]{source.Id,a.Id,b.Id};
        void Select(params Guid[] selection)=>RefreshHierarchy(selectionIds:selection);
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||UndoMenu.IsEnabled||HasChanges||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(sceneBytes))
                throw new Exception("Unapproved whole-set copy changed authored scene.");
        }
        async Task<GroupAnimationCopyWindow> Open(bool whole=true)
        {
            Click(GroupAnimationButton);
            await Until(()=>OwnedWindows.OfType<GroupAnimationCopyWindow>().Any(w=>w.IsVisible),"Animation set dialog unavailable.");
            var dialog=OwnedWindows.OfType<GroupAnimationCopyWindow>().Single(w=>w.IsVisible);
            Find<CheckBox>(dialog,"GroupAnimationWhole").IsChecked=whole;
            return dialog;
        }
        string Report(GroupAnimationCopyWindow dialog)=>Find<SelectableTextBlock>(dialog,"GroupAnimationReport").Text??"";
        async Task Review(GroupAnimationCopyWindow dialog,bool allowed,string expected)
        {
            var review=Find<Button>(dialog,"GroupAnimationReview");
            await Until(()=>review.IsEnabled,"Whole-set review unavailable.");
            Click(review);
            await Until(()=>review.IsEnabled&&Find<Button>(dialog,"GroupAnimationApply").IsEnabled==allowed&&Report(dialog).Contains(expected),
                "Whole-set review not ready: "+expected);
        }
        async Task Finish(GroupAnimationCopyWindow dialog,string key)
        {
            Click(Find<Button>(dialog,key));
            await Until(()=>!dialog.IsVisible&&!_confirming&&IsEnabled,"Whole-set dialog did not close.");
        }

        // Exercise the actual playback editor once: reject invalid input, review exact changes, cancel, then one Undo.
        Select(source.Id,existing.Id,a.Id);
        GroupAppearanceExpander.IsExpanded=true;
        async Task<GroupAnimationPlaybackWindow> OpenPlayback()
        {
            Click(GroupAnimationPlaybackButton);
            await Until(()=>OwnedWindows.OfType<GroupAnimationPlaybackWindow>().Any(w=>w.IsVisible),"Playback window unavailable.");
            return OwnedWindows.OfType<GroupAnimationPlaybackWindow>().Single(w=>w.IsVisible);
        }
        void PlaybackSettings(GroupAnimationPlaybackWindow window)
        {
            Find<ComboBox>(window,"GroupPlaybackScope").SelectedIndex=2;
            Find<ComboBox>(window,"GroupPlaybackRateMode").SelectedIndex=2;
            Find<TextBox>(window,"GroupPlaybackRateValue").Text="999";
            if(Find<Button>(window,"GroupPlaybackApply").IsEnabled)throw new Exception("Invalid animation rate was accepted.");
            Find<TextBox>(window,"GroupPlaybackRateValue").Text="200";
            Find<ComboBox>(window,"GroupPlaybackLoop").SelectedIndex=1;
            if(!Find<Button>(window,"GroupPlaybackApply").IsEnabled)throw new Exception("Valid playback plan was rejected.");
        }
        var playback=await OpenPlayback();PlaybackSettings(playback);
        await Task.Delay(80);CaptureTestWindow(playback,"group-animation-playback");
        Click(Find<Button>(playback,"GroupPlaybackCancel"));
        await Until(()=>!playback.IsVisible&&!_confirming,"Playback cancel did not close.");Unchanged();
        playback=await OpenPlayback();PlaybackSettings(playback);
        Click(Find<Button>(playback,"GroupPlaybackApply"));
        await Until(()=>!playback.IsVisible&&!_confirming,"Playback apply did not close.");
        if(!UndoMenu.IsEnabled||!HasChanges||!SelectedIds().ToHashSet().SetEquals(new[]{source.Id,existing.Id,a.Id})||
            _currentScene!.Entities.Where(e=>e.Id==source.Id||e.Id==existing.Id).Any(e=>SceneAnimationLibrary.Read(e)?.Default.Clip.FramesPerSecond!=16)||
            !ReferenceEquals(_currentScene.Entities.Single(e=>e.Id==a.Id),baseline.Entities.Single(e=>e.Id==a.Id)))
            throw new Exception("Playback window did not apply exact compatible clips once.");
        MoveHistory(false);Unchanged();
        GroupAppearanceExpander.IsExpanded=false;

        Select(source.Id,a.Id,existing.Id,missing.Id,linked.Id);
        var dialog=await Open();
        await Review(dialog,false,EditorLocalization.Get("GroupAnimationWholeExisting"));
        if(!Report(dialog).Contains(EditorLocalization.Get("GroupAnimationWholeTargetAsset"))||
           !Report(dialog).Contains(EditorLocalization.Get("GroupAnimationLinked")))
            throw new Exception("Whole-set target blockers not all visible.");
        await Finish(dialog,"GroupAnimationCancel");Unchanged();
        _hiddenObjects.Add(hidden.Id);Select(source.Id,hidden.Id);
        dialog=await Open();await Review(dialog,false,EditorLocalization.Get("GroupAnimationProtected"));
        await Finish(dialog,"GroupAnimationCancel");Unchanged();_hiddenObjects.Remove(hidden.Id);
        _fixedObjects.Add(locked.Id);Select(source.Id,locked.Id);
        if(GroupAnimationButton.IsEnabled)throw new Exception("Locked group exposed set transfer.");
        _fixedObjects.Remove(locked.Id);Select(ids);

        dialog=await Open(false);
        await Review(dialog,true,"Pulse");
        Find<CheckBox>(dialog,"GroupAnimationWhole").IsChecked=true;
        Click(Find<Button>(dialog,"GroupAnimationApply"));
        if(!dialog.IsVisible)throw new Exception("Old single-clip review authorized whole set.");
        await Finish(dialog,"GroupAnimationCancel");Unchanged();

        dialog=await Open();
        await Review(dialog,true,"Pulse ▶ → Idle");
        if(!Report(dialog).Contains("Idle ★")||!Report(dialog).Contains(targetBase)||
            !Report(dialog).Contains(a.Id.ToString("D"))||!Report(dialog).Contains(b.Id.ToString("D")))
            throw new Exception("Whole set preview omitted internal links or target assets.");
        await Task.Delay(110);CaptureTestWindow(dialog,"group-animation-set-review");
        Image(targetBase,SKColors.Red);
        await Finish(dialog,"GroupAnimationApply");Unchanged();
        if(StatusText.Text?.Contains(EditorLocalization.Get("GroupAnimationChanged"))!=true)
            throw new Exception("Changed target base bytes did not invalidate whole-set confirmation.");
        File.WriteAllBytes(Path.Combine(directory,targetBase),baseBytes);

        dialog=await Open();await Review(dialog,true,"Pulse ▶ → Idle");
        await Finish(dialog,"GroupAnimationApply");
        var after=_currentScene!;
        SceneAnimationLibrary Library(Guid id)=>SceneAnimationLibrary.Read(_currentScene!.Entities.Single(e=>e.Id==id))!;
        var sets=new[]{Library(a.Id),Library(b.Id)};
        var used=original.Clips.Select(c=>c.Id).Append(marker.Id).ToHashSet();
        foreach(var set in sets)
        {
            var copiedIdle=set.Clips.Single(c=>c.Name=="Idle");
            var copiedPulse=set.Clips.Single(c=>c.Name=="Pulse");
            if(set.Clips.Length!=2||set.DefaultId!=copiedIdle.Id||set.MovingId!=copiedPulse.Id||
                copiedPulse.NextId!=copiedIdle.Id||!used.Add(copiedIdle.Id)||!used.Add(copiedPulse.Id)||
                copiedPulse.Clip.MarkerAt(0) is not { } m||m.Name!=marker.Name||!used.Add(m.Id)||
                !copiedPulse.Clip.VisualFrames.SequenceEqual(original.Find(pulse)!.Clip.VisualFrames)||
                !copiedPulse.Clip.HoldValues().SequenceEqual(new[]{2,3})||!copiedPulse.Clip.Reverse||copiedPulse.Clip.Loop)
                throw new Exception("Whole-set identity, payload or transition remap failed.");
        }
        foreach(var entity in baseline.Entities)
        {
            var current=after.Entities.Single(e=>e.Id==entity.Id);
            if(entity.Id!=a.Id&&entity.Id!=b.Id)
            {if(!ReferenceEquals(entity,current))throw new Exception("Whole-set copy altered source/unrelated object.");}
            else if(!current.Components.Where(c=>c.TypeId!=SceneSpriteAnimation.TypeId).SequenceEqual(entity.Components))
                throw new Exception("Whole-set copy changed nonanimation components.");
        }
        if(!HasChanges||!UndoMenu.IsEnabled||!SelectedIds().ToHashSet().SetEquals(ids)||
            !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(sceneBytes)||
            !File.ReadAllBytes(Path.Combine(directory,frame)).SequenceEqual(frameBytes))
            throw new Exception("Whole-set copy implicitly saved or changed frames.");
        MoveHistory(false);Unchanged();MoveHistory(true);
        if(!ReferenceEquals(after,_currentScene)||!await SaveCurrentAsync())throw new Exception("Whole-set redo/save failed.");
        await ShowProjectAsync(_currentProject!);
        for(int i=0;i<2;i++)
        {
            var loaded=Library(i==0?a.Id:b.Id);
            if(loaded.DefaultId!=sets[i].DefaultId||loaded.MovingId!=sets[i].MovingId||
                loaded.Clips.Single(c=>c.Name=="Pulse").NextId!=sets[i].DefaultId||
                loaded.Clips.Single(c=>c.Name=="Pulse").Clip.MarkerAt(0)?.Id!=sets[i].Clips.Single(c=>c.Name=="Pulse").Clip.MarkerAt(0)?.Id)
                throw new Exception("Whole-set internal link IDs did not round-trip.");
        }
    }
}
