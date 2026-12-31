using Avalonia.Controls;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Keep the transient scene tool tied to the actual authored selection.</summary>
    private void RefreshViewportSelectionActions(ForgeSceneEntity[] selected)
    {
        StudioCreateActions.ContextMenu?.Close();
        StudioCreateActions.ContextMenu=null;
        StudioSelectionActions.ContextMenu?.Close();
        StudioSelectionActions.ContextMenu=null;
        StudioSelectionActions.IsVisible=selected.Length>0&&_currentScene is not null;
        StudioSelectionActions.Content=selected.Length==1
            ?EditorLocalization.Get("StudioSelectionObject")+" ▾"
            :EditorLocalization.Format("StudioSelectionGroup",selected.Length)+" ▾";
    }

    /// <summary>Only stable authoring contexts may expose or execute selection commands.</summary>
    private bool CanOpenViewportAuthoringTools()=>CanUseResources()&&_layoutOpen&&_currentProject is not null&&
        _currentScene is not null&&_runtimeService is null&&!_boundPreviewBusy&&!_bindingBusy&&!_importingSprites&&
        _placementAsset is null&&_prefabPlacement is null&&!_spritePickerMode&&!_isPanning&&_dragEntityId is null&&_marquee is null&&_brushStroke is null&&
        _eraseOperation is null&&_dockPointer is null&&_hierarchyDrag is null&&_overlayPointer is null;

    /// <summary>Build a selection-specific menu using existing commands, never a second write path.</summary>
    private ContextMenu? CreateViewportSelectionMenu()
    {
        if(!CanOpenViewportAuthoringTools()||_currentProject is not {} project||_currentScene is not {} scene)return null;
        var ids=SelectedIds().ToHashSet();
        if(ids.Count==0||scene.Entities.Count(e=>ids.Contains(e.Id))!=ids.Count)return null;
        bool SameContext()=>CanOpenViewportAuthoringTools()&&ReferenceEquals(project,_currentProject)&&
            ReferenceEquals(scene,_currentScene)&&ids.SetEquals(SelectedIds());
        var menu=new ContextMenu();
        MenuItem Command(string key,Func<bool> available,Action<object?,RoutedEventArgs> handler)
        {
            var item=new MenuItem{Header=EditorLocalization.Get(key),Tag=key};
            item.Click+=(_,args)=>{if(SameContext()&&available())handler(this,args);};
            return item;
        }
        void Add(string key,Control source,Action<object?,RoutedEventArgs> handler)
        {
            if(source.IsEnabled)menu.Items.Add(Command(key,()=>source.IsEnabled,handler));
        }
        void Category(string key,params (string Key,Control Source,Action<object?,RoutedEventArgs> Run)[] commands)
        {
            var category=new MenuItem{Header=EditorLocalization.Get(key),Tag=key};
            foreach(var command in commands)
                if(command.Source.IsEnabled)category.Items.Add(Command(command.Key,()=>command.Source.IsEnabled,command.Run));
            if(category.Items.Count>0)menu.Items.Add(category);
        }

        if(ids.Count==1)
        {
            var entity=scene.Entities.Single(e=>ids.Contains(e.Id));
            Add("MechanicsTitle",WorkspaceMechanicsTool,OnMechanicsClick);
            Add("EditObjectLayers",EditObjectLayersButton,OnEditObjectLayersButton);
            Add("InspectorReadyAppearance",InspectorReadyAppearance,OnReadySpriteClick);
            Add("ObjectSourcesTitle",InspectorObjectSources,OnObjectResourceSourcesClick);
            Add("InspectorObjectScriptsLabel",InspectorObjectScripts,OnInspectorObjectScriptsClick);
            if(InspectorLogicAdd.IsEnabled)
            {
                var logic=new MenuItem{Header=EditorLocalization.Get("InspectorLogicAddLabel"),Tag="InspectorLogicAddLabel"};
                foreach(var choice in InspectorLogicChoices(scene,entity,SameContext))logic.Items.Add(choice);
                menu.Items.Add(logic);
            }
            Add("NewAnimationClipTitle",NewAnimationClipButton,OnNewAnimationClipClick);
            Add("AnimationReuseTitle",AnimationReuseButton,OnAnimationReuseClick);
            if(CanSelectSimilarSceneObjects())
                menu.Items.Add(Command("SimilarSceneTitle",CanSelectSimilarSceneObjects,OnSceneSimilarSelectionClick));
            if(InspectorHeaderEnabled.IsEnabled)
                menu.Items.Add(Command(entity.Enabled?"StudioSelectionDisableObject":"StudioSelectionEnableObject",
                    ()=>InspectorHeaderEnabled.IsEnabled,(_,_)=>SetSingleObjectRuntimeEnabled(!entity.Enabled)));
        }
        else
        {
            Category("StudioSelectionStructure",
                ("HierarchyGroupTitle",HierarchyGroupMenu,OnHierarchyGroupClick),
                ("GroupRenameTitle",GroupRenameMenu,OnGroupRenameClick),
                ("GroupTransformTitle",GroupTransformMenu,OnGroupTransformClick),
                ("GroupPivotTitle",GroupPivotMenu,OnGroupPivotClick),
                ("GroupVariationTitle",GroupVariationMenu,OnGroupVariationClick),
                ("GroupFormationTitle",GroupFormationMenu,OnGroupFormationClick));
            Category("StudioSelectionAppearance",
                ("GroupAppearanceTitle",GroupAppearanceMenu,OnGroupAppearanceClick),
                ("GroupMaterialsTitle",GroupMaterialsMenu,OnGroupMaterialsClick),
                ("GroupAnimationTitle",GroupAnimationMenu,OnGroupAnimationClick),
                ("GroupPlaybackTitle",GroupAnimationPlaybackMenu,OnGroupAnimationPlaybackClick),
                ("GroupAnimationRemoveTitle",GroupAnimationRemoveMenu,OnGroupAnimationRemoveClick),
                ("GroupEffectEditTitle",GroupEffectEditMenu,OnGroupEffectEditClick),
                ("GroupEffectTitle",GroupEffectMenu,OnGroupEffectClick));
            Category("StudioSelectionPhysics",
                ("GroupColliderTitle",GroupColliderMenu,OnGroupColliderClick),
                ("GroupColliderRemoveTitle",GroupColliderRemoveMenu,OnGroupColliderRemoveClick),
                ("GroupColliderCopyTitle",GroupColliderCopyMenu,OnGroupColliderCopyClick),
                ("GroupGeometryTitle",GroupColliderGeometryMenu,OnGroupColliderGeometryClick),
                ("GroupPhysicsTitle",GroupPhysicsMenu,OnGroupPhysicsClick));
            Category("StudioSelectionLogic",
                ("GroupBindingTitle",GroupBindingMenu,OnGroupBindingClick),
                ("GroupBindingRemoveTitle",GroupBindingRemoveMenu,OnGroupBindingRemoveClick),
                ("GroupParameterTitle",GroupParameterMenu,OnGroupParameterClick),
                ("GroupEnableTitle",GroupEnableMenu,OnGroupEnableClick),
                ("GroupDisableTitle",GroupDisableMenu,OnGroupDisableClick));
        }
        // Selection navigation remains useful even if all selected objects are protected from editing.
        if(CanUseSceneSelectionSets())
        {
            var selection=new MenuItem{Header=EditorLocalization.Get("StudioSelectionNavigation"),Tag="StudioSelectionNavigation"};
            selection.Items.Add(Command("ComponentQueryTitle",CanUseSceneSelectionSets,OnComponentQueryClick));
            selection.Items.Add(Command("SelectionCombineTitle",CanUseSceneSelectionSets,OnSceneSelectionCombineClick));
            selection.Items.Add(Command("SceneSelectionSetsManage",CanUseSceneSelectionSets,OnSceneSelectionSetsManageClick));
            menu.Items.Add(selection);
        }
        if(menu.Items.Count==0)menu.Items.Add(new MenuItem{Header=EditorLocalization.Get("StudioSelectionUnavailable"),IsEnabled=false});
        return menu;
    }

    /// <summary>One creation path from the scene, including the existing asset and prefab catalogues.</summary>
    private ContextMenu? CreateViewportCreationMenu()
    {
        if(!CanOpenViewportAuthoringTools()||_currentProject is not {} project||_currentScene is not {} scene)return null;
        var menu=new ContextMenu();
        bool SameScene()=>CanOpenViewportAuthoringTools()&&ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene);
        void Add(string key,Func<bool> available,Action<object?,RoutedEventArgs> command)
        {
            if(!available())return;
            var item=new MenuItem{Tag=key,Header=EditorLocalization.Get(key)};
            item.Click+=(_,args)=>{if(SameScene()&&available())command(this,args);};
            menu.Items.Add(item);
        }
        Add("StudioCreateEmpty",()=>HierarchyAddPrimary.IsEnabled,OnAddObjectClick);
        Add("PrototypeGalleryTitle",CanCreatePrototypeShape,OnPrototypeGalleryClick);
        Add("RoomLayoutTitle",CanCreatePrototypeShape,OnRoomLayoutClick);
        Add("PrefabCatalog",()=>PrefabCatalogButton.IsEnabled,OnPrefabCatalogClick);
        Add("StudioCreateImport",()=>true,OnImportSpriteClick);
        return menu;
    }

    /// <summary>Open the available scene creation actions without changing the current selection or project.</summary>
    private void OnStudioCreateActions(object? sender,RoutedEventArgs args)
    {
        var menu=CreateViewportCreationMenu();
        if(menu is null)return;
        StudioCreateActions.ContextMenu=menu;menu.Open(StudioCreateActions);
    }

    /// <summary>Open the compact menu beside the existing viewport controls.</summary>
    private void OnStudioSelectionActions(object? sender,RoutedEventArgs args)
    {
        var menu=CreateViewportSelectionMenu();
        if(menu is null)return;
        StudioSelectionActions.ContextMenu=menu;
        menu.Open(StudioSelectionActions);
    }
}
