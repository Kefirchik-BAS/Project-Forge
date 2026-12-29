using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Replace exact shared image paths in legacy and marked named clips, without changing serialized animation structure.</summary>
    private async Task VerifyAnimationSpriteSwapAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Animation atlas replacement");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string source="Assets/Sprites/animation-old.png",target="Assets/Sprites/animation-new.png",
            small="Assets/Sprites/animation-small.png",other="Assets/Sprites/animation-other.png";
        void Image(string path,int size,SKColor color)
        {
            using var bitmap=new SKBitmap(size,size);bitmap.Erase(color);
            using var image=SKImage.FromBitmap(bitmap);using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,path),data.ToArray());
        }
        Image(source,16,SKColors.Blue);Image(target,32,SKColors.Green);Image(small,4,SKColors.Red);Image(other,16,SKColors.Purple);
        var idle=Guid.NewGuid();var run=Guid.NewGuid();var end=Guid.NewGuid();var marker=new AnimationFrameMarker(Guid.NewGuid(),"step");
        var crop=new TileSourceRect(8,8,8,8);
        var library=new SceneAnimationLibrary(idle,[
            new(idle,"Idle",new([source,other,source],12,true,Regions:[crop,null,null],Holds:[3,1,2],Markers:[marker,null,null])),
            new(run,"Move",new([source,other],18,true,MotionOnly:true,Reverse:true,Regions:[crop,null])),
            new(end,"Finish",new([other],8,false),idle)],run);
        ForgeSceneEntity Make(string name,string path)=>ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(10,15,30,1,2)),path);
        var modern=library.Write(SceneBox2D.Write(Make("Twin",other),new SceneBox2D(22,31)));
        var legacyClip=new SceneSpriteAnimation([source,other],8,true,MotionOnly:true,PingPong:true);
        var legacy=legacyClip.Write(Make("Twin",source));
        var plain=Make("Plain",source);
        var locked=modern with{Id=Guid.NewGuid(),Name="Locked"};
        var unrelated=Make("Unrelated",other);
        await _projectService.SaveSceneAsync(project,scene with{Entities=[plain,legacy,modern,locked,unrelated]});
        await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        _fixedObjects.Add(locked.Id);RefreshHierarchy(modern.Id);
        var selection=SelectedIds();byte[] saved=File.ReadAllBytes(before.SceneFilePath),manifest=File.ReadAllBytes(project.ProjectFilePath);
        byte[] sourceBytes=File.ReadAllBytes(Path.Combine(directory,source)),targetBytes=File.ReadAllBytes(Path.Combine(directory,target));
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||!SelectedIds().SequenceEqual(selection)||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(Path.Combine(directory,source)).SequenceEqual(sourceBytes))
                throw new Exception("Unapproved animation replacement changed authored state.");
        }
        OnFloatingResourceBrowserClick(this,new RoutedEventArgs());
        var browser=_floatingResourceBrowser??throw new Exception("Resource browser unavailable.");
        var catalog=Find<ListBox>(browser,"ResourceResults");
        await Until(()=>catalog.Items.OfType<ProjectResourceEntry>().Any(row=>row.RelativePath==source),"Animation source not listed.");
        catalog.SelectedItem=catalog.Items.OfType<ProjectResourceEntry>().Single(row=>row.RelativePath==source);
        async Task<SpriteSwapWindow> Open()
        {
            Click(Find<Button>(browser,"ResourceSpriteSwap"));
            await Until(()=>browser.OwnedWindows.OfType<SpriteSwapWindow>().Any(w=>w.IsVisible),"Animation replacement dialog unavailable.");
            return browser.OwnedWindows.OfType<SpriteSwapWindow>().Single(w=>w.IsVisible);
        }
        CheckBox Include(SpriteSwapWindow w)=>Find<CheckBox>(w,"SpriteSwapIncludeAnimation");
        Button Apply(SpriteSwapWindow w)=>Find<Button>(w,"SpriteSwapApply");
        string Report(SpriteSwapWindow w)=>Find<SelectableTextBlock>(w,"SpriteSwapReport").Text??"";
        async Task Inspect(SpriteSwapWindow w,string path,bool allow)
        {
            var list=Find<ListBox>(w,"SpriteSwapTargets");
            list.SelectedItem=list.Items.OfType<ProjectResourceEntry>().Single(row=>row.RelativePath==path);
            var check=Find<Button>(w,"SpriteSwapInspect");
            await Until(()=>check.IsEnabled,"Animation review unavailable.");
            Click(check);
            await Until(()=>check.IsEnabled&&Apply(w).IsEnabled==allow&&Report(w).Contains(path),"Animation review did not finish.");
        }
        async Task Finish(SpriteSwapWindow w,string action)
        {
            Click(Find<Button>(w,action));await Until(()=>!w.IsVisible&&!_confirming&&IsEnabled,"Animation replacement did not close.");
        }
        SceneSpriteAnimation Replaced(SceneSpriteAnimation clip)=>clip with{Frames=clip.Frames.Select(path=>path==source?target:path).ToArray()};
        void VerifyResult(ForgeSceneManifest actual)
        {
            var m=actual.Entities.Single(e=>e.Id==modern.Id);var l=actual.Entities.Single(e=>e.Id==legacy.Id);
            var next=SceneAnimationLibrary.Read(m)!;var old=SceneAnimationLibrary.Read(l)!;
            if(ForgeSceneSprite2D.ReadAssetPath(m)!=other||ForgeSceneSprite2D.ReadAssetPath(l)!=target||
                ForgeSceneSprite2D.ReadAssetPath(actual.Entities.Single(e=>e.Id==plain.Id))!=target||
                m.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion!=9||
                l.Components.Single(c=>c.TypeId==SceneSpriteAnimation.TypeId).SchemaVersion!=3||
                next.DefaultId!=idle||next.MovingId!=run||next.Clips.Length!=library.Clips.Length||
                next.Clips.Zip(library.Clips).Any(pair=>pair.First.Id!=pair.Second.Id||pair.First.Name!=pair.Second.Name||
                    pair.First.NextId!=pair.Second.NextId||!pair.First.Clip.SameAuthoredClip(Replaced(pair.Second.Clip)))||
                !old.Default.Clip.SameAuthoredClip(Replaced(legacyClip))||old.DefaultId!=SceneAnimationLibrary.LegacyId||
                SceneBox2D.Read(m)!=SceneBox2D.Read(modern)||ForgeSceneTransform2D.Read(m)!=ForgeSceneTransform2D.Read(modern)||
                !SceneAnimationLibrary.Read(actual.Entities.Single(e=>e.Id==locked.Id))!.Default.Clip.SameAuthoredClip(library.Default.Clip))
                throw new Exception("Animation paths, stable metadata, exact crops or independent data did not survive replacement.");
        }
        try
        {
            var dialog=await Open();
            if(Include(dialog).IsChecked==true)throw new Exception("Animation replacement opted in by default.");
            await Inspect(dialog,small,true); // Static plain sprite fits, animated objects are excluded.
            Include(dialog).IsChecked=true;Click(Apply(dialog));
            await Until(()=>dialog.IsVisible&&!Apply(dialog).IsEnabled,"Changing animation opt-in accepted stale review.");
            await Inspect(dialog,small,false);
            if(!Report(dialog).Contains(EditorLocalization.Get("SpriteSwapRegionBlocked"))||!Report(dialog).Contains(idle.ToString()))
                throw new Exception("Frame-only crop incompatibility or clip UUID not disclosed.");
            await Inspect(dialog,target,true);
            if(!Report(dialog).Contains(idle.ToString())||!Report(dialog).Contains(run.ToString())||
                !Report(dialog).Contains(EditorLocalization.Get("SpriteSwapProtected")))
                throw new Exception("Exact clip/frame or lock preview missing.");
            await Task.Delay(100);CaptureTestWindow(dialog,"animation-sprite-swap");
            await Finish(dialog,"SpriteSwapCancel");Unchanged();

            dialog=await Open();Include(dialog).IsChecked=true;await Inspect(dialog,target,true);
            Image(target,32,SKColors.Yellow);
            await Finish(dialog,"SpriteSwapApply");Unchanged();
            File.WriteAllBytes(Path.Combine(directory,target),targetBytes);

            dialog=await Open();Include(dialog).IsChecked=true;await Inspect(dialog,target,true);
            await Finish(dialog,"SpriteSwapApply");
            var after=_currentScene!;VerifyResult(after);
            if(!HasChanges||!UndoMenu.IsEnabled||!SelectedIds().SequenceEqual(selection)||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest)||
                !File.ReadAllBytes(Path.Combine(directory,target)).SequenceEqual(targetBytes))
                throw new Exception("Animation replacement wrote files early or lost selection/history.");
            foreach(var entity in before.Entities)
            {
                var next=after.Entities.Single(e=>e.Id==entity.Id);
                if(entity.Id==locked.Id||entity.Id==unrelated.Id)
                {if(!ReferenceEquals(entity,next))throw new Exception("Protected/untargeted entity changed.");continue;}
                if(!entity.Components.Select(c=>c.TypeId).SequenceEqual(next.Components.Select(c=>c.TypeId))||
                    !entity.Components.Where(c=>c.TypeId!="forge.sprite2d"&&c.TypeId!=SceneSpriteAnimation.TypeId)
                        .SequenceEqual(next.Components.Where(c=>c.TypeId!="forge.sprite2d"&&c.TypeId!=SceneSpriteAnimation.TypeId)))
                    throw new Exception("Replacement modified other components or their ordering.");
            }
            MoveHistory(false);Unchanged();MoveHistory(true);
            if(!ReferenceEquals(after,_currentScene))throw new Exception("Animation replacement redo failed.");
        }
        finally{CloseFloatingResourceBrowser();}
        if(!await SaveCurrentAsync())throw new Exception("Animation replacement save failed.");
        await ShowProjectAsync(_currentProject!);VerifyResult(_currentScene!);
    }
}
