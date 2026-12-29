using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using SkiaSharp;

namespace ProjectForge.Editor;
public partial class MainWindow
{
    /// <summary>Exercise actual floating In-scene resource filter, exact usage counts, nonhierarchy selection and live history.</summary>
    private async Task VerifyLiveResourceUsageAsync(DirectoryInfo root)
    {
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name) where T:Control=>
            parent.GetLogicalDescendants().OfType<T>().Single(x=>x.Name==name);
        async Task Until(Func<bool> done,string error)
        {
            for(int i=0;i<250;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        var material=new ForgeMaterial{Id=Guid.NewGuid(),Name="Usage material",Tint="#88AAFF"};
        var project=(await _projectService.CreateAsync(root.FullName,"Live resource usages")) with{Materials=[material]};
        await _projectService.SaveAsync(project);var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string shared="Assets/Sprites/shared.png",frameOnly="Assets/Sprites/frame-only.png",
            hudOnly="Assets/Sprites/hud-only.png",tileOnly="Assets/Sprites/tile-only.png",
            baseOnly="Assets/Sprites/base-only.png",unused="Assets/Sprites/unused.png";
        foreach(string path in new[]{shared,frameOnly,hudOnly,tileOnly,baseOnly,unused})
        {
            using var bitmap=new SKBitmap(16,16);bitmap.Erase(SKColors.Blue);
            using var image=SKImage.FromBitmap(bitmap);using var data=image.Encode(SKEncodedImageFormat.Png,100);
            File.WriteAllBytes(Path.Combine(directory,path),data.ToArray());
        }
        ForgeSceneEntity Sprite(string path,bool enabled=true)=>ForgeSceneSprite2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Twin",Enabled=enabled},path);
        var a=SceneMaterials.Assign(new SceneSpriteAnimation([shared,frameOnly,frameOnly],9,true).Write(Sprite(shared)),material);
        var b=new SceneSpriteAnimation([shared],8,true).Write(Sprite(baseOnly,false));
        HudImage Icon(string path,double x)=>new(){Id=Guid.NewGuid(),Text="Icon",AssetPath=path,Anchor=HudAnchor.TopLeft,
            OffsetX=x,OffsetY=12,Width=40,Height=40,FontSize=12,Color="#FFFFFF"};
        var images=new[]{Icon(shared,12),Icon(hudOnly,68)};
        var tiles=new[]{new TileCell(0,0,tileOnly,false,0),new TileCell(0,0,tileOnly,false,3),new TileCell(1,0,shared,true,2)};
        var authored=new SceneTileMap(32,tiles).Write(SceneHud.Write(scene with{Entities=[a,b]},HudDocument.Empty with{Images=images}));
        await _projectService.SaveSceneAsync(project,authored);await ShowProjectAsync(project);
        project=_currentProject!;var before=_currentScene!;
        _hiddenObjects.Add(a.Id);_fixedObjects.Add(a.Id);RefreshHierarchy(b.Id);
        byte[] saved=File.ReadAllBytes(before.SceneFilePath),manifest=File.ReadAllBytes(project.ProjectFilePath);
        var materialKey=ProjectResourceCatalog.MaterialKey(material.Id);
        var index=SceneResourceUsageIndex.For(before);
        if(index[shared]!=new SceneResourceUse(Objects:2,BaseSprites:1,Frames:2,HudImages:1,Tiles:1)||
            index[frameOnly]!=new SceneResourceUse(Objects:1,Frames:2)||
            index[hudOnly]!=new SceneResourceUse(HudImages:1)||index[tileOnly]!=new SceneResourceUse(Tiles:2)||
            index[baseOnly]!=new SceneResourceUse(Objects:1,BaseSprites:1)||
            index[materialKey]!=new SceneResourceUse(Objects:1,Materials:1)||index.ContainsKey(unused)||
            index.ContainsKey(shared.ToUpperInvariant())||!ReferenceEquals(index,SceneResourceUsageIndex.For(before)))
            throw new Exception("Live usage index counts or exact case identity incorrect.");
        var moved=before with{Entities=before.Entities.Select(e=>e.Id==a.Id?
            ForgeSceneTransform2D.Write(e,new ForgeTransform2D(72,81,12,2,1)):e).ToArray()};
        var movedIndex=SceneResourceUsageIndex.For(moved);
        if(ReferenceEquals(movedIndex,index)||!index.Keys.ToHashSet().SetEquals(movedIndex.Keys)||
            index.Any(pair=>movedIndex[pair.Key]!=pair.Value))
            throw new Exception("Pose revision usage cache incorrect.");
        void Unchanged()
        {
            if(!ReferenceEquals(before,_currentScene)||UndoMenu.IsEnabled||HasChanges||
                !_hiddenObjects.SetEquals(new[]{a.Id})||!_fixedObjects.SetEquals(new[]{a.Id})||
                !File.ReadAllBytes(before.SceneFilePath).SequenceEqual(saved)||!File.ReadAllBytes(project.ProjectFilePath).SequenceEqual(manifest))
                throw new Exception("Resource discovery changed authored scene, protection or files.");
        }

        var panels=CapturePanels();
        OnFloatingResourceBrowserClick(this,new RoutedEventArgs());
        var browser=_floatingResourceBrowser??throw new Exception("Floating usage browser unavailable.");
        var view=browser.Browser;
        var list=Find<ListBox>(browser,"ResourceResults");
        var filter=Find<CheckBox>(browser,"ResourceSceneOnly");
        var details=Find<TextBlock>(browser,"ResourceDetails");
        var uses=Find<Button>(browser,"ResourceUses");
        string[] Paths()=>list.Items.OfType<ProjectResourceEntry>().Select(e=>e.RelativePath).ToArray();
        bool SharedRow(int count)=>list.GetVisualDescendants().OfType<TextBlock>().Any(x=>
            x.Text is {} label&&label.StartsWith("×"+count+"   ",StringComparison.Ordinal)&&label.EndsWith("shared.png",StringComparison.Ordinal));
        void Select(string path)=>list.SelectedItem=list.Items.OfType<ProjectResourceEntry>().Single(e=>e.RelativePath==path);
        async Task Review(string path,SceneResourceUse count)
        {
            Select(path);
            await Until(()=>view.Selected?.RelativePath==path&&details.Text!.Contains(SceneResourceUsageIndex.Describe(ProjectResourceKind.Sprite,count))&&
                uses.IsVisible&&uses.IsEnabled,"Live resource detail/action incorrect for "+path);
        }
        try
        {
            await view.LocateAsync(ProjectResourceKind.Sprite,shared);
            await Until(()=>view.Selected?.RelativePath==shared,"Resource locate unavailable.");
            filter.IsChecked=true;
            var expected=new[]{shared,frameOnly,hudOnly,tileOnly,baseOnly};
            await Until(()=>Paths().ToHashSet().SetEquals(expected),"In-scene filter omitted frame/HUD/tile-only resources.");
            await Review(shared,index[shared]);
            await Until(()=>SharedRow(5),"Initial shared reference count not visible.");
            await Task.Delay(100);CaptureTestWindow(browser,"live-resource-usages");
            Click(uses);
            if(!SelectedIds().ToHashSet().SetEquals(new[]{a.Id,b.Id}))throw new Exception("Sprite base/frame object users not exact.");
            await Review(frameOnly,index[frameOnly]);Click(uses);
            if(_selectedEntityId!=a.Id)throw new Exception("Frame-only user not selected.");
            foreach(var path in new[]{hudOnly,tileOnly})
            {
                await Review(path,index[path]);Click(uses);
                if(_selectedEntityId!=a.Id||StatusText.Text?.Contains(EditorLocalization.Get("DockUseObjectOnly"))!=true)
                    throw new Exception("Non-hierarchy usage changed selection or was not explained.");
            }
            Unchanged();

            // Change the unsaved live draft only: remove frame-only/HUD-only/tile-only references and then undo.
            RememberScene();
            var actor=before.Entities.Single(e=>e.Id==a.Id);
            var revised=SceneAnimationLibrary.Read(actor)!.Default.Clip with{Frames=[shared,shared]};
            var live=before with{Entities=before.Entities.Select(e=>e.Id==actor.Id?revised.Write(e):e).ToArray()};
            live=SceneHud.Write(live,SceneHud.Read(live) with{Images=[images[0]]});
            _currentScene=new SceneTileMap(32,[tiles[2]]).Write(live);
            RefreshHierarchy(selectionIds:[a.Id]);
            await Until(()=>Paths().ToHashSet().SetEquals(new[]{shared,baseOnly}),"Live filter did not remove obsolete uses.");
            await Review(shared,new SceneResourceUse(Objects:2,BaseSprites:1,Frames:3,HudImages:1,Tiles:1));
            await Until(()=>SharedRow(6),"Live shared row count did not refresh.");
            MoveHistory(false);
            await Until(()=>Paths().ToHashSet().SetEquals(expected),"Undo did not restore live usage index.");
            await Review(frameOnly,index[frameOnly]);
            await Until(()=>SharedRow(5),"Undo did not restore visible row count.");Unchanged();

            await view.LocateAsync(ProjectResourceKind.Material,materialKey);
            await Until(()=>view.Selected?.Identity==material.Id,"Material resource unavailable.");
            filter.IsChecked=true;
            await Until(()=>Paths().SequenceEqual(new[]{materialKey})&&details.Text!.Contains(SceneResourceUsageIndex.Describe(ProjectResourceKind.Material,index[materialKey])),
                "Material In-scene semantics changed.");
            Click(uses);
            if(_selectedEntityId!=a.Id)throw new Exception("Material user selection changed.");
            Unchanged();
        }
        finally{CloseFloatingResourceBrowser();ApplyPanelProfile(panels);}
    }
}
