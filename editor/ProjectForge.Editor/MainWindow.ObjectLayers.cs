using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Open the same object editor from the inspector.</summary>
    private void OnEditObjectLayersButton(object? sender, Avalonia.Interactivity.RoutedEventArgs args) => OnEditObjectLayers();

    /// <summary>Apply a confirmed layer edit as one scene history entry.</summary>
    private async void OnEditObjectLayers()
    {
        if(!TryInspectorHeaderTarget(out var scene,out var entity)||_currentProject is not {} project||
            _fixedObjects.Contains(entity.Id)||_runtimeService is not null||_boundPreviewBusy||_hierarchyDrag is not null)return;
        var id=entity.Id;
        Bitmap? bitmap=ForgeSceneSprite2D.ReadAssetPath(entity) is string path?GetSpriteBitmap(path):null;
        var dialog=new ObjectLayerEditorWindow(entity,bitmap,TryComponentSpriteBounds(entity,out var basis)?basis:null);
        (ForgeSceneEntity Entity,SceneBox2D? Box)? result;
        _confirming=true;
        try{result=await dialog.ShowDialog<(ForgeSceneEntity Entity,SceneBox2D? Box)?>(this);}
        finally{_confirming=false;}
        if(result is not {} edit||!TryInspectorHeaderTarget(out var current,out var actual)||
            !ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,current)||actual.Id!=id||
            _fixedObjects.Contains(id)||_runtimeService is not null||_boundPreviewBusy||
            !InspectorTransformRules.IsValid(ForgeSceneTransform2D.Read(edit.Entity)))return;
        var updated = SceneBox2D.Read(entity)==edit.Box?edit.Entity:SceneBox2D.Write(edit.Entity, edit.Box);
        if (ForgeSceneTransform2D.Read(updated) == ForgeSceneTransform2D.Read(entity) &&
            SceneBox2D.Read(updated) == SceneBox2D.Read(entity) &&
            SceneLighting2D.Read(updated) == SceneLighting2D.Read(entity) &&
            SceneShadow2D.Read(updated) == SceneShadow2D.Read(entity) &&
            SceneTriggerZone2D.Read(updated)==SceneTriggerZone2D.Read(entity)) return;
        var entities=scene.Entities.Select(e=>e.Id==id?updated:e).ToArray();
        try { ProjectService.ValidateLinkedPrefabScene(entities);SceneLighting2D.Validate(entities);SceneShadow2D.Validate(entities);SceneTriggerZone2D.ValidateScene(entities); }
        catch(InvalidDataException error){SetStatus(error.Message,warning:true);return;}
        RememberScene();
        _currentScene = scene with { Entities = entities };
        RefreshHierarchy(id);
        SetStatus(EditorLocalization.Get("ShapeSaved"));
    }
}
