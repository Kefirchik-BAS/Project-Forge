using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SkiaSharp;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Review exact base sprite/crop and type matches using the actual Edit menu and palette.</summary>
    private async Task VerifySceneSimilarSelectionAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control owner,string name) where T:Control =>
            owner.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var project=await _projectService.CreateAsync(root.FullName,"Similar scene objects");
        var scene=await _projectService.LoadMainSceneAsync(project);
        const string sheet="Assets/Sprites/similar-sheet.png",other="Assets/Sprites/similar-other.png";
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        using(var bitmap=new SKBitmap(32,16))
        {
            bitmap.Erase(SKColors.Blue);using var image=SKImage.FromBitmap(bitmap);
            using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,sheet),data.ToArray());
            File.WriteAllBytes(Path.Combine(directory,other),data.ToArray());
        }
        ForgeSceneEntity Sprite(string path,TileSourceRect? crop,bool active=true)=>SceneSpriteRegion.Write(
            ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Twin",Enabled=active},path),crop);
        var crop=new TileSourceRect(0,0,16,16);
        var source=Sprite(sheet,crop);var same=Sprite(sheet,crop,false);
        var differentCrop=Sprite(sheet,new TileSourceRect(16,0,16,16));var full=Sprite(sheet,null);
        var differentFile=Sprite(other,crop);var plain=new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Twin"};
        var requirements=new Dictionary<string,bool>{{"forge.sprite2d",true},{"forge.sprite_region2d",false}};
        if(!SceneComponentQueryWindow.Matches(full,requirements) || SceneComponentQueryWindow.Matches(source,requirements) ||
            SceneComponentQueryWindow.Matches(plain,requirements) ||
            !SceneComponentQueryWindow.Combine([same.Id,source.Id],[source.Id,full.Id],1).SequenceEqual(new[]{same.Id,source.Id,full.Id}) ||
            !SceneComponentQueryWindow.Combine([same.Id,source.Id],[source.Id,full.Id],2).SequenceEqual(new[]{same.Id}))
            throw new Exception("Component query confused component presence or duplicate object names");
        await _projectService.SaveSceneAsync(project,scene with{Entities=[source,same,differentCrop,full,differentFile,plain]});
        await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        _hiddenObjects.Add(same.Id);_fixedObjects.Add(same.Id);RefreshHierarchy(source.Id);
        byte[] sceneBytes=File.ReadAllBytes(before.SceneFilePath),projectBytes=File.ReadAllBytes(project.ProjectFilePath);
        var camera=_cameraOffset;double zoom=_cameraZoom;
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||_cameraOffset!=camera||_cameraZoom!=zoom||
                !_hiddenObjects.SetEquals(new[]{same.Id})||!_fixedObjects.SetEquals(new[]{same.Id})||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(sceneBytes)||
                !File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(projectBytes))
                throw new Exception("Similar selection changed authoring state.");
        }
        async Task<SceneSimilarSelectionWindow> Open(bool palette=false)
        {
            if(palette)FilterPalette(PaletteCommands(),"select similar sprite component crop").Single().Execute();
            else SceneSimilarSelectionMenu.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            await Until(()=>OwnedWindows.OfType<SceneSimilarSelectionWindow>().Any(w=>w.IsVisible),"Similar selection unavailable.");
            return OwnedWindows.OfType<SceneSimilarSelectionWindow>().Single(w=>w.IsVisible);
        }
        ComboBox Criteria(SceneSimilarSelectionWindow w)=>Find<ComboBox>(w,"SimilarSceneCriterion");
        Guid[] Rows(SceneSimilarSelectionWindow w)=>Find<ListBox>(w,"SimilarSceneRows").Items.OfType<SimilarSceneRow>().Select(r=>r.Id).ToArray();
        async Task Review(SceneSimilarSelectionWindow w,SimilarSceneKind kind,string? type,Guid[] expected)
        {
            Criteria(w).SelectedItem=Criteria(w).Items.OfType<SimilarSceneCriterion>().Single(c=>c.Kind==kind &&
                (type is null||c.Value==type));
            await Until(()=>Rows(w).SequenceEqual(expected)&&Find<Button>(w,"SimilarSceneApply").IsEnabled,"Wrong exact match preview.");
        }
        async Task Finish(SceneSimilarSelectionWindow w,string button)
        {
            Click(Find<Button>(w,button));
            await Until(()=>!w.IsVisible&&!_confirming&&IsEnabled,"Similar selection did not close.");
        }
        var dialog=await Open();
        await Review(dialog,SimilarSceneKind.SpriteAsset,null,[source.Id,same.Id,differentCrop.Id,full.Id]);
        await Review(dialog,SimilarSceneKind.SpriteRegion,null,[source.Id,same.Id]);
        var protectedRow=Find<ListBox>(dialog,"SimilarSceneRows").Items.OfType<SimilarSceneRow>().Single(r=>r.Id==same.Id);
        if(!protectedRow.State.Contains(EditorLocalization.Get("SceneObjectFindHidden"))||
            !protectedRow.State.Contains(EditorLocalization.Get("SceneObjectFindLocked"))||
            !protectedRow.State.Contains(EditorLocalization.Get("SceneObjectFindDisabled")))
            throw new Exception("Protected/disabled match not disclosed.");
        Find<CheckBox>(dialog,"SimilarSceneExcludeProtected").IsChecked=true;
        await Until(()=>Rows(dialog).SequenceEqual(new[]{source.Id}),"Protected exclusion incorrect.");
        await Finish(dialog,"SimilarSceneCancel");
        if(_selectedEntityId!=source.Id)throw new Exception("Cancel changed selection.");
        Unchanged();
        dialog=await Open(true);
        await Review(dialog,SimilarSceneKind.Component,"forge.sprite2d",[source.Id,same.Id,differentCrop.Id,full.Id,differentFile.Id]);
        await Review(dialog,SimilarSceneKind.SpriteRegion,null,[source.Id,same.Id]);
        await Task.Delay(100);CaptureTestWindow(dialog,"scene-similar-objects");
        await Finish(dialog,"SimilarSceneApply");
        if(!SelectedIds().ToHashSet().SetEquals(new[]{source.Id,same.Id}))throw new Exception("Exact crop selection failed.");
        Unchanged();
        RefreshHierarchy(source.Id);
        dialog=await Open();
        await Review(dialog,SimilarSceneKind.SpriteRegion,null,[source.Id,same.Id]);
        _currentScene=before with{Name=before.Name};
        await Finish(dialog,"SimilarSceneApply");
        try{if(_selectedEntityId!=source.Id)throw new Exception("Stale similarity accepted.");}
        finally{_currentScene=before;}
        Unchanged();
    }
}
