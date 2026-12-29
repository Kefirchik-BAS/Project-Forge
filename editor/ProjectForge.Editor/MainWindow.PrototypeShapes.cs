using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Creation is a new ordinary authoring action; do not interrupt a runtime, another modal or pointer gesture.</summary>
    private bool CanCreatePrototypeShape()=>CanUseSceneSelectionSets()&&!_bindingBusy&&!_importingSprites&&
        _currentScene is {} scene&&ScenePrimitives3D.Read(scene).Length==0&&
        SceneCanvas.Bounds.Width>0&&SceneCanvas.Bounds.Height>0;

    /// <summary>Expose the shortcut in an empty scene without expanding the hierarchy permanently.</summary>
    private void RefreshPrototypeShapeAvailability()
    {
        bool available=_currentScene is {} scene&&scene.Entities.Length==0&&ScenePrimitives3D.Read(scene).Length==0;
        if(PrototypeShapeButton is not null)PrototypeShapeButton.IsVisible=available;
        if(SceneEmptyText is not null)SceneEmptyText.Text=EditorLocalization.Get(available?"EmptyScenePrototypeHint":"EmptySceneHint");
    }

    /// <summary>Choose an original shape from the existing hierarchy; a dismissed menu performs no file or scene action.</summary>
    private void OnPrototypeShapeMenuClick(object? sender,RoutedEventArgs args)
    {
        if(!CanCreatePrototypeShape()||_currentProject is not {} project||_currentScene is not {} scene)return;
        var menu=new ContextMenu();
        foreach(var shape in Enum.GetValues<PrototypeShape>())
        {
            var item=new MenuItem{Name="PrototypeShape"+shape,Header=EditorLocalization.Get(PrototypeShapeAsset.ActionKey(shape))};
            ToolTip.SetTip(item,EditorLocalization.Get("PrototypeShapeHelp"));
            item.Click+=(_,_)=>{menu.Close();CreatePrototypeShape(shape,project,scene);};
            menu.Items.Add(item);
        }
        PrototypeShapeButton.ContextMenu=menu;menu.Open(PrototypeShapeButton);
    }

    /// <summary>The permanent File submenu uses precisely the same creation path.</summary>
    private void OnPrototypeShapeClick(object? sender,RoutedEventArgs args)
    {
        if(sender is MenuItem{Tag:string tag}&&Enum.TryParse<PrototypeShape>(tag,out var shape)&&Enum.IsDefined(shape)&&
            _currentProject is {} project&&_currentScene is {} scene)CreatePrototypeShape(shape,project,scene);
    }

    /// <summary>Publish one new original PNG, then add a single ordinary Sprite2D at the current snapped viewport center.</summary>
    private void CreatePrototypeShape(PrototypeShape shape,ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        if(!CanCreatePrototypeShape()||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            !Enum.IsDefined(shape))return;
        if(PlacementTransform(new Point(SceneCanvas.Bounds.Width/2,SceneCanvas.Bounds.Height/2),_snapAlways) is not {} pose)return;
        string? path=null;
        try
        {
            path=PrototypeShapeAsset.Create(Path.GetDirectoryName(project.ProjectFilePath)!,shape);
            // The local resource is deliberately independent of scene history; don't delete it if later placement fails.
            if(!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
                !IsUsableSpriteAsset(path)||!SceneSpriteRegion.Pixels(GetSpriteBitmap(path),null).HasValue)
            {
                SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);return;
            }
            var name=EditorLocalization.Format("PrototypeObjectName",EditorLocalization.Get(PrototypeShapeAsset.NameKey(shape)),scene.Entities.Length+1);
            var entity=ForgeSceneTransform2D.Write(WithLibrarySprite(CreateSceneEntity(name),path,null),pose);
            RememberScene();_currentScene=scene with{Entities=scene.Entities.Append(entity).ToArray()};
            // Select the reusable resource, but keep the new object and hierarchy controls in view.
            // RefreshSpriteAssets already clears a filename filter when necessary.
            RefreshSpriteAssets(path, revealSelection:false);RefreshHierarchy(entity.Id);
            if(_resourceDock is {} dock)_=dock.RefreshAsync();
            if(_floatingResourceBrowser?.Browser is {} browser)_=browser.RefreshAsync();
            SetStatus(EditorLocalization.Format("PrototypeShapeCreated",path));
        }
        catch(Exception error)
        {
            ReportError(EditorLocalization.Get("PrototypeShapeTitle"),error);
            if(path is not null&&ReferenceEquals(scene,_currentScene))
                SetStatus(EditorLocalization.Format("PrototypeAssetOnly",path),warning:true);
        }
    }
}
