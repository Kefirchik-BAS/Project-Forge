using System.Globalization;
using Avalonia.Interactivity;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    // Inspector-only route draft; selecting a different object reloads its authored route.
    private string _encounterRoute="";
    private bool _encounterRoutePingPong;
    /// <summary>Synchronizes the selected object's decoration controls, including read-only conflicts.</summary>
    private void RefreshDecorBehaviour(ForgeSceneEntity? entity)
    {
        var settings = entity is null ? null : SceneDecorBehaviour.Read(entity);
        bool eligible = entity is not null && SceneBox2D.Read(entity) is null && ScenePlayer.Read(_currentScene).Id != entity.Id;
        DecorMode.SelectedIndex = settings?.Mode switch { "bob" => 1, "orbit" => 2, "input_move" => 3, "patrol" => 4, "chase" => 5, "tile_route" => 6, "session_rotate" => 7, "encounter" => 8, _ => 0 };
        if (settings is { Mode: "patrol" or "chase" } npc)
        {
            DecorMovementSpeed.Text = npc.Rate.ToString("G", CultureInfo.CurrentCulture);
            DecorRadius.Text = npc.Amplitude.ToString("G", CultureInfo.CurrentCulture);
        }
        DecorRotation.Text = (settings is { Mode: "rotate" or "orbit" } rotate ? rotate.Rate : 90).ToString("G", CultureInfo.CurrentCulture);
        DecorFrequency.Text = (settings is { Mode: "bob" } bob ? bob.Rate : 1).ToString("G", CultureInfo.CurrentCulture);
        DecorAmplitude.Text = (settings is { Mode: "bob" } oscillation ? oscillation.Amplitude : 24).ToString("G", CultureInfo.CurrentCulture);
        DecorRadius.Text = (settings is { Mode: "orbit" } orbit ? orbit.Amplitude : 100).ToString("G", CultureInfo.CurrentCulture);
        DecorMovementSpeed.Text = (settings is { Mode: "input_move" or "tile_route" or "encounter" } movement ? movement.Rate : 90).ToString("G", CultureInfo.CurrentCulture);
        if (settings is { Mode: "patrol" or "chase" } npcSettings)
        {
            DecorMovementSpeed.Text = npcSettings.Rate.ToString("G", CultureInfo.CurrentCulture);
            DecorRadius.Text = npcSettings.Amplitude.ToString("G", CultureInfo.CurrentCulture);
        }
        var map = SceneTileMap.Read(_currentScene);
        var pose = entity is null ? ForgeTransform2D.Default : ForgeSceneTransform2D.Read(entity);
        int x = (int)Math.Clamp(Math.Floor(pose.PositionX / map.CellSize + .5), -10000, 10000);
        int y = (int)Math.Clamp(Math.Floor(pose.PositionY / map.CellSize + .5), -10000, 10000);
        int defaultX = SceneTileMap.ValidCell(map.CellSize,x+2,y) ? x+2 : x;
        DecorTileRouteX.Text = (settings is {Mode:"tile_route"} target ? target.TargetCellX : defaultX).ToString(CultureInfo.CurrentCulture);
        DecorTileRouteY.Text = (settings is {Mode:"tile_route"} destination ? destination.TargetCellY : y).ToString(CultureInfo.CurrentCulture);
        DecorTileRoutePadding.Text = (settings?.Padding ?? 8).ToString(CultureInfo.CurrentCulture);
        DecorTileRouteRoundTrip.IsChecked = settings?.RoundTrip ?? false;
        DecorTileRouteFields.IsEnabled = eligible;
        DecorSessionFields.IsEnabled = eligible;
        DecorSessionSpeedSuggestions.Content=DecorSessionAngleSuggestions.Content=null;
        DecorSessionSpeedSuggestions.IsVisible=DecorSessionAngleSuggestions.IsVisible=false;
        DecorSessionSpeed.Text = settings is {Mode:"session_rotate"} session ? session.SpeedKey : "Demo.Speed";
        DecorSessionAngle.Text = settings is {Mode:"session_rotate"} result ? result.AngleKey : "Demo.Angle";
        DecorEncounterFields.IsEnabled=eligible;
        DecorEncounterContact.Content=ProjectItems.L("Настроить игровой контакт","Configure gameplay contact");
        DecorEncounterContact.IsEnabled=eligible&&settings is {Mode:"encounter"}&&entity is {Enabled:true,PrefabInstance:null}&&ScenePlayer.Read(_currentScene).Id.HasValue;
        DecorNpcRelationship.Content=ProjectItems.L("Настроить отношение к игроку","Configure relationship to player");
        DecorNpcRelationship.IsEnabled=DecorEncounterContact.IsEnabled;
        DecorNpcHealth.Content=ProjectItems.L("Настроить здоровье NPC","Configure NPC health");
        DecorNpcHealth.IsEnabled=entity is not null&&settings is {Mode:"encounter"}&&SceneNpcHealth2D.Supports(entity);
        DecorEncounterDistance.Text=(settings is {Mode:"encounter"} encounter?encounter.Amplitude:120).ToString("G",CultureInfo.CurrentCulture);
        _encounterRoute=settings is {Mode:"encounter"} routeSettings?routeSettings.Route:"";
        _encounterRoutePingPong=settings is {Mode:"encounter"} routeMode&&routeMode.RoutePingPong;
        RefreshEncounterRouteDraft();
        DecorEncounterNavigation.IsChecked=settings is {Mode:"encounter",NavigateTiles:true};
        DecorEncounterSpeed.Text=(settings is {Mode:"encounter"} approach?approach.ApproachSpeed:100).ToString("G",CultureInfo.CurrentCulture);
        DecorEncounterRadius.Text=(settings is {Mode:"encounter"} range?range.DetectionRadius:180).ToString("G",CultureInfo.CurrentCulture);
        DecorEncounterStop.Text=(settings is {Mode:"encounter"} stop?stop.StopDistance:24).ToString("G",CultureInfo.CurrentCulture);
        DecorEncounterActivation.Text=settings is {Mode:"encounter"} activation?activation.ActivationKey:"";
        DecorEncounterState.Text=settings is {Mode:"encounter"} state?state.StateKey:"";
        DecorEncounterActivationSuggestions.Content=DecorEncounterStateSuggestions.Content=null;
        DecorEncounterActivationSuggestions.IsVisible=DecorEncounterStateSuggestions.IsVisible=false;
        UpdateDecorFields();
        DecorMode.IsEnabled = DecorRotation.IsEnabled = DecorFrequency.IsEnabled = DecorAmplitude.IsEnabled = DecorRadius.IsEnabled = DecorMovementSpeed.IsEnabled = ApplyDecor.IsEnabled = eligible;
        ClearDecor.IsEnabled = settings.HasValue;
        DecorStatus.Text = EditorLocalization.Get(entity is null ? "DecorSelect" :
            !eligible ? "DecorBlocked" : (settings?.Mode is "orbit" or "input_move" or "chase" or "encounter") && ScenePlayer.Read(_currentScene).Id is null ? "DecorRequiresPlayer" : settings.HasValue ? "DecorConfigured" : "DecorNone");
        if(eligible && entity is not null && settings is {Mode:"tile_route"} route)
        {
            bool found=GetTileRouteGuide(entity,map,route).Status==TileNavigationStatus.Found;
            DecorStatus.Text=EditorLocalization.Get(found?"DecorTileRouteReady":"DecorTileRouteNoPath");
        }
    }

    /// <summary>Only display parameters of the selected mode in the compact inspector.</summary>
    private void UpdateDecorFields()
    {
        bool bob = DecorMode.SelectedIndex == 1, orbit = DecorMode.SelectedIndex == 2, movement = DecorMode.SelectedIndex == 3;
        bool npc = DecorMode.SelectedIndex is 4 or 5, route = DecorMode.SelectedIndex == 6, session = DecorMode.SelectedIndex == 7, encounter = DecorMode.SelectedIndex == 8;
        DecorSessionFields.IsVisible = session;
        DecorEncounterFields.IsVisible=encounter;
        DecorRotationLabel.IsVisible = DecorRotation.IsVisible = !bob && !movement && !npc && !route && !session && !encounter;
        DecorMovementSpeedLabel.IsVisible = DecorMovementSpeed.IsVisible = movement || npc || route || encounter;
        DecorTileRouteFields.IsVisible = route;
        DecorFrequencyLabel.IsVisible = DecorFrequency.IsVisible = DecorAmplitudeLabel.IsVisible = DecorAmplitude.IsVisible = bob;
        DecorRadiusLabel.IsVisible = DecorRadius.IsVisible = orbit || npc;
    }

    /// <summary>Show the actual draft route without silently changing the existing patrol distance.</summary>
    private void RefreshEncounterRouteDraft()
    {
        bool custom=EncounterPatrolRoute.TryParse(_encounterRoute,out var waypoints)&&waypoints.Length>0;
        DecorEncounterDistanceLabel.IsVisible=DecorEncounterDistance.IsVisible=!custom;
        DecorEncounterRouteSummary.Text=custom?EditorLocalization.Format("DecorRouteSummary",waypoints.Length,
            EditorLocalization.Get(_encounterRoutePingPong?"DecorRoutePingPong":"DecorRouteLoop")):EditorLocalization.Get("DecorRouteLegacy");
    }

    /// <summary>Choose and preview a route locally. The inspector's Apply button commits all parameters in one Undo.</summary>
    private async void OnDecorEncounterRouteClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not {} scene||_currentProject is not {} project||_dragEntityId.HasValue||
            _switching||_saving||_confirming||DecorMode.SelectedIndex!=8||ProtectedSelection())return;
        var entity=scene.Entities.SingleOrDefault(e=>e.Id==_selectedEntityId);
        if(entity is null||SceneBox2D.Read(entity) is not null||ScenePlayer.Read(scene).Id==entity.Id)return;
        if(!TryDecorNumber(DecorEncounterDistance.Text,out double fallback)||fallback is <1 or >500)
        {SetStatus(EditorLocalization.Get("DecorInvalid"));return;}
        string originalRoute=_encounterRoute;bool originalMode=_encounterRoutePingPong;
        try
        {
            var window=new EncounterRouteWindow(ForgeSceneTransform2D.Read(entity),originalRoute,originalMode,fallback);
            var choice=await window.ShowDialog<EncounterRouteChoice?>(this);
            if(choice is null||!ReferenceEquals(scene,_currentScene)||!ReferenceEquals(project,_currentProject)||
                _selectedEntityId!=entity.Id||DecorMode.SelectedIndex!=8||_switching||_saving||_confirming||
                ProtectedSelection()||_encounterRoute!=originalRoute||_encounterRoutePingPong!=originalMode)return;
            _encounterRoute=choice.Route;_encounterRoutePingPong=choice.PingPong;
            RefreshEncounterRouteDraft();SetStatus(EditorLocalization.Get("DecorRouteDraft"));
        }
        catch(Exception error)when(error is InvalidDataException or ArgumentException)
        {SetStatus(error.Message);}
    }

    /// <summary>Accepts a single localized decimal separator and rejects non-finite fields.</summary>
    private static bool TryDecorNumber(string? text, out double value) =>
        double.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>Choose a visual goal into the draft inspector only; explicit Apply remains the one scene edit.</summary>
    private async void OnDecorTileRoutePickClick(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not { } scene||_currentProject is not { } project||_dragEntityId.HasValue||
            _switching||_saving||_confirming||DecorMode.SelectedIndex!=6||ProtectedSelection())return;
        var entity=scene.Entities.SingleOrDefault(e=>e.Id==_selectedEntityId);
        if(entity is null||SceneBox2D.Read(entity) is not null||ScenePlayer.Read(scene).Id==entity.Id)return;
        if(!int.TryParse(DecorTileRoutePadding.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int padding)||padding is <0 or >16)
        {SetStatus(EditorLocalization.Get("DecorInvalid"));return;}
        var map=SceneTileMap.Read(scene);
        var pose=ForgeSceneTransform2D.Read(entity);
        int x,y;
        if(!int.TryParse(DecorTileRouteX.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out x)||
            !int.TryParse(DecorTileRouteY.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out y))
        {x=int.MaxValue;y=int.MaxValue;}
        try
        {
            var dialog=new TileRoutePickerWindow(map,Path.GetDirectoryName(project.ProjectFilePath)!,pose,new(x,y),padding);
            var chosen=await dialog.ShowDialog<TileNavigationCell?>(this);
            if(chosen is not { } goal||!ReferenceEquals(scene,_currentScene)||!ReferenceEquals(project,_currentProject)||
                _selectedEntityId!=entity.Id||DecorMode.SelectedIndex!=6||_switching||_saving||_confirming||ProtectedSelection())return;
            DecorTileRouteX.Text=goal.X.ToString(CultureInfo.CurrentCulture);
            DecorTileRouteY.Text=goal.Y.ToString(CultureInfo.CurrentCulture);
            SetStatus(EditorLocalization.Get("RoutePickDraft"));
        }
        catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {SetStatus(error.Message);}
    }

    /// <summary>Explicitly load scene-local authored keys, without changing either draft field or the scene.</summary>
    private async void OnDecorSessionKeysClick(object? sender,RoutedEventArgs args) => await LoadDecorSessionKeysAsync();

    /// <summary>Keep suggestions tied to the exact live scene and selection across asynchronous graph reads.</summary>
    private async Task LoadDecorSessionKeysAsync()
    {
        int mode=DecorMode.SelectedIndex;
        if(_currentScene is not { } scene||_currentProject is not { } project||_selectedEntityId is not Guid entityId||
            !Current())return;
        bool Current()=>ReferenceEquals(scene,_currentScene)&&ReferenceEquals(project,_currentProject)&&
            _selectedEntityId==entityId&&DecorMode.SelectedIndex==mode&&!_dragEntityId.HasValue&&!_switching&&!_saving&&!_confirming&&
            (DecorMode.SelectedIndex==7&&DecorSessionFields.IsEnabled||DecorMode.SelectedIndex==8&&DecorEncounterFields.IsEnabled)&&!ProtectedSelection();
        try
        {
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!Current())return;
            var keys=SceneSessionKeyCatalog.WithDefaults(SceneSessionKeyCatalog.Collect(source?.Document,SceneHud.Read(scene),scene.Entities),project.SessionDefaults);
            if(mode==8)
            {
                var activation=new SessionKeyPicker("DecorEncounterActivationPicker",DecorEncounterActivation);
                var state=new SessionKeyPicker("DecorEncounterStatePicker",DecorEncounterState);
                activation.RefreshKeys(keys);state.RefreshKeys(keys);
                DecorEncounterActivationSuggestions.Content=activation;DecorEncounterStateSuggestions.Content=state;
                DecorEncounterActivationSuggestions.IsVisible=DecorEncounterStateSuggestions.IsVisible=true;return;
            }
            var speed=new SessionKeyPicker("DecorSessionSpeedPicker",DecorSessionSpeed);
            var angle=new SessionKeyPicker("DecorSessionAnglePicker",DecorSessionAngle);
            speed.RefreshKeys(keys);angle.RefreshKeys(keys);
            DecorSessionSpeedSuggestions.Content=speed;DecorSessionAngleSuggestions.Content=angle;
            DecorSessionSpeedSuggestions.IsVisible=DecorSessionAngleSuggestions.IsVisible=true;
        }
        catch(Exception error)when(error is IOException or InvalidDataException or UnauthorizedAccessException)
        {if(Current())SetStatus(error.Message);}
    }

    /// <summary>Writes or removes the selected component as one undoable edit.</summary>
    private void OnDecorBehaviourClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _switching || _confirming || _saving || ProtectedSelection())
            return;
        var entity = scene.Entities.FirstOrDefault(item => item.Id == _selectedEntityId);
        if (entity is null) return;
        var before = SceneDecorBehaviour.Read(entity);
        SceneDecorBehaviour? after;
        if (sender == ClearDecor)
        {
            if (!before.HasValue) return;
            after = null;
        }
        else
        {
            if (SceneBox2D.Read(entity) is not null || ScenePlayer.Read(scene).Id == entity.Id) return;
            if (DecorMode.SelectedIndex == 0 && TryDecorNumber(DecorRotation.Text, out var speed))
                after = new("rotate", speed, 0);
            else if (DecorMode.SelectedIndex == 1 && TryDecorNumber(DecorFrequency.Text, out var frequency) &&
                TryDecorNumber(DecorAmplitude.Text, out var amplitude))
                after = new("bob", frequency, amplitude);
            else if (DecorMode.SelectedIndex == 2 && TryDecorNumber(DecorRotation.Text, out var orbitSpeed) &&
                TryDecorNumber(DecorRadius.Text, out var radius))
                after = new("orbit", orbitSpeed, radius);
            else if (DecorMode.SelectedIndex == 3 && TryDecorNumber(DecorMovementSpeed.Text, out var movementSpeed))
                after = new("input_move", movementSpeed, 0);
            else if (DecorMode.SelectedIndex is 4 or 5 && TryDecorNumber(DecorMovementSpeed.Text, out var npcSpeed) &&
                TryDecorNumber(DecorRadius.Text, out var npcRange) && (DecorMode.SelectedIndex != 5 || ScenePlayer.Read(scene).Id.HasValue))
                after = new(DecorMode.SelectedIndex == 4 ? "patrol" : "chase", npcSpeed, npcRange);
            else if (DecorMode.SelectedIndex == 6 && TryDecorNumber(DecorMovementSpeed.Text,out var routeSpeed) &&
                int.TryParse(DecorTileRouteX.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int x) &&
                int.TryParse(DecorTileRouteY.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int y) &&
                int.TryParse(DecorTileRoutePadding.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out int padding) &&
                SceneTileMap.ValidCell(SceneTileMap.Read(scene).CellSize,x,y))
                after = new("tile_route",routeSpeed,0,x,y,padding,DecorTileRouteRoundTrip.IsChecked==true);
            else if (DecorMode.SelectedIndex == 7)
                after = new("session_rotate",0,0,SpeedKey:DecorSessionSpeed.Text??"",AngleKey:DecorSessionAngle.Text??"");
            else if(DecorMode.SelectedIndex==8&&ScenePlayer.Read(scene).Id.HasValue&&TryDecorNumber(DecorMovementSpeed.Text,out var patrolSpeed)&&
                TryDecorNumber(DecorEncounterDistance.Text,out var patrolDistance)&&TryDecorNumber(DecorEncounterSpeed.Text,out var approachSpeed)&&
                TryDecorNumber(DecorEncounterRadius.Text,out var detectRadius)&&TryDecorNumber(DecorEncounterStop.Text,out var stopDistance))
                after=new("encounter",patrolSpeed,patrolDistance,ApproachSpeed:approachSpeed,DetectionRadius:detectRadius,StopDistance:stopDistance,
                    ActivationKey:DecorEncounterActivation.Text??"",StateKey:DecorEncounterState.Text??"",
                    Route:_encounterRoute,RoutePingPong:_encounterRoutePingPong,NavigateTiles:DecorEncounterNavigation.IsChecked==true);
            else after = null;
            if (after is not { IsValid: true }) { SetStatus(EditorLocalization.Get("DecorInvalid")); return; }
        }
        if(after is {Mode:"encounter",StateKey.Length:>0} encounterState&&scene.Entities.Any(e=>e.Id!=entity.Id&&
            SceneDecorBehaviour.Read(e) is {} other&&(other.Mode=="encounter"&&other.StateKey==encounterState.StateKey||
            other.Mode=="session_rotate"&&(other.SpeedKey==encounterState.StateKey||other.AngleKey==encounterState.StateKey))))
        {SetStatus(EditorLocalization.Get("DecorEncounterKeyConflict"));return;}
        if (before == after) return;
        var updated = after is { } settings ? settings.Write(entity) : SceneDecorBehaviour.Remove(entity);
        if(SceneNpcHealth2D.Read(entity).HasValue&&!SceneNpcHealth2D.Supports(updated))
        {SetStatus(ProjectItems.L("Сначала отключите здоровье NPC, чтобы изменить тип поведения.","Remove NPC health before changing the behaviour type."));return;}
        RememberScene();
        _currentScene = scene with { Entities = scene.Entities.Select(item => item.Id == updated.Id ? updated : item).ToArray() };
        RefreshHierarchy(updated.Id);
        SetStatus(EditorLocalization.Get("DecorUpdated"));
    }
}
