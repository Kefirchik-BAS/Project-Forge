using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>A compact, scene-local authoring recipe, not a proof of playable reachability or export readiness.</summary>
    private bool CanOpenFirstLevelChecklist() => CanCreatePrototypeShape() && !_brushMode && !_stampMode &&
        _currentScene is not null;

    private void OnFirstLevelChecklistClick(object? sender, RoutedEventArgs args)
    {
        if (!CanOpenFirstLevelChecklist() || _currentProject is not {} project || _currentScene is not {} scene) return;
        var playerId = ScenePlayer.Read(scene).Id;
        var player = scene.Entities.FirstOrDefault(e => e.Id == playerId);
        bool playerReady = CanCreatePrototypeGoal(scene);
        bool cameraReady = playerReady && SceneCamera.Read(scene).Target == player!.Id;
        SceneBox2D? body = playerReady ? SceneBox2D.Read(player!) : null;
        var obstacles = new List<ForgeSceneEntity>();
        var pickups = new List<ForgeSceneEntity>();
        var finishes = new List<ForgeSceneEntity>();
        // Read actual enabled components and reciprocal layers, not localized object names.
        foreach (var e in scene.Entities)
        {
            if (!e.Enabled || e.Id == player?.Id || SceneBox2D.Read(e) is not {} box ||
                body is not {} actor || !actor.CanCollide(box)) continue;
            if (!box.IsTrigger && !box.Dynamic && !box.Platformer && !box.Moving && !box.OneWay) obstacles.Add(e);
            else if (box.IsTrigger && box.TriggerAction == 1) pickups.Add(e);
            else if (box.IsTrigger && box.TriggerAction == 3) finishes.Add(e);
        }
        int count = (cameraReady ? 1 : 0) + (obstacles.Count > 0 ? 1 : 0) +
            (pickups.Count > 0 ? 1 : 0) + (finishes.Count > 0 ? 1 : 0);
        var menu = new ContextMenu { MaxHeight = 460, Placement = PlacementMode.BottomEdgeAlignedLeft };
        bool Current() => CanOpenFirstLevelChecklist() && ReferenceEquals(project,_currentProject) &&
            ReferenceEquals(scene,_currentScene);
        void ActionRow(string name, string label, Action action, bool enabled = true)
        {
            var item = new MenuItem { Name = name, Header = label, IsEnabled = enabled };
            item.Click += (_,_) =>
            {
                if (!menu.IsOpen || !item.IsEnabled || !Current()) return;
                menu.Close();
                if (Current()) action();
            };
            menu.Items.Add(item);
        }
        void Locate(Guid id)
        {
            // Same selection/framing path as the scene object finder; do not unhide or unlock anything.
            if (!scene.Entities.Any(e => e.Id == id)) return;
            RefreshHierarchy(id);
            if (ProjectHierarchyPanel.IsEffectivelyVisible && _leftRailMode is not (LeftRailMode.All or LeftRailMode.Hierarchy))
                SetLeftRailMode(LeftRailMode.Hierarchy);
            FocusSelection();
        }
        void Guide(string key)
        {
            SceneCanvas.Focus();
            SetStatus(EditorLocalization.Get(key));
        }
        void OpenRole(GameObjectRole? preferred=null)=>_ = ShowGameObjectWizardAsync(project,scene,preferred);
        void Role(string suffix, List<ForgeSceneEntity> entities, string missingKey,GameObjectRole? create=null)
        {
            if (entities.Count > 0)
                ActionRow("FirstLevel"+suffix, EditorLocalization.Format("FirstLevelFound",
                    EditorLocalization.Get("FirstLevel"+suffix),entities.Count), () => Locate(entities[0].Id));
            else
                ActionRow("FirstLevel"+suffix, EditorLocalization.Get(missingKey), () =>
                {
                    if(create.HasValue)OpenRole(create);
                    else Guide(missingKey);
                });
        }
        menu.Items.Add(new MenuItem { Name="FirstLevelSummary", IsEnabled=false,
            Header=EditorLocalization.Format("FirstLevelSummary",count) });
        ActionRow("FirstLevelCreateObject",EditorLocalization.Get("GameObjectWizardTitle"),()=>OpenRole());
        if(scene.Entities.Count(e=>SceneTriggerZone2D.Read(e).HasValue)<SceneTriggerZone2D.Limit)
            ActionRow("FirstLevelCreateZone",EditorLocalization.Get("GameObjectIndependentZone"),()=>OpenRole(GameObjectRole.IndependentZone));
        if(CanAuthorGamePlayer(scene))
            ActionRow("FirstLevelReusePlayer",EditorLocalization.Get("LevelPlayerReuse"),()=>_ = ReuseLevelPlayerAsync(project,scene));
        ActionRow("FirstLevelMap",EditorLocalization.Get("SceneConnections"),()=>OnSceneConnectionsClick(this,new RoutedEventArgs()),SceneConnectionsButton.IsEnabled);
        if(playerReady)
            ActionRow("FirstLevelPortal",EditorLocalization.Get("GameObjectPortal")+"…",()=>OpenRole(GameObjectRole.Portal));
        if (cameraReady)
            ActionRow("FirstLevelPlayer", EditorLocalization.Get("FirstLevelPlayerFound"), () => Locate(player!.Id));
        else if (FirstPlayerCandidate(scene) && SceneTileMap.Read(scene).Cells.Count==0)
            ActionRow("FirstLevelPlayer", EditorLocalization.Get("FirstPlayerCreate"), () => CreateFirstPlayerAtCenter(project,scene));
        else if(CanAuthorGamePlayer(scene))
            ActionRow("FirstLevelPlayer",EditorLocalization.Get("GameObjectCreatePlayer"),()=>OpenRole(GameObjectRole.Player));
        else
            ActionRow("FirstLevelPlayer", EditorLocalization.Get("FirstLevelPlayerMissing"), () =>
            {
                if (player is not null) Locate(player.Id);
                Guide("FirstLevelPlayerMissing");
            });
        Role("Obstacle",obstacles,"GameObjectCreateObstacle",GameObjectRole.Block);
        ActionRow("FirstLevelRoom",EditorLocalization.Get("RoomLayoutTitle"),()=>OnRoomLayoutClick(this,new RoutedEventArgs()));
        Role("Pickup",pickups,playerReady?"GameObjectCreatePickup":"FirstLevelPickupNeedsPlayer",playerReady?GameObjectRole.Pickup:null);
        Role("Finish",finishes,playerReady?"GameObjectCreateFinish":"FirstLevelFinishNeedsPlayer",playerReady?GameObjectRole.Finish:null);
        var configure=new MenuItem{Name="FirstLevelConfigure",Header=EditorLocalization.Get("GameObjectConfigureGame")};
        void Configure(string key,Action action,bool available=true)
        {
            var item=new MenuItem{Header=EditorLocalization.Get(key),IsEnabled=available};
            item.Click+=(_,_)=>{if(menu.IsOpen&&item.IsEnabled&&Current()){menu.Close();if(Current())action();}};
            configure.Items.Add(item);
        }
        Configure("GameSystemsTitle",()=>OnGameSystemsClick(this,new RoutedEventArgs()),CanOpenGameSystems());
        Configure("MechanicsTitle",()=>OnMechanicsClick(this,new RoutedEventArgs()));
        Configure("GraphEditor",()=>OnSceneGraphClick(this,new RoutedEventArgs()));
        Configure("HudEditor",()=>OnSceneHudClick(this,new RoutedEventArgs()));
        Configure("InventorySlotsTitle",()=>OnInventorySlotsClick(this,new RoutedEventArgs()),CanOpenInventorySlots());
        Configure("SessionDefaultsTitle",()=>OnSessionDefaultsClick(this,new RoutedEventArgs()),CanOpenSessionDefaults());
        Configure("ControlMapTitle",()=>OnSceneControlMapClick(this,new RoutedEventArgs()));
        Configure("GameBriefingTitle",()=>OnGameBriefingClick(this,new RoutedEventArgs()),SceneGameBriefingButton.IsEnabled);
        Configure("GameEndingTitle",()=>OnGameEndingClick(this,new RoutedEventArgs()),SceneGameEndingButton.IsEnabled);
        Configure("StudioProject",()=>OnStudioProjectClick(this,new RoutedEventArgs()));
        menu.Items.Add(configure);
        menu.Items.Add(new Separator());
        ActionRow("FirstLevelRun",EditorLocalization.Get("FirstLevelRun"), () => OnRunClick(this,new RoutedEventArgs()),RunPreviewButton.IsEnabled);
        if(project.DefaultScene is Guid start&&start!=scene.SceneId)
            ActionRow("FirstLevelRunStartup",EditorLocalization.Get("FirstLevelRunStartup"),()=>StartCurrentPreview(null,fromStartup:true),RunPreviewButton.IsEnabled);
        ActionRow("FirstLevelSave",EditorLocalization.Get("FirstLevelSave"), () => OnSaveProjectClick(this,new RoutedEventArgs()),HasChanges);
        ActionRow("FirstLevelExport",EditorLocalization.Get("FirstLevelExport"), () => OnExportGame(this,new RoutedEventArgs()),!_exportFlowActive);
        menu.Items.Add(new MenuItem { Name="FirstLevelDisclaimer", IsEnabled=false,
            Header=new TextBlock { Text=EditorLocalization.Get("FirstLevelDisclaimer"), MaxWidth=340, TextWrapping=Avalonia.Media.TextWrapping.Wrap } });
        menu.Closed+=(_,_)=>Dispatcher.UIThread.Post(()=>
        {
            if(ReferenceEquals(FirstLevelChecklistButton.ContextMenu,menu)&&!menu.IsOpen)
                FirstLevelChecklistButton.ContextMenu=null;
        },DispatcherPriority.Loaded);
        FirstLevelChecklistButton.ContextMenu=menu;
        menu.Open(FirstLevelChecklistButton);
    }
}
