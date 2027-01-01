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
        StudioSpriteTools.ContextMenu?.Close();
        StudioSpriteTools.ContextMenu=null;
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
                ("GroupSpriteSizeTitle",GroupSpriteSizeMenu,OnGroupSpriteSizeClick),
                ("GroupPivotTitle",GroupPivotMenu,OnGroupPivotClick),
                ("GroupVariationTitle",GroupVariationMenu,OnGroupVariationClick),
                ("GroupFormationTitle",GroupFormationMenu,OnGroupFormationClick),
                ("GroupBoundsLayoutTitle",GroupBoundsLayoutMenu,OnGroupBoundsLayoutClick));
            Category("StudioSelectionAppearance",
                ("GroupAppearanceTitle",GroupAppearanceMenu,OnGroupAppearanceClick),
                ("GroupDrawOrderTitle",GroupAppearanceMenu,OnGroupDrawOrderClick),
                ("GroupMaterialsTitle",GroupMaterialsMenu,OnGroupMaterialsClick),
                ("GroupAnimationTitle",GroupAnimationMenu,OnGroupAnimationClick),
                ("GroupPlaybackTitle",GroupAnimationPlaybackMenu,OnGroupAnimationPlaybackClick),
                ("GroupAnimationRemoveTitle",GroupAnimationRemoveMenu,OnGroupAnimationRemoveClick),
                ("GroupEffectEditTitle",GroupEffectEditMenu,OnGroupEffectEditClick),
                ("GroupEffectTitle",GroupEffectMenu,OnGroupEffectClick));
            Category("StudioSelectionPhysics",
                ("GroupColliderTitle",GroupColliderMenu,OnGroupColliderClick),
                ("GroupZoneTitle",GroupZoneMenu,OnGroupTriggerZoneClick),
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
        Add("BatchSpriteTitle",CanOpenViewportSpriteBatch,OnViewportSpriteBatchClick);
        Add("PrefabCatalog",()=>PrefabCatalogButton.IsEnabled,OnPrefabCatalogClick);
        Add("StudioCreateImport",()=>true,OnImportSpriteClick);
        return menu;
    }

    /// <summary>Expose existing sprite tools at the viewport with an explicit, exact source.</summary>
    private ContextMenu? CreateViewportSpriteTools()
    {
        if(!CanOpenViewportAuthoringTools()||_currentProject is not {} project||_currentScene is not {} scene)return null;
        var source=(SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath;
        var region=_assetRegion;
        var menu=new ContextMenu();
        bool SameScene()=>CanOpenViewportAuthoringTools()&&ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene);
        bool SameSource()=>SameScene()&&source is not null&&
            StringComparer.Ordinal.Equals(source,(SpriteAssetsList.SelectedItem as SpriteAssetEntry)?.AssetPath)&&_assetRegion==region&&IsUsableSpriteAsset(source);
        MenuItem Command(string key,string title,Func<bool> available,Action<RoutedEventArgs> run)
        {
            var item=new MenuItem{Tag=key,Header=title,IsEnabled=available()};
            item.Click+=(_,args)=>{if(available())run(args);};
            return item;
        }
        var filename=source is null?"":Path.GetFileName(source);
        if(filename.Length>48)filename=filename[..45]+"…";
        var caption=source is null?EditorLocalization.Get("StudioSpriteNoSource"):EditorLocalization.Format("StudioSpriteSource",filename);
        if(region is {} crop)caption+=" · "+EditorLocalization.Format("TileRegionInfo",crop.X,crop.Y,crop.Width,crop.Height);
        menu.Items.Add(new MenuItem{Tag="StudioSpriteSource",Header=caption,IsEnabled=false});
        menu.Items.Add(Command("StudioSpriteChoose",EditorLocalization.Get("StudioSpriteChoose"),SameScene,
            args=>
            {
                OnFloatingResourceBrowserClick(this,args);
                _floatingResourceBrowser?.Browser.SelectCategory(ProjectResourceKind.Sprite);
                _floatingResourceBrowser?.Browser.FocusSearch();
            }));
        menu.Items.Add(Command("BatchSpriteTitle",EditorLocalization.Get("BatchSpriteTitle"),()=>SameScene()&&CanOpenViewportSpriteBatch(),
            args=>OnViewportSpriteBatchClick(this,args)));
        menu.Items.Add(Command("PickSprite",EditorLocalization.Get("PickSprite"),()=>SameScene()&&PickSpriteButton.IsEnabled,
            args=>OnPickSpriteClick(this,args)));
        menu.Items.Add(new Separator());
        menu.Items.Add(Command("PlaceSprite",EditorLocalization.Get("PlaceSprite"),()=>SameSource()&&PlaceSpriteButton.IsEnabled,args=>OnPlaceSpriteClick(this,args)));
        menu.Items.Add(Command("StudioSpriteCollider",EditorLocalization.Get(StampColliderInput.IsChecked==true?"StudioSpriteColliderOn":"StudioSpriteColliderOff"),
            ()=>SameSource()&&StampColliderInput.IsEnabled,_=>StampColliderInput.IsChecked=StampColliderInput.IsChecked!=true));
        menu.Items.Add(Command("PaintSprite",EditorLocalization.Get("PaintSprite"),()=>SameSource()&&PaintSpriteButton.IsEnabled,args=>OnPaintSpriteClick(this,args)));
        var shapes=new MenuItem{Tag="StudioSpriteStamp",Header=EditorLocalization.Get("StudioSpriteStamp"),IsEnabled=SameSource()&&StampSpriteButton.IsEnabled};
        string[] labels=["StampShapeRectangle","StampShapeOutline","StampShapeLine","StampShapeChecker"];
        for(int i=0;i<labels.Length;i++)
        {
            int shape=i;
            shapes.Items.Add(Command(labels[i],EditorLocalization.Get(labels[i]),()=>SameSource()&&StampShapeInput.IsEnabled&&StampSpriteButton.IsEnabled,args=>
            {
                StampShapeInput.SelectedIndex=shape;
                OnStampSpriteClick(this,args);
            }));
        }
        menu.Items.Add(shapes);
        menu.Items.Add(Command("EraseSprite",EditorLocalization.Get("EraseSprite"),()=>SameSource()&&EraseSpriteButton.IsEnabled,args=>OnEraseSpriteClick(this,args)));
        return menu;
    }

    /// <summary>Open sprite tools beside the view; this never arms or edits a tool until a command is chosen.</summary>
    private void OnStudioSpriteTools(object? sender,RoutedEventArgs args)
    {
        var menu=CreateViewportSpriteTools();
        if(menu is null)return;
        StudioSpriteTools.ContextMenu=menu;menu.Open(StudioSpriteTools);
    }

    /// <summary>Cancel the active sprite or prefab operation without mutating the scene.</summary>
    private void OnStudioCancelPlacement(object? sender,RoutedEventArgs args)
    {
        if(_placementAsset is null&&!_spritePickerMode&&_prefabPlacement is null)return;
        CancelSpritePlacement();
        SetStatus(EditorLocalization.Get("SpritePlacementCancelled"));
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
