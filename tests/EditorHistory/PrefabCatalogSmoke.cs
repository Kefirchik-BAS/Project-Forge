using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Input.Raw;
using Avalonia.Interactivity;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Review actual saved branch visuals, reject stale source/dependency revisions, then place through the existing tool.</summary>
    private async Task VerifyPrefabCatalogAsync(DirectoryInfo root,bool favoritesOnly=false)
    {
        const string asset="Assets/Sprites/catalog-sprite.png";
        var project=await _projectService.CreateAsync(root.FullName,favoritesOnly?"Prefab favorites catalog":"Prefab catalog");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        string assetPath=Path.Combine(directory,asset);
        using(var input=Avalonia.Platform.AssetLoader.Open(new Uri("avares://ProjectForge.Editor/Assets/project-forge-icon.png")))
        using(var output=File.Create(assetPath))input.CopyTo(output);
        byte[] imageBytes=File.ReadAllBytes(assetPath);
        var parent=ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Root"},
            new ForgeTransform2D(10,20,12,1,1)),asset);
        var child=ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Child",ParentId=parent.Id},
            new ForgeTransform2D(110,40,25,1.3,1)),asset);
        if(favoritesOnly)child=SceneBox2D.Write(child,new SceneBox2D(24,16));
        string branchName=favoritesOnly?"Catalog Z branch":"Catalog branch",singleName=favoritesOnly?"Catalog A single":"Catalog single";
        string branch=await _projectService.CreateBranchPrefabAsync(project,branchName,[parent,child],parent.Id);
        string single=await _projectService.CreatePrefabAsync(project,singleName,parent);
        string path=Path.Combine(directory,"Prefabs",branch);byte[] source=File.ReadAllBytes(path);
        await ShowProjectAsync(project);project=_currentProject!;var baseline=_currentScene!;
        byte[] saved=File.ReadAllBytes(baseline.SceneFilePath);ResetHistory();RefreshPrefabs(single);
        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Window window,string name)=>Find<Button>(window,name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        async Task<PrefabCatalogWindow> Open(bool linked=false)
        {
            PrefabCatalogButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>OwnedWindows.OfType<PrefabCatalogWindow>().Any(w=>w.IsVisible),"Prefab catalog did not open");
            var window=OwnedWindows.OfType<PrefabCatalogWindow>().Single(w=>w.IsVisible);
            await Until(()=>window.GetVisualDescendants().OfType<Control>().Any(c=>c.Name=="PrefabCatalogSearch"),"Catalog layout missing");
            Find<ComboBox>(window,"PrefabCatalogKind").SelectedIndex=linked?1:2;
            Find<TextBox>(window,"PrefabCatalogSearch").Text=linked?"single":"branch";
            await Until(()=>Find<ListBox>(window,"PrefabCatalogRows").SelectedItem is PrefabCatalogRow row&&row.File==(linked?single:branch)&&
                Find<Button>(window,linked?"PrefabCatalogLinked":"PrefabCatalogPlace").IsEnabled,
                "Exact catalog review did not become available");
            return window;
        }
        void Unchanged()
        {
            if(!ReferenceEquals(baseline,_currentScene)||HasChanges||UndoMenu.IsEnabled||
                !File.ReadAllBytes(baseline.SceneFilePath).SequenceEqual(saved))
                throw new Exception("Catalog preview/cancel changed authored state");
        }
        async Task CloseCatalog(PrefabCatalogWindow window)
        {
            Click(window,"PrefabCatalogCancel");
            await Until(()=>!window.IsVisible&&!_confirming,"Catalog cancel did not complete");
        }
        await Until(()=>SceneCanvas.Bounds.Width>200&&SceneCanvas.Bounds.Height>200,"Scene layout missing");
        var point=new Point(SceneCanvas.Bounds.Width*.6,SceneCanvas.Bounds.Height*.42);
        var at=SceneCanvas.TranslatePoint(point,this)!.Value;
        var pointer=new Pointer(911,PointerType.Mouse,true);
        void Place()=>SceneCanvas.RaiseEvent(new PointerPressedEventArgs(SceneCanvas,pointer,this,at,2,
            new PointerPointProperties(RawInputModifiers.LeftMouseButton,PointerUpdateKind.LeftButtonPressed),KeyModifiers.None,1));

        var catalog=await Open();
        if(favoritesOnly)
        {
            var branchEntry=new ProjectResourceEntry(ProjectResourceKind.Prefab,"Catalog branch","Prefabs/"+branch);
            var singleEntry=new ProjectResourceEntry(ProjectResourceKind.Prefab,"Catalog single","Prefabs/"+single);
            Click(catalog,"PrefabCatalogFavorite");
            await Until(()=>_resourceFavorites?.Contains(branchEntry)==true&&Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,
                "Prefab favorite did not preserve the exact review.");
            Find<ComboBox>(catalog,"PrefabCatalogKind").SelectedIndex=0;
            Find<TextBox>(catalog,"PrefabCatalogSearch").Text="";
            var sorted=Find<ListBox>(catalog,"PrefabCatalogRows");
            await Until(()=>sorted.Items.OfType<PrefabCatalogRow>().Select(row=>row.File).SequenceEqual(new[]{single,branch})&&
                Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,"Default file order did not present both templates.");
            Find<ComboBox>(catalog,"PrefabCatalogSort").SelectedIndex=2;
            await Until(()=>sorted.Items.OfType<PrefabCatalogRow>().Select(row=>row.File).SequenceEqual(new[]{branch,single})&&
                sorted.SelectedItem is PrefabCatalogRow selected&&selected.File==branch&&Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,
                "Largest-first template sorting did not use authored object counts.");
            var component=Find<ComboBox>(catalog,"PrefabCatalogComponent");
            component.SelectedIndex=Array.IndexOf(PrefabComponentCoverage.Types,"forge.collider2d.box")+1;
            var filtered=Find<ListBox>(catalog,"PrefabCatalogRows");
            await Until(()=>filtered.Items.OfType<PrefabCatalogRow>().Count()==1&&filtered.Items.OfType<PrefabCatalogRow>().First().File==branch&&
                filtered.Items.OfType<PrefabCatalogRow>().First().Coverage?.Single(c=>c.Type=="forge.collider2d.box").Count==1&&
                Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,"Component filter did not use authored object coverage.");
            component.SelectedIndex=0;
            await Until(()=>filtered.Items.OfType<PrefabCatalogRow>().Select(row=>row.File).SequenceEqual(new[]{branch,single})&&
                Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,"Clearing component filter did not restore both rows.");
            Find<CheckBox>(catalog,"PrefabCatalogFavoriteOnly").IsChecked=true;
            var rows=Find<ListBox>(catalog,"PrefabCatalogRows");
            await Until(()=>rows.Items.OfType<PrefabCatalogRow>().Count()==1&&rows.Items.OfType<PrefabCatalogRow>().First().File==branch&&Find<Button>(catalog,"PrefabCatalogPlace").IsEnabled,
                "Favorite-only filter did not use resource-bookmark identity.");
            await Until(()=>rows.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Bounds.Height>0&&
                x.Text?.Contains("★  "+branchName)==true),"Bookmarked template row did not render.");
            await Task.Delay(150);CaptureTestWindow(catalog,"studio-group-dashboard-prefab-favorites");
            await CloseCatalog(catalog);Unchanged();
            catalog=await Open();
            if(Find<Button>(catalog,"PrefabCatalogFavorite").Content as string!=EditorLocalization.Get("DockUnstar")||
                _resourceFavorites?.Contains(singleEntry)==true)throw new Exception("Bookmarks leaked or were lost on cancel.");
            Click(catalog,"PrefabCatalogFavorite");await Until(()=>_resourceFavorites?.Contains(branchEntry)==false,"Could not remove favorite.");
            await CloseCatalog(catalog);Unchanged();return;
        }
        await Until(()=>Find<Canvas>(catalog,"PrefabCatalogPreview").Children.Count==2,"Saved branch preview missing markers");
        if(Find<Canvas>(catalog,"PrefabCatalogPreview").GetVisualDescendants().OfType<Image>().Count()!=2||
            !Find<ListBox>(catalog,"PrefabCatalogDependencies").Items.OfType<string>().Any(t=>t.Contains(asset))||
            Find<Button>(catalog,"PrefabCatalogLinked").IsEnabled)
            throw new Exception("Branch preview/dependencies or linked classification incorrect");
        await Task.Delay(100);CaptureTestWindow(catalog,"prefab-visual-catalog");
        File.WriteAllBytes(path,source.Concat(new byte[]{32}).ToArray());
        Click(catalog,"PrefabCatalogPlace");
        await Until(()=>Find<TextBlock>(catalog,"PrefabCatalogStatus").Text==EditorLocalization.Get("PrefabCatalogStale"),"Stale catalog source was not rejected");
        if(!catalog.IsVisible||_prefabPlacement is not null)throw new Exception("Stale catalog armed placement");
        await CloseCatalog(catalog);File.WriteAllBytes(path,source);Unchanged();

        catalog=await Open();Click(catalog,"PrefabCatalogPlace");
        await Until(()=>!catalog.IsVisible&&_prefabPlacement?.Reviewed is not null&&!_switching,"Catalog placement not armed");
        File.WriteAllBytes(assetPath,imageBytes.Concat(new byte[]{32}).ToArray());Place();
        await Until(()=>_prefabPlacement is null&&!_switching,"Stale dependency placement did not finish");
        File.WriteAllBytes(assetPath,imageBytes);Unchanged();

        catalog=await Open();Click(catalog,"PrefabCatalogPlace");
        await Until(()=>!catalog.IsVisible&&_prefabPlacement?.Reviewed is not null&&!_switching,"Current review placement not armed");
        Place();
        await Until(()=>_currentScene!.Entities.Length==baseline.Entities.Length+2&&!_switching,"Catalog branch placement failed");
        var placed=_currentScene!.Entities[^2..];var placedRoot=placed.Single(e=>e.ParentId is null);
        var placedChild=placed.Single(e=>e.ParentId==placedRoot.Id);
        var rootPose=ForgeSceneTransform2D.Read(placedRoot);var childPose=ForgeSceneTransform2D.Read(placedChild);
        if(placedRoot.Id==parent.Id||placedChild.Id==child.Id||Math.Abs(childPose.PositionX-rootPose.PositionX-100)>1e-8||
            Math.Abs(childPose.PositionY-rootPose.PositionY-20)>1e-8||!UndoMenu.IsEnabled||
            !File.ReadAllBytes(path).SequenceEqual(source)||!File.ReadAllBytes(assetPath).SequenceEqual(imageBytes))
            throw new Exception("Catalog placement lost pose/identity/source bytes");
        MoveHistory(false);Unchanged();

        catalog=await Open(true);Click(catalog,"PrefabCatalogLinked");
        await Until(()=>!catalog.IsVisible&&_prefabPlacement?.Reviewed is not null&&!_switching,"Catalog linked placement not armed");
        Place();
        await Until(()=>_currentScene!.Entities.Length==baseline.Entities.Length+1&&!_switching,"Catalog linked placement failed");
        if(_currentScene!.Entities[^1].PrefabInstance is null)throw new Exception("Catalog lost linked source metadata");
        MoveHistory(false);Unchanged();
    }
}
