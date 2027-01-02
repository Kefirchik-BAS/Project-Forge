using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Standalone player's master level follows every replacement world, while F5 and new process default to 100.</summary>
    private async Task VerifyGameMasterVolumeAsync(DirectoryInfo root)
    {
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Громкость игры",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));
        var button=SceneHud.Read(camp).Buttons.Single();var player=ScenePlayer.Read(camp).Id;var vaultPlayer=ScenePlayer.Read(vault).Id;
        var checkpoint=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        // Optional isolated hazard above the vault checkpoint exercises actual defeat/retry without changing the route.
        var hazard=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Проверка повтора"},new ForgeTransform2D(80,-90,0,1,1)),
            new SceneBox2D(54,34,IsTrigger:true,TriggerAction:2));
        vault=vault with{Entities=[..vault.Entities,hazard]};await _projectService.SaveSceneAsync(project,vault);
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(60);
            var preview=_runtimePreview??throw new Exception("Audio F5 missing");
            if(_runtimeService?.MasterAudioVolume!=100||Find<Slider>(preview,"GameMasterVolume").IsEffectivelyVisible||
                Find<Button>(preview,"GameDisplayMode").IsEffectivelyVisible||Find<Button>(preview,"GameControlsHelp").IsEffectivelyVisible||preview.Title!=L("RuntimePreviewWindowTitle")+" · "+camp.Name)
                throw new Exception("Standalone player preferences or title leaked into editor F5");
            string previewTitle=preview.Title;preview.WindowState=WindowState.Maximized;
            if(preview.Title!=previewTitle)throw new Exception("Display state changed diagnostic F5 title");
            preview.WindowState=WindowState.Normal;
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"GameVolumeRuntime"),parent=Path.Combine(root.FullName,"GameVolumeExport"),saves=Path.Combine(root.FullName,"GameVolumeSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,camp))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var slot=new CheckpointSaveStore(saves,exported.ProjectId,1);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        string prompt=EditorLocalization.Format("ScriptLockedPortalNearBoth","E");
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool At(Guid? actor,Guid zone)=>Marker(actor) is {} p&&Marker(zone) is {} target&&Center(p)>=Center(target);
        Button Action(string resource)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        bool Hit(Control control)
        {
            if(!control.IsEffectivelyVisible||!control.IsEnabled||control.Bounds.Width<=0||control.Bounds.Height<=0||
                control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),game) is not {} p||
                p.X<0||p.Y<0||p.X>game.Bounds.Width||p.Y>game.Bounds.Height)return false;
            var hit=game.InputHitTest(p) as Visual;return hit is not null&&(ReferenceEquals(hit,control)||hit.GetVisualAncestors().Contains(control));
        }
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"Audio game start missing");
            var volume=Find<Slider>(game,"GameMasterVolume");var mute=Find<CheckBox>(game,"GameMasterMute");
            var display=Find<Button>(game,"GameDisplayMode");
            void Shortcut()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F11});
            bool DisplayState(WindowState state,string label)=>game.WindowState==state&&display.Content?.ToString()==L(label)+"  F11"&&game.Title==exported.Name;
            game.ApplyLanguage();
            if(volume.IsEffectivelyVisible||mute.IsEffectivelyVisible||display.IsEffectivelyVisible||game.CurrentGameMasterVolume!=100||
                !DisplayState(WindowState.Normal,"GameFullScreenMode"))throw new Exception("Standalone controls visible while playing or wrong initial preferences/title");
            Pause();game.UpdateLayout();await Until(()=>Hit(volume)&&Hit(mute)&&Hit(display),"Compact audio/display pause controls obscured");
            CaptureTestWindow(game,"game-display-options-small");
            Click(display);await Until(()=>DisplayState(WindowState.FullScreen,"GameWindowedMode"),"Display action did not enter full screen");
            Shortcut();await Until(()=>DisplayState(WindowState.Normal,"GameFullScreenMode"),"F11 did not restore windowed mode");
            if(slot.Exists()||!State(0,0))throw new Exception("Display action altered saved or current progress");
            game.WindowState=WindowState.Maximized;Shortcut();await Until(()=>DisplayState(WindowState.FullScreen,"GameWindowedMode"),"Maximized F11 did not enter full screen");
            Click(display);await Until(()=>DisplayState(WindowState.Maximized,"GameFullScreenMode"),"Display action lost previous maximized mode");
            game.WindowState=WindowState.Normal;Shortcut();await Until(()=>DisplayState(WindowState.FullScreen,"GameWindowedMode"),"F11 state not synchronized");

            volume.Value=40;await Until(()=>game.CurrentGameMasterVolume==40&&Find<TextBlock>(game,"GameMasterVolumeLabel").Text==EditorLocalization.Format("GameMasterVolume",40),"Audio slider not applied");
            mute.IsChecked=true;await Until(()=>game.CurrentGameMasterVolume==0&&volume.Value==40,"Audio mute lost slider preference");
            CaptureTestWindow(game,"game-master-volume-small");Pause();
            Move(PhysicalKey.D,true);await Until(()=>At(player,gate.Id)&&Displays(prompt)&&State(2,0),"Audio game gate missing");Move(PhysicalKey.D,false);
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
            await Until(()=>Displays(L("VaultEscapeVault"))&&State(2,0),"Audio transition missing");
            if(game.CurrentGameMasterVolume!=0||mute.IsChecked!=true||volume.Value!=40||
                !DisplayState(WindowState.FullScreen,"GameWindowedMode"))throw new Exception("Player preferences/title not carried into destination before Start");
            Pause();mute.IsChecked=false;await Until(()=>game.CurrentGameMasterVolume==40,"Audio unmute did not restore stored level");Pause();
            Move(PhysicalKey.D,true);await Until(()=>At(vaultPlayer,checkpoint.Id)&&State(2,1),"Audio game checkpoint unreachable");Move(PhysicalKey.D,false);
            Move(PhysicalKey.W,true);await Until(()=>Displays(L("GameLost")),"Audio game defeat missing");Move(PhysicalKey.W,false);
            var retry=Find<Button>(game,"GameRetryAction");
            if(retry.Content?.ToString()!=L("GameCheckpointRetry")||game.CurrentGameMasterVolume!=40)throw new Exception("Audio defeat retry fixture missing");
            Click(retry);await Until(()=>State(2,1)&&Displays(L("VaultEscapeVault"))&&!retry.IsVisible,"Audio retry state missing");
            if(game.CurrentGameMasterVolume!=40||!DisplayState(WindowState.FullScreen,"GameWindowedMode"))throw new Exception("Retry reset player options");
            Pause();game.UpdateLayout();var save=Action("GameSaveCheckpoint");await Until(()=>Hit(save)&&Hit(volume)&&Hit(mute),"Compact audio/save controls obscured");
            Click(save);await Until(()=>slot.Exists(),"Audio game checkpoint not saved");
            var newGame=Find<Button>(game,"GameNewSession");Click(newGame);await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle")),"Audio new game confirmation missing");
            var confirm=game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle"));Click(Find<Button>(confirm,"GameNewSessionConfirm"));
            await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"Audio new game reset missing");
            if(game.CurrentGameMasterVolume!=40||volume.Value!=40||!DisplayState(WindowState.FullScreen,"GameWindowedMode"))throw new Exception("New session reset player preferences");
            Pause();game.UpdateLayout();var load=Action("GameLoadCheckpoint");await Until(()=>Hit(load),"Audio old slot load unavailable");Click(load);
            await Until(()=>State(2,1)&&Displays(L("VaultEscapeVault")),"Audio old slot did not restore");
            if(game.CurrentGameMasterVolume!=40||!DisplayState(WindowState.FullScreen,"GameWindowedMode"))throw new Exception("Save load reset player preferences");
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("VaultEscapeCamp"))&&State(2,1),"Audio return missing");Move(PhysicalKey.D,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("VaultEscapeVictory"))&&State(2,1),"Audio victory missing");Move(PhysicalKey.D,false);
            if(!DisplayState(WindowState.FullScreen,"GameWindowedMode")||!Find<Button>(game,"GameControlsHelp").IsEffectivelyVisible)
                throw new Exception("Victory changed game window options or hid controls help");
            await Until(()=>Hit(display),"Victory display mode action obscured");
            Click(display);await Until(()=>DisplayState(WindowState.Normal,"GameFullScreenMode"),"Victory display action did not leave full screen");
            Click(retry);await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"Audio victory new run missing");
            if(game.CurrentGameMasterVolume!=40||!DisplayState(WindowState.Normal,"GameFullScreenMode"))throw new Exception("Victory replay reset player preferences");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Show();await Until(()=>State(0,0),"Audio new launch missing");
            if(game.CurrentGameMasterVolume!=100||game.WindowState!=WindowState.Normal||game.Title!=exported.Name)
                throw new Exception("Player preference persisted outside launch");
        }
        finally{game.Close();}
        // Existing v1 manifests accepted nonblank display names that were not portable window titles.
        // Opening an older package must still work without writing/sanitizing its data.
        await _projectService.SaveAsync(exported with{Name="Старое\nимя"});
        var legacyBytes=File.ReadAllBytes(data);
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Show();game.ApplyLanguage();await Until(()=>State(0,0),"Legacy display name prevented starting game");
            if(game.Title!=L("RuntimePreviewWindowTitle")||!legacyBytes.SequenceEqual(File.ReadAllBytes(data)))
                throw new Exception("Legacy name fallback changed project data or leaked control characters");
        }finally{game.Close();}
    }

    /// <summary>The real standalone launch entry does not start a world over an existing autoslot before the player chooses.</summary>
    private async Task VerifyGameLaunchContinueAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Продолжение игры",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);
        var campSave=camp.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var player=camp.Entities.Single(e=>e.Id==ScenePlayer.Read(camp).Id);
        var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));var button=SceneHud.Read(camp).Buttons.Single();
        // Spawn directly on an authored autosaving checkpoint: a premature fresh world would replace an old vault save.
        var location=ForgeSceneTransform2D.Read(player);
        camp=camp with{Entities=camp.Entities.Select(e=>e.Id==campSave.Id?ForgeSceneTransform2D.Write(e,location):e).ToArray()};
        camp=SceneMovementKeys.Write(camp,"IJKD");vault=SceneMovementKeys.Write(vault,"TFGD");
        // Distinct live inputs: registered release R, one disabled registered button, one hidden registered button and one unbound button.
        HudButton HelpButton(string text,int offset)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopRight,OffsetX=16,OffsetY=offset,
            Width=170,Height=38,FontSize=18,Color="#FFFFFF",Background="#405A78"};
        var disabled=HelpButton("Проверка недоступна",12);var hidden=HelpButton("Скрытый сюжет",62);var unbound=HelpButton("Без события",112);
        vault=SceneHud.Write(vault,SceneHud.Read(vault) with{Buttons=[disabled,hidden,unbound]});
        await _projectService.SaveSceneAsync(project,camp);await _projectService.SaveSceneAsync(project,vault);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,vault)??throw new Exception("Help graph missing");
        var draft=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(vault),new HashSet<Guid>{camp.SceneId},
            ProjectService.GraphEntities(vault),ProjectService.GraphButtons(vault),ProjectService.GraphHudElements(vault),hudTexts:ProjectService.GraphHudTexts(vault));
        var end=draft.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var key=draft.AddNode(GraphNodeTypes.KeyUp,0,1800);draft.SetProperties(key,"R",null,0);draft.Connect(key,"out",end);
        foreach(var item in new[]{disabled,hidden})
        {
            var click=draft.AddNode(GraphNodeTypes.UiClick,0,1900);draft.SetProperties(click,"",item.Id,0);draft.Connect(click,"out",end);
        }
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var target=draft.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var hide=draft.AddNode(GraphNodeTypes.SetHudVisible,0,2000);draft.SetProperties(hide,"",hidden.Id,0,visible:false);
        var disable=draft.AddNode(GraphNodeTypes.SetHudButtonEnabled,0,2100);draft.SetProperties(disable,"",disabled.Id,0,visible:false);
        draft.Connect(start,"out",hide);draft.Connect(hide,"out",disable);draft.Connect(disable,"out",target);
        await ProjectService.SaveSceneGraphAsync(project,vault,draft.Document,source.Digest);
        string runtime=Path.Combine(root.FullName,"LaunchRuntime"),parent=Path.Combine(root.FullName,"LaunchExport"),saves=Path.Combine(root.FullName,"LaunchSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,camp))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        string folder=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
        string autoPath=Path.Combine(folder,"checkpoint-auto.json"),manualPath=Path.Combine(folder,"checkpoint.json");
        string settingsPath=Path.Combine(saves,"ProjectForge","PlayerPreferences",exported.ProjectId.ToString("N"),"settings.json");
        var settingsStore=new GamePlayerPreferencesStore(saves,exported.ProjectId);
        byte[] manifestBytes=File.ReadAllBytes(data);
        RuntimePreviewWindow? openedGame=null;
        Window Entry()=>RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{openedGame=g;g.Show();},saves);
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        async Task<GameControlsWindow> OpenHelp(Window owner,string buttonName)
        {
            Click(Find<Button>(owner,buttonName));
            await Until(()=>owner.OwnedWindows.OfType<GameControlsWindow>().Any(w=>w.IsVisible),"Player controls help did not open");
            return owner.OwnedWindows.OfType<GameControlsWindow>().Single(w=>w.IsVisible);
        }
        async Task DismissHelp(GameControlsWindow help)
        {
            var owner=help.Owner as Window??throw new Exception("Player controls help lost its owner");
            var action=Find<Button>(owner,owner is RuntimePreviewWindow?"GameControlsHelp":"GameLaunchControlsHelp");
            Click(Find<Button>(help,"GameControlsClose"));
            // IsVisible may clear before ShowDialog's continuation has released the owner's input guard.
            await Until(()=>!help.IsVisible&&action.IsEnabled,"Player controls help did not close and restore owner input");
        }
        void CheckHelp(GameControlsWindow help,int section,string movement,string press,string release,string? hud)
        {
            string suffix=section.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if(Find<TextBlock>(help,"GameControlsMovement"+suffix).Text!=movement||
                Find<TextBlock>(help,"GameControlsPress"+suffix).Text!=EditorLocalization.Format("GameControlsPress",press)||
                Find<TextBlock>(help,"GameControlsRelease"+suffix).Text!=EditorLocalization.Format("GameControlsRelease",release)||
                (hud is not null&&Find<TextBlock>(help,"GameControlsHud"+suffix).Text!=EditorLocalization.Format("GameControlsHud",hud)))
                throw new Exception("Wrong current player controls");
        }
        string CampMovement()=>EditorLocalization.Format("GameControlsMovement",'I','J','K','D');
        string VaultMovement()=>EditorLocalization.Format("GameControlsMovement",'T','F','G','D');
        bool Displays(RuntimePreviewWindow game,string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==text);
        bool State(RuntimePreviewWindow game,string place,int keys,int core)=>Displays(game,place)&&Displays(game,L("VaultEscapeKeys")+keys)&&Displays(game,L("VaultEscapeCoreCount")+core);
        void Move(RuntimePreviewWindow game,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause(RuntimePreviewWindow game)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        void FullScreen(RuntimePreviewWindow game)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.F11});
        bool Options(RuntimePreviewWindow game,int volume,bool muted,bool full)=>Find<Slider>(game,"GameMasterVolume").Value==volume&&
            Find<CheckBox>(game,"GameMasterMute").IsChecked==muted&&game.CurrentGameMasterVolume==(muted?0:volume)&&
            game.WindowState==(full?WindowState.FullScreen:WindowState.Normal);

        Border? Marker(RuntimePreviewWindow game,Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        var first=Entry() as RuntimePreviewWindow??throw new Exception("Fresh install should start directly");
        try
        {
            first.Width=640;first.Height=420;first.Show();await Until(()=>auto.Exists()&&auto.Load().ZoneId==campSave.Id,"Spawn checkpoint did not auto publish");
            if(Find<Button>(first,"GameControlsHelp").IsEffectivelyVisible)throw new Exception("Help visible outside game menu");
            Pause(first);first.UpdateLayout();var helpButton=Find<Button>(first,"GameControlsHelp");
            bool HitHelp()
            {
                if(!helpButton.IsEffectivelyVisible||!helpButton.IsEnabled||helpButton.TranslatePoint(new Point(helpButton.Bounds.Width/2,helpButton.Bounds.Height/2),first) is not {} p||
                    p.X<0||p.Y<0||p.X>first.Bounds.Width||p.Y>first.Bounds.Height)return false;
                var hit=first.InputHitTest(p) as Visual;return hit is not null&&(ReferenceEquals(hit,helpButton)||hit.GetVisualAncestors().Contains(helpButton));
            }
            await Until(HitHelp,"Compact controls help action obscured");
            var help=await OpenHelp(first,"GameControlsHelp");
            CheckHelp(help,0,CampMovement(),"E",L("GameControlsNone"),button.Text);
            CaptureTestWindow(help,"game-controls-help-camp");await DismissHelp(help);
            if(!State(first,L("VaultEscapeCamp"),0,0)||!helpButton.IsEffectivelyVisible)throw new Exception("Help changed paused game");
            Pause(first);await Until(()=>!helpButton.IsEffectivelyVisible,"Help dismissal did not permit gameplay resume");
            if(File.Exists(settingsPath)||!Options(first,100,false,false))throw new Exception("Fresh launch wrote preferences or default is wrong");
            Move(first,true);await Until(()=>State(first,L("VaultEscapeCamp"),2,0)&&
                Marker(first,player.Id) is {} p&&Marker(first,gate.Id) is {} z&&Center(p)>=Center(z)&&Displays(first,EditorLocalization.Format("ScriptLockedPortalNearBoth","E")),"Launch fixture gate missing");
            Move(first,false);Click(first.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
            await Until(()=>State(first,L("VaultEscapeVault"),2,0),"Launch fixture vault missing");
            Move(first,true);await Until(()=>State(first,L("VaultEscapeVault"),2,1)&&auto.Load().ZoneId==vaultSave.Id,"Launch fixture vault save missing");Move(first,false);
            var priorAuto=File.ReadAllBytes(autoPath);
            Pause(first);
            var vaultHelp=await OpenHelp(first,"GameControlsHelp");
            CheckHelp(vaultHelp,0,VaultMovement(),L("GameControlsNone"),"R",disabled.Text+L("GameControlsUnavailableButton"));
            CaptureTestWindow(vaultHelp,"game-controls-help-vault");await DismissHelp(vaultHelp);
            try
            {
                EditorLocalization.Apply("en");first.ApplyLanguage();
                var english=await OpenHelp(first,"GameControlsHelp");
                if(english.Title!="Controls")throw new Exception("English controls help not localized");
                CheckHelp(english,0,VaultMovement(),L("GameControlsNone"),"R",disabled.Text+L("GameControlsUnavailableButton"));
                await DismissHelp(english);
            }
            finally{EditorLocalization.Apply("ru");first.ApplyLanguage();}
            if(!State(first,L("VaultEscapeVault"),2,1)||!priorAuto.SequenceEqual(File.ReadAllBytes(autoPath)))
                throw new Exception("Vault help changed game progress");
            Find<Slider>(first,"GameMasterVolume").Value=37;Find<CheckBox>(first,"GameMasterMute").IsChecked=true;FullScreen(first);
            if(!Options(first,37,true,true)||!priorAuto.SequenceEqual(File.ReadAllBytes(autoPath)))
                throw new Exception("Player options changed checkpoint or failed in current run");
            // Close immediately, requiring the normal close flush rather than waiting for the debounce timer.
        }finally{first.Close();}
        if(settingsStore.Load(out bool missing)!=new GamePlayerPreferences(37,true,true)||missing||
            !manifestBytes.SequenceEqual(File.ReadAllBytes(data)))throw new Exception("Explicit player preferences not persisted separately");
        byte[] settingsBytes=File.ReadAllBytes(settingsPath);
        var otherStore=new GamePlayerPreferencesStore(saves,Guid.NewGuid());
        if(otherStore.Load(out bool otherMissing)!=new GamePlayerPreferences()||otherMissing)throw new Exception("Preferences leaked to another project UUID");
        var oldSave=auto.Load();new CheckpointSaveStore(saves,exported.ProjectId,1).Save(oldSave);
        byte[] oldBytes=File.ReadAllBytes(autoPath),manualBytes=File.ReadAllBytes(manualPath);
        bool Unchanged(byte[] expected)=>expected.SequenceEqual(File.ReadAllBytes(autoPath))&&manualBytes.SequenceEqual(File.ReadAllBytes(manualPath));
        // Baseline direct start in a disposable profile proves the real spawn-overwrite hazard without touching the old slot.
        string baseline=Path.Combine(root.FullName,"LaunchBaseline");var baselineAuto=CheckpointSaveStore.Autosave(baseline,exported.ProjectId);baselineAuto.Save(oldSave);
        var unguarded=RuntimePreviewWindow.OpenGame(data,baseline);
        try{unguarded.Show();await Until(()=>baselineAuto.Load().ZoneId==campSave.Id,"Direct fresh launch did not reproduce spawn autosave overwrite");}
        finally{unguarded.Close();}
        if(!Unchanged(oldBytes))throw new Exception("Baseline modified protected slot");
        Window Menu()
        {
            openedGame=null;var menu=Entry();
            if(menu is RuntimePreviewWindow)throw new Exception("Occupied autoslot launched native world before choice");
            menu.Width=560;menu.Height=330;menu.Show();return menu;
        }
        var launch=Menu();
        try
        {
            await Task.Delay(150);var proceed=Find<Button>(launch,"GameLaunchContinue");
            if(!proceed.IsEnabled||!Find<TextBlock>(launch,"GameLaunchSaveSummary").Text!.Contains(vault.Name)||
                !Find<TextBlock>(launch,"GameLaunchSaveSummary").Text!.Contains(vaultSave.Name)||openedGame is not null||!Unchanged(oldBytes))
                throw new Exception("Launch preview failed or game began before choice");
            CaptureTestWindow(launch,"game-launch-continue");
            var launchHelp=await OpenHelp(launch,"GameLaunchControlsHelp");
            CheckHelp(launchHelp,0,CampMovement(),"E",L("GameControlsNone"),null);
            CheckHelp(launchHelp,1,VaultMovement(),L("GameControlsNone"),"R",null);
            if(Find<TextBlock>(launchHelp,"GameControlsHud1").Text!=L("GameControlsAuthoredHud")||
                Find<TextBlock>(launchHelp,"GameControlsAuthored0").Text!=L("GameControlsAuthored"))
                throw new Exception("Launch help implied live hidden controls");
            CaptureTestWindow(launchHelp,"game-controls-help-launch");await DismissHelp(launchHelp);
            if(openedGame is not null||!Unchanged(oldBytes))throw new Exception("Launch help started game or changed save");
            Click(Find<Button>(launch,"GameLaunchCancel"));
            if(launch.IsVisible||openedGame is not null||!Unchanged(oldBytes)||!settingsBytes.SequenceEqual(File.ReadAllBytes(settingsPath)))
                throw new Exception("Launch cancel changed save/preferences or started game");
        }finally{if(launch.IsVisible)launch.Close();}
        launch=Menu();
        try
        {
            byte[] altered=[..oldBytes,(byte)' '];File.WriteAllBytes(autoPath,altered);
            Click(Find<Button>(launch,"GameLaunchContinue"));
            if(openedGame is not null||!launch.IsVisible||Find<TextBlock>(launch,"GameLaunchStatus").Text!=L("GameSlotChanged")||!Unchanged(altered))
                throw new Exception("Changed slot was not rejected before runtime");
            Click(Find<Button>(launch,"GameLaunchContinue"));
            var game=openedGame??throw new Exception("Explicit continue did not start game");
            try
            {
                await Until(()=>State(game,L("VaultEscapeVault"),2,1)&&Options(game,37,true,true),"Continue did not restore old vault and preferences directly");
                await Task.Delay(150);if(!Unchanged(altered)||!settingsBytes.SequenceEqual(File.ReadAllBytes(settingsPath)))
                    throw new Exception("Continue rewrote checkpoint/preferences before explicit change");
                game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
                var resumedHelp=await OpenHelp(game,"GameControlsHelp");
                CheckHelp(resumedHelp,0,VaultMovement(),L("GameControlsNone"),"R",disabled.Text+L("GameControlsUnavailableButton"));
                await DismissHelp(resumedHelp);
                Click(Find<Button>(game,"GameNewSession"));
                await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle")),"Continued game new session missing");
                Click(Find<Button>(game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle")),"GameNewSessionConfirm"));
                await Until(()=>State(game,L("VaultEscapeCamp"),0,0)&&auto.Load().ZoneId==campSave.Id&&Options(game,37,true,true),
                    "Continued game forgot original launch scene or preferences");
                Pause(game);var freshHelp=await OpenHelp(game,"GameControlsHelp");
                CheckHelp(freshHelp,0,CampMovement(),"E",L("GameControlsNone"),button.Text);await DismissHelp(freshHelp);
                if(!State(game,L("VaultEscapeCamp"),0,0))throw new Exception("New session controls help changed game");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        byte[] corrupt=[1,2,3];File.WriteAllBytes(autoPath,corrupt);launch=Menu();
        try
        {
            if(Find<Button>(launch,"GameLaunchContinue").IsEnabled||!Find<Button>(launch,"GameLaunchNew").IsEnabled||
                Find<TextBlock>(launch,"GameLaunchSaveSummary").Text!=L("GameSlotUnreadable"))throw new Exception("Corrupt autoslot launch review wrong");
            Click(Find<Button>(launch,"GameLaunchCancel"));if(!Unchanged(corrupt))throw new Exception("Corrupt slot cancel changed bytes");
        }finally{if(launch.IsVisible)launch.Close();}
        byte[] oversized=new byte[CheckpointSaveCodec.MaxBytes+1];File.WriteAllBytes(autoPath,oversized);launch=Menu();
        try
        {
            if(Find<Button>(launch,"GameLaunchContinue").IsEnabled||Find<Button>(launch,"GameLaunchNew").IsEnabled||
                Find<TextBlock>(launch,"GameLaunchStatus").Text!=L("GameLaunchUnreadable")||!Unchanged(oversized))
                throw new Exception("Unreadable autoslot was not fail-closed");
        }finally{launch.Close();}
        File.WriteAllBytes(autoPath,oldBytes);launch=Menu();
        try
        {
            Click(Find<Button>(launch,"GameLaunchNew"));var game=openedGame??throw new Exception("Explicit new launch did not start game");
            try
            {
                await Until(()=>State(game,L("VaultEscapeCamp"),0,0)&&auto.Load().ZoneId==campSave.Id&&Options(game,37,true,true),"Explicit new did not preserve preferences and permit next autosave");
                if(!manualBytes.SequenceEqual(File.ReadAllBytes(manualPath)))throw new Exception("New launch changed manual slot");
                byte[] saved=File.ReadAllBytes(autoPath);
                Pause(game);Find<Slider>(game,"GameMasterVolume").Value=61;Find<CheckBox>(game,"GameMasterMute").IsChecked=false;
                Click(Find<Button>(game,"GameDisplayMode"));
                await Until(()=>Options(game,61,false,false)&&settingsStore.Load(out _)==new GamePlayerPreferences(61,false,false),"Debounced settings change was not stored");
                if(!Unchanged(saved))throw new Exception("Player options changed checkpoint bytes");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        byte[] goodSettings=File.ReadAllBytes(settingsPath),currentAuto=File.ReadAllBytes(autoPath);
        launch=Menu();
        try
        {
            Click(Find<Button>(launch,"GameLaunchContinue"));var game=openedGame??throw new Exception("Windowed preferences continue failed");
            try{await Until(()=>Options(game,61,false,false),"Windowed/unmuted preferences not restored");}
            finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(!Unchanged(currentAuto)||!goodSettings.SequenceEqual(File.ReadAllBytes(settingsPath)))throw new Exception("Reopen wrote data without user edit");
        // Malformed but readable local preferences fall back in the actual game; only an explicit edit may replace them.
        byte[] badSettings=[123,125];File.WriteAllBytes(settingsPath,badSettings);launch=Menu();
        try
        {
            Click(Find<Button>(launch,"GameLaunchContinue"));var game=openedGame??throw new Exception("Malformed preferences prevented opening game");
            try
            {
                await Until(()=>Options(game,100,false,false),"Malformed preferences did not use defaults");
                if(!badSettings.SequenceEqual(File.ReadAllBytes(settingsPath)))throw new Exception("Opening repaired preferences without explicit edit");
                Pause(game);Find<Slider>(game,"GameMasterVolume").Value=24;
                await Until(()=>settingsStore.Load(out _)==new GamePlayerPreferences(24,false,false),"Explicit change did not replace readable malformed preferences");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        byte[] oversizedSettings=new byte[GamePlayerPreferencesStore.MaxBytes+1];File.WriteAllBytes(settingsPath,oversizedSettings);launch=Menu();
        try
        {
            Click(Find<Button>(launch,"GameLaunchContinue"));var game=openedGame??throw new Exception("Oversized preferences prevented playing");
            try
            {
                await Until(()=>Options(game,100,false,false),"Oversized preferences did not use defaults");
                Pause(game);Find<Slider>(game,"GameMasterVolume").Value=19;await Task.Delay(450);
                if(!Options(game,19,false,false)||!Find<TextBlock>(game,"GamePlayerOptionsStatus").IsEffectivelyVisible||
                    !oversizedSettings.SequenceEqual(File.ReadAllBytes(settingsPath)))throw new Exception("Unsafe preferences file overwritten or live option failed");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(!Unchanged(currentAuto)||!manifestBytes.SequenceEqual(File.ReadAllBytes(data)))throw new Exception("Preferences changed game files");

        // A separate profile has real manual snapshots but no autoslot. A direct fresh world at the
        // authored spawn checkpoint would immediately publish a new auto before the manual slot was chosen.
        string manualProfile=Path.Combine(root.FullName,"ManualOnlyLaunch");
        var manualAuto=CheckpointSaveStore.Autosave(manualProfile,exported.ProjectId);
        var manualOne=new CheckpointSaveStore(manualProfile,exported.ProjectId,1);
        var manualTwo=new CheckpointSaveStore(manualProfile,exported.ProjectId,2);
        var campSnapshot=auto.Load();
        manualOne.Save(oldSave);manualTwo.Save(campSnapshot);
        string manualFolder=Path.Combine(manualProfile,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
        string onePath=Path.Combine(manualFolder,"checkpoint.json"),twoPath=Path.Combine(manualFolder,"checkpoint-2.json"),
            threePath=Path.Combine(manualFolder,"checkpoint-3.json"),manualAutoPath=Path.Combine(manualFolder,"checkpoint-auto.json");
        byte[] oneBytes=File.ReadAllBytes(onePath),twoBytes=File.ReadAllBytes(twoPath),manualCorrupt=[4,5,6];
        File.WriteAllBytes(threePath,manualCorrupt);
        bool ManualUnchanged()=>oneBytes.SequenceEqual(File.ReadAllBytes(onePath))&&twoBytes.SequenceEqual(File.ReadAllBytes(twoPath))&&
            manualCorrupt.SequenceEqual(File.ReadAllBytes(threePath));
        Window ManualMenu()
        {
            openedGame=null;
            var menu=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{openedGame=g;g.Show();},manualProfile);
            if(menu is RuntimePreviewWindow)throw new Exception("Manual-only launch started a fresh world before a choice");
            menu.Width=560;menu.Height=390;menu.Show();return menu;
        }
        launch=ManualMenu();
        try
        {
            var choose=Find<ComboBox>(launch,"GameLaunchSlotChoice");var proceed=Find<Button>(launch,"GameLaunchContinue");
            var summary=Find<TextBlock>(launch,"GameLaunchSaveSummary");
            if(choose.SelectedIndex!=0||!proceed.IsEnabled||!summary.Text!.Contains(vault.Name)||!summary.Text!.Contains(vaultSave.Name))
                throw new Exception("Manual-only default slot did not show an actual compatible checkpoint");
            // Empty and corrupt entries remain visible but not playable.
            choose.SelectedIndex=CheckpointSaveStore.SlotCount;
            if(proceed.IsEnabled||summary.Text!=L("GameSaveSlotEmpty"))throw new Exception("Empty autoslot was offered as Continue");
            choose.SelectedIndex=2;
            if(proceed.IsEnabled||summary.Text!=L("GameSlotUnreadable"))throw new Exception("Corrupt manual slot was offered as Continue");
            choose.SelectedIndex=1;
            if(!proceed.IsEnabled||!summary.Text!.Contains(camp.Name)||!summary.Text!.Contains(campSave.Name))
                throw new Exception("Manual second slot preview missing");
            choose.SelectedIndex=0;
            var help=await OpenHelp(launch,"GameLaunchControlsHelp");
            CheckHelp(help,1,VaultMovement(),L("GameControlsNone"),"R",null);await DismissHelp(help);
            await Task.Delay(150);
            if(openedGame is not null||manualAuto.Exists()||!ManualUnchanged())throw new Exception("Manual launch preview started world or changed saves");
            CaptureTestWindow(launch,"game-launch-manual-slots");
            Click(Find<Button>(launch,"GameLaunchCancel"));
            if(launch.IsVisible||openedGame is not null||manualAuto.Exists()||!ManualUnchanged())
                throw new Exception("Manual-only cancel started game or changed saves");
        }finally{if(launch.IsVisible)launch.Close();}
        launch=ManualMenu();
        try
        {
            var proceed=Find<Button>(launch,"GameLaunchContinue");
            oneBytes=[..oneBytes,(byte)' '];File.WriteAllBytes(onePath,oneBytes);
            Click(proceed);
            if(openedGame is not null||Find<TextBlock>(launch,"GameLaunchStatus").Text!=L("GameSlotChanged")||!ManualUnchanged()||manualAuto.Exists())
                throw new Exception("Stale selected manual bytes accepted");
            // An autoslot appearing after the manual-slot review may be replaced by future gameplay.
            // It must be reviewed before a launch, even though it is not the selected save.
            manualAuto.Save(campSnapshot);byte[] appeared=File.ReadAllBytes(manualAutoPath);
            Click(proceed);
            if(openedGame is not null||Find<TextBlock>(launch,"GameLaunchStatus").Text!=L("GameSlotChanged")||
                !ManualUnchanged()||!appeared.SequenceEqual(File.ReadAllBytes(manualAutoPath))||
                !Find<TextBlock>(launch,"GameLaunchAutoSummary").IsEffectivelyVisible)
                throw new Exception("Unreviewed autoslot accepted during manual Continue");
            Click(proceed);var game=openedGame??throw new Exception("Manual Continue did not start game");
            try
            {
                await Until(()=>State(game,L("VaultEscapeVault"),2,1),"Manual Continue did not restore actual vault checkpoint");
                await Task.Delay(150);
                if(!ManualUnchanged()||!appeared.SequenceEqual(File.ReadAllBytes(manualAutoPath)))throw new Exception("Manual Continue rewrote saves before new checkpoint");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        // Clear only the disposable profile's test-created autoslot. Manual-only direct restore must not create one by itself.
        File.Delete(manualAutoPath);launch=ManualMenu();
        try
        {
            Find<ComboBox>(launch,"GameLaunchSlotChoice").SelectedIndex=1;
            Click(Find<Button>(launch,"GameLaunchContinue"));var game=openedGame??throw new Exception("Manual slot 2 did not open");
            try
            {
                await Until(()=>State(game,L("VaultEscapeCamp"),0,0),"Manual slot 2 did not restore its distinct scene");
                await Task.Delay(150);if(manualAuto.Exists()||!ManualUnchanged())throw new Exception("Manual restored checkpoint unexpectedly autosaved");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        launch=ManualMenu();
        try
        {
            Click(Find<Button>(launch,"GameLaunchNew"));var game=openedGame??throw new Exception("Manual-only explicit New did not start");
            try
            {
                await Until(()=>State(game,L("VaultEscapeCamp"),0,0)&&manualAuto.Exists()&&manualAuto.Load().ZoneId==campSave.Id,
                    "Explicit New did not start original scene and publish new checkpoint");
                if(!ManualUnchanged())throw new Exception("Explicit New altered a manual slot");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(!manifestBytes.SequenceEqual(File.ReadAllBytes(data)))throw new Exception("Manual startup changed exported project");
    }

    /// <summary>Author terminal messages, prove real outcomes and the standalone resume/exit lifecycle without save changes.</summary>
    private async Task VerifyGameEndingAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Завершение игры");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var player=SceneBox2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player"},new SceneBox2D(14,14));
        var checkpoint=SceneBox2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Checkpoint"},new SceneBox2D(48,48,IsTrigger:true,TriggerAction:6));
        scene=SceneCheckpointAutosave.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,checkpoint]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Ending",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene));
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        void Outcome(string key,string type)
        {
            var entry=draft.AddNode(GraphNodeTypes.KeyDown,10,160);draft.SetProperties(entry,key,null,0);
            var outcome=draft.AddNode(type,260,160);draft.Connect(entry,"out",outcome);draft.Connect(outcome,"out",end);
        }
        Outcome("E",GraphNodeTypes.Win);Outcome("R",GraphNodeTypes.Lose);
        var graph=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        await ShowProjectAsync(project);project=_currentProject!;var original=_currentScene!;
        string graphFile=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId));
        byte[] source=File.ReadAllBytes(original.SceneFilePath),graphBytes=File.ReadAllBytes(graphFile);
        var expected=new SceneGameEnding("Экспедиция завершена","Попробуйте снова");
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error){for(int i=0;i<200&&!done();i++)await Task.Delay(20);if(!done())throw new Exception(error);}
        async Task<GameEndingWindow> Edit()
        {
            Click(SceneGameEndingButton);await Until(()=>OwnedWindows.OfType<GameEndingWindow>().Any(w=>w.IsVisible),"Ending editor absent");
            var editor=OwnedWindows.OfType<GameEndingWindow>().Single(w=>w.IsVisible);
            Find<TextBox>(editor,"GameEndingWin").Text=expected.Win;Find<TextBox>(editor,"GameEndingLose").Text=expected.Lose;
            await Until(()=>Find<Button>(editor,"GameEndingApply").IsEnabled&&Find<TextBlock>(editor,"GameEndingPreview").Text!.Contains(expected.Win)&&
                Find<TextBlock>(editor,"GameEndingPreview").Text!.Contains(expected.Lose),"Ending preview missing");
            return editor;
        }
        var editor=await Edit();CaptureTestWindow(editor,"game-ending-author");
        Click(Find<Button>(editor,"GameEndingCancel"));await Until(()=>!editor.IsVisible,"Ending cancel did not close");
        if(!ReferenceEquals(_currentScene,original)||HasChanges||UndoMenu.IsEnabled)throw new Exception("Ending cancel changed scene");
        editor=await Edit();Click(Find<Button>(editor,"GameEndingApply"));
        await Until(()=>!editor.IsVisible&&_currentScene is {} current&&SceneGameEnding.Read(current)==expected,"Ending apply missing");
        var edited=_currentScene!;if(!HasChanges||!source.SequenceEqual(File.ReadAllBytes(original.SceneFilePath))||
            !graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))throw new Exception("Ending apply wrote source/graph");
        MoveHistory(false);if(!ReferenceEquals(_currentScene,original)||UndoMenu.IsEnabled)throw new Exception("Ending did not use one Undo");
        MoveHistory(true);if(!ReferenceEquals(_currentScene,edited)||!await SaveCurrentAsync())throw new Exception("Ending redo/save failed");
        var saved=await _projectService.LoadMainSceneAsync(project);
        if(SceneGameEnding.Read(saved)!=expected)throw new Exception("Ending captions lost on save");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(60);
            var world=_runtimeService??throw new Exception("Ending F5 missing");var preview=_runtimePreview??throw new Exception("Ending preview absent");
            if(Find<TextBlock>(preview,"GameEndingNotice").IsEffectivelyVisible||Find<Button>(preview,"GameExitAction").IsEffectivelyVisible)
                throw new Exception("Ending appeared before actual outcome or standalone exit leaked to F5");
            world.SetPreviewFocus(true);world.SetGraphKey("E",true);OnStepRuntimeClick(this,new RoutedEventArgs());
            if(!world.GameWon||Find<TextBlock>(preview,"GameEndingNotice").Text!=expected.Win||!Find<TextBlock>(preview,"GameEndingNotice").IsEffectivelyVisible)
                throw new Exception("F5 true victory did not show authored message");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"EndingRuntime"),parent=Path.Combine(root.FullName,"EndingExport"),saves=Path.Combine(root.FullName,"EndingSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,saved))!,"Data","Project.forgeproj");
        var auto=CheckpointSaveStore.Autosave(saves,project.ProjectId);var manual=new CheckpointSaveStore(saves,project.ProjectId,1);
        string folder=Path.Combine(saves,"ProjectForge","Saves",project.ProjectId.ToString("N"));
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>auto.Exists(),"Ending actual checkpoint missing");
            manual.Save(auto.Load());byte[] autoBytes=File.ReadAllBytes(Path.Combine(folder,"checkpoint-auto.json")),manualBytes=File.ReadAllBytes(Path.Combine(folder,"checkpoint.json"));
            bool Unchanged()=>autoBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"checkpoint-auto.json")))&&manualBytes.SequenceEqual(File.ReadAllBytes(Path.Combine(folder,"checkpoint.json")));
            var notice=Find<TextBlock>(game,"GameEndingNotice");var resume=Find<Button>(game,"GameResumeAction");var exit=Find<Button>(game,"GameExitAction");
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
            void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
            void KeyDown(PhysicalKey key)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=key});
            bool Hit(Control control)
            {
                if(!control.IsEffectivelyVisible||!control.IsEnabled||control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),game) is not {} p||
                    p.X<0||p.Y<0||p.X>game.Bounds.Width||p.Y>game.Bounds.Height)return false;
                var hit=game.InputHitTest(p) as Visual;return hit is not null&&(ReferenceEquals(hit,control)||hit.GetVisualAncestors().Contains(control));
            }
            if(notice.IsEffectivelyVisible||resume.IsEffectivelyVisible||exit.IsEffectivelyVisible)throw new Exception("Navigation or ending leaked into gameplay");
            Pause();game.UpdateLayout();await Until(()=>Hit(resume)&&Hit(exit),"Compact player navigation obstructed");
            Click(exit);await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameExitTitle")),"Exit confirmation missing");
            var confirmation=game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameExitTitle"));Click(Find<Button>(confirmation,"GameExitCancel"));
            await Until(()=>!confirmation.IsVisible&&resume.IsEnabled&&exit.IsEnabled,"Exit cancel did not restore paused menu");
            if(!game.IsVisible||!resume.IsVisible||notice.IsVisible||!Unchanged())throw new Exception("Exit cancel changed paused game/save");
            Click(resume);await Until(()=>!resume.IsVisible&&!exit.IsVisible,"Mouse resume did not return to game");
            KeyDown(PhysicalKey.R);await Until(()=>Displays(L("GameLost"))&&notice.IsEffectivelyVisible&&notice.Text==expected.Lose,"Defeat caption missing");
            if(resume.IsVisible||!exit.IsVisible||!Unchanged())throw new Exception("Defeat offered resume or changed checkpoint");
            CaptureTestWindow(game,"game-ending-defeat");
            Click(Find<Button>(game,"GameRetryAction"));await Until(()=>!notice.IsVisible&&!exit.IsVisible,"Checkpoint retry kept terminal presentation");
            KeyDown(PhysicalKey.E);await Until(()=>Displays(L("GameWon"))&&notice.IsEffectivelyVisible&&notice.Text==expected.Win,"Victory caption missing");
            await Until(()=>Hit(exit),"Victory exit action obscured");CaptureTestWindow(game,"game-ending-victory");
            Click(exit);await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameExitTitle")),"Victory exit confirmation missing");
            confirmation=game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameExitTitle"));Click(Find<Button>(confirmation,"GameExitConfirm"));
            await Until(()=>!game.IsVisible,"Confirmed exit did not close game");
            if(!Unchanged()||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))throw new Exception("Exit or presentation changed checkpoint/graph");
        }finally{if(game.IsVisible)game.Close();}
    }

    /// <summary>Author a real prelaunch briefing, restore the selected level's briefing and recall it during gameplay.</summary>
    private async Task VerifyGameBriefingAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Инструкции экспедиции",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);
        var player=camp.Entities.Single(e=>e.Id==ScenePlayer.Read(camp).Id);
        var checkpoint=camp.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));var button=SceneHud.Read(camp).Buttons.Single();
        camp=camp with{Entities=camp.Entities.Select(e=>e.Id==checkpoint.Id?ForgeSceneTransform2D.Write(e,ForgeSceneTransform2D.Read(player)):e).ToArray()};
        var firstBriefing=new SceneGameBriefing("Отыщите два ключа","Войдите в золотой портал.\nЗапомните путь назад.");
        var secondBriefing=new SceneGameBriefing("Найдите ядро","Пройдите контрольную точку и вернитесь.");
        vault=secondBriefing.Write(vault);await _projectService.SaveSceneAsync(project,camp);await _projectService.SaveSceneAsync(project,vault);
        await ShowProjectAsync(project);project=_currentProject!;var baseline=_currentScene!;
        string graphFile=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(camp.SceneId));
        byte[] source=File.ReadAllBytes(baseline.SceneFilePath),graphBytes=File.ReadAllBytes(graphFile);
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task Until(Func<bool> done,string error){for(int i=0;i<240&&!done();i++)await Task.Delay(40);if(!done())throw new Exception(error);}
        async Task<GameBriefingWindow> Edit()
        {
            Click(SceneGameBriefingButton);await Until(()=>OwnedWindows.OfType<GameBriefingWindow>().Any(w=>w.IsVisible),"Briefing author window missing");
            var editor=OwnedWindows.OfType<GameBriefingWindow>().Single(w=>w.IsVisible);
            Find<TextBox>(editor,"GameBriefingObjective").Text=firstBriefing.Objective;
            Find<TextBox>(editor,"GameBriefingInstructions").Text=firstBriefing.Instructions;
            await Until(()=>Find<Button>(editor,"GameBriefingApply").IsEnabled&&Find<TextBlock>(editor,"GameBriefingPreview").Text==firstBriefing.Describe(),"Briefing preview wrong");
            return editor;
        }
        var editor=await Edit();CaptureTestWindow(editor,"game-briefing-author");Click(Find<Button>(editor,"GameBriefingCancel"));
        await Until(()=>!editor.IsVisible,"Briefing cancel did not close");
        if(!ReferenceEquals(_currentScene,baseline)||HasChanges||UndoMenu.IsEnabled)throw new Exception("Briefing cancel changed scene");
        editor=await Edit();Click(Find<Button>(editor,"GameBriefingApply"));
        await Until(()=>!editor.IsVisible&&_currentScene is {} current&&SceneGameBriefing.Read(current)==firstBriefing,"Briefing apply missing");
        var edited=_currentScene!;
        if(!HasChanges||!source.SequenceEqual(File.ReadAllBytes(baseline.SceneFilePath))||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))throw new Exception("Briefing wrote source before save");
        MoveHistory(false);if(!ReferenceEquals(_currentScene,baseline)||UndoMenu.IsEnabled)throw new Exception("Briefing edit did not use one Undo");
        MoveHistory(true);if(!ReferenceEquals(_currentScene,edited)||!await SaveCurrentAsync())throw new Exception("Briefing redo/save failed");
        camp=await _projectService.LoadMainSceneAsync(project);
        if(SceneGameBriefing.Read(camp)!=firstBriefing)throw new Exception("Saved briefing changed");
        string runtime=Path.Combine(root.FullName,"BriefingRuntime"),parent=Path.Combine(root.FullName,"BriefingExport"),saves=Path.Combine(root.FullName,"BriefingSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,camp))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var manual=new CheckpointSaveStore(saves,exported.ProjectId,1);
        string folder=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
        string autoPath=Path.Combine(folder,"checkpoint-auto.json"),manualPath=Path.Combine(folder,"checkpoint.json");
        RuntimePreviewWindow? openedGame=null;
        Window Entry()
        {
            openedGame=null;var window=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{openedGame=g;g.Show();},saves);
            if(window is RuntimePreviewWindow)throw new Exception("Authored briefing or existing save launched before player choice");
            window.Show();return window;
        }
        bool Displays(RuntimePreviewWindow game,string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==text);
        bool State(RuntimePreviewWindow game,string place,int keys,int core)=>Displays(game,place)&&Displays(game,L("VaultEscapeKeys")+keys)&&Displays(game,L("VaultEscapeCoreCount")+core);
        void Move(RuntimePreviewWindow game,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        Border? Marker(RuntimePreviewWindow game,Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        async Task CheckHelp(RuntimePreviewWindow game,SceneGameBriefing text)
        {
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
            Click(Find<Button>(game,"GameControlsHelp"));
            await Until(()=>game.OwnedWindows.OfType<GameControlsWindow>().Any(w=>w.IsVisible),"Current briefing help missing");
            var help=game.OwnedWindows.OfType<GameControlsWindow>().Single(w=>w.IsVisible);
            if(Find<TextBlock>(help,"GameControlsBriefing0").Text!=text.Describe())throw new Exception("Current scene briefing wrong");
            CaptureTestWindow(help,"game-briefing-current");
            Click(Find<Button>(help,"GameControlsClose"));
            var resume=Find<Button>(game,"GameResumeAction");
            await Until(()=>!help.IsVisible&&Find<Button>(game,"GameControlsHelp").IsEnabled&&resume.IsEnabled&&resume.IsVisible,
                "Briefing help did not close and restore paused navigation");
            Click(resume);
            await Until(()=>!Find<Button>(game,"GameControlsHelp").IsEffectivelyVisible,"Briefing help did not preserve paused/resume flow");
        }
        var launch=Entry();
        try
        {
            if(Find<TextBlock>(launch,"GameLaunchHeading").Text!=L("GameBriefingStartTitle")||
                !Find<TextBlock>(launch,"GameLaunchStartBriefing").Text!.Contains(firstBriefing.Describe())||
                Find<ComboBox>(launch,"GameLaunchSlotChoice").IsVisible||Find<Button>(launch,"GameLaunchContinue").IsVisible)
                throw new Exception("First startup briefing layout wrong");
            await Task.Delay(150);if(openedGame is not null||auto.Exists())throw new Exception("First briefing started runtime/autosave before player choice");
            CaptureTestWindow(launch,"game-briefing-start");Click(Find<Button>(launch,"GameLaunchCancel"));
            if(openedGame is not null||auto.Exists())throw new Exception("Briefing cancel started a game");
        }finally{if(launch.IsVisible)launch.Close();}
        launch=Entry();
        try
        {
            Click(Find<Button>(launch,"GameLaunchNew"));var game=openedGame??throw new Exception("Explicit briefing Start did not open game");
            try
            {
                await Until(()=>State(game,L("VaultEscapeCamp"),0,0)&&auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Briefing start world missing");
                manual.Save(auto.Load());await CheckHelp(game,firstBriefing);
                Move(game,true);await Until(()=>State(game,L("VaultEscapeCamp"),2,0)&&Marker(game,player.Id) is {} p&&Marker(game,gate.Id) is {} z&&
                    Center(p)>=Center(z)&&Displays(game,EditorLocalization.Format("ScriptLockedPortalNearBoth","E")),"Briefing fixture gate missing");
                Move(game,false);Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
                await Until(()=>State(game,L("VaultEscapeVault"),2,0),"Briefing second scene missing");
                if(game.OwnedWindows.Any(w=>w.IsVisible))throw new Exception("Transition forced a modal briefing");
                await CheckHelp(game,secondBriefing);
                Move(game,true);await Until(()=>State(game,L("VaultEscapeVault"),2,1)&&auto.Load().ZoneId==vaultSave.Id,"Briefing vault checkpoint missing");Move(game,false);
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        byte[] oldAuto=File.ReadAllBytes(autoPath),oldManual=File.ReadAllBytes(manualPath);
        bool Unchanged()=>oldAuto.SequenceEqual(File.ReadAllBytes(autoPath))&&oldManual.SequenceEqual(File.ReadAllBytes(manualPath));
        launch=Entry();
        try
        {
            var choose=Find<ComboBox>(launch,"GameLaunchSlotChoice");
            var savedText=Find<TextBlock>(launch,"GameLaunchContinueBriefing");
            if(choose.SelectedIndex!=CheckpointSaveStore.SlotCount||!savedText.IsVisible||!savedText.Text!.Contains(secondBriefing.Describe()))
                throw new Exception("Resume briefing did not match selected saved level");
            choose.SelectedIndex=0;if(savedText.IsVisible)throw new Exception("Manual starting scene duplicated or leaked vault briefing");
            choose.SelectedIndex=CheckpointSaveStore.SlotCount;if(!savedText.IsVisible)throw new Exception("Selecting auto did not restore vault briefing");
            CaptureTestWindow(launch,"game-briefing-continue");
            // A changed exported scene presentation must not silently launch under the stale displayed instructions.
            var exportedVault=(await _projectService.LoadSceneCatalogAsync(exported)).Single(s=>s.SceneId==vault.SceneId);
            var revised=secondBriefing with{Instructions="Возвращайтесь через зелёный маяк."};
            await _projectService.SaveSceneAsync(exported,revised.Write(exportedVault));
            Click(Find<Button>(launch,"GameLaunchContinue"));
            if(openedGame is not null||!Find<TextBlock>(launch,"GameLaunchStatus").Text!.Contains(L("GameBriefingChanged"))||!Unchanged())
                throw new Exception("Stale reviewed briefing launched or changed saves");
        }finally{if(launch.IsVisible)launch.Close();}
        launch=Entry();
        try
        {
            var revised=secondBriefing with{Instructions="Возвращайтесь через зелёный маяк."};
            if(!Find<TextBlock>(launch,"GameLaunchContinueBriefing").Text!.Contains(revised.Describe()))throw new Exception("Reopened briefing not refreshed");
            Click(Find<Button>(launch,"GameLaunchContinue"));var game=openedGame??throw new Exception("Current briefing Continue not opened");
            try{await Until(()=>State(game,L("VaultEscapeVault"),2,1),"Briefing continuation state lost");await CheckHelp(game,revised);}
            finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(!Unchanged()||!graphBytes.SequenceEqual(File.ReadAllBytes(graphFile)))throw new Exception("Briefing changed progress or source graph");
    }

    /// <summary>Actual selected checkpoint preview and explicit occupied-slot replacement in a compact standalone game.</summary>
    private async Task VerifyGameSaveSlotReviewAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys",core="Vault.Core";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Проверка слотов",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));
        var campSave=camp.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var button=SceneHud.Read(camp).Buttons.Single();var player=ScenePlayer.Read(camp).Id;var vaultPlayer=ScenePlayer.Read(vault).Id;
        string gatePrompt=EditorLocalization.Format("ScriptLockedPortalNearBoth","E");
        string runtime=Path.Combine(root.FullName,"SlotReviewRuntime"),parent=Path.Combine(root.FullName,"SlotReviewExport"),saves=Path.Combine(root.FullName,"SlotReviewSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,camp))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var slot1=new CheckpointSaveStore(saves,exported.ProjectId,1);var slot2=new CheckpointSaveStore(saves,exported.ProjectId,2);var slot3=new CheckpointSaveStore(saves,exported.ProjectId,3);
        string folder=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
        string path1=Path.Combine(folder,"checkpoint.json"),path2=Path.Combine(folder,"checkpoint-2.json"),path3=Path.Combine(folder,"checkpoint-3.json"),autoPath=Path.Combine(folder,"checkpoint-auto.json");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(string resource)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool AtGate()=>Marker(player) is {} p&&Marker(gate.Id) is {} zone&&Center(p)>=Center(zone);
        bool Hit(Control control)
        {
            if(!control.IsEffectivelyVisible||!control.IsEnabled||control.Bounds.Width<=0||control.Bounds.Height<=0||
                control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),game) is not {} p||
                p.X<0||p.Y<0||p.X>game.Bounds.Width||p.Y>game.Bounds.Height)return false;
            var hit=game.InputHitTest(p) as Visual;return hit is not null&&(ReferenceEquals(hit,control)||hit.GetVisualAncestors().Contains(control));
        }
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"Slot review initial state missing");
            var selector=Find<ComboBox>(game,"GameSaveSlotChoice");var summary=Find<TextBlock>(game,"GameSaveSlotStatus");var save=Action("GameSaveCheckpoint");var load=Action("GameLoadCheckpoint");
            Move(true);await Until(()=>AtGate()&&State(2,0)&&Displays(gatePrompt)&&auto.Exists()&&auto.Load().ZoneId==campSave.Id,"Slot review camp checkpoint missing");Move(false);
            Pause();game.UpdateLayout();await Until(()=>Hit(save)&&summary.Text!.Contains(L("VaultEscapeCamp"))&&summary.Text!.Contains(campSave.Name),"Slot review current checkpoint preview missing");
            if(load.IsEnabled||!summary.Text!.Contains(L("GameSaveSlotEmpty")))throw new Exception("Slot review empty manual status wrong");
            Click(save);await Until(()=>slot1.Exists()&&Displays(L("GameSaveDone")),"Slot review empty slot did not save directly");
            if(game.OwnedWindows.Any(w=>w.IsVisible)||slot1.Load().ZoneId!=campSave.Id||slot1.Load().Session.Single(v=>v.Key==keys).Value!=2||
                slot1.Load().Session.Any(v=>v.Key==core&&v.Value!=0))throw new Exception("Slot review empty save showed an overwrite dialog or wrong stock");
            byte[] firstBytes=File.ReadAllBytes(path1);Pause();
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
            await Until(()=>Displays(L("VaultEscapeVault"))&&State(2,0),"Slot review vault transition missing");
            Move(true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==vaultSave.Id&&State(2,1),"Slot review vault checkpoint missing");Move(false);
            Pause();game.UpdateLayout();selector.SelectedIndex=1;await Until(()=>Hit(save),"Slot review second manual not available");Click(save);
            await Until(()=>slot2.Exists()&&Displays(L("GameSaveDone")),"Slot review second manual not saved");
            byte[] secondBytes=File.ReadAllBytes(path2),autoBytes=File.ReadAllBytes(autoPath);
            // Both independent stores reviewed the same empty slot before publication. Only one can win,
            // including the final window between the byte recheck and atomic platform no-replace.
            string raceProfile=Path.Combine(root.FullName,"SlotReviewRace");
            var raceA=new CheckpointSaveStore(raceProfile,exported.ProjectId,1);var raceB=new CheckpointSaveStore(raceProfile,exported.ProjectId,1);
            var reviewA=raceA.Review();var reviewB=raceB.Review();var saveA=slot1.Load();var saveB=slot2.Load();
            using(var barrier=new Barrier(2))
            {
                async Task<bool> Race(CheckpointSaveStore store,CheckpointSlotReview review,CheckpointSave snapshot)=>
                    await Task.Run(()=>{barrier.SignalAndWait();try{store.SaveReviewed(snapshot,review);return true;}catch(IOException){return false;}});
                var winner=await Task.WhenAll(Race(raceA,reviewA,saveA),Race(raceB,reviewB,saveB));
                if(winner.Count(value=>value)!=1||raceA.Load().ZoneId!=(winner[0]?saveA.ZoneId:saveB.ZoneId))
                    throw new Exception("Two reviewed empty slot writers both succeeded or lost winner");
                string raceDirectory=Path.Combine(raceProfile,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
                if(!File.ReadAllBytes(Path.Combine(raceDirectory,"checkpoint.json")).SequenceEqual(CheckpointSaveCodec.Encode(winner[0]?saveA:saveB,exported.ProjectId))||
                    Directory.EnumerateFiles(raceDirectory,"*.tmp").Any())throw new Exception("Empty reviewed slot publication changed winner bytes or leaked staging");
            }
            selector.SelectedIndex=0;
            await Until(()=>Hit(save)&&Hit(load)&&summary.Text!.Contains(EditorLocalization.Format("GameSlotLocation",camp.Name+" · "+campSave.Name))&&
                summary.Text!.Contains(EditorLocalization.Format("GameSlotCurrent",vault.Name+" · "+vaultSave.Name)),"Slot review old/new locations missing");
            CaptureTestWindow(game,"save-slot-preview-small");
            var pausedActor=Marker(vaultPlayer)??throw new Exception("Slot review paused actor absent");double x=Center(pausedActor);
            async Task<Window> OpenOverwrite()
            {
                Click(save);await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameSlotOverwriteTitle")),"Slot overwrite confirmation missing");
                return game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameSlotOverwriteTitle"));
            }
            var modal=await OpenOverwrite();
            try
            {
                if(!Find<TextBlock>(modal,"GameSlotOverwriteBefore").Text!.Contains(camp.Name)||!Find<TextBlock>(modal,"GameSlotOverwriteAfter").Text!.Contains(vault.Name))throw new Exception("Slot overwrite missing before/after");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"save-slot-overwrite-confirm");
                Click(Find<Button>(modal,"GameSlotOverwriteCancel"));await Until(()=>!modal.IsVisible&&save.IsEnabled,"Slot overwrite cancel did not return");
            }finally{if(modal.IsVisible)modal.Close(false);}
            if(!firstBytes.SequenceEqual(File.ReadAllBytes(path1))||!secondBytes.SequenceEqual(File.ReadAllBytes(path2))||!autoBytes.SequenceEqual(File.ReadAllBytes(autoPath))||
                !State(2,1)||!ReferenceEquals(pausedActor,Marker(vaultPlayer))||Center(pausedActor)!=x)throw new Exception("Slot overwrite cancel changed file or world");
            modal=await OpenOverwrite();
            try
            {
                File.WriteAllBytes(path1,secondBytes);Click(Find<Button>(modal,"GameSlotOverwriteConfirm"));
                await Until(()=>!modal.IsVisible&&Displays(L("GameSlotChanged")),"Slot overwrite stale bytes were not rejected");
            }finally{if(modal.IsVisible)modal.Close(false);}
            if(!secondBytes.SequenceEqual(File.ReadAllBytes(path1)))throw new Exception("Stale reviewed slot replaced external bytes");
            File.WriteAllBytes(path1,firstBytes);
            modal=await OpenOverwrite();
            try{Click(Find<Button>(modal,"GameSlotOverwriteConfirm"));await Until(()=>!modal.IsVisible&&Displays(L("GameSaveDone")),"Slot overwrite approved write missing");}
            finally{if(modal.IsVisible)modal.Close(false);}
            if(slot1.Load().SceneId!=vault.SceneId||slot1.Load().ZoneId!=vaultSave.Id||slot1.Load().Session.Single(v=>v.Key==keys).Value!=2||
                slot1.Load().Session.Single(v=>v.Key==core).Value!=1||!secondBytes.SequenceEqual(File.ReadAllBytes(path2))||!autoBytes.SequenceEqual(File.ReadAllBytes(autoPath)))
                throw new Exception("Slot overwrite changed other slots or wrong checkpoint");
            // Corrupt, foreign and incompatible data are not presented as playable; load remains explicitly validated.
            File.WriteAllText(path3,"{bad");selector.SelectedIndex=2;await Until(()=>summary.Text!.Contains(L("GameSlotUnreadable"))&&load.IsEnabled,"Slot corrupt preview missing");
            Click(load);await Until(()=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsEffectivelyVisible&&t.Text?.StartsWith(L("GameLoadFailed").Split('{')[0])==true),"Slot corrupt load refusal missing");
            if(!ReferenceEquals(pausedActor,Marker(vaultPlayer))||!State(2,1)||File.ReadAllText(path3)!="{bad")throw new Exception("Slot corrupt load changed world/file");
            Guid foreign=Guid.NewGuid();var saved=slot2.Load();File.WriteAllBytes(path3,CheckpointSaveCodec.Encode(saved with{ProjectId=foreign},foreign));selector.SelectedIndex=1;selector.SelectedIndex=2;
            await Until(()=>summary.Text!.Contains(L("GameSlotUnreadable")),"Slot foreign preview missing");
            slot3.Save(saved with{ZoneId=Guid.NewGuid()});selector.SelectedIndex=1;selector.SelectedIndex=2;
            await Until(()=>summary.Text!.Contains(EditorLocalization.Format("GameSlotIncompatible",vault.Name+" · "+slot3.Load().ZoneId.ToString("D"))),"Slot incompatible scene/zone preview missing");
            selector.SelectedIndex=CheckpointSaveStore.SlotCount;await Until(()=>!save.IsEnabled&&load.IsEnabled&&summary.Text!.Contains(vault.Name),"Slot automatic preview/load-only missing");
            // Return to the explicitly selected manual checkpoint and continue.
            selector.SelectedIndex=0;Click(load);await Until(()=>State(2,1)&&Displays(L("VaultEscapeVault"))&&!selector.IsVisible,"Slot reviewed load failed");
            Move(true);await Until(()=>Displays(L("VaultEscapeCamp"))&&State(2,1),"Slot reviewed load return failed");Move(false);
            Move(true);await Until(()=>Displays(L("VaultEscapeVictory"))&&State(2,1),"Slot reviewed load victory failed");Move(false);
        }finally{game.Close();}
    }

    /// <summary>Start a new session from a live cross-scene game without damaging saved slots or mislabeling victory.</summary>
    private async Task VerifyGameNewSessionAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys",core="Vault.Core";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Новая игра",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));
        var button=SceneHud.Read(camp).Buttons.Single();var player=ScenePlayer.Read(camp).Id;var vaultPlayer=ScenePlayer.Read(vault).Id;
        var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        string gatePrompt=EditorLocalization.Format("ScriptLockedPortalNearBoth","E");
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        await ShowProjectAsync(project);
        try
        {
            EngineRuntimeService World()=>_runtimeService??throw new Exception("New session F5 missing");
            async Task Focus(){await Task.Delay(60);World().SetPreviewFocus(true);}
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(Func<bool> done,string error)
            {
                var old=World();old.SetMovementKey(3,true);for(int i=0;i<280&&!done()&&!World().GameEnded;i++)Step(1);
                if(ReferenceEquals(old,_runtimeService))old.SetMovementKey(3,false);
                if(!done())throw new Exception(error);
            }
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Focus();
            Walk(()=>World().LogicStatus==gatePrompt&&World().CaptureSnapshot().Single(e=>e.Id==player).Transform.PositionX>=70,"New session F5 gate not reached");
            World().QueueHudClick(button.Id);Step(1);if(_runtimeScene?.SceneId!=vault.SceneId)throw new Exception("New session F5 transition missing");
            await Focus();Walk(()=>World().HasCheckpoint,"New session F5 vault checkpoint missing");Walk(()=>_runtimeScene?.SceneId==camp.SceneId,"New session F5 return missing");
            await Focus();Walk(()=>World().GameWon,"New session F5 victory missing");
            if(!World().HasCheckpoint||World().SessionState.Read(keys)!=2||World().SessionState.Read(core)!=1)throw new Exception("New session F5 fixture lacks victory checkpoint");
            var view=_runtimePreview??throw new Exception("New session F5 preview missing");var retry=Find<Button>(view,"GameRetryAction");
            if(!retry.IsEffectivelyVisible||retry.Content?.ToString()!=L("GameRetry")||Find<Button>(view,"GameNewSession").IsVisible)throw new Exception("F5 victory falsely labeled checkpoint retry");
            Click(retry);await Focus();
            if(_runtimeScene?.SceneId!=camp.SceneId||World().SessionState.Read(keys)!=0||World().SessionState.Read(core)!=0||World().HasCheckpoint)
                throw new Exception("New session F5 victory did not start fresh");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"NewSessionRuntime"),parent=Path.Combine(root.FullName,"NewSessionExport"),saves=Path.Combine(root.FullName,"NewSessionSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,camp))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);var slot=new CheckpointSaveStore(saves,exported.ProjectId,1);
        string saveDirectory=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"));
        string manualPath=Path.Combine(saveDirectory,"checkpoint.json"),autoPath=Path.Combine(saveDirectory,"checkpoint-auto.json");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool AtGate()=>Marker(player) is {} p&&Marker(gate.Id) is {} zone&&Center(p)>=Center(zone);
        bool Hit(Control control)
        {
            if(!control.IsEffectivelyVisible||!control.IsEnabled||control.Bounds.Width<=0||control.Bounds.Height<=0||
                control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),game) is not {} p||
                p.X<0||p.Y<0||p.X>game.Bounds.Width||p.Y>game.Bounds.Height)return false;
            var hit=game.InputHitTest(p) as Visual;return hit is not null&&(ReferenceEquals(hit,control)||hit.GetVisualAncestors().Contains(control));
        }
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"New session standalone initial missing");
            if(Find<Button>(game,"GameNewSession").IsVisible)throw new Exception("New session button visible while playing");
            Move(true);await Until(()=>AtGate()&&Displays(gatePrompt)&&State(2,0),"New session standalone gate missing");Move(false);
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
            await Until(()=>Displays(L("VaultEscapeVault"))&&State(2,0),"New session standalone vault missing");
            Move(true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==vaultSave.Id&&State(2,1),"New session vault checkpoint missing");Move(false);
            Pause();game.UpdateLayout();var save=Action(game,"GameSaveCheckpoint");var newGame=Find<Button>(game,"GameNewSession");
            await Until(()=>Hit(save)&&Hit(newGame),"New session compact pause menu controls obscured");Click(save);
            await Until(()=>slot.Exists()&&Displays(L("GameSaveDone")),"New session manual slot not saved");
            byte[] manual=File.ReadAllBytes(manualPath),automatic=File.ReadAllBytes(autoPath);
            var priorActor=Marker(vaultPlayer)??throw new Exception("New session paused actor missing");double x=Center(priorActor);
            async Task<Window> Confirm()
            {
                Click(newGame);await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle")),"New session confirmation missing");
                return game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GameNewSessionTitle"));
            }
            var modal=await Confirm();
            try
            {
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"game-new-session-confirm");
                Click(Find<Button>(modal,"GameNewSessionCancel"));await Until(()=>!modal.IsVisible&&newGame.IsEnabled,"New session cancel not returned");
            }finally{if(modal.IsVisible)modal.Close(false);}
            if(!State(2,1)||!Displays(L("VaultEscapeVault"))||!ReferenceEquals(priorActor,Marker(vaultPlayer))||Center(priorActor)!=x||
                !manual.SequenceEqual(File.ReadAllBytes(manualPath))||!automatic.SequenceEqual(File.ReadAllBytes(autoPath))||!Find<ComboBox>(game,"GameSaveSlotChoice").IsVisible)
                throw new Exception("New session cancel mutated paused game or slots");
            modal=await Confirm();
            try{Click(Find<Button>(modal,"GameNewSessionConfirm"));await Until(()=>!modal.IsVisible,"New session confirm not closed");}
            finally{if(modal.IsVisible)modal.Close(false);}
            await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp"))&&!newGame.IsVisible,"New session did not reset launch scene");
            if(!manual.SequenceEqual(File.ReadAllBytes(manualPath))||!automatic.SequenceEqual(File.ReadAllBytes(autoPath))||Displays(L("GameAutosaveDone")))
                throw new Exception("Starting new session rewrote saves or retained stale autosave notification");
            Pause();game.UpdateLayout();var load=Action(game,"GameLoadCheckpoint");
            await Until(()=>Hit(load)&&!Action(game,"GameSaveCheckpoint").IsEnabled,"New session old slot load unavailable or new checkpoint fabricated");
            Click(load);await Until(()=>State(2,1)&&Displays(L("VaultEscapeVault")),"New session old manual slot not restored");
            Move(true);await Until(()=>Displays(L("VaultEscapeCamp"))&&State(2,1),"New session restored vault return failed");Move(false);
            Move(true);await Until(()=>Displays(L("VaultEscapeVictory"))&&State(2,1),"New session restored victory missing");Move(false);
            var retry=Find<Button>(game,"GameRetryAction");await Until(()=>Hit(retry),"New session victory restart obscured");
            if(retry.Content?.ToString()!=L("GameRetry")||newGame.IsVisible)throw new Exception("Standalone victory retry mislabeled or duplicate");
            byte[] latestAuto=File.ReadAllBytes(autoPath);Click(retry);await Until(()=>State(0,0)&&Displays(L("VaultEscapeCamp")),"New session victory restart did not reset");
            if(!manual.SequenceEqual(File.ReadAllBytes(manualPath))||!latestAuto.SequenceEqual(File.ReadAllBytes(autoPath)))throw new Exception("Victory restart rewrote saved slots");
            game.UpdateLayout();await Task.Delay(100);CaptureTestWindow(game,"game-new-session-fresh");
        }finally{game.Close();}
    }

    /// <summary>Choose an exact remote-scene key from the actual trigger picker; cross-scene stock survives standalone reload.</summary>
    private async Task VerifyProjectSharedKeyPickerAsync(DirectoryInfo root,bool reviewOnly=false)
    {
        const string key="Quest.RemoteKey",other="quest.remotekey",titleA="Станция сбора",titleB="Комната финиша",blocked="Нужен образец из станции.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Ключ другой сцены");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var first=await _projectService.LoadMainSceneAsync(project);var second=await _projectService.CreateSceneAsync(project,titleB);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Actor(string name)=>SceneBox2D.Write(Object(name,0),new SceneBox2D(4,4));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0,Guid? dest=null)=>SceneBox2D.Write(e,new SceneBox2D(18,30,IsTrigger:true,TriggerAction:action,TargetScene:dest));
        var actorA=Actor("Игрок A");var actorB=Actor("Игрок B");
        var item=Zone(ForgeSceneSprite2D.Write(Object("Образец",45),sprite));var portal=Zone(Object("Переход",120),7,second.SceneId);
        var checkpoint=Zone(Object("Сохранение",35),6);var goal=Zone(Object("Финиш",100));
        HudText Text(string text,double y,HudBinding? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=420,Height=28,FontSize=18,Color="#FFFFFF",Binding=binding};
        first=SceneHud.Write(new ScenePlayer(actorA.Id,80).Write(first with{Name=titleA,Entities=[actorA,item,portal]}),new HudDocument{Version=1,
            Texts=[Text(titleA,8),Text("Запас: ",40,new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key})]});
        second=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(actorB.Id,80).Write(second with{Entities=[actorB,checkpoint,goal]}),
            new HudDocument{Version=1,Texts=[Text(titleB,8),Text("Другой регистр: ",40,new HudBinding{Source=HudValueSource.SessionInt,SessionKey=other})]}),true);
        await _projectService.SaveSceneAsync(project,first);await _projectService.SaveSceneAsync(project,second);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,second);
        var pickup=SceneGraphDraft.Create(titleA,ProjectService.GraphTriggers(first),ProjectService.GraphSceneTargets(first,catalog),ProjectService.GraphEntities(first),hudTexts:ProjectService.GraphHudTexts(first));
        pickup.AttachPersistentCollectible(item,new(key,2,"Запас: "));
        var firstSource=await ProjectService.SaveSceneGraphAsync(project,first,pickup.Document,null);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,second,null,catalog);
        var remote=report.Rows.Single(r=>r.Key==key);
        if(report.Incomplete||remote.References.Length!=1||remote.References[0].SceneId!=first.SceneId||remote.References[0].Usage.GraphWrites!=1||
            !report.Rows.Any(r=>r.Key==other&&r.References.Single().SceneId==second.SceneId)||report.Rows.Any(r=>r.Key.StartsWith(CollectibleScriptSettings.FlagPrefix,StringComparison.Ordinal)))
            throw new Exception("Project key catalog exact sources or reserved flags incorrect");
        var sites=remote.References.Single().Sites??[];
        var graphId=pickup.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key).Id;
        var readNode=pickup.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.LoadSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key);
        var hudId=SceneHud.Read(first).Texts.Single(t=>t.Binding?.SessionKey==key).Id;
        if(sites.Length!=3||sites.SingleOrDefault(site=>site.Id==graphId) is not {Reads:true,Writes:true,Kind:"SharedKeySiteGraph"}||
            sites.SingleOrDefault(site=>site.Id==readNode.Id) is not {Reads:true,Writes:false,Kind:"SharedKeySiteGraph"}||
            sites.SingleOrDefault(site=>site.Id==hudId) is not {Reads:true,Writes:false,Kind:"SharedKeySiteText"}||
            remote.References.Single().SitesTruncated||!report.Rows.Single(r=>r.Key==other).References.Single().Sites!.All(site=>site.Key==other))
            throw new Exception("Project key catalog exact node/HUD sites, access or case mismatch.");
        var dense=pickup.Document with{Nodes=Enumerable.Range(0,100).Select(_=>readNode with{Id=Guid.NewGuid()}).ToArray(),Connections=[]};
        var denseReport=await ProjectService.ReadProjectSharedKeysAsync(project,second,dense,catalog);
        var denseSites=denseReport.Rows.Single(r=>r.Key==key).References.Single(r=>r.SceneId==second.SceneId);
        if(denseReport.Incomplete||denseSites.Usage.GraphReads!=100||denseSites.Sites?.Length!=96||!denseSites.SitesTruncated)
            throw new Exception("Exact detail bounds changed aggregate counts or omitted truncation.");
        // A broken remote graph is reported incomplete; remaining valid HUD references still appear.
        string graphFile=Path.Combine(directory,ProjectService.SceneGraphRelative(first.SceneId));
        byte[] sourceBytes=File.ReadAllBytes(graphFile);var sourceTime=File.GetLastWriteTimeUtc(graphFile);
        try
        {
            File.WriteAllText(graphFile,"{broken");var partial=await ProjectService.ReadProjectSharedKeysAsync(project,second,null,catalog);
            if(!partial.Incomplete||partial.UnreadableGraphs!=1||partial.Rows.Single(r=>r.Key==key).References.Single().Usage.GraphWrites!=0||
                partial.Rows.Single(r=>r.Key==key).References.Single().Sites is not [{Kind:"SharedKeySiteText"}])
                throw new Exception("Project key catalog hid incomplete remote graph");
            var parsed=System.Text.Json.Nodes.JsonNode.Parse(sourceBytes)??throw new Exception("Project key fixture JSON missing");
            parsed["nodes"]![0]!["properties"]=null;File.WriteAllText(graphFile,parsed.ToJsonString());
            var malformed=await ProjectService.ReadProjectSharedKeysAsync(project,second,null,catalog);
            if(!malformed.Incomplete||malformed.UnreadableGraphs!=1||malformed.Rows.Single(r=>r.Key==key).References.Single().Usage.GraphWrites!=0)
                throw new Exception("Project key catalog treated structurally malformed graph as complete");
        }finally{File.WriteAllBytes(graphFile,sourceBytes);File.SetLastWriteTimeUtc(graphFile,sourceTime);}
        byte[] sceneBytes=File.ReadAllBytes(second.SceneFilePath);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        await ShowProjectAsync(project);await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(second.SceneFilePath)));
        RefreshHierarchy(goal.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());TriggerScriptPickerWindow? picker=null;
        try
        {
            await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Project key trigger picker missing");
            var window=picker??throw new Exception("Project key trigger picker null");Find<ComboBox>(window,"TriggerScriptRecipe").SelectedIndex=5;
            var input=Find<TextBox>(window,"TriggerObjectiveCounter");var local=Find<ComboBox>(window,"TriggerObjectiveSuggestions");string before=input.Text??"";
            if(local.Items.Cast<object>().Any(o=>o.ToString()==key)||!local.Items.Cast<object>().Any(o=>o.ToString()==other))throw new Exception("Project key local-only control unexpectedly included remote key");
            async Task<Window> Open()
            {
                Click(Find<Button>(window,"TriggerObjectiveCounterProjectKeys"));
                await Until(()=>window.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle")),"Project key catalog modal missing");
                return window.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle"));
            }
            var modal=await Open();
            try
            {
                var search=Find<TextBox>(modal,"ProjectSharedKeysSearch");search.Text=titleA;
                var list=Find<ListBox>(modal,"ProjectSharedKeysList");await Until(()=>list.Items.Count==1,"Project key scene search did not isolate remote key");
                list.SelectedItem=list.Items.Cast<object>().Single();await Until(()=>Find<Button>(modal,"ProjectSharedKeysApply").IsEnabled&&Find<SelectableTextBlock>(modal,"ProjectSharedKeysDetails").Text!.Contains(first.SceneId.ToString("D"))&&
                    Find<SelectableTextBlock>(modal,"ProjectSharedKeysDetails").Text!.Contains(graphId.ToString("D"))&&
                    Find<SelectableTextBlock>(modal,"ProjectSharedKeysDetails").Text!.Contains(hudId.ToString("D")),"Project key exact source details missing");
                await Until(()=>Find<TextBlock>(modal,"StudioSharedKeySelected").Text==key,"Project key selection title missing.");
                search.Text=key;await Until(()=>list.SelectedItem is ProjectSharedKeyRow row&&row.Key==key&&Find<Button>(modal,"ProjectSharedKeysApply").IsEnabled,
                    "Matching search lost the exact case-sensitive selected key");
                search.Text=titleB;await Until(()=>list.ItemCount==1&&list.SelectedItem is null&&!Find<Button>(modal,"ProjectSharedKeysApply").IsEnabled,
                    "Filtering away the chosen key silently selected a different source");
                search.Text="";await Until(()=>list.SelectedItem is ProjectSharedKeyRow row&&row.Key==key&&Find<Button>(modal,"ProjectSharedKeysApply").IsEnabled,
                    "Clearing search did not restore the exact selected key");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"project-shared-key-picker");
                Click(Find<Button>(modal,"ProjectSharedKeysCancel"));await Until(()=>!modal.IsVisible,"Project key cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            if(input.Text!=before||await ProjectService.ReadSceneGraphSourceAsync(project,second) is not null)throw new Exception("Project key cancel changed parent field or graph");
            if(reviewOnly)
            {
                // The focused PR reviews the actual dialog; main retains the complete export scenario.
                window.Close();await Until(()=>!window.IsVisible&&!_confirming,"Project key review picker did not close.");
                return;
            }
            modal=await Open();
            try
            {
                var list=Find<ListBox>(modal,"ProjectSharedKeysList");list.SelectedItem=list.Items.OfType<ProjectSharedKeyRow>().Single(r=>r.Key==key);
                var apply=Find<Button>(modal,"ProjectSharedKeysApply");await Until(()=>apply.IsEnabled&&Find<SelectableTextBlock>(modal,"ProjectSharedKeysDetails").Text!.Contains(key),"Project key exact chosen row missing");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"project-shared-key-picker");Click(apply);await Until(()=>!modal.IsVisible,"Project key selection not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>input.Text==key,"Project key selection did not copy exact case");
            if(await ProjectService.ReadSceneGraphSourceAsync(project,second) is not null||!sceneBytes.SequenceEqual(File.ReadAllBytes(second.SceneFilePath)))
                throw new Exception("Project key selection wrote before recipe apply");
            Find<TextBox>(window,"TriggerObjectiveThreshold").Text="2";Find<TextBox>(window,"TriggerObjectiveBlockedText").Text=blocked;
            var insert=Find<Button>(window,"TriggerScriptApply");await Until(()=>insert.IsEnabled,"Project key gate apply disabled");Click(insert);await Until(()=>!window.IsVisible,"Project key recipe not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Project key graph authoring missing");
            var editor=graph??throw new Exception("Project key graph null");Click(Action(editor,"GraphMoreTools"));
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Project key gate Undo missing");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Project key gate not one Undo");Click(Action(editor,"GraphRedo"));
            await Until(()=>Action(editor,"GraphUndo").IsEnabled&&!Action(editor,"GraphRedo").IsEnabled,"Project key gate redo not restored");
            Click(Find<Button>(editor,"GraphProjectSharedKeysButton"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle")),"Project key graph usage browser missing");
            var browser=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle"));
            try
            {
                var rows=Find<ListBox>(browser,"ProjectSharedKeysList");var sitesPicker=Find<ComboBox>(browser,"ProjectSharedKeysLocalSites");
                var jump=Find<Button>(browser,"ProjectSharedKeysJump");
                rows.SelectedItem=rows.Items.OfType<ProjectSharedKeyRow>().Single(r=>r.Key==other);
                await Until(()=>sitesPicker.ItemCount==0&&!jump.IsEnabled,"HUD-only key unexpectedly offers graph navigation");
                rows.SelectedItem=rows.Items.OfType<ProjectSharedKeyRow>().Single(r=>r.Key==key);
                await Until(()=>sitesPicker.Items.Count>0&&Find<SelectableTextBlock>(browser,"ProjectSharedKeysDetails").Text!.Contains(first.SceneId.ToString("D")),"Current draft and saved scene reference not shown");
                var exactRow=(ProjectSharedKeyRow)rows.SelectedItem!;
                var currentSite=exactRow.References.Single(r=>r.SceneId==second.SceneId).Sites!.Single(s=>s.Kind=="SharedKeySiteGraph"&&s.Label==GraphNodeTypes.BranchSessionInt);
                sitesPicker.SelectedItem=sitesPicker.Items.Cast<object>().Single(o=>o.ToString()!.Contains(currentSite.Id.ToString("D")));
                await Until(()=>jump.IsEnabled&&!Find<Button>(browser,"ProjectSharedKeysApply").IsVisible,"Read-only browser did not enable exact current node");
                var search=Find<TextBox>(browser,"ProjectSharedKeysSearch");search.Text=key;
                bool ExactNode()=>jump.IsEnabled&&sitesPicker.SelectedItem?.ToString()?.Contains(currentSite.Id.ToString("D"))==true;
                await Until(ExactNode,"Matching search lost exact graph source");
                search.Text="__no_matching_key__";await Until(()=>!jump.IsEnabled&&rows.SelectedItem is null,"Hidden graph source remained actionable");
                search.Text="";await Until(ExactNode,"Clearing search lost exact graph UUID");
                browser.UpdateLayout();await Task.Delay(100);CaptureTestWindow(browser,"project-shared-key-graph-usages");
                Click(jump);await Until(()=>!browser.IsVisible,"Project key navigation did not close browser");
                await Until(()=>editor.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid id&&id==currentSite.Id&&
                    (b.BorderBrush as Avalonia.Media.ISolidColorBrush)?.Color==Avalonia.Media.Colors.Gold),"Project key browser failed to reveal exact current draft node");
                if(!Action(editor,"GraphUndo").IsEnabled||Action(editor,"GraphRedo").IsEnabled||
                    await ProjectService.ReadSceneGraphSourceAsync(project,second) is not null)throw new Exception("Project key navigation changed history or wrote graph");
            }finally{if(browser.IsVisible)browser.Close();}
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Project key graph Save not closed");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,second)??throw new Exception("Project key gate source missing");
        if(!saved.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key&&SceneGraphDraft.ReadValue(n,"value")=="2")||
            !firstSource.Bytes.SequenceEqual(File.ReadAllBytes(graphFile))||!sceneBytes.SequenceEqual(File.ReadAllBytes(second.SceneFilePath)))
            throw new Exception("Project key gate changed source or selected wrong key");
        // The normal tabbed editor jumps to the exact saved remote node, never a changed source.
        var sessionTask=GraphEditorWindow.RunSessionAsync(this,project,second,saved,catalog,null);
        GraphEditorWindow? sessionEditor=null;
        try
        {
            await Until(()=>(sessionEditor=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,
                "Project key session missing");
            var origin=sessionEditor!;
            async Task<Window> RemoteBrowser()
            {
                var open=Find<Button>(origin,"GraphProjectSharedKeysButton");
                await Until(()=>origin.IsVisible&&origin.IsEnabled&&open.IsEnabled,"Project key session browser disabled");
                Click(open);await Until(()=>origin.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle")),"Cross-scene key browser missing");
                var browser=origin.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ProjectSharedKeysTitle"));
                var rows=Find<ListBox>(browser,"ProjectSharedKeysList");rows.SelectedItem=rows.Items.OfType<ProjectSharedKeyRow>().Single(r=>r.Key==key);
                var choices=Find<ComboBox>(browser,"ProjectSharedKeysLocalSites");
                await Until(()=>choices.Items.Cast<object>().Any(o=>o.ToString()!.Contains(graphId.ToString("D"))),"Saved remote graph node not offered");
                choices.SelectedItem=choices.Items.Cast<object>().Single(o=>o.ToString()!.Contains(graphId.ToString("D")));
                await Until(()=>Find<Button>(browser,"ProjectSharedKeysJump").IsEnabled,"Cross-scene key jump not enabled");
                return browser;
            }
            var browser=await RemoteBrowser();
            try
            {
                File.WriteAllBytes(graphFile,sourceBytes.Concat(new byte[]{32}).ToArray());
                Click(Find<Button>(browser,"ProjectSharedKeysJump"));
                await Until(()=>origin.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L("ProjectSharedKeysStaleTarget")),"Changed graph did not refuse cross-scene key jump");
                if(!origin.IsVisible||OwnedWindows.OfType<GraphEditorWindow>().Count(w=>w.IsVisible)!=1)
                    throw new Exception("Changed graph unexpectedly replaced the current tab");
            }
            finally{if(browser.IsVisible)browser.Close();File.WriteAllBytes(graphFile,sourceBytes);File.SetLastWriteTimeUtc(graphFile,sourceTime);}
            browser=await RemoteBrowser();
            browser.UpdateLayout();await Task.Delay(100);CaptureTestWindow(browser,"project-shared-key-remote-navigation");
            Click(Find<Button>(browser,"ProjectSharedKeysJump"));
            await Until(()=>(sessionEditor=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null&&sessionEditor!=origin,
                "Remote graph tab did not open");
            var destination=sessionEditor!;
            await Until(()=>destination.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid id&&id==graphId&&
                (b.BorderBrush as Avalonia.Media.ISolidColorBrush)?.Color==Avalonia.Media.Colors.Gold),"Remote graph did not focus exact saved UUID");
            var originTab=destination.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GraphSceneTab"&&b.Tag is Guid id&&id==second.SceneId);
            Click(originTab);
            await Until(()=>(sessionEditor=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null&&sessionEditor!=destination,
                "Original key graph tab was lost");
            var reopenedSource=await ProjectService.ReadSceneGraphSourceAsync(project,second);
            if(!sourceBytes.SequenceEqual(File.ReadAllBytes(graphFile))||reopenedSource is null||!saved.Bytes.SequenceEqual(reopenedSource.Bytes))
                throw new Exception("Cross-scene key navigation changed saved graph bytes");
        }
        finally
        {
            // Closing the active tab restores other tabs; clear them individually.
            for(int i=0;i<4&&!sessionTask.IsCompleted;i++)
            {
                var active=OwnedWindows.OfType<GraphEditorWindow>().FirstOrDefault(w=>w.IsVisible);
                if(active is not null)
                {
                    foreach(var child in active.OwnedWindows.Where(w=>w.IsVisible).ToArray())child.Close();
                    active.Close(false);
                }
                await Task.Delay(120);
            }
            await sessionTask.WaitAsync(TimeSpan.FromSeconds(5));
        }
        await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(first.SceneFilePath)));
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Project key F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            world.SetMovementKey(3,true);for(int i=0;i<240&&_runtimeScene?.SceneId!=second.SceneId;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            if(_runtimeScene?.SceneId!=second.SceneId||_runtimeService?.SessionState.Read(key)!=2)throw new Exception("Project key F5 transition lost carry");
            world=_runtimeService??throw new Exception("Project key destination world missing");await Task.Delay(80);world.SetPreviewFocus(true);world.SetMovementKey(3,true);
            for(int i=0;i<240&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetMovementKey(3,false);
            if(!world.GameWon||world.SessionState.Read(key)!=2||world.SessionState.Read(other)!=0)throw new Exception("Project key F5 wrong exact gate state");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"ProjectKeyRuntime"),parent=Path.Combine(root.FullName,"ProjectKeyExport"),saves=Path.Combine(root.FullName,"ProjectKeySaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,first))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            Show();await Until(()=>Displays(titleA)&&Displays("Запас: 0"),"Project key exported start missing");
            Move(true);await Until(()=>Displays(titleB),"Project key exported transition failed");Move(false);
            Move(true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==2),"Project key carried checkpoint missing");Move(false);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            Show();await Until(()=>Displays(titleA),"Project key fresh reopen missing");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Project key actual slot unavailable");Click(load);
            await Until(()=>Displays(titleB)&&Displays("Другой регистр: 0"),"Project key restored wrong scene or case");
            Move(true);await Until(()=>Displays(L("ScriptObjectiveReached")),"Project key restored objective gate failed");Move(false);
            game.UpdateLayout();await Task.Delay(100);CaptureTestWindow(game,"project-shared-key-victory");
        }finally{game.Close();}
    }

    /// <summary>Compare complete candidate identities/settings and the unchanged draft, including the immutable cache hit.</summary>
    private static string CompareCollectionPortalRecognition(ForgeSceneManifest scene,Func<SceneGraphDraft> create,int expected)
    {
        var previous=create();previous.PreviousCollectionPortalScanForSmoke=true;var optimized=create();
        var baseline=previous.CollectionPortalEdits(scene);var current=optimized.CollectionPortalEdits(scene);
        string Signature(CollectionPortalEditShape[] shapes)=>System.Text.Json.JsonSerializer.Serialize(shapes);
        string signature=Signature(baseline);
        if(baseline.Length!=expected||current.Length!=expected||Signature(current)!=signature||previous.CanUndo||optimized.CanUndo||
            !ReferenceEquals(previous.Document,optimized.Document)||baseline.Any(s=>!ReferenceEquals(s.Source,previous.Document))||
            current.Any(s=>!ReferenceEquals(s.Source,optimized.Document))||
            !ReferenceEquals(baseline,previous.CollectionPortalEdits(scene))||!ReferenceEquals(current,optimized.CollectionPortalEdits(scene)))
            throw new Exception("Collection portal fast rejection changed exact recognition/cache/history");
        return signature;
    }

    /// <summary>Cold A/B/B/A scan measurement only; called by the isolated diagnostic probe, not an additional CI stage.</summary>
    private async Task VerifyCollectionPortalRecognitionPerfAsync(DirectoryInfo root)
    {
        string template=Path.GetFullPath("samples/2D-Demo");
        var projects=new (string Label,Func<Task<ForgeProjectManifest>> Create,int Expected)[]
        {
            ("QuestLab",()=>_projectService.CreateFromTemplateAsync(root.FullName,"Perf quest",template,questLab:true),0),
            ("Recovery",()=>_projectService.CreateFromTemplateAsync(root.FullName,"Perf recovery",template,recoveryStation:true),0),
            ("BranchCamp",()=>_projectService.CreateFromTemplateAsync(root.FullName,"Perf branch",template,branchExpedition:true),0),
            ("VaultCamp",()=>_projectService.CreateFromTemplateAsync(root.FullName,"Perf vault",template,vaultEscape:true),1)
        };
        foreach(var item in projects)
        {
            var project=await item.Create();var scene=await _projectService.LoadMainSceneAsync(project);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Collection portal benchmark source missing");
            var triggers=ProjectService.GraphTriggers(scene);var targets=ProjectService.GraphSceneTargets(scene,catalog);var entities=ProjectService.GraphEntities(scene);
            var buttons=ProjectService.GraphButtons(scene);var hudElements=ProjectService.GraphHudElements(scene);var texts=ProjectService.GraphHudTexts(scene);
            SceneGraphDraft Draft(GraphDocument document)=>new(document,triggers,targets,entities,buttons,hudElements,hudTexts:texts);
            void Measure(string name,GraphDocument doc,int expected)
            {
                string signature=CompareCollectionPortalRecognition(scene,()=>Draft(doc),expected);
                const int repetitions=32;
                foreach(bool warm in new[]{false,true})
                foreach(bool old in new[]{true,false,false,true})
                {
                    long bytes=0,ticks=0;CollectionPortalEditShape[]? result=null;
                    for(int i=0;i<repetitions;i++)
                    {
                        var draft=Draft(doc);draft.PreviousCollectionPortalScanForSmoke=old;
                        // Real RefreshDialogueTextButton has already visited these sibling recognizers.
                        if(warm){_=draft.MissionHudEdits(scene);_=draft.CollectibleEdits(scene);_=draft.LockedPortalEdits(scene);}
                        long start=System.Diagnostics.Stopwatch.GetTimestamp(),allocated=GC.GetAllocatedBytesForCurrentThread();
                        result=draft.CollectionPortalEdits(scene);
                        bytes+=GC.GetAllocatedBytesForCurrentThread()-allocated;ticks+=System.Diagnostics.Stopwatch.GetTimestamp()-start;
                        if(result.Length!=expected||draft.CanUndo||!ReferenceEquals(draft.Document,doc))throw new Exception("Collection portal measurement mutated draft");
                    }
                    if(System.Text.Json.JsonSerializer.Serialize(result)!=signature)throw new Exception("Collection portal measured result mismatch");
                    Console.WriteLine(FormattableString.Invariant($"COLLECTION_PORTAL_SCAN {name} nodes={doc.Nodes.Length} {(warm?"toolbar":"cold")} {(old?"A":"B")} bytes/call={bytes/(double)repetitions:F1} us/call={ticks*1_000_000.0/System.Diagnostics.Stopwatch.Frequency/repetitions:F3} result={expected}"));
                }
            }
            Measure(item.Label,source.Document,item.Expected);
            if(item.Expected!=1)continue;
            var recognised=Draft(source.Document).CollectionPortalEdits(scene).Single();
            var portalOnly=SceneGraphDraft.Create("Portal only",triggers,targets,entities,buttons,hudElements,hudTexts:texts);
            portalOnly.AttachLockedPortal(scene,scene.Entities.Single(e=>e.Id==recognised.Portal.Trigger),recognised.Portal.Initial);
            var one=scene.Entities.Single(e=>e.Id==recognised.Entities[0]);
            portalOnly.AttachPersistentCollectible(one,new("Other.Stock",1,recognised.Prefix));
            Measure("VaultOnePickup",portalOnly.Document,0);
            var two=scene.Entities.Single(e=>e.Id==recognised.Entities[1]);portalOnly.AttachPersistentCollectible(two,new("Other.Stock",1,recognised.Prefix));
            Measure("VaultWrongPickupKey",portalOnly.Document,0);
            // A valid scene change at Start, without any TriggerEnter, must also be rejected early.
            var noTrigger=SceneGraphDraft.Create("Start scene change",triggers,targets,entities,buttons,hudElements,hudTexts:texts);
            var begin=noTrigger.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
            var continuation=noTrigger.Document.Connections.Single(e=>e.FromNodeId==begin&&e.FromPortId=="out").ToNodeId;
            var transition=noTrigger.AddNode(GraphNodeTypes.ChangeScene,400,2000);noTrigger.SetProperties(transition,"",recognised.Portal.Destination,0);
            noTrigger.Connect(begin,"out",transition);noTrigger.Connect(transition,"out",continuation);_=noTrigger.Compile();
            Measure("VaultNoTrigger",noTrigger.Document,0);
        }
    }

    /// <summary>Balance a real Vault key source and portal together, including the old save and linked mission caption.</summary>
    private async Task VerifyCollectionPortalEditAsync(DirectoryInfo root)
    {
        const string key="Vault.Keys",caption="Соберите хотя бы один ключ.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Сбор и портал",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var vault=catalog.Single(l=>l.SceneId!=scene.SceneId);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Collection portal source missing");
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        _=CompareCollectionPortalRecognition(scene,()=>Draft(source.Document),1);
        var fixture=Draft(source.Document);var shape=fixture.CollectionPortalEdits(scene).Single();
        var mission=shape.Mission??throw new Exception("Collection portal linked HUD missing");
        var values=shape.Initial with{Amount=2,Required=1,InitialCaption=caption};
        if(shape.Pickups.Length!=2||shape.Mission is null||shape.Portal.Destination!=vault.SceneId||fixture.ApplyCollectionPortalEdit(scene,shape,shape.Initial)||fixture.CanUndo)
            throw new Exception("Collection portal initial recognized shape/no-op");
        try{fixture.ApplyCollectionPortalEdit(scene,shape,values with{Required=3});throw new Exception("Unreachable old supply accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(fixture.Document,source.Document)||fixture.CanUndo)throw new Exception("Invalid collection portal changed document");
        var custom=Draft(source.Document);var writer=custom.AddNode(GraphNodeTypes.CommandSessionInt,40,12000);custom.SetProperties(writer,key,null,1,sessionOperation:"add");
        if(custom.CollectionPortalEdits(scene).Length!=0)throw new Exception("Collection portal accepted unknown stock writer");
        _=CompareCollectionPortalRecognition(scene,()=>Draft(custom.Document),0);
        var noPortal=source.Document with{Nodes=source.Document.Nodes.Select(n=>n.NodeTypeId==GraphNodeTypes.ChangeScene?n with
            {NodeTypeId=GraphNodeTypes.Message,Properties=new Dictionary<string,System.Text.Json.JsonElement>{["text"]=System.Text.Json.JsonSerializer.SerializeToElement("No portal")}}:n).ToArray()};
        _=CompareCollectionPortalRecognition(scene,()=>Draft(noPortal),0);
        var saveZone=scene.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);var actor=ScenePlayer.Read(scene).Id;
        string runtime=Path.Combine(root.FullName,"CollectionPortalRuntime"),oldParent=Path.Combine(root.FullName,"CollectionPortalOld"),newParent=Path.Combine(root.FullName,"CollectionPortalNew"),saves=Path.Combine(root.FullName,"CollectionPortalSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var data=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        byte[] oldSlot;
        var slotPath=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");
        try
        {
            Show();await Until(()=>Displays(L("VaultEscapeKeys")+"0"),"Collection portal old initial count");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==saveZone.Id&&Displays(L("VaultEscapeKeys")+"2"),"Collection portal old checkpoint");Move(PhysicalKey.D,false);
            oldSlot=File.ReadAllBytes(slotPath);
        }finally{game.Close();}
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Collection portal graph missing");
            var editor=graph!;Click(Action(editor,"GraphMoreTools"));
            var launch=Find<Button>(editor,"GraphCollectionPortalEditButton");await Until(()=>launch.IsEffectivelyVisible&&launch.IsEnabled,"Collection portal action missing");Click(launch);
            await Until(()=>editor.OwnedWindows.OfType<CollectionPortalEditWindow>().Any(w=>w.IsVisible),"Collection portal modal missing");
            var modal=editor.OwnedWindows.OfType<CollectionPortalEditWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Find<Button>(modal,"CollectionPortalApply");if(apply.IsEnabled)throw new Exception("Collection portal implicit apply");
                Find<TextBox>(modal,"CollectionPortalAmount").Text="2";Find<TextBox>(modal,"CollectionPortalRequired").Text="3";
                await Until(()=>!apply.IsEnabled,"Collection portal impossible threshold");
                Find<TextBox>(modal,"CollectionPortalRequired").Text="1";Find<TextBox>(modal,"CollectionPortalCaption").Text=caption;
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"CollectionPortalPreview").Text!.Contains(vault.SceneId.ToString("D")),"Collection portal valid preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"collection-portal-edit-preview");Click(apply);await Until(()=>!modal.IsVisible,"Collection portal modal did not close");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Collection portal Undo missing");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Collection portal not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Collection portal Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Collection portal save missing");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Collection portal revised graph missing");
        var edited=Draft(revised.Document).CollectionPortalEdits(scene).Single();
        if(edited.Initial!=values||edited.Portal.Entry!=shape.Portal.Entry||!edited.Entities.SequenceEqual(shape.Entities)||edited.Mission?.Entry!=mission.Entry)
            throw new Exception("Collection portal linked identity/settings changed");
        var touched=shape.Pickups.Select(p=>p.Award).Append(shape.Portal.Condition).Append(shape.Portal.Failure).Append(mission.ProgressCondition).Append(mission.InitialCaption).ToHashSet();
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>touched.Contains(n.Id)?source.Document.Nodes.Single(old=>old.Id==n.Id):n).ToArray()};
        if(!source.Bytes.ToArray().SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Collection portal changed unrelated graph");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Collection portal F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            if(!world.Hud.Texts.Any(t=>t.Text==caption))throw new Exception("Collection portal initial HUD not revised");
            void Step()=>OnStepRuntimeClick(this,new RoutedEventArgs());
            world.SetMovementKey(3,true);for(int i=0;i<200&&world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX<70;i++)Step();world.SetMovementKey(3,false);
            if(world.SessionState.Read(key)!=4||world.LogicStatus!=edited.Portal.NearPrompt(edited.Portal.Initial))throw new Exception("Collection portal revised F5 amount");
            world.SetGraphKey("E",true);Step();if(_runtimeScene?.SceneId!=vault.SceneId||_runtimeService?.SessionState.Read(key)!=4)throw new Exception("Collection portal F5 transition/spent stock");
        }finally{StopRuntime();}
        data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            Show();await Until(()=>Displays(L("VaultEscapeKeys")+"0"),"Collection portal revised initial state");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            Find<ComboBox>(game,"GameSaveSlotChoice").SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Collection portal old checkpoint load missing");Click(load);
            await Until(()=>Displays(L("VaultEscapeKeys")+"2")&&Displays(L("VaultEscapeReady")),"Collection portal old stock or linked HUD lost");
            if(!oldSlot.SequenceEqual(File.ReadAllBytes(slotPath)))throw new Exception("Collection portal load rewrote old save");
            var gate=scene.Entities.Single(e=>e.Id==shape.Portal.Trigger);
            Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
            static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
            Move(PhysicalKey.D,true);await Until(()=>Marker(actor) is {} p&&Marker(gate.Id) is {} g&&Center(p)>=Center(g)&&Displays(edited.Portal.NearPrompt(edited.Portal.Initial)),"Collection portal old save restored gate missing");Move(PhysicalKey.D,false);
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==shape.Portal.Button));
            await Until(()=>Displays(L("VaultEscapeVault"))&&Displays(L("VaultEscapeKeys")+"2"),"Collection portal old save could not pass without spending");
        }finally{game.Close();}
    }

    /// <summary>Reconfigure an actual Vault portal, preserve both old checkpoint scene identities and carried keys.</summary>
    private async Task VerifyExistingLockedPortalEditAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys",core="Vault.Core",alternateTitle="Новая комната доступа",blocked="Нужен хотя бы один ключ.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Настройка доступа",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var initialCatalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=initialCatalog.Single(s=>s.SceneId!=camp.SceneId);var alt=await _projectService.CreateSceneAsync(project,alternateTitle);
        var actor=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Игрок"},new ForgeTransform2D(0,0,0,1,1)),new SceneBox2D(4,4));
        HudText Text(string text,double y,HudBinding? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=420,Height=28,FontSize=18,Color="#FFFFFF",Binding=binding};
        alt=SceneHud.Write(new ScenePlayer(actor.Id,80).Write(alt with{Entities=[actor]}),new HudDocument{Version=1,
            Texts=[Text(alternateTitle,8),Text(L("VaultEscapeKeys"),40,new HudBinding{Source=HudValueSource.SessionInt,SessionKey=keys}),
                Text(L("VaultEscapeCoreCount"),72,new HudBinding{Source=HudValueSource.SessionInt,SessionKey=core})]});
        await _projectService.SaveSceneAsync(project,alt);var catalog=await _projectService.LoadSceneCatalogAsync(project,camp);
        var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));var button=SceneHud.Read(camp).Buttons.Single();var player=ScenePlayer.Read(camp).Id;
        var campSave=camp.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,camp)??throw new Exception("Locked edit source missing");
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(camp),ProjectService.GraphSceneTargets(camp,catalog),
            ProjectService.GraphEntities(camp),ProjectService.GraphButtons(camp),ProjectService.GraphHudElements(camp),hudTexts:ProjectService.GraphHudTexts(camp));
        var fixture=Draft(source.Document);var shape=fixture.LockedPortalEdits(camp).Single();
        var values=shape.Initial with{Required=1,BlockMessage=blocked,Key="J",Destination=alt.SceneId};
        if(shape.Trigger!=gate.Id||shape.Button!=button.Id||shape.Required!=2||shape.Destination!=vault.SceneId||fixture.ApplyLockedPortalEdit(camp,shape,shape.Initial)||fixture.CanUndo)
            throw new Exception("Locked edit initial shape or no-op incorrect");
        foreach(var invalid in new[]{values with{Key="W"},values with{Key=null},values with{CounterKey="Wrong.Key"},values with{Button=null},values with{Required=0},values with{Destination=camp.SceneId}})
        {
            try{fixture.ApplyLockedPortalEdit(camp,shape,invalid);throw new Exception("Locked edit invalid choice accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document)||fixture.CanUndo)throw new Exception("Invalid locked edit changed graph");
        }
        var customized=Draft(source.Document with{Nodes=source.Document.Nodes.Select(n=>n.Id==shape.Failure?n with{Properties=new(n.Properties){["text"]=System.Text.Json.JsonSerializer.SerializeToElement("Чужая подпись")}}:n).ToArray()});
        if(customized.LockedPortalEdits(camp).Length!=0)throw new Exception("Locked edit accepted custom failure");
        var occupied=Draft(source.Document);var eventNode=occupied.AddNode(GraphNodeTypes.KeyDown,40,8000);occupied.SetProperties(eventNode,"J",null,0);occupied.Connect(eventNode,"out",occupied.AddNode(GraphNodeTypes.End,320,8000));
        if(occupied.LockedPortalEdits(camp).Single().FreeKeys.Contains("J"))throw new Exception("Locked edit offered occupied key");
        if(!fixture.ApplyLockedPortalEdit(camp,shape,values))throw new Exception("Locked edit direct apply failed");
        var state=new GraphSessionState();var instance=fixture.Compile().Instantiate(session:state);instance.Start();instance.Enter(gate.Id);
        if(instance.KeyChanged("J",true,GraphCompiler.MaxNodes).Message!=shape.FailurePrefix(values)+"0")throw new Exception("Locked edit new threshold refused incorrectly");
        instance.KeyChanged("J",false,GraphCompiler.MaxNodes);state.TryWrite(keys,1);
        if(instance.KeyChanged("E",true,GraphCompiler.MaxNodes).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene)||
            !instance.KeyChanged("J",true,GraphCompiler.MaxNodes).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==alt.SceneId)||state.Read(keys)!=1)
            throw new Exception("Locked edit threshold/key/target incorrectly applied");
        string runtime=Path.Combine(root.FullName,"LockedEditRuntime"),oldParent=Path.Combine(root.FullName,"LockedEditOld"),newParent=Path.Combine(root.FullName,"LockedEditNew"),saves=Path.Combine(root.FullName,"LockedEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string data=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,camp));var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Enter()=>Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool AtGate()=>Marker(player) is {} p&&Marker(gate.Id) is {} zone&&Center(p)>=Center(zone);
        CheckpointSave campSnapshot,vaultSnapshot;
        try
        {
            Show();await Until(()=>State(0,0),"Locked edit old initial state missing");
            Move(PhysicalKey.D,true);await Until(()=>AtGate()&&Displays(shape.NearPrompt(shape.Initial))&&State(2,0)&&auto.Exists()&&auto.Load().ZoneId==campSave.Id,"Locked edit old camp save missing");Move(PhysicalKey.D,false);
            campSnapshot=auto.Load();Enter();await Until(()=>Displays(L("VaultEscapeVault"))&&State(2,0),"Locked edit original destination not reached");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==vaultSave.Id&&State(2,1),"Locked edit old vault save missing");Move(PhysicalKey.D,false);vaultSnapshot=auto.Load();
        }finally{game.Close();}
        byte[] beforeScene=File.ReadAllBytes(camp.SceneFilePath),graphBefore=source.Bytes.ToArray(),destinationBytes=File.ReadAllBytes(alt.SceneFilePath);
        var destinationTime=File.GetLastWriteTimeUtc(alt.SceneFilePath);
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Locked edit graph missing");
            var editor=graph??throw new Exception("Locked edit graph null");Click(Action(editor,"GraphMoreTools"));
            async Task<Window> Open()
            {
                var launch=Find<Button>(editor,"GraphLockedPortalEditButton");await Until(()=>launch.IsEffectivelyVisible,"Locked edit action missing");Click(launch);
                await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ScriptLockedPortalEditTitle")),"Locked edit modal missing");
                return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ScriptLockedPortalEditTitle"));
            }
            void Configure(Window modal)
            {
                Find<TextBox>(modal,"LockedPortalEditRequired").Text="1";Find<TextBox>(modal,"LockedPortalEditHint").Text=blocked;
                var key=Find<ComboBox>(modal,"LockedPortalEditKey");key.SelectedItem="J";
                var destination=Find<ComboBox>(modal,"LockedPortalEditDestination");destination.SelectedItem=destination.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==alt.SceneId);
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"LockedPortalEditApply");var key=Find<ComboBox>(modal,"LockedPortalEditKey");
                if(apply.IsEnabled||key.Items.Cast<object>().Any(o=>o.ToString()=="W"))throw new Exception("Locked edit implicit or movement selection");
                Configure(modal);await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"LockedPortalEditPreview").Text!.Contains(alt.SceneId.ToString("D"))&&Find<TextBlock>(modal,"LockedPortalEditPreview").Text!.Contains(keys),"Locked edit preview missing exact target/key");
                Find<TextBox>(modal,"LockedPortalEditRequired").Text="0";await Until(()=>!apply.IsEnabled,"Locked edit zero accepted");
                Click(Find<Button>(modal,"LockedPortalEditReset"));await Until(()=>!apply.IsEnabled&&key.SelectedItem?.ToString()=="E","Locked edit reset failed");
                Configure(modal);await Until(()=>apply.IsEnabled,"Locked edit valid changes disabled");Click(Find<Button>(modal,"LockedPortalEditCancel"));await Until(()=>!modal.IsVisible,"Locked edit cancel missing");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Locked edit cancel changed draft");
            modal=await Open();
            try
            {
                Configure(modal);var apply=Find<Button>(modal,"LockedPortalEditApply");await Until(()=>apply.IsEnabled,"Locked edit stale test setup");
                File.AppendAllText(alt.SceneFilePath,"\n");Click(apply);await Until(()=>!modal.IsVisible,"Locked edit stale modal not closed");
                await Until(()=>editor.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L("ScriptLockedPortalEditUnsupported")),"Locked edit stale destination not rejected");
                if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Locked edit stale destination changed graph");
            }finally{if(modal.IsVisible)modal.Close();File.WriteAllBytes(alt.SceneFilePath,destinationBytes);File.SetLastWriteTimeUtc(alt.SceneFilePath,destinationTime);}
            modal=await Open();
            try{Configure(modal);var apply=Find<Button>(modal,"LockedPortalEditApply");await Until(()=>apply.IsEnabled,"Locked edit valid setup disabled");modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"locked-portal-edit-preview");Click(apply);await Until(()=>!modal.IsVisible,"Locked edit apply failed");}
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Locked edit Undo missing");Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Locked edit not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Locked edit Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Locked edit save not closed");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,camp)??throw new Exception("Locked edit saved graph missing");var edited=Draft(saved.Document).LockedPortalEdits(camp).Single();
        var touched=new[]{shape.Condition,shape.Failure,shape.Transition,shape.Prompt,shape.KeyNode!.Value}.ToHashSet();
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>touched.Contains(n.Id)?source.Document.Nodes.Single(old=>old.Id==n.Id):n).ToArray()};
        if(edited.Initial!=values||edited.Entry!=shape.Entry||!graphBefore.SequenceEqual(GraphJson.Serialize(reversed))||!beforeScene.SequenceEqual(File.ReadAllBytes(camp.SceneFilePath)))
            throw new Exception("Locked edit changed other graph data or scene");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Locked edit F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            world.SetMovementKey(3,true);for(int i=0;i<200&&world.CaptureSnapshot().Single(e=>e.Id==player).Transform.PositionX<70;i++)Step(1);world.SetMovementKey(3,false);
            if(world.SessionState.Read(keys)!=2||world.LogicStatus!=edited.NearPrompt(values))throw new Exception("Locked edit F5 new prompt or carried keys missing");
            world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);if(_runtimeScene?.SceneId!=camp.SceneId)throw new Exception("Locked edit old key still active");
            world.SetGraphKey("J",true);Step(1);if(_runtimeScene?.SceneId!=alt.SceneId||_runtimeService?.SessionState.Read(keys)!=2)throw new Exception("Locked edit F5 wrong transition or spent keys");
        }finally{StopRuntime();}
        data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,camp));
        async Task Load(CheckpointSave snapshot,string profile)
        {
            CheckpointSaveStore.Autosave(profile,exported.ProjectId).Save(snapshot);game=RuntimePreviewWindow.OpenGame(data,profile);Show();
            await Until(()=>State(0,0),"Locked edit fresh re-export initial state missing");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Locked edit old slot unavailable");Click(load);
        }
        await Load(campSnapshot,Path.Combine(root.FullName,"LockedEditCampSave"));
        try
        {
            await Until(()=>Displays(L("VaultEscapeCamp"))&&State(2,0),"Locked edit old camp snapshot lost");
            Move(PhysicalKey.D,true);await Until(()=>AtGate()&&Displays(edited.NearPrompt(values)),"Locked edit restored new prompt missing");Move(PhysicalKey.D,false);
            Enter();await Until(()=>Displays(alternateTitle)&&State(2,0),"Locked edit old stock/new HUD route incorrect");game.UpdateLayout();await Task.Delay(100);CaptureTestWindow(game,"locked-portal-edited-destination");
        }finally{game.Close();}
        await Load(vaultSnapshot,Path.Combine(root.FullName,"LockedEditVaultSave"));
        try{await Until(()=>Displays(L("VaultEscapeVault"))&&State(2,1),"Locked edit moved an old vault save or lost inventory");}
        finally{game.Close();}
    }

    /// <summary>Insert live inventory counters using the actual HUD editor, then play and reopen the same quest.</summary>
    private async Task VerifyInventoryHudCountersAsync(DirectoryInfo root)
    {
        const string inventory="Quest.Samples",reward="Quest.Reward",completed="Quest.Delivered",stockLabel="Собрано",rewardLabel="Награда";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"HUD запаса",Path.GetFullPath("samples/2D-Demo"),questLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var original=SceneHud.Read(scene);
        // Keep the actual active quest status/button and completion readout; author only the two missing counters.
        var oldHud=original with{Texts=original.Texts.Where(t=>t.Binding?.SessionKey!=inventory&&t.Binding?.SessionKey!=reward).ToArray()};
        scene=SceneHud.Write(scene,oldHud);await _projectService.SaveSceneAsync(project,scene);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Inventory HUD quest graph missing");
        var known=SceneSessionKeyCatalog.Collect(source.Document,oldHud,scene.Entities);
        if(!HudInventoryCounters.AvailableKeys(oldHud,known).ToHashSet().SetEquals([inventory,reward]))throw new Exception("Inventory HUD available keys mismatch");
        var candidateRows=new[]{new HudInventoryCounter(Guid.NewGuid(),inventory,stockLabel),new HudInventoryCounter(Guid.NewGuid(),reward,rewardLabel)};
        var direct=HudInventoryCounters.Create(oldHud,known,candidateRows,HudAnchor.BottomRight)??throw new Exception("Inventory HUD no fitting corner");
        if(direct.Texts.Length!=oldHud.Texts.Length+2||!direct.Texts.Take(oldHud.Texts.Length).SequenceEqual(oldHud.Texts)||
            HudInventoryCounters.Create(oldHud,known,[candidateRows[0],candidateRows[0]],HudAnchor.TopLeft) is not null||
            HudInventoryCounters.Create(oldHud,known,[candidateRows[0] with{Key=completed}],HudAnchor.TopLeft) is not null||
            HudInventoryCounters.Create(oldHud,known,[candidateRows[0] with{Caption=" "}],HudAnchor.TopLeft) is not null)
            throw new Exception("Inventory HUD exact selection or preservation invalid");
        var covering=new HudText{Id=Guid.NewGuid(),Text="Occupied",Anchor=HudAnchor.TopLeft,OffsetX=0,OffsetY=0,Width=960,Height=540,FontSize=18,Color="#FFFFFF"};
        if(HudInventoryCounters.Create(oldHud with{Texts=[..oldHud.Texts,covering]},known,candidateRows,HudAnchor.BottomRight) is not null)
            throw new Exception("Inventory HUD accepted overlapping layout");
        await ShowProjectAsync(project);var baseline=_currentScene??throw new Exception("Inventory HUD editor scene missing");ResetHistory();
        byte[] beforeScene=File.ReadAllBytes(scene.SceneFilePath),graphBytes=source.Bytes.ToArray();
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        var editing=ShowHudEditorAsync();HudEditorWindow? hudWindow=null;
        try
        {
            await Until(()=>(hudWindow=OwnedWindows.OfType<HudEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Inventory HUD editor missing");
            var editor=hudWindow??throw new Exception("Inventory HUD window null");var list=Find<ListBox>(editor,"HudElementList");int originalCount=list.Items.Count;
            async Task<Window> Open()
            {
                Click(Find<Button>(editor,"HudInventoryOpen"));await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("HudInventoryTitle")),"Inventory HUD counter picker missing");
                return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("HudInventoryTitle"));
            }
            void Configure(Window modal)
            {
                foreach(var (key,label) in new[]{(inventory,stockLabel),(reward,rewardLabel)})
                {
                    var toggle=modal.GetVisualDescendants().OfType<CheckBox>().Single(c=>c.Content?.ToString()==key);
                    toggle.IsChecked=true;Find<TextBox>(modal,"HudInventoryCaption"+toggle.Name!["HudInventorySelect".Length..]).Text=label;
                }
                Find<ComboBox>(modal,"HudInventoryCorner").SelectedIndex=3;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"HudInventoryApply");await Until(()=>!apply.IsEnabled,"Inventory HUD accepted no selection");
                Configure(modal);await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"HudInventoryPreview").Text!.Contains(inventory)&&Find<TextBlock>(modal,"HudInventoryPreview").Text!.Contains(reward),"Inventory HUD exact preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"inventory-hud-preview");
                Click(Find<Button>(modal,"HudInventoryCancel"));await Until(()=>!modal.IsVisible,"Inventory HUD cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            if(list.Items.Count!=originalCount||Find<Button>(editor,"HudInventoryUndo").IsEnabled)throw new Exception("Inventory HUD cancel changed draft");
            async Task Insert()
            {
                var picker=await Open();
                try{Configure(picker);var apply=Find<Button>(picker,"HudInventoryApply");await Until(()=>apply.IsEnabled,"Inventory HUD valid setup disabled");Click(apply);await Until(()=>!picker.IsVisible,"Inventory HUD insert not closed");}
                finally{if(picker.IsVisible)picker.Close();}
                await Until(()=>list.Items.Count==originalCount+2&&Find<Button>(editor,"HudInventoryUndo").IsEnabled,"Inventory HUD two counters not inserted");
            }
            await Insert();Click(Find<Button>(editor,"HudInventoryUndo"));await Until(()=>list.Items.Count==originalCount&&!Find<Button>(editor,"HudInventoryUndo").IsEnabled,"Inventory HUD exact local Undo failed");
            await Insert();
            // The new counters are ordinary bound text controls and the source scene remains untouched until HUD save.
            if(!ReferenceEquals(_currentScene,baseline)||UndoMenu.IsEnabled||!beforeScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Inventory HUD wrote source before Save");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible&&editing.IsCompleted,"Inventory HUD Save not closed");await editing;
        }finally{if(hudWindow?.IsVisible==true)hudWindow.Close(null);await editing;}
        var applied=_currentScene??throw new Exception("Inventory HUD scene missing after Save");var authored=SceneHud.Read(applied);
        var added=authored.Texts.Where(t=>t.Binding?.SessionKey is inventory or reward).ToArray();
        if(added.Length!=2||!authored.Texts.Take(oldHud.Texts.Length).SequenceEqual(oldHud.Texts)||!UndoMenu.IsEnabled)
            throw new Exception("Inventory HUD saved group changed other elements");
        MoveHistory(false);if(!ReferenceEquals(_currentScene,baseline)||UndoMenu.IsEnabled||!RedoMenu.IsEnabled)throw new Exception("Inventory HUD not one scene Undo");
        MoveHistory(true);if(!ReferenceEquals(_currentScene,applied)||!added.Select(t=>t.Id).ToHashSet().SetEquals(SceneHud.Read(_currentScene!).Texts.Where(t=>t.Binding?.SessionKey is inventory or reward).Select(t=>t.Id)))throw new Exception("Inventory HUD redo lost identities");
        if(!await SaveCurrentAsync())throw new Exception("Inventory HUD scene save failed");
        var saved=await _projectService.LoadMainSceneAsync(project);var savedHud=SceneHud.Read(saved);var savedGraph=await ProjectService.ReadSceneGraphSourceAsync(project,saved);
        if(!added.SequenceEqual(savedHud.Texts.Where(t=>t.Binding?.SessionKey is inventory or reward))||savedGraph is null||!graphBytes.SequenceEqual(savedGraph.Bytes))throw new Exception("Inventory HUD save changed graph or bindings");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Inventory HUD F5 missing");var view=_runtimePreview??throw new Exception("Inventory HUD F5 view missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            bool Displays(string t)=>view.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
            void Walk(Func<bool> done){world.SetMovementKey(3,true);for(int i=0;i<240&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(3,false);if(!done())throw new Exception("Inventory HUD F5 route not reached");}
            await Until(()=>Displays(stockLabel+": 0")&&Displays(rewardLabel+": 0"),"Inventory HUD F5 initial labels missing");
            Walk(()=>world.SessionState.Read(inventory)==3);await Until(()=>Displays(stockLabel+": 3"),"Inventory HUD F5 stock did not update");
            Walk(()=>world.CaptureSnapshot().Single(e=>e.Id==ScenePlayer.Read(saved).Id).Transform.PositionX>=95);
            world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(15);
            await Until(()=>Displays(stockLabel+": 0")&&Displays(rewardLabel+": 3"),"Inventory HUD F5 reward did not update");
            Walk(()=>world.GameWon);
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"InventoryHudRuntime"),parent=Path.Combine(root.FullName,"InventoryHudExport"),saves=Path.Combine(root.FullName,"InventoryHudSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,saved))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var slot=new CheckpointSaveStore(saves,exported.ProjectId,1);
        var game=RuntimePreviewWindow.OpenGame(data,saves);var recipient=saved.Entities.Single(e=>e.Name==L("QuestLabRecipient")).Id;
        var checkpoint=saved.Entities.Single(e=>e.Name==L("QuestLabAfter")).Id;var player=ScenePlayer.Read(saved).Id;
        bool GameDisplays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool At(Guid id)=>Marker(player) is {} p&&Marker(id) is {} target&&Center(p)>=Center(target);
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            Show();await Until(()=>GameDisplays(stockLabel+": 0")&&GameDisplays(rewardLabel+": 0"),"Inventory HUD exported initial state missing");
            Move(true);await Until(()=>At(recipient)&&GameDisplays(stockLabel+": 3"),"Inventory HUD exported collection missing");Move(false);
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==savedHud.Buttons.Single().Id));
            await Until(()=>GameDisplays(stockLabel+": 0")&&GameDisplays(rewardLabel+": 3"),"Inventory HUD exported delivery missing");
            Move(true);await Until(()=>At(checkpoint),"Inventory HUD completion checkpoint missing");Move(false);
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var save=Action(game,"GameSaveCheckpoint");await Until(()=>save.IsEffectivelyVisible&&save.IsEnabled,"Inventory HUD saved checkpoint unavailable");Click(save);
            await Until(()=>slot.Exists(),"Inventory HUD actual slot missing");
            if(slot.Load().Session.Single(v=>v.Key==reward).Value!=3||slot.Load().ZoneId!=checkpoint)throw new Exception("Inventory HUD saved reward mismatch");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            Show();await Until(()=>GameDisplays(rewardLabel+": 0"),"Inventory HUD fresh reopen missing");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Inventory HUD old slot unavailable");Click(load);
            await Until(()=>GameDisplays(stockLabel+": 0")&&GameDisplays(rewardLabel+": 3"),"Inventory HUD restored live counters mismatch");
            CaptureTestWindow(game,"inventory-hud-restored-small");
            Move(true);await Until(()=>GameDisplays(L("ScriptObjectiveReached")),"Inventory HUD exported win missing");Move(false);
        }finally{game.Close();}
    }

    /// <summary>Author collection, delivery, reward and status in one operation; resume actual prior and completed checkpoints.</summary>
    private async Task VerifyCollectionDeliveryRecipeAsync(DirectoryInfo root)
    {
        const string key="Inventory.Relics",complete="Quest.RelicsDelivered",reward="Inventory.Stars",countCaption="Реликвии: ",rewardCaption="Звёзды: ";
        const string initial="Соберите реликвии",progress="Доставьте реликвии",ready="Задание выполнено",success="Реликвии приняты";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Сбор и сдача");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0,int width=16)=>SceneBox2D.Write(e,new SceneBox2D(width,32,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var receiver=Zone(Object("Получатель",-55),width:28);
        var first=Zone(ForgeSceneSprite2D.Write(Object("Реликвия",55),sprite));var second=Zone(ForgeSceneSprite2D.Write(Object("Реликвия",125),sprite));
        var partial=Zone(Object("Сохранение",90),6);var delivered=Zone(Object("Сохранение после сдачи",-100),6);
        HudText Text(string text,double y,string? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=340,Height=28,FontSize=17,Color="#FFFFFF",
            Binding=binding is null?null:new HudBinding{Source=HudValueSource.SessionInt,SessionKey=binding}};
        var status=Text("Задание",8);var count=Text(countCaption,40,key);var stars=Text(rewardCaption,72,reward);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Сдать",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=100,Height=34,FontSize=17,Color="#FFFFFF",Background="#205040"};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,receiver,first,second,partial,delivered]}),
            new HudDocument{Version=1,Texts=[status,count,stars],Buttons=[button]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var draft=SceneGraphDraft.Create("Сдача",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var original=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var settings=new CollectionDeliverySettings(new([first.Id,second.Id],new(key,1,countCaption)),receiver.Id,
            new(key,2,complete,success,"E",button.Id,QuestTurnInAction.Stay,RewardKey:reward,RewardAmount:4),
            new(complete,1,status.Id,initial,progress,ready,key,2));
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(original.Document);
        foreach(var invalid in new[]{settings with{Receiver=first.Id},settings with{Receiver=partial.Id},settings with{Delivery=settings.Delivery with{Required=3}},
            settings with{Delivery=settings.Delivery with{CompletionKey=key}},settings with{Delivery=settings.Delivery with{Key="D"}},settings with{Delivery=settings.Delivery with{RewardKey=complete}},
            settings with{Mission=settings.Mission! with{TextId=count.Id}},settings with{Mission=settings.Mission! with{ProgressCounterKey="Wrong.Key"}}})
        {
            try{fixture.InsertCollectionDelivery(scene,invalid);throw new Exception("Invalid delivery wizard accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,original.Document)||fixture.CanUndo)throw new Exception("Invalid delivery wizard changed graph");
        }
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Delivery wizard graph missing");
            var editor=graph??throw new Exception("Delivery wizard graph null");Click(Action(editor,"GraphMoreTools"));
            async Task<Window> Open()
            {
                Click(Action(editor,"GraphRecipes"));await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Delivery wizard picker missing");
                var modal=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=9;return modal;
            }
            void Configure(Window modal)
            {
                Click(Find<Button>(modal,"CollectionDeliveryGroupSelectAll"));Find<TextBox>(modal,"CollectionDeliveryGroupKey").Text=key;Find<TextBox>(modal,"CollectionDeliveryGroupPrefix").Text=countCaption;
                void Pick(string name,Guid id){var combo=Find<ComboBox>(modal,name);combo.SelectedItem=combo.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D")));}
                Pick("CollectionDeliveryReceiver",receiver.Id);Pick("CollectionDeliveryButton",button.Id);Pick("CollectionDeliveryHud",status.Id);
                Find<TextBox>(modal,"CollectionDeliveryRequired").Text="2";Find<TextBox>(modal,"CollectionDeliveryCompletion").Text=complete;Find<TextBox>(modal,"CollectionDeliverySuccess").Text=success;
                Find<CheckBox>(modal,"CollectionDeliveryRewardEnabled").IsChecked=true;Find<TextBox>(modal,"CollectionDeliveryRewardKey").Text=reward;Find<TextBox>(modal,"CollectionDeliveryRewardAmount").Text="4";
                Find<TextBox>(modal,"CollectionDeliveryInitial").Text=initial;Find<TextBox>(modal,"CollectionDeliveryProgress").Text=progress;Find<TextBox>(modal,"CollectionDeliveryReady").Text=ready;
            }
            var modal=await Open();
            try
            {
                Configure(modal);var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Delivery wizard valid setup disabled");
                Find<TextBox>(modal,"CollectionDeliveryCompletion").Text=key;await Until(()=>!insert.IsEnabled,"Delivery wizard duplicate completion key accepted");
                Find<TextBox>(modal,"CollectionDeliveryCompletion").Text=complete;await Until(()=>insert.IsEnabled&&new[]{receiver.Id,button.Id,status.Id}.All(id=>Find<TextBlock>(modal,"CollectionDeliveryPreview").Text!.Contains(id.ToString("D")))&&Find<TextBlock>(modal,"CollectionDeliveryPreview").Text!.Contains(reward),"Delivery wizard preview missing exact identities");
                Click(Find<Button>(modal,"GraphRecipeCancel"));await Until(()=>!modal.IsVisible,"Delivery wizard cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Delivery wizard cancel changed history");
            modal=await Open();
            try{Configure(modal);var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Delivery wizard valid setup rejected");Click(insert);await Until(()=>!modal.IsVisible,"Delivery wizard apply not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Delivery wizard Undo missing");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Delivery wizard not one Undo");Click(Action(editor,"GraphRedo"));
            await Until(()=>Action(editor,"GraphUndo").IsEnabled&&!Action(editor,"GraphRedo").IsEnabled,"Delivery wizard redo missing");Click(Action(editor,"SaveNow"));
            await Until(()=>!editor.IsVisible,"Delivery wizard Save not closed");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Delivery wizard saved graph missing");
        var savedDraft=Draft(saved.Document);var quest=savedDraft.QuestTurnInEdits(scene).Single();
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||savedDraft.CollectibleEdits(scene).Length!=2||
            savedDraft.LinkedQuestMissionHuds(scene,quest).Single().Target!=status.Id||quest.Trigger!=receiver.Id||quest.RewardAmount!=4)
            throw new Exception("Delivery wizard broke re-edit compatibility or scene identity");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Delivery wizard F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<350&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Delivery wizard F5 route not reached");}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            Press();if(world.SessionState.Read(complete)!=0)throw new Exception("Outside delivery accepted");
            Walk(1,()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<=-55);Press();
            if(world.SessionState.Read(complete)!=0||world.SessionState.Read(reward)!=0)throw new Exception("Insufficient delivery accepted");
            Walk(3,()=>world.SessionState.Read(key)==2);Walk(1,()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<=-55);
            Press();Press();if(world.SessionState.Read(key)!=0||world.SessionState.Read(complete)!=1||world.SessionState.Read(reward)!=4||world.GameEnded)throw new Exception("Delivery wizard F5 atomic one-time reward mismatch");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"DeliveryWizardRuntime"),parent=Path.Combine(root.FullName,"DeliveryWizardExport"),saves=Path.Combine(root.FullName,"DeliveryWizardSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        void Deliver()=>Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id&&b.IsEffectivelyVisible));
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool Near()=>Marker(player.Id) is {} actor&&Marker(receiver.Id) is {} npc&&Center(actor)<=Center(npc);
        async Task Load(Guid zone)
        {
            Show();await Until(()=>Displays(initial),"Delivery wizard fresh reopen missing");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Delivery wizard checkpoint unavailable");
            if(auto.Load().ZoneId!=zone)throw new Exception("Delivery wizard wrong saved zone");Click(load);
        }
        try
        {
            Show();await Until(()=>Displays(initial)&&Displays(countCaption+"0"),"Delivery wizard standalone initial missing");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==partial.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==1),"Delivery wizard partial save missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        string AutoFile(string rootPath)=>Path.Combine(rootPath,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");
        string autoFile=AutoFile(saves);byte[] oldPartialBytes=File.ReadAllBytes(autoFile);
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(partial.Id);await Until(()=>Displays(initial)&&Displays(countCaption+"1"),"Delivery wizard partial stock not restored");
            Move(PhysicalKey.D,true);await Until(()=>Displays(progress)&&Displays(countCaption+"2"),"Delivery wizard ready to deliver missing");Move(PhysicalKey.D,false);
            Deliver();await Until(()=>Displays(L("ScriptQuestOutside"))&&Displays(countCaption+"2")&&Displays(rewardCaption+"0"),"Outside HUD delivery changed stock or missing refusal");
            Move(PhysicalKey.A,true);await Until(Near,"Delivery wizard receiver interior not reached");Move(PhysicalKey.A,false);Deliver();
            await Until(()=>Displays(ready)&&Displays(countCaption+"0")&&Displays(rewardCaption+"4"),"Delivery wizard completed HUD/reward missing");
            Deliver();await Until(()=>Displays(L("ScriptQuestAlready"))&&Displays(countCaption+"0")&&Displays(rewardCaption+"4"),"Delivery wizard duplicate reward or missing already-complete hint");
            Move(PhysicalKey.A,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==delivered.Id&&auto.Load().Session.Any(v=>v.Key==complete&&v.Value==1),"Delivery wizard completed save missing");Move(PhysicalKey.A,false);
            CaptureTestWindow(game,"collection-delivery-completed");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(delivered.Id);await Until(()=>Displays(ready)&&Displays(countCaption+"0")&&Displays(rewardCaption+"4"),"Delivery wizard completed state lost");
            Move(PhysicalKey.D,true);await Until(()=>Marker(player.Id) is {} actor&&Marker(receiver.Id) is {} npc&&Center(actor)>=Center(npc),"Delivery wizard restored receiver interior not reached");Move(PhysicalKey.D,false);
            Deliver();await Until(()=>Displays(L("ScriptQuestAlready"))&&Displays(rewardCaption+"4")&&Displays(countCaption+"0"),"Delivery wizard restored completion was repeatable");
        }finally{game.Close();}
        // The original pending and completed saves are genuine exported runtime snapshots.
        byte[] oldCompletedBytes=File.ReadAllBytes(autoFile);
        var composition=Draft(saved.Document).CollectionDeliveryEdits(scene).Single();
        if(composition.Pickups.Length!=2||composition.Hud?.Target!=status.Id||composition.MaximumRequired(2)!=2)
            throw new Exception("Collection delivery linked edit identity/balance wrong");
        var modified=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>n.Id==composition.Pickups[0].Award?n with
        {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){["operation"]=System.Text.Json.JsonSerializer.SerializeToElement("set")}}:n).ToArray()};
        if(Draft(modified).CollectionDeliveryEdits(scene).Length!=0)throw new Exception("Collection delivery accepted a custom stock writer");
        var testDraft=Draft(saved.Document);var testShape=testDraft.CollectionDeliveryEdits(scene).Single();
        var bad=new QuestTurnInEditValues(3,5,"Новая награда",new(composition.Hud!.Entry,initial,progress,ready),new(composition.Entities,2,countCaption));
        try{testDraft.ApplyCollectionDeliveryEdit(scene,testShape,bad);throw new Exception("Collection delivery stranded old progress");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(testDraft.Document,saved.Document)||testDraft.CanUndo)throw new Exception("Collection delivery invalid edit changed graph");
        const string newInitial="Найдите реликвию",newProgress="Реликвия готова к сдаче",newReady="Новая миссия завершена",newSuccess="Новая сдача принята",newPrefix="Запас реликвий: ";
        await ShowProjectAsync(project);var editOpening=ShowSceneGraphAsync();GraphEditorWindow? editGraph=null;
        try
        {
            await Until(()=>(editGraph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Collection delivery edit graph missing");
            var editor=editGraph!;Click(Action(editor,"GraphMoreTools"));
            var launchEdit=Find<Button>(editor,"GraphCollectionDeliveryEditButton");
            async Task<QuestTurnInEditWindow> OpenEdit()
            {
                Click(launchEdit);await Until(()=>editor.OwnedWindows.OfType<QuestTurnInEditWindow>().Any(w=>w.IsVisible),"Collection delivery edit dialog missing");
                return editor.OwnedWindows.OfType<QuestTurnInEditWindow>().Single(w=>w.IsVisible);
            }
            void ConfigureEdit(QuestTurnInEditWindow dialog)
            {
                Find<TextBox>(dialog,"CollectionEditPickupAmount").Text="2";Find<TextBox>(dialog,"CollectionEditPickupPrefix").Text=newPrefix;
                Find<TextBox>(dialog,"QuestEditRequired").Text="1";Find<TextBox>(dialog,"QuestEditReward").Text="5";
                Find<TextBox>(dialog,"QuestEditSuccess").Text=newSuccess;
                Find<TextBox>(dialog,"QuestEditHudInitial").Text=newInitial;Find<TextBox>(dialog,"QuestEditHudProgress").Text=newProgress;Find<TextBox>(dialog,"QuestEditHudReady").Text=newReady;
            }
            var dialog=await OpenEdit();
            try
            {
                var apply=Find<Button>(dialog,"QuestEditApply");if(apply.IsEnabled)throw new Exception("Collection delivery no-op enabled");
                ConfigureEdit(dialog);await Until(()=>apply.IsEnabled,"Collection delivery valid edit unavailable");
                Find<TextBox>(dialog,"QuestEditRequired").Text="3";await Until(()=>!apply.IsEnabled,"Collection delivery old save cap not enforced");
                Click(Find<Button>(dialog,"QuestEditCancel"));await Until(()=>!dialog.IsVisible,"Collection delivery cancel not closed");
            }finally{if(dialog.IsVisible)dialog.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Collection delivery cancel changed graph");
            dialog=await OpenEdit();
            try
            {
                ConfigureEdit(dialog);var apply=Find<Button>(dialog,"QuestEditApply");
                await Until(()=>apply.IsEnabled&&new[]{first.Id,second.Id,status.Id}.All(id=>Find<TextBlock>(dialog,"QuestEditPreview").Text!.Contains(id.ToString("D")))&&
                    Find<TextBlock>(dialog,"QuestEditPreview").Text!.Contains(newProgress)&&Find<TextBlock>(dialog,"QuestEditChanges").Text!.Contains("2 → 1"),"Collection delivery exact preview missing");
                CaptureTestWindow(dialog,"collection-delivery-edit");
                Click(apply);await Until(()=>!dialog.IsVisible,"Collection delivery edit not closed");
            }finally{if(dialog.IsVisible)dialog.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Collection delivery edit missing Undo");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Collection delivery edit not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Collection delivery edit Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Collection delivery edit save missing");await editOpening;
        }finally{if(editGraph?.IsVisible==true)editGraph.Close(false);await editOpening;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Collection delivery revised source missing");
        var revisedShape=Draft(revised.Document).CollectionDeliveryEdits(scene).Single();
        if(revisedShape.Amount!=2||revisedShape.Prefix!=newPrefix||revisedShape.Quest.Required!=1||revisedShape.Quest.RewardAmount!=5||
            revisedShape.Hud is not {} revisedHud||revisedHud.Initial.ProgressThreshold!=1||revisedHud.Initial.ProgressText!=newProgress||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Collection delivery revised values missing");
        var properties=new Dictionary<Guid,string>{{composition.Quest.Enough,"value"},{composition.Quest.Spend,"value"},{composition.Quest.Missing,"text"},
            {composition.Quest.Capacity!.Value,"value"},{composition.Quest.Award!.Value,"value"},{composition.Quest.Success,"text"}};
        foreach(var pickup in composition.Pickups){properties.Add(pickup.Award,"value");properties.Add(pickup.Message,"text");}
        foreach(var change in composition.Hud!.Changes(composition.Hud.Initial with{ProgressThreshold=1,InitialText=newInitial,ProgressText=newProgress,ReadyText=newReady}))
            properties.Add(change.Id,change.Property);
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>properties.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=saved.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!saved.Bytes.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Collection delivery edit changed unrelated graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var revisedWorld=_runtimeService??throw new Exception("Collection delivery edit F5 missing");await Task.Delay(80);revisedWorld.SetPreviewFocus(true);
            void Tick(int count){for(int i=0;i<count;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void WalkEdited(int direction,Func<bool> done){revisedWorld.SetMovementKey(direction,true);for(int i=0;i<350&&!done();i++)Tick(1);revisedWorld.SetMovementKey(direction,false);if(!done())throw new Exception("Collection delivery edited F5 route not reached");}
            WalkEdited(3,()=>revisedWorld.SessionState.Read(key)==4);WalkEdited(1,()=>revisedWorld.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<=-55);
            revisedWorld.SetGraphKey("E",true);Tick(1);revisedWorld.SetGraphKey("E",false);Tick(1);
            if(revisedWorld.SessionState.Read(key)!=3||revisedWorld.SessionState.Read(complete)!=1||revisedWorld.SessionState.Read(reward)!=5)
                throw new Exception("Collection delivery edited F5 transaction wrong");
        }finally{StopRuntime();}
        string revisedData=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        string pendingRoot=Path.Combine(root.FullName,"DeliveryWizardPending");string pendingFile=AutoFile(pendingRoot);
        Directory.CreateDirectory(Path.GetDirectoryName(pendingFile)!);File.WriteAllBytes(pendingFile,oldPartialBytes);
        RuntimePreviewWindow? opened=null;
        Window Launch(string rootPath)=>RuntimePreviewWindow.OpenStandaloneLaunch(revisedData,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},rootPath);
        var launcher=Launch(pendingRoot);
        try
        {
            launcher.Show();Click(Find<Button>(launcher,"GameLaunchContinue"));game=opened??throw new Exception("Collection delivery revised pending launch missing");
            try
            {
                await Until(()=>Displays(newProgress)&&Displays(countCaption+"1"),"Collection delivery old pending stock/HUD changed");
                if(!oldPartialBytes.SequenceEqual(File.ReadAllBytes(pendingFile))||Marker(first.Id) is not null)throw new Exception("Collection delivery altered old pending save/pickup");
                Move(PhysicalKey.D,true);await Until(()=>Displays(countCaption+"3"),"Collection delivery remaining pickup not rebalanced");Move(PhysicalKey.D,false);
                Move(PhysicalKey.A,true);await Until(Near,"Collection delivery revised receiver missing");Move(PhysicalKey.A,false);Deliver();
                await Until(()=>Displays(newReady)&&Displays(countCaption+"2")&&Displays(rewardCaption+"5"),"Collection delivery revised spend/reward wrong");
            }finally{game.Close();}
        }finally{if(launcher.IsVisible)launcher.Close();}
        opened=null;launcher=Launch(saves);
        try
        {
            launcher.Show();Click(Find<Button>(launcher,"GameLaunchContinue"));game=opened??throw new Exception("Collection delivery revised completed launch missing");
            try
            {
                await Until(()=>Displays(newReady)&&Displays(countCaption+"0")&&Displays(rewardCaption+"4"),"Collection delivery old completed reward altered");
                Move(PhysicalKey.D,true);await Until(()=>Marker(player.Id) is {} actor&&Marker(receiver.Id) is {} npc&&Center(actor)>=Center(npc),"Collection delivery revised completed receiver missing");Move(PhysicalKey.D,false);
                Deliver();await Until(()=>Displays(L("ScriptQuestAlready"))&&Displays(rewardCaption+"4")&&Displays(countCaption+"0"),"Collection delivery old completion re-awarded");
                if(!oldCompletedBytes.SequenceEqual(File.ReadAllBytes(autoFile)))throw new Exception("Collection delivery old completed autoslot changed");
            }finally{game.Close();}
        }finally{if(launcher.IsVisible)launcher.Close();}
    }

    /// <summary>Build a complete no-code collection objective, try the closed finish and resume a real exported checkpoint.</summary>
    private async Task VerifyCollectionObjectiveRecipeAsync(DirectoryInfo root)
    {
        const string key="Inventory.Relics",caption="Реликвии: ",initial="Соберите реликвии",progress="Осталась реликвия",ready="Вернитесь на финиш",blocked="Финиш пока закрыт.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Сбор и финиш");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0)=>SceneBox2D.Write(e,new SceneBox2D(14,32,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var first=Zone(ForgeSceneSprite2D.Write(Object("Реликвия",60),sprite));var second=Zone(ForgeSceneSprite2D.Write(Object("Реликвия",145),sprite));var third=Zone(ForgeSceneSprite2D.Write(Object("Запасная реликвия",210),sprite));
        var finish=Zone(Object("Финиш",-45));var checkpoint=Zone(Object("Сохранение",95),6);
        var status=new HudText{Id=Guid.NewGuid(),Text="Цель",Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=8,Width=340,Height=28,FontSize=17,Color="#FFFFFF"};
        var count=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=40,Width=240,Height=28,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,first,second,third,finish,checkpoint]}),new HudDocument{Version=1,Texts=[status,count]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var draft=SceneGraphDraft.Create("Сбор",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var original=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var settings=new CollectionObjectiveSettings(new([first.Id,second.Id],new(key,1,caption)),finish.Id,2,blocked,new(key,2,status.Id,initial,progress,ready));
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(original.Document);
        foreach(var invalid in new[]{settings with{Exit=first.Id},settings with{Exit=checkpoint.Id},settings with{Threshold=3},settings with{Mission=settings.Mission! with{TextId=count.Id}},settings with{Mission=settings.Mission! with{CounterKey="Wrong.Key"}}})
        {
            try{fixture.InsertCollectionObjective(scene,invalid);throw new Exception("Invalid complete objective accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,original.Document)||fixture.CanUndo)throw new Exception("Invalid complete objective changed graph");
        }
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Collection objective graph missing");
            var editor=graph??throw new Exception("Collection objective graph null");Click(Action(editor,"GraphMoreTools"));
            async Task<Window> Open()
            {
                Click(Action(editor,"GraphRecipes"));await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Collection objective picker missing");
                var modal=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=8;return modal;
            }
            void Configure(Window modal)
            {
                var items=Find<ListBox>(modal,"CollectionObjectiveGroupItems");
                foreach(var id in new[]{first.Id,second.Id})items.SelectedItems!.Add(items.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D"))));
                Find<TextBox>(modal,"CollectionObjectiveGroupKey").Text=key;Find<TextBox>(modal,"CollectionObjectiveGroupPrefix").Text=caption;
                var exit=Find<ComboBox>(modal,"CollectionObjectiveExit");exit.SelectedItem=exit.Items.Cast<object>().Single(o=>o.ToString()!.Contains(finish.Id.ToString("D")));
                var hud=Find<ComboBox>(modal,"CollectionObjectiveHud");hud.SelectedItem=hud.Items.Cast<object>().Single(o=>o.ToString()!.Contains(status.Id.ToString("D")));
                Find<TextBox>(modal,"CollectionObjectiveThreshold").Text="2";Find<TextBox>(modal,"CollectionObjectiveBlocked").Text=blocked;
                Find<TextBox>(modal,"CollectionObjectiveInitial").Text=initial;Find<TextBox>(modal,"CollectionObjectiveProgress").Text=progress;Find<TextBox>(modal,"CollectionObjectiveReady").Text=ready;
            }
            var modal=await Open();
            try
            {
                Configure(modal);var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Complete objective valid picker disabled");
                Find<TextBox>(modal,"CollectionObjectiveThreshold").Text="3";await Until(()=>!insert.IsEnabled,"Objective accepted unreachable total");
                Find<TextBox>(modal,"CollectionObjectiveThreshold").Text="2";await Until(()=>insert.IsEnabled&&Find<TextBlock>(modal,"CollectionObjectivePreview").Text!.Contains(finish.Id.ToString("D"))&&Find<TextBlock>(modal,"CollectionObjectivePreview").Text!.Contains(status.Id.ToString("D")),"Objective preview missing exact references");
                Click(Find<Button>(modal,"GraphRecipeCancel"));await Until(()=>!modal.IsVisible,"Objective cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Objective cancellation altered history");
            modal=await Open();
            try{Configure(modal);var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Objective valid setup disabled");Click(insert);await Until(()=>!modal.IsVisible,"Objective apply not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Objective Undo unavailable");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Objective not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Objective Redo unavailable");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Objective save not closed");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Objective saved graph missing");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||Draft(saved.Document).CollectibleEdits(scene).Length!=2)
            throw new Exception("Objective changed scene or lost recognized pickups");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Objective F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<320&&!done()&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetMovementKey(direction,false);if(!done())throw new Exception("Objective F5 route not reached");}
            Walk(1,()=>world.LogicStatus?.StartsWith(blocked)==true);
            if(world.GameEnded||world.SessionState.Read(key)!=0)throw new Exception("Objective premature victory");
            Walk(3,()=>world.SessionState.Read(key)==2);Walk(1,()=>world.GameWon);
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"ObjectiveRuntime"),parent=Path.Combine(root.FullName,"ObjectiveExport"),saves=Path.Combine(root.FullName,"ObjectiveSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        void Show(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            Show();await Until(()=>Displays(initial)&&Displays(caption+"0"),"Objective initial HUD missing");
            Move(PhysicalKey.A,true);await Until(()=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsEffectivelyVisible&&t.Text?.StartsWith(blocked)==true),"Objective standalone blocked hint missing");Move(PhysicalKey.A,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(progress)&&Displays(caption+"1")&&auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==1),"Objective partial checkpoint missing");Move(PhysicalKey.D,false);
            CaptureTestWindow(game,"collection-objective-partial");
        }finally{game.Close();}
        var oldPartial=auto.Load(); // Exact runtime-produced checkpoint, retained for the later re-export acceptance.
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            Show();await Until(()=>Displays(initial),"Objective fresh reopen failed");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Objective saved checkpoint unavailable");Click(load);
            await Until(()=>Displays(progress)&&Displays(caption+"1"),"Objective restored HUD/count mismatch");
            Move(PhysicalKey.D,true);await Until(()=>Displays(ready)&&Displays(caption+"2"),"Objective ready HUD missing");Move(PhysicalKey.D,false);
            CaptureTestWindow(game,"collection-objective-ready");
            Move(PhysicalKey.A,true);await Until(()=>Displays(L("ScriptObjectiveReached")),"Objective standalone victory missing");Move(PhysicalKey.A,false);
        }finally{game.Close();}
        var editDraft=Draft(saved.Document);var shape=editDraft.ObjectiveGateEdits(scene).Single();
        var linked=editDraft.LinkedObjectiveHuds(scene,shape).Single();
        if(linked.Target!=status.Id||shape.Threshold!=2||shape.Trigger!=finish.Id)throw new Exception("Objective edit exact shape/HUD mismatch");
        var beforeEdit=editDraft.Document;
        try{editDraft.ApplyObjectiveGateEdit(scene,shape,new(1,blocked,"Новая победа",new(Guid.NewGuid(),initial,progress,ready)));throw new Exception("Incorrect HUD linked to objective");}catch(InvalidOperationException){}
        if(!ReferenceEquals(beforeEdit,editDraft.Document)||editDraft.CanUndo)throw new Exception("Invalid objective edit changed graph");
        var customized=Draft(beforeEdit with{Nodes=beforeEdit.Nodes.Select(n=>n.Id==shape.Failure?n with{Properties=new(n.Properties){["text"]=System.Text.Json.JsonSerializer.SerializeToElement("Чужая подпись")}}:n).ToArray()});
        if(customized.ObjectiveGateEdits(scene).Length!=0)throw new Exception("Customized objective incorrectly recognized");
        const string editedReady="Реликвий достаточно",editedSuccess="Новая победа",editedBlocked="Соберите ещё реликвии.";
        var composition=editDraft.LinkedCollectionObjective(scene,shape)??throw new Exception("Collection objective expansion not recognized");
        var expansion=new ObjectiveGateEditValues(4,editedBlocked,editedSuccess,new(linked.Entry,initial,progress,editedReady),new(composition.Entities,[third.Id],2,caption));
        if(!composition.Accepts(expansion)||composition.Accepts(expansion with{Threshold=5})||composition.Accepts(expansion with{Collection=expansion.Collection! with{Added=[third.Id,third.Id]}}))
            throw new Exception("Collection expansion safe maximum or duplicate guard");
        var altered=scene with{Entities=scene.Entities.Where(e=>e.Id!=third.Id).ToArray()};
        try{editDraft.ApplyObjectiveGateEdit(altered,shape,expansion);throw new Exception("Removed expansion item accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(beforeEdit,editDraft.Document)||editDraft.CanUndo)throw new Exception("Invalid expansion changed draft");
        var editOpening=ShowSceneGraphAsync();GraphEditorWindow? editWindow=null;
        try
        {
            await Until(()=>(editWindow=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Objective edit graph missing");
            var editor=editWindow??throw new Exception("Objective edit graph null");Click(Action(editor,"GraphMoreTools"));
            async Task<Window> OpenEdit()
            {
                var button=Find<Button>(editor,"GraphObjectiveGateEditButton");await Until(()=>button.IsEffectivelyVisible,"Objective edit action missing");
                Click(button);await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ScriptObjectiveEditTitle")),"Objective edit modal missing");
                return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ScriptObjectiveEditTitle"));
            }
            void ConfigureEdit(Window modal)
            {
                Find<TextBox>(modal,"ObjectiveEditPickupAmount").Text="2";
                var extras=Find<ListBox>(modal,"ObjectiveEditPickupExtras");extras.SelectedItems!.Add(extras.Items.Cast<object>().Single(o=>o.ToString()!.Contains(third.Id.ToString("D"))));
                Find<TextBox>(modal,"ObjectiveEditThreshold").Text="4";Find<TextBox>(modal,"ObjectiveEditHint").Text=editedBlocked;Find<TextBox>(modal,"ObjectiveEditSuccess").Text=editedSuccess;
                var hud=Find<ComboBox>(modal,"ObjectiveEditHud");if(hud.IsEnabled||hud.SelectedItem?.ToString()?.Contains(status.Id.ToString("D"))!=true)throw new Exception("Objective linked HUD not fixed");
                Find<TextBox>(modal,"ObjectiveEditHudReady").Text=editedReady;
            }
            var modal=await OpenEdit();
            try
            {
                var apply=Find<Button>(modal,"ObjectiveEditApply");await Until(()=>!apply.IsEnabled,"Unchanged objective edit enabled");
                ConfigureEdit(modal);await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"ObjectiveEditPreview").Text!.Contains(status.Id.ToString("D"))&&Find<TextBlock>(modal,"ObjectiveEditPreview").Text!.Contains(editedReady),"Objective edit preview missing linked HUD");
                Find<TextBox>(modal,"ObjectiveEditThreshold").Text="5";await Until(()=>!apply.IsEnabled,"Objective edit unreachable old supply enabled");
                Find<TextBox>(modal,"ObjectiveEditThreshold").Text="4";await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"ObjectiveEditPreview").Text!.Contains(third.Id.ToString("D")),"Objective edit valid expansion disabled");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"collection-objective-edit");
                Click(Find<Button>(modal,"ObjectiveEditCancel"));await Until(()=>!modal.IsVisible,"Objective edit cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Objective edit cancellation changed history");
            modal=await OpenEdit();
            try{ConfigureEdit(modal);var apply=Find<Button>(modal,"ObjectiveEditApply");await Until(()=>apply.IsEnabled,"Objective edit apply disabled");Click(apply);await Until(()=>!modal.IsVisible,"Objective edit apply not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Objective edit Undo missing");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Objective edit not one Undo");Click(Action(editor,"GraphRedo"));
            await Until(()=>Action(editor,"GraphUndo").IsEnabled&&!Action(editor,"GraphRedo").IsEnabled,"Objective edit Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Objective edit Save not closed");await editOpening;
        }finally{if(editWindow?.IsVisible==true)editWindow.Close(false);await editOpening;}
        var balanced=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Edited objective source missing");
        var afterDraft=Draft(balanced.Document);var edited=afterDraft.ObjectiveGateEdits(scene).Single();var editedHud=afterDraft.LinkedObjectiveHuds(scene,edited).Single();
        var restoredStart=saved.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;var expandedItems=afterDraft.CollectibleEdits(scene);
        if(edited.Entry!=shape.Entry||edited.Threshold!=4||edited.Hint!=editedBlocked||edited.Initial.Success!=editedSuccess||editedHud.Entry!=linked.Entry||
            editedHud.Initial.Threshold!=4||editedHud.Initial.ReadyText!=editedReady||saved.Document.Connections.Where(e=>e.FromNodeId!=restoredStart).Any(e=>!balanced.Document.Connections.Contains(e))||
            expandedItems.Length!=3||expandedItems.Any(p=>p.Initial.Amount!=2)||composition.Pickups.Any(p=>!expandedItems.Any(q=>q.Entry==p.Entry&&q.Award==p.Award))||
            balanced.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==CollectibleScriptSettings.FlagKey(third.Id))!=1||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Objective edit changed topology or failed linked HUD sync");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Edited objective F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<320&&!done()&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetMovementKey(direction,false);if(!done())throw new Exception("Edited objective F5 route not reached");}
            Walk(1,()=>world.LogicStatus?.StartsWith(editedBlocked)==true);Walk(3,()=>world.SessionState.Read(key)==4);Walk(1,()=>world.GameWon);
            if(world.SessionState.Read(key)!=4||!world.CaptureSnapshot().Single(e=>e.Id==third.Id).Visible)throw new Exception("Edited objective incorrectly collected additional item");
        }finally{StopRuntime();}
        string editedParent=Path.Combine(root.FullName,"ObjectiveEdited"),oldProfile=Path.Combine(root.FullName,"ObjectivePriorPartial");Directory.CreateDirectory(editedParent);
        var kept=CheckpointSaveStore.Autosave(oldProfile,exported.ProjectId);kept.Save(oldPartial);
        string keptPath=Path.Combine(oldProfile,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");byte[] keptBytes=File.ReadAllBytes(keptPath);
        data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,editedParent,project,scene))!,"Data","Project.forgeproj");
        game=RuntimePreviewWindow.OpenGame(data,oldProfile);
        try
        {
            Show();await Until(()=>Displays(initial),"Edited objective fresh reopen failed");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=Action(game,"GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Edited objective old save unavailable");Click(load);
            await Until(()=>Displays(progress)&&Displays(caption+"1"),"Edited objective did not preserve old count");
            if(!keptBytes.SequenceEqual(File.ReadAllBytes(keptPath)))throw new Exception("Edited objective old save rewritten");
            CaptureTestWindow(game,"collection-objective-edited-restore");
            Move(PhysicalKey.D,true);await Until(()=>Displays(caption+"3"),"Edited objective second old item yield missing");
            await Until(()=>Displays(editedReady)&&Displays(caption+"5"),"Edited objective new pickup/threshold missing");Move(PhysicalKey.D,false);
            Move(PhysicalKey.A,true);await Until(()=>Displays(editedSuccess),"Edited objective old save victory missing");Move(PhysicalKey.A,false);
            if(!Displays(caption+"5"))throw new Exception("Edited objective old stock changed");
        }finally{game.Close();}
    }

    /// <summary>Author several persistent pickups in one operation and resume both old and newly collected items after re-export.</summary>
    /// <summary>Actual optional stock capacity, atomic refusal and retry, exact saved visibility and safe legacy balance edit.</summary>
    private async Task VerifyBoundedCollectibleAsync(DirectoryInfo root)
    {
        const string stock="Bag.Parts",reward="Bag.Tickets",prefix="Детали: ";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Подбор с вместимостью");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;const string sprite="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0,int width=20)=>SceneBox2D.Write(e,new SceneBox2D(width,32,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var first=Zone(ForgeSceneSprite2D.Write(Object("Первый запас",25),sprite));
        var limited=Zone(ForgeSceneSprite2D.Write(Object("Предмет с пределом",85),sprite),width:28);
        var vendor=Zone(Object("Обмен", -55),width:28);var checkpoint=Zone(Object("Сохранение",120),6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Обменять",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=150,Height=36,FontSize=17,Color="#FFFFFF",Background="#205040"};
        HudText Text(string text,string key,double y)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=260,Height=28,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,first,limited,vendor,checkpoint]}),
            new HudDocument{Version=1,Texts=[Text(prefix,stock,8),Text("Билеты: ",reward,40)],Buttons=[button]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Вместимость",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var draft=New();draft.AttachPersistentCollectible(first,new(stock,2,prefix));
        var trade=new QuestTurnInSettings(stock,1,"","Обмен принят","E",button.Id,QuestTurnInAction.Stay,RewardKey:reward,RewardAmount:1,Repeatable:true);
        draft.AttachQuestTurnIn(scene,vendor,trade);
        var original=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var options=new CollectibleScriptSettings(stock,2,prefix,3);
        if(new CollectibleScriptSettings(stock,2,prefix,1).IsValid||new CollectibleGroupSettings([first.Id,limited.Id],options).IsValid)
            throw new Exception("Bounded collectible invalid group/settings accepted");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> done,string error){for(int i=0;i<220&&!done();i++)await Task.Delay(40);if(!done())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(Window editor,string key)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        await ShowProjectAsync(project);project=_currentProject!;RefreshHierarchy(limited.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Bounded collectible picker missing");
        try
        {
            var dialog=picker!;Find<ComboBox>(dialog,"TriggerScriptRecipe").SelectedIndex=4;
            var enabled=Find<CheckBox>(dialog,"TriggerCollectibleLimitEnabled");var cap=Find<TextBox>(dialog,"TriggerCollectibleCapacity");
            if(enabled.IsChecked==true)throw new Exception("Bounded collectible changed default unlimited behavior");
            Find<TextBox>(dialog,"TriggerCollectibleCounter").Text=stock;Find<TextBox>(dialog,"TriggerCollectibleAmount").Text="2";
            Find<TextBox>(dialog,"TriggerCollectiblePrefix").Text=prefix;enabled.IsChecked=true;cap.Text="1";
            var apply=Find<Button>(dialog,"TriggerScriptApply");await Until(()=>!apply.IsEnabled,"Bounded collectible accepted amount above cap");
            cap.Text="3";await Until(()=>apply.IsEnabled&&Find<TextBlock>(dialog,"TriggerCollectiblePreview").Text!.Contains(EditorLocalization.Format("ScriptCollectibleLimitPreview",3,1)),"Bounded collectible preview missing");
            CaptureTestWindow(dialog,"bounded-collectible-picker");Click(apply);await Until(()=>!dialog.IsVisible,"Bounded collectible picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Bounded collectible graph missing");
        try
        {
            var editor=graph!;Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Bounded collectible not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Bounded collectible redo missing");
            Click(Action(editor,"GraphMoreTools"));Click(Find<Button>(editor,"GraphCollectibleEditButton"));
            await Until(()=>editor.OwnedWindows.OfType<CollectibleEditWindow>().Any(w=>w.IsVisible),"Bounded collectible balance dialog missing");
            var modal=editor.OwnedWindows.OfType<CollectibleEditWindow>().Single(w=>w.IsVisible);
            try
            {
                Click(Find<Button>(modal,"CollectibleEditAll"));Find<TextBox>(modal,"CollectibleEditAmount").Text="4";
                var apply=Find<Button>(modal,"CollectibleEditApply");await Until(()=>!apply.IsEnabled&&Find<TextBlock>(modal,"CollectibleEditStatus").Text==L("ScriptCollectibleEditLimitInvalid"),"Bounded collectible unsafe bulk balance enabled");
                Find<TextBox>(modal,"CollectibleEditAmount").Text="3";await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"CollectibleEditPreview").Text!.Contains(EditorLocalization.Format("ScriptCollectibleLimitPreview",3,0)),"Bounded collectible balance preview missing cap");
                Click(Find<Button>(modal,"CollectibleEditCancel"));await Until(()=>!modal.IsVisible,"Bounded collectible balance cancel missing");
            }finally{if(modal.IsVisible)modal.Close();}
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Bounded collectible save missing");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Bounded collectible saved graph missing");
        var fixture=new SceneGraphDraft(authored.Document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var shape=fixture.CollectibleEdits(scene).Single(s=>s.Trigger==limited.Id);
        if(shape.Initial!=options||shape.LimitCheck is null||shape.LimitMessage is null||fixture.CollectibleEdits(scene).Single(s=>s.Trigger==first.Id).Initial.Capacity is not null||
            !original.Document.Nodes.All(n=>authored.Document.Nodes.Any(m=>m.Id==n.Id)))
            throw new Exception("Bounded collectible exact generated shape/old pickup wrong");
        try{fixture.ApplyCollectibleEdit(scene,fixture.Document,new([first.Id,limited.Id],4,prefix));throw new Exception("Bounded collectible invalid mixed balance accepted");}
        catch(InvalidOperationException){}
        if(fixture.CanUndo||!ReferenceEquals(fixture.Document,authored.Document))throw new Exception("Bounded collectible invalid bulk edit changed graph");
        fixture.ApplyCollectibleEdit(scene,fixture.Document,new([first.Id,limited.Id],3,prefix));
        var adjusted=fixture.CollectibleEdits(scene).Single(s=>s.Trigger==limited.Id);
        if(adjusted.Initial.Capacity!=3||adjusted.Initial.Amount!=3||adjusted.LimitCheck!=shape.LimitCheck||adjusted.LimitMessage!=shape.LimitMessage||
            SceneGraphDraft.ReadValue(fixture.Document.Nodes.Single(n=>n.Id==adjusted.LimitCheck),"value")!="0"||
            SceneGraphDraft.ReadValue(fixture.Document.Nodes.Single(n=>n.Id==adjusted.LimitMessage),"text")!=new CollectibleScriptSettings(stock,3,prefix,3).FullMessage)
            throw new Exception("Bounded collectible valid bulk edit failed to preserve cap/guard");
        fixture.Undo(false);if(fixture.CanUndo||!ReferenceEquals(fixture.Document,authored.Document))throw new Exception("Bounded collectible balance not one Undo");
        string flag=CollectibleScriptSettings.FlagKey(limited.Id);
        foreach(int initial in new[]{2,int.MaxValue})
        {
            var state=new GraphSessionState();state.TryWrite(stock,initial);var instance=authored.Compiled.Instantiate(session:state);instance.Start();
            var denial=instance.Enter(limited.Id);
            if(state.Read(stock)!=initial||state.Read(flag)!=0||denial.Commands.Length!=0)throw new Exception("Bounded collectible denied item consumed");
        }
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(80);
            var world=_runtimeService??throw new Exception("Bounded collectible F5 missing");world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX;
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<350&&!done();i++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Bounded collectible F5 route unreachable");}
            bool Visible()=>world.CaptureSnapshot().Single(e=>e.Id==limited.Id).Visible;
            Walk(3,()=>X()>=85);Step(25);
            if(world.SessionState.Read(stock)!=2||world.SessionState.Read(flag)!=0||!Visible()||world.LogicStatus!=options.FullMessage)throw new Exception("Bounded collectible full refusal incorrect");
            Walk(1,()=>X()<=-55);world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);
            if(world.SessionState.Read(stock)!=1||world.SessionState.Read(reward)!=1)throw new Exception("Bounded collectible exchange failed");
            Walk(3,()=>X()>=120);Step(1);
            var captured=world.CaptureCheckpoint()??throw new Exception("Bounded collectible F5 checkpoint missing");
            if(world.SessionState.Read(stock)!=3||world.SessionState.Read(flag)!=1||Visible()||captured.Zone!=checkpoint.Id||captured.SharedState?.Read(stock)!=3)
                throw new Exception("Bounded collectible exact capacity admission incorrect");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"BoundedPickupRuntime"),parentPath=Path.Combine(root.FullName,"BoundedPickupExport"),saves=Path.Combine(root.FullName,"BoundedPickupSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parentPath);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parentPath,project,scene))!,"Data","Project.forgeproj");
        var auto=CheckpointSaveStore.Autosave(saves,project.ProjectId);var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool NearVendor()=>Marker(player.Id) is {} p&&Marker(vendor.Id) is {} v&&Center(p)<=Center(v);
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        async Task WalkGame(PhysicalKey key,Func<bool> ready,string error){Move(key,true);try{await Until(ready,error);}finally{Move(key,false);}}
        void ClickVendor()=>Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id));
        try
        {
            game.Show();await Until(()=>Displays(prefix+"0"),"Bounded collectible standalone initial missing");
            await WalkGame(PhysicalKey.D,()=>Displays(options.FullMessage)&&Displays(prefix+"2")&&auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Bounded collectible denied autosave missing");
            if(Marker(limited.Id) is null||auto.Load().Session.Any(v=>v.Key==flag&&v.Value!=0))throw new Exception("Bounded collectible denied item hidden/saved");
        }finally{game.Close();}
        RuntimePreviewWindow? opened=null;
        Window Launch()=>RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        var launch=Launch();
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Bounded collectible pending Continue missing");
            try
            {
                await Until(()=>Displays(prefix+"2")&&Marker(limited.Id) is not null,"Bounded collectible denied item not restored");
                await WalkGame(PhysicalKey.A,NearVendor,"Bounded collectible export exchange unreachable");ClickVendor();
                await Until(()=>Displays(prefix+"1")&&Displays("Билеты: 1"),"Bounded collectible export spend missing");
                await WalkGame(PhysicalKey.D,()=>Displays(prefix+"3")&&Marker(limited.Id) is null&&auto.Load().Session.Any(v=>v.Key==flag&&v.Value==1),"Bounded collectible export accepted checkpoint missing");
                CaptureTestWindow(game,"bounded-collectible-restored");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        opened=null;launch=Launch();
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Bounded collectible completed Continue missing");
            try{await Until(()=>Displays(prefix+"3")&&Displays("Билеты: 1")&&Marker(limited.Id) is null,"Bounded collectible restored accepted state wrong");}
            finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Bounded collectible mutated authored scene");
    }

    private async Task VerifyCollectibleGroupRecipeAsync(DirectoryInfo root)
    {
        const string key="Inventory.Crystals",caption="Кристаллы: ",prefix="Собрано: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Группа предметов");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0)=>SceneBox2D.Write(e,new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        ForgeSceneEntity Item(string name,double x,int action=0)=>Zone(ForgeSceneSprite2D.Write(Object(name,x),sprite),action);
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var prior=Item("Кристалл",25);
        var oldSave=Zone(Object("Первая точка",60),6);var a=Item("Кристалл",90);var newSave=Zone(Object("Вторая точка",115),6);var b=Item("Кристалл",145);var c=Item("Кристалл",190);
        var finish=Zone(Object("Выход",240));var occupied=Item("С чужим входом",300);var visible=Item("С чужой видимостью",340);var builtin=Item("Встроенный финиш",380,3);
        var lamp=ForgeSceneSprite2D.Write(Object("Индикатор",50),sprite);
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var goal=text with{Id=Guid.NewGuid(),Text="Цель",Binding=null,OffsetY=42};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,prior,oldSave,a,newSave,b,c,finish,occupied,visible,builtin,lamp]}),
            new HudDocument{Version=1,Texts=[text,goal]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var draft=SceneGraphDraft.Create("Сбор",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        draft.AttachPersistentCollectible(prior,new(key,1,prefix));draft.AttachObjectiveGate(finish,new(key,7,"Нужно больше кристаллов.",ObjectiveGateAction.Win));
        var existing=draft.AddNode(GraphNodeTypes.TriggerEnter,40,3000);draft.SetProperties(existing,"",occupied.Id,0);draft.Connect(existing,"out",draft.AddNode(GraphNodeTypes.End,320,3000));
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;var continuation=draft.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var hide=draft.AddNode(GraphNodeTypes.SetVisible,40,3300);draft.SetProperties(hide,"",visible.Id,0,visible:false);draft.Connect(start,"out",hide);draft.Connect(hide,"out",continuation);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var settings=new CollectibleGroupSettings([a.Id,b.Id,c.Id],new(key,2,prefix));
        var eligible=CollectibleGroupSettings.AvailableEntities(scene,source.Document);
        if(!eligible.Select(e=>e.Id).ToHashSet().SetEquals(settings.Entities))throw new Exception("Collection group eligible set mismatch");
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(source.Document);
        foreach(var invalid in new[]{settings with{Entities=[a.Id,a.Id]},settings with{Entities=[a.Id,prior.Id]},settings with{Entities=[a.Id,occupied.Id]},settings with{Entities=[a.Id,visible.Id]},settings with{Entities=[a.Id,builtin.Id]},settings with{Entities=[a.Id,Guid.NewGuid()]},settings with{Item=settings.Item with{CounterKey=CollectibleScriptSettings.FlagKey(a.Id)}},settings with{Item=settings.Item with{Amount=0}},settings with{Entities=Enumerable.Repeat(a.Id,17).ToArray()}})
        {
            try{fixture.InsertCollectibleGroup(scene,invalid);throw new Exception("Invalid collection group accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document)||fixture.CanUndo)throw new Exception("Invalid group changed graph");
        }
        // Prove rollback even if a later item exhausts the existing graph node budget.
        var dense=Draft(source.Document);var denseStart=dense.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var oldNext=dense.Document.Connections.Single(e=>e.FromNodeId==denseStart&&e.FromPortId=="out").ToNodeId;
        Guid tail=denseStart;
        while(dense.Document.Nodes.Length<GraphCompiler.MaxGraphNodes-16)
        {
            var filler=dense.AddNode(GraphNodeTypes.Message,40,4000);dense.SetProperties(filler,"Прочее авторское начало",null,0);dense.Connect(tail,"out",filler);tail=filler;
        }
        dense.Connect(tail,"out",oldNext);_=dense.Compile();var denseBefore=dense.Document;
        try{dense.InsertCollectibleGroup(scene,settings);throw new Exception("Over-budget group accepted");}
        catch(InvalidOperationException){}catch(GraphDiagnosticException){}
        if(!ReferenceEquals(dense.Document,denseBefore))throw new Exception("Over-budget group partially changed draft");

        string runtime=Path.Combine(root.FullName,"GroupPickupRuntime"),oldParent=Path.Combine(root.FullName,"GroupPickupOld"),newParent=Path.Combine(root.FullName,"GroupPickupNew"),saves=Path.Combine(root.FullName,"GroupPickupSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));var oldExport=await _projectService.OpenAsync(oldData);
        var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Count(int n)=>Displays(caption+n);
        bool Visible(Guid id)=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null});
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>Count(0)&&Visible(prior.Id),"Group old standalone fresh state");
            Move(true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==oldSave.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==1),"Group old checkpoint missing");Move(false);
            if(!auto.Load().Session.Any(v=>v.Key==CollectibleScriptSettings.FlagKey(prior.Id)&&v.Value==1))throw new Exception("Group old pickup flag missing");
        }finally{game.Close();}
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Group graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Group graph editor missing");
            var window=graph??throw new Exception("Group null graph");Click(Action(window,"GraphMoreTools"));
            async Task<Window> Open()
            {
                Click(Action(window,"GraphRecipes"));await Until(()=>window.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Group recipe picker missing");
                return window.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));
            }
            var modal=await Open();
            try
            {
                Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=7;
                var list=Find<ListBox>(modal,"GraphCollectibleGroupItems");var insert=Find<Button>(modal,"GraphRecipeInsert");
                await Until(()=>list.IsEffectivelyVisible&&list.Items.Count==3&&!insert.IsEnabled,"Group picker eligibility/implicit selection mismatch");
                Click(Find<Button>(modal,"GraphCollectibleGroupSelectAll"));Find<TextBox>(modal,"GraphCollectibleGroupKey").Text=key;Find<TextBox>(modal,"GraphCollectibleGroupAmount").Text="2";Find<TextBox>(modal,"GraphCollectibleGroupPrefix").Text=prefix;
                await Until(()=>insert.IsEnabled&&list.SelectedItems!.Count==3&&Find<TextBlock>(modal,"GraphCollectibleGroupPreview").Text is {} preview&&preview.Contains(key)&&settings.Entities.All(id=>preview.Contains(id.ToString("D")))&&preview.Contains("6"),"Group preview missing exact identities/total");
                Find<TextBox>(modal,"GraphCollectibleGroupAmount").Text="0";await Until(()=>!insert.IsEnabled,"Group accepted zero award");
                Find<TextBox>(modal,"GraphCollectibleGroupAmount").Text="2";Click(Find<Button>(modal,"GraphCollectibleGroupClear"));await Until(()=>!insert.IsEnabled&&list.SelectedItems!.Count==0,"Group clear retained selection");
                list.SelectedItems!.Add(list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(a.Id.ToString("D"))));
                await Until(()=>!insert.IsEnabled,"Group accepted single item");
                list.SelectedItems!.Add(list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(b.Id.ToString("D"))));
                await Until(()=>insert.IsEnabled&&Find<TextBlock>(modal,"GraphCollectibleGroupPreview").Text!.Contains("4"),"Group custom subset preview missing");
                Click(Find<Button>(modal,"GraphRecipeCancel"));await Until(()=>!modal.IsVisible,"Group cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Group cancel changed graph");
            modal=await Open();
            try
            {
                Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=7;Click(Find<Button>(modal,"GraphCollectibleGroupSelectAll"));
                Find<TextBox>(modal,"GraphCollectibleGroupKey").Text=key;Find<TextBox>(modal,"GraphCollectibleGroupAmount").Text="2";Find<TextBox>(modal,"GraphCollectibleGroupPrefix").Text=prefix;
                var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Group valid draft rejected");modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"collectible-group-preview");
                Click(insert);await Until(()=>!modal.IsVisible,"Group insert not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Group Undo missing");var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Group wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Group not one Undo");
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Group redo missing");
            // The real author adds presentation AFTER the group. These read-only Start calls must not erase pickup editability.
            int Cards()=>window.GetVisualDescendants().OfType<Border>().Count(b=>b.Tag is Guid&&b.Parent is Canvas);
            foreach(int recipe in new[]{6,4})
            {
                int before=Cards();modal=await Open();
                try
                {
                    Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=recipe;
                    if(recipe==6)
                    {
                        var target=Find<ComboBox>(modal,"GraphIndicatorTarget");target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()!.Contains(lamp.Id.ToString("D")));
                        Find<TextBox>(modal,"GraphIndicatorKey").Text=key;Find<TextBox>(modal,"GraphIndicatorThreshold").Text="3";
                    }
                    else
                    {
                        Find<ComboBox>(modal,"GraphMissionText").SelectedIndex=0;
                        Find<TextBox>(modal,"GraphMissionCounter").Text=key;Find<TextBox>(modal,"GraphMissionThreshold").Text="7";
                        Find<TextBox>(modal,"GraphMissionInitial").Text="Соберите кристаллы";Find<TextBox>(modal,"GraphMissionProgress").Text="Продолжайте сбор";Find<TextBox>(modal,"GraphMissionReady").Text="Готово";
                    }
                    var insert=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Group presentation recipe invalid");Click(insert);await Until(()=>!modal.IsVisible,"Group presentation modal not closed");
                }finally{if(modal.IsVisible)modal.Close();}
                await Until(()=>window.IsEnabled&&Cards()>before,"Group presentation graph not committed");
                if(!Find<Button>(window,"GraphCollectibleEditButton").IsEffectivelyVisible)throw new Exception("Presentation removed pickup editability");
            }
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Group Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||CollectibleGroupSettings.AvailableEntities(scene,saved.Document).Length!=0||
            source.Document.Nodes.Any(n=>!saved.Document.Nodes.Any(after=>after.Id==n.Id&&after.NodeTypeId==n.NodeTypeId&&after.Properties.Count==n.Properties.Count&&n.Properties.All(p=>after.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText())))||
            saved.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"operation")=="set"&&settings.Entities.Select(CollectibleScriptSettings.FlagKey).Contains(SceneGraphDraft.ReadValue(n,"key"))).Count()!=3)
            throw new Exception("Group changed authored entities/nodes or missing exact private flags");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Group F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<300&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Group F5 route not reached");}
            Walk(3,()=>world.SessionState.Read(key)==3);Step(16);if(!world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible||!world.Hud.Texts.Any(t=>t.Text=="Продолжайте сбор")||world.CaptureSnapshot().Single(e=>e.Id==prior.Id).Visible||world.CaptureSnapshot().Single(e=>e.Id==a.Id).Visible)throw new Exception("Group F5 first flags/visibility");
            Walk(1,()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<70);
            Walk(3,()=>world.SessionState.Read(key)==7);
            if(settings.Entities.Any(id=>world.SessionState.Read(CollectibleScriptSettings.FlagKey(id))!=1||world.CaptureSnapshot().Single(e=>e.Id==id).Visible))throw new Exception("Group F5 individual item flags missing");
            Walk(3,()=>world.GameWon);
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));var exported=await _projectService.OpenAsync(data);
        if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Group re-export changed project identity");
        async Task Load(Guid zone,int count)
        {
            SmallWindow();await Until(()=>Count(0),"Group standalone fresh reopen");game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Group previous autosave unavailable");
            if(auto.Load().ZoneId!=zone)throw new Exception("Group incorrect autosave zone");
            Click(load);await Until(()=>Count(count),"Group restored stock incorrect");
        }
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(oldSave.Id,1);await Until(()=>!Visible(prior.Id)&&!Visible(lamp.Id)&&Displays("Продолжайте сбор")&&Visible(a.Id)&&Visible(b.Id)&&Visible(c.Id),"Group old save flags/remaining items incorrect");
            Move(true);await Until(()=>Count(3)&&auto.Exists()&&auto.Load().ZoneId==newSave.Id&&auto.Load().Session.Any(v=>v.Key==CollectibleScriptSettings.FlagKey(a.Id)&&v.Value==1),"Group new partial autosave missing");Move(false);
            await Until(()=>Visible(lamp.Id),"Group presentation indicator did not follow restored progress");
            CaptureTestWindow(game,"collectible-group-partial-small");
        }finally{game.Close();}
        // Rebalance the existing group after a real partial checkpoint, not a synthetic session.
        var editFixture=Draft(saved.Document);var shapes=editFixture.CollectibleEdits(scene);
        if(!shapes.Select(v=>v.Trigger).ToHashSet().SetEquals(settings.Entities))throw new Exception("Pickup edit exact generated set mismatch");
        var beforeEdit=editFixture.Document;
        try{editFixture.ApplyCollectibleEdit(scene,beforeEdit,new([a.Id,a.Id],3,"Новая награда: "));throw new Exception("Pickup edit duplicated identity accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(beforeEdit,editFixture.Document)||editFixture.CanUndo)throw new Exception("Invalid pickup edit mutated graph");
        var amountShape=shapes.Single(v=>v.Trigger==b.Id);
        var customized=Draft(beforeEdit with{Nodes=beforeEdit.Nodes.Select(n=>n.Id==amountShape.Award?n with{Properties=new(n.Properties){["operation"]=System.Text.Json.JsonSerializer.SerializeToElement("set")}}:n).ToArray()});
        if(customized.CollectibleEdits(scene).Any(v=>v.Trigger==b.Id))throw new Exception("Customized pickup incorrectly recognized");
        var editOpening=ShowSceneGraphAsync();GraphEditorWindow? editGraph=null;
        try
        {
            await Until(()=>(editGraph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Pickup edit graph missing");
            var editor=editGraph??throw new Exception("Pickup edit graph null");Click(Action(editor,"GraphMoreTools"));
            async Task<Window> OpenEdit()
            {
                var button=Find<Button>(editor,"GraphCollectibleEditButton");await Until(()=>button.IsEffectivelyVisible,"Pickup edit action missing");
                Click(button);await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("ScriptCollectibleEditTitle")),"Pickup edit modal missing");
                return editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("ScriptCollectibleEditTitle"));
            }
            var modal=await OpenEdit();
            try
            {
                Click(Find<Button>(modal,"CollectibleEditAll"));
                var amount=Find<TextBox>(modal,"CollectibleEditAmount");var apply=Find<Button>(modal,"CollectibleEditApply");
                if(apply.IsEnabled)throw new Exception("Unchanged pickup edit enabled");
                amount.Text="0";await Until(()=>!apply.IsEnabled,"Pickup edit zero enabled");amount.Text="3";
                Find<TextBox>(modal,"CollectibleEditPrefix").Text="Новая награда: ";
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"CollectibleEditPreview").Text!.Contains("9")&&settings.Entities.All(id=>Find<TextBlock>(modal,"CollectibleEditPreview").Text!.Contains(id.ToString("D"))),"Pickup edit preview missing totals and identities");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"collectible-group-edit");
                Click(Find<Button>(modal,"CollectibleEditCancel"));await Until(()=>!modal.IsVisible,"Pickup edit cancel missing");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Pickup edit cancel added history");
            modal=await OpenEdit();
            try
            {
                Click(Find<Button>(modal,"CollectibleEditAll"));Find<TextBox>(modal,"CollectibleEditAmount").Text="3";Find<TextBox>(modal,"CollectibleEditPrefix").Text="Новая награда: ";
                var apply=Find<Button>(modal,"CollectibleEditApply");await Until(()=>apply.IsEnabled,"Pickup edit valid changes disabled");Click(apply);await Until(()=>!modal.IsVisible,"Pickup edit apply not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Pickup edit history missing");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Pickup edit not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled&&!Action(editor,"GraphRedo").IsEnabled,"Pickup edit redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Pickup edit Save missing");await editOpening;
        }finally{if(editGraph?.IsVisible==true)editGraph.Close(false);await editOpening;}
        var balanced=await SavedSource();
        var balanceShapes=Draft(balanced.Document).CollectibleEdits(scene);
        if(balanceShapes.Length!=3||balanceShapes.Any(v=>v.Initial.Amount!=3||v.Initial.Prefix!="Новая награда: ")||
            !balanceShapes.Select(v=>v.Entry).ToHashSet().SetEquals(shapes.Select(v=>v.Entry))||
            !balanced.Document.Connections.SequenceEqual(saved.Document.Connections)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Pickup balancing altered graph identities/links/scene");
        // New gameplay awards 1+3+3+3; a previous checkpoint retains the exact earlier 1+2.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Pickup edit F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            world.SetMovementKey(3,true);for(int i=0;i<320&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetMovementKey(3,false);
            if(!world.GameWon||world.SessionState.Read(key)!=10)throw new Exception("Pickup edit F5 new yield mismatch");
        }finally{StopRuntime();}
        string balancedParent=Path.Combine(root.FullName,"GroupPickupBalanced");Directory.CreateDirectory(balancedParent);
        data=Data(await ProjectService.ExportGameAsync(runtime,balancedParent,project,scene));
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(newSave.Id,3);await Until(()=>!Visible(prior.Id)&&!Visible(a.Id)&&Visible(b.Id)&&Visible(c.Id),"Group partial save restored wrong pickups");
            Move(true);await Until(()=>Count(9)&&Displays(L("ScriptObjectiveReached")),"Balanced remaining pickups/finish missing");Move(false);
            if(settings.Entities.Any(Visible))throw new Exception("Group collected items visible again");
        }finally{game.Close();}
    }

    /// <summary>Retarget one saved branching route without changing the branch decision or relocating old saves.</summary>
    private async Task VerifyExistingChoicePortalEditAsync(DirectoryInfo root)
    {
        const string key="Route.Choice",power="Route.Power",alternateLabel="Новая башня",blocked="Выберите дорогу у проводника.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Edit expedition routes",Path.GetFullPath("samples/2D-Demo"),branchExpedition:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var initialCatalog=await _projectService.LoadSceneCatalogAsync(project);
        var garden=initialCatalog.Single(s=>s.Name==L("BranchExpeditionGarden"));var tower=initialCatalog.Single(s=>s.Name==L("BranchExpeditionTower"));
        var alternate=await _projectService.CreateSceneAsync(project,alternateLabel);
        var alternateActor=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Игрок"},new ForgeTransform2D(0,0,0,1,1)),new SceneBox2D(4,4));
        HudText Text(string text,double y,HudBinding? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=420,Height=28,FontSize=18,Color="#FFFFFF",Binding=binding};
        alternate=SceneHud.Write(new ScenePlayer(alternateActor.Id,80).Write(alternate with{Entities=[alternateActor]}),new HudDocument{Version=1,
            Texts=[Text(alternateLabel,8),Text(L("BranchExpeditionChoiceCount"),40,new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key})]});
        await _projectService.SaveSceneAsync(project,alternate);var catalog=await _projectService.LoadSceneCatalogAsync(project,camp);
        var campHud=SceneHud.Read(camp);var towerHud=SceneHud.Read(tower);
        var gardenButton=campHud.Buttons.Single(b=>b.Text==L("BranchExpeditionGardenButton"));var towerButton=campHud.Buttons.Single(b=>b.Text==L("BranchExpeditionTowerButton"));var powerButton=towerHud.Buttons.Single(b=>b.Text==L("BranchExpeditionPowerButton"));
        var guide=camp.Entities.Single(e=>e.Name==L("ExpeditionGuide"));var portal=camp.Entities.Single(e=>e.Name==L("BranchExpeditionPortal"));
        var console=tower.Entities.Single(e=>e.Name==L("BranchExpeditionConsole"));var campSave=camp.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));var towerSave=tower.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));
        var campPlayer=ScenePlayer.Read(camp).Id??throw new Exception("Choice portal edit camp actor missing");var towerPlayer=ScenePlayer.Read(tower).Id??throw new Exception("Choice portal edit tower actor missing");
        var toggle=new SharedSwitchSettings(power,L("BranchExpeditionPowerOn"),L("BranchExpeditionPowerOff"),"E",powerButton.Id);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,camp)??throw new Exception("Choice portal edit initial graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest scene,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(camp,source.Document);var shape=fixture.ChoicePortalEdits(camp).Single();
        var original=shape.Initial;var edited=original with{SecondScene=alternate.SceneId,BlockMessage=blocked};
        if(shape.Trigger!=portal.Id||shape.ChoiceKey!=key||original.FirstScene!=garden.SceneId||original.SecondScene!=tower.SceneId||
            fixture.ApplyChoicePortalEdit(camp,shape,original)||fixture.CanUndo||shape.ChangedCount(edited)!=2)throw new Exception("Choice portal edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{ChoiceKey="Different.Key"},edited with{SecondScene=camp.SceneId},edited with{SecondScene=garden.SceneId},edited with{SecondScene=Guid.NewGuid()},edited with{BlockMessage=" "}})
        {
            try{fixture.ApplyChoicePortalEdit(camp,shape,invalid);throw new Exception("Choice portal edit invalid choice accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Choice portal invalid edit changed graph");
        }
        var stale=Draft(camp,source.Document);var staleShape=stale.ChoicePortalEdits(camp).Single();stale.SetProperties(staleShape.BlockMessage,"Новая правка",null,0);var retained=stale.Document;
        try{stale.ApplyChoicePortalEdit(camp,staleShape,edited);throw new Exception("Choice portal edit stale shape accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(stale.Document,retained))throw new Exception("Choice portal stale apply mutated draft");
        var altered=Draft(camp,source.Document);var condition=altered.Document.Nodes.First(n=>shape.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.BranchSessionInt);
        altered.SetProperties(condition.Id,key,null,1,sessionOperation:"ge");
        if(altered.ChoicePortalEdits(camp).Length!=0)throw new Exception("Choice portal edited nonexclusive comparison accepted");
        var external=Draft(camp,source.Document);var input=external.AddNode(GraphNodeTypes.KeyDown,40,3200);external.SetProperties(input,"F",null,0);external.Connect(input,"out",shape.SecondTransition);
        if(external.ChoicePortalEdits(camp).Length!=0)throw new Exception("Choice portal extra event accepted");
        var otherPortal=portal with{Id=Guid.NewGuid(),Name="Другой портал"};var extended=camp with{Entities=[..camp.Entities,otherPortal]};
        var two=Draft(extended,source.Document);two.AttachChoicePortal(otherPortal,new("Other.Choice",garden.SceneId,tower.SceneId,"Другой выбор"));
        var both=two.ChoicePortalEdits(extended);
        var routes=GuidedWorldEditCatalog.Read(two,extended).Where(r=>r.Kind==GuidedWorldEditKind.ChoicePortal).ToArray();
        if(routes.Length!=2||routes.Single(r=>r.Owner==portal.Id).Entry!=both.Single(r=>r.Trigger==portal.Id).Entry||
            routes.Single(r=>r.Owner==otherPortal.Id).Entry!=both.Single(r=>r.Trigger==otherPortal.Id).Entry||
            GuidedWorldEditCatalog.Read(altered,camp).Any(r=>r.Kind==GuidedWorldEditKind.ChoicePortal&&r.Owner==portal.Id))
            throw new Exception("Guided world route accepted an ambiguous or hand-edited portal.");
        if(both.Length!=2||both.Single(s=>s.Trigger==portal.Id).Nodes.Overlaps(both.Single(s=>s.Trigger==otherPortal.Id).Nodes)||
            !two.ApplyChoicePortalEdit(extended,both.Single(s=>s.Trigger==portal.Id),edited)||
            two.ChoicePortalEdits(extended).Single(s=>s.Trigger==otherPortal.Id).Initial.ChoiceKey!="Other.Choice")
            throw new Exception("Choice portal independent route identity lost");

        string runtime=Path.Combine(root.FullName,"ChoiceEditRuntime"),oldParent=Path.Combine(root.FullName,"ChoiceEditOld"),newParent=Path.Combine(root.FullName,"ChoiceEditNew"),saves=Path.Combine(root.FullName,"ChoiceEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,camp));var exportedOld=await _projectService.OpenAsync(oldData);
        var store=new CheckpointSaveStore(saves,exportedOld.ProjectId,1);var towerStore=new CheckpointSaveStore(saves,exportedOld.ProjectId,2);var auto=CheckpointSaveStore.Autosave(saves,exportedOld.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Choice(int value)=>Displays(L("BranchExpeditionChoiceCount")+value);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey input,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=input});
        void ClickHud(Guid button)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Button GameAction(string resource)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        async Task Approach(Guid actor,Guid interaction,string message)
        {
            Move(PhysicalKey.D,true);await Until(()=>Displays(message)&&Marker(actor) is {} player&&Marker(interaction) is {} target&&Center(player)>=Center(target),"Choice portal edit guide/console interior unreachable");Move(PhysicalKey.D,false);
        }
        try
        {
            SmallWindow();await Until(()=>Choice(0)&&Displays(L("BranchExpeditionCamp")),"Choice portal edit old fresh camp");
            await Approach(campPlayer,guide.Id,L("BranchExpeditionPrompt"));ClickHud(towerButton.Id);await Until(()=>Choice(2)&&Displays(L("BranchExpeditionTowerChoice")),"Choice portal edit old chosen route");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().SceneId==camp.SceneId&&auto.Load().ZoneId==campSave.Id,"Choice portal edit old camp autosave");Move(PhysicalKey.D,false);
            Pause();game.UpdateLayout();var save=GameAction("GameSaveCheckpoint");await Until(()=>save.IsEffectivelyVisible&&save.IsEnabled,"Choice portal edit old manual save unavailable");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>store.Exists(),"Choice portal edit old manual slot missing");
            if(store.Load().Session.Single(v=>v.Key==key).Value!=2)throw new Exception("Choice portal edit old slot branch incorrect");
            Pause();Move(PhysicalKey.D,true);await Until(()=>Choice(2)&&Displays(L("BranchExpeditionTower")),"Choice portal old tower transition missing");Move(PhysicalKey.D,false);
            await Approach(towerPlayer,console.Id,toggle.NearPrompt);ClickHud(powerButton.Id);await Until(()=>Displays(L("BranchExpeditionTowerPartial")),"Choice portal old power not enabled");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().SceneId==tower.SceneId&&auto.Load().ZoneId==towerSave.Id&&auto.Load().Session.Any(v=>v.Key==power&&v.Value==1),"Choice portal old tower checkpoint missing");Move(PhysicalKey.D,false);
            Pause();game.UpdateLayout();var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=1;
            var towerSaveButton=GameAction("GameSaveCheckpoint");await Until(()=>towerSaveButton.IsEffectivelyVisible&&towerSaveButton.IsEnabled,"Choice portal old tower manual save unavailable");
            towerSaveButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>towerStore.Exists()&&towerStore.Load().SceneId==tower.SceneId,"Choice portal old tower slot missing");
        }finally{game.Close();}
        byte[] sceneBytes=File.ReadAllBytes(camp.SceneFilePath),graphBefore=source.Bytes.ToArray(),destinationBytes=File.ReadAllBytes(alternate.SceneFilePath);
        DateTime destinationTime=File.GetLastWriteTimeUtc(alternate.SceneFilePath);
        await ShowProjectAsync(project);
        GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        RefreshHierarchy(portal.Id);
        var opening=OpenGameSystemsAsync(portal.Id);
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Choice portal dashboard missing");
        var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var rows=Find<ListBox>(dashboard,"GameSystemsRows");
        rows.SelectedItem=rows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.ChoicePortal});
        if(Find<ComboBox>(dashboard,"GameSystemsTarget").SelectedItem is not GameSystemsWindow.Target {Available:true,ExistingWizard:true,WorldEdit:var route}||
            route!=new GuidedWorldEditRoute(GuidedWorldEditKind.ChoicePortal,portal.Id,shape.Entry))
            throw new Exception("Choice portal dashboard lost exact recognized route");
        Click(Find<Button>(dashboard,"GameSystemsOpen"));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,camp)??throw new Exception("Choice portal edit source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Choice portal edit graph editor missing");
            var window=graph??throw new Exception("Choice portal edit graph null");var launch=Find<Button>(window,"GraphChoicePortalEditButton");
            if(!launch.IsEffectivelyVisible)throw new Exception("Choice portal edit toolbar action missing");
            await Until(()=>window.OwnedWindows.OfType<ChoicePortalEditWindow>().Any(w=>w.IsVisible),"Dashboard did not directly open existing choice portal form");
            async Task<ChoicePortalEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<ChoicePortalEditWindow>().Any(w=>w.IsVisible),"Choice portal edit modal missing");
                return window.OwnedWindows.OfType<ChoicePortalEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(ChoicePortalEditWindow dialog)
            {
                var pick=Find<ComboBox>(dialog,"ChoicePortalEditSecond");pick.SelectedItem=pick.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==alternate.SceneId);
                Find<TextBox>(dialog,"ChoicePortalEditBlocked").Text=blocked;
            }
            var modal=window.OwnedWindows.OfType<ChoicePortalEditWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Find<Button>(modal,"ChoicePortalEditApply");var pick=Find<ComboBox>(modal,"ChoicePortalEditSecond");
                if(apply.IsEnabled||pick.Items.Count!=3||!Find<TextBlock>(modal,"ChoicePortalEditIdentity").Text!.Contains(portal.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"ChoicePortalEditIdentity").Text!.Contains(key))throw new Exception("Choice portal edit identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Choice portal valid re-edit rejected");
                pick.SelectedItem=pick.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==garden.SceneId);await Until(()=>!apply.IsEnabled,"Choice portal accepted duplicate target");
                Click(Find<Button>(modal,"ChoicePortalEditReset"));await Until(()=>!apply.IsEnabled&&pick.SelectedItem is PortalRepairWindow.Destination d&&d.Id==tower.SceneId,"Choice portal edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Choice portal valid draft not restored");Click(Find<Button>(modal,"ChoicePortalEditCancel"));await Until(()=>!modal.IsVisible,"Choice portal edit cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Choice portal cancel changed graph");
            Click(Action(window,"GraphMoreTools"));
            // A valid scene file can be edited while the modal is open. Do not silently accept the stale destination snapshot.
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"ChoicePortalEditApply");await Until(()=>apply.IsEnabled,"Choice portal stale target setup");
                File.AppendAllText(alternate.SceneFilePath,"\n");Click(apply);await Until(()=>!modal.IsVisible,"Choice portal stale modal did not close");
                await Until(()=>window.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L("ScriptChoicePortalEditUnsupported")),"Choice portal stale destination not rejected");
                if(Action(window,"GraphUndo").IsEnabled)throw new Exception("Choice portal stale destination changed draft");
            }
            finally
            {
                if(modal.IsVisible)modal.Close();File.WriteAllBytes(alternate.SceneFilePath,destinationBytes);File.SetLastWriteTimeUtc(alternate.SceneFilePath,destinationTime);
            }
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"ChoicePortalEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"ChoicePortalEditPreview").Text is {} preview&&preview.Contains(key)&&preview.Contains(garden.SceneId.ToString("D"))&&preview.Contains(alternate.SceneId.ToString("D"))&&preview.Contains(blocked),"Choice portal edit preview incomplete");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"choice-portal-edit-preview");Click(apply);await Until(()=>!modal.IsVisible,"Choice portal apply not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Choice portal edit Undo missing");var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Choice portal edit wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Choice portal edit not one Undo");
            modal=await Open();
            try{if(Find<ComboBox>(modal,"ChoicePortalEditSecond").SelectedItem is not PortalRepairWindow.Destination target||target.Id!=tower.SceneId||Find<TextBox>(modal,"ChoicePortalEditBlocked").Text!=original.BlockMessage)throw new Exception("Choice portal edit Undo incorrect");Click(Find<Button>(modal,"ChoicePortalEditCancel"));await Until(()=>!modal.IsVisible,"Choice portal Undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Choice portal edit redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Choice portal edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(camp,saved.Document).ChoicePortalEdits(camp).Single();
        if(after.Initial!=edited||!sceneBytes.SequenceEqual(File.ReadAllBytes(camp.SceneFilePath)))throw new Exception("Choice portal saved values/scene incorrect");
        var touched=new[]{shape.SecondTransition,shape.BlockMessage}.ToHashSet();
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>touched.Contains(n.Id)?source.Document.Nodes.Single(before=>before.Id==n.Id):n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Choice portal edit changed other graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Choice portal edit F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<300&&!done()&&ReferenceEquals(_runtimeService,world);i++)Step(1);if(ReferenceEquals(_runtimeService,world))world.SetMovementKey(direction,false);if(!done())throw new Exception("Choice portal edit F5 route not reached");}
            Walk(3,()=>world.LogicStatus==blocked);if(_runtimeScene?.SceneId!=camp.SceneId||world.SessionState.Read(key)!=0)throw new Exception("Choice portal edited block not enforced");
            Walk(1,()=>world.LogicStatus==L("BranchExpeditionPrompt")&&world.CaptureSnapshot().Single(e=>e.Id==campPlayer).Transform.PositionX<=-175);
            world.QueueHudClick(gardenButton.Id);Step(16);if(world.SessionState.Read(key)!=1)throw new Exception("Choice portal edit first choice missing");
            Walk(3,()=>_runtimeScene?.SceneId==garden.SceneId);if(_runtimeService?.SessionState.Read(key)!=1)throw new Exception("Choice portal edit original first route changed");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,camp));var exported=await _projectService.OpenAsync(data);
        if(exported.ProjectId!=exportedOld.ProjectId)throw new Exception("Choice portal edit project ID changed");
        async Task Load(int slot,string goal)
        {
            SmallWindow();await Until(()=>Choice(0)&&Displays(L("BranchExpeditionCamp")),"Choice portal edit fresh reopen");
            Pause();game.UpdateLayout();var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=slot;
            var load=GameAction("GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Choice portal edit prior save unavailable");
            Click(load);await Until(()=>Choice(2)&&Displays(goal),"Choice portal edit saved choice not restored");
        }
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(0,L("BranchExpeditionReady"));Move(PhysicalKey.D,true);
            await Until(()=>Choice(2)&&Displays(alternateLabel),"Choice portal edit saved branch did not reach new destination");Move(PhysicalKey.D,false);
            CaptureTestWindow(game,"choice-portal-edited-destination");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(1,L("BranchExpeditionTowerPartial"));
            if(!Displays(L("BranchExpeditionTower"))||!Displays(L("BranchExpeditionPowerCount")+"1")||Displays(alternateLabel))
                throw new Exception("Choice portal edit relocated a player saved in the old destination");
        }finally{game.Close();}
    }

    /// <summary>Play the branching expedition with both endings and restore a chosen tower path through two real autosaves.</summary>
    private async Task VerifyBranchExpeditionTemplateAsync(DirectoryInfo root)
    {
        const string choice="Route.Choice",samples="Route.Crystals",power="Route.Power",relay="Route.Relay";
        string L(string resource)=>EditorLocalization.Get(resource);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Развилка экспедиции",template,branchExpedition:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var garden=catalog.Single(s=>s.Name==L("BranchExpeditionGarden"));var tower=catalog.Single(s=>s.Name==L("BranchExpeditionTower"));
        var campHud=SceneHud.Read(camp);var gardenHud=SceneHud.Read(garden);var towerHud=SceneHud.Read(tower);
        var campGoal=campHud.Texts.Single(t=>t.Text==L("BranchExpeditionInitial")).Id;
        var gardenGoal=gardenHud.Texts.Single(t=>t.Text==L("BranchExpeditionGardenInitial")).Id;
        var towerGoal=towerHud.Texts.Single(t=>t.Text==L("BranchExpeditionTowerInitial")).Id;
        var gardenButton=campHud.Buttons.Single(b=>b.Text==L("BranchExpeditionGardenButton"));var towerButton=campHud.Buttons.Single(b=>b.Text==L("BranchExpeditionTowerButton"));
        var powerButton=towerHud.Buttons.Single(b=>b.Text==L("BranchExpeditionPowerButton"));
        var relayButton=towerHud.Buttons.Single(b=>b.Text==L("BranchExpeditionRelayButton"));var guide=camp.Entities.Single(e=>e.Name==L("ExpeditionGuide"));
        var console=tower.Entities.Single(e=>e.Name==L("BranchExpeditionConsole"));var lamp=tower.Entities.Single(e=>e.Name==L("BranchExpeditionLamp"));
        var relayConsole=tower.Entities.Single(e=>e.Name==L("BranchExpeditionRelayConsole"));var relayLamp=tower.Entities.Single(e=>e.Name==L("BranchExpeditionRelayLamp"));
        var campSave=camp.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));var gardenSave=garden.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));var towerSave=tower.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));
        var gardenItems=garden.Entities.Where(e=>e.Name==L("ExpeditionSample")).ToArray();
        var campPlayer=ScenePlayer.Read(camp).Id??throw new Exception("Branch camp actor missing");var towerPlayer=ScenePlayer.Read(tower).Id??throw new Exception("Branch tower actor missing");
        var toggle=new SharedSwitchSettings(power,L("BranchExpeditionPowerOn"),L("BranchExpeditionPowerOff"),"E",powerButton.Id);
        var relayToggle=new SharedSwitchSettings(relay,L("BranchExpeditionRelayOn"),L("BranchExpeditionRelayOff"),"Q",relayButton.Id);
        if(catalog.Length!=3||gardenItems.Length!=2||catalog.Any(s=>!SceneCheckpointAutosave.Read(s)||!SceneGameBriefing.Read(s).HasContent)||ForgeSceneSprite2D.ReadAssetPath(guide) is null||
            SceneGameEnding.Read(garden).Win!=L("BranchExpeditionGardenVictory")||SceneGameEnding.Read(tower).Win!=L("BranchExpeditionTowerVictory")||
            !gardenHud.Texts.Any(text=>text.Binding?.SessionKey==samples&&text.Text==L("ExpeditionSamplesCount"))||L("ExpeditionSamplesCount")==L("ExpeditionCarryCount")||
            !ProjectTemplateCatalog.Describe("TemplateBranchExpeditionOption",L("TemplateBranchExpedition"),true).Matches("expedition"))
            throw new Exception("Branch expedition missing three scenes, actor, saves or catalog metadata");
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        await ShowProjectAsync(project);
        foreach(int selected in new[]{1,2})
        {
            try
            {
                OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
                EngineRuntimeService World()=>_runtimeService??throw new Exception("Branch expedition F5 world missing");
                async Task Focus(){if(_runtimePreview is {} view){view.Width=740;view.Height=540;view.UpdateLayout();}await Task.Delay(60);World().SetPreviewFocus(true);}
                void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
                void Walk(Func<bool> done,string error,int direction=3)
                {
                    var old=World();old.SetMovementKey(direction,true);for(int i=0;i<300&&!done()&&!World().GameEnded;i++)Step(1);
                    if(ReferenceEquals(old,_runtimeService))old.SetMovementKey(direction,false);
                    if(!done())throw new Exception(error);
                }
                string Goal(Guid id)=>World().Hud.Texts.Single(t=>t.Id==id).Text;
                double ActorX(Guid id)=>World().CaptureSnapshot().Single(e=>e.Id==id).Transform.PositionX;
                await Focus();if(World().SessionState.Read(choice)!=0||Goal(campGoal)!=L("BranchExpeditionInitial"))throw new Exception("Branch fresh camp goal/choice");
                if(selected==1)
                {
                    Walk(()=>World().LogicStatus==L("ScriptChoicePortalBlocked"),"Branch undecided portal not denied");
                    if(_runtimeScene?.SceneId!=camp.SceneId)throw new Exception("Branch no-choice portal transitioned");
                    Walk(()=>World().LogicStatus==L("BranchExpeditionPrompt")&&ActorX(campPlayer)<=-175,"Branch guide return",1);
                }
                else Walk(()=>World().LogicStatus==L("BranchExpeditionPrompt")&&ActorX(campPlayer)>=-175,"Branch guide approach");
                World().QueueHudClick(selected==1?gardenButton.Id:towerButton.Id);Step(16);
                if(World().SessionState.Read(choice)!=selected||Goal(campGoal)!=L("BranchExpeditionReady"))throw new Exception("Branch choice or ready objective missing");
                World().QueueHudClick(selected==1?towerButton.Id:gardenButton.Id);Step(1);
                if(World().SessionState.Read(choice)!=selected)throw new Exception("Branch contrary choice overwrote decision");
                Walk(()=>_runtimeScene?.SceneId==(selected==1?garden.SceneId:tower.SceneId),"Branch chosen destination missing");await Focus();
                if(World().SessionState.Read(choice)!=selected)throw new Exception("Branch transition lost choice");
                if(selected==1)
                {
                    if(Goal(gardenGoal)!=L("BranchExpeditionGardenInitial"))throw new Exception("Branch garden initial goal");
                    Walk(()=>World().SessionState.Read(samples)==1,"Branch first crystal missing");Step(15);
                    if(Goal(gardenGoal)!=L("BranchExpeditionGardenProgress"))throw new Exception("Branch garden intermediate goal");
                    Walk(()=>World().SessionState.Read(samples)==2,"Branch second crystal missing");Step(15);
                    if(Goal(gardenGoal)!=L("BranchExpeditionGardenReady"))throw new Exception("Branch garden ready goal");
                    Walk(()=>World().GameWon,"Branch garden victory missing");
                    var checkpoint=World().CaptureCheckpoint()??throw new Exception("Branch garden checkpoint missing");
                    if(World().GameLost||Goal(gardenGoal)!=L("BranchExpeditionGardenVictory")||checkpoint.Zone!=gardenSave.Id||
                        checkpoint.SharedState?.Read(choice)!=1||checkpoint.SharedState.Read(samples)!=2)throw new Exception("Branch garden victory/checkpoint mismatch");
                }
                else
                {
                    if(Goal(towerGoal)!=L("BranchExpeditionTowerInitial")||World().CaptureSnapshot().Any(e=>(e.Id==lamp.Id||e.Id==relayLamp.Id)&&e.Visible))throw new Exception("Branch tower initial goal/indicator");
                    Walk(()=>World().LogicStatus?.StartsWith(L("BranchExpeditionBlocked"),StringComparison.Ordinal)==true,"Branch tower unpowered finish not blocked");
                    if(World().GameEnded)throw new Exception("Branch unpowered tower won");
                    Walk(()=>World().LogicStatus==toggle.NearPrompt&&ActorX(towerPlayer)<=-165,"Branch tower console return",1);
                    World().SetGraphKey("E",true);Step(1);World().SetGraphKey("E",false);Step(15);
                    if(World().SessionState.Read(power)!=1||World().SessionState.Read(relay)!=0||Goal(towerGoal)!=L("BranchExpeditionTowerPartial")||!World().CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible)
                        throw new Exception("Branch tower first power/HUD/indicator missing");
                    var twoLineGate=new CompositeGateSettings(power,1,relay,1,L("BranchExpeditionBlocked"),ObjectiveGateAction.Win);
                    Walk(()=>World().LogicStatus==twoLineGate.FailurePrefix(true)+"0","Branch tower single-line finish not blocked");
                    if(World().GameEnded)throw new Exception("Branch tower single line incorrectly won");
                    Walk(()=>World().LogicStatus==relayToggle.NearPrompt&&ActorX(towerPlayer)<=-25,"Branch tower relay console return",1);
                    World().QueueHudClick(relayButton.Id);Step(16);
                    if(World().SessionState.Read(relay)!=1||Goal(towerGoal)!=L("BranchExpeditionTowerReady")||!World().CaptureSnapshot().Single(e=>e.Id==relayLamp.Id).Visible)
                        throw new Exception("Branch tower second line missing");
                    Walk(()=>World().GameWon,"Branch tower victory missing");
                    var checkpoint=World().CaptureCheckpoint()??throw new Exception("Branch tower checkpoint missing");
                    if(World().GameLost||Goal(towerGoal)!=L("BranchExpeditionTowerVictory")||checkpoint.Zone!=towerSave.Id||
                        checkpoint.SharedState?.Read(choice)!=2||checkpoint.SharedState.Read(power)!=1||checkpoint.SharedState.Read(relay)!=1)throw new Exception("Branch tower victory/checkpoint mismatch");
                }
            }finally{StopRuntime();}
        }
        string runtime=Path.Combine(root.FullName,"BranchExpeditionRuntime"),parent=Path.Combine(root.FullName,"BranchExpeditionExport"),saves=Path.Combine(root.FullName,"BranchExpeditionSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,camp),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        RuntimePreviewWindow? opened=null;
        Window Launch()=>RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        var launcher=Launch();if(launcher is RuntimePreviewWindow)throw new Exception("Branch expedition authored briefing missing");
        launcher.Show();if(auto.Exists())throw new Exception("Branch expedition saved before Start");
        launcher.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchNew").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var game=opened??throw new Exception("Branch expedition New did not start");if(launcher.IsVisible)launcher.Close();
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Choice(int value)=>Displays(L("BranchExpeditionChoiceCount")+value);
        bool Power(int value,int second=0)=>Displays(L("BranchExpeditionPowerCount")+value)&&Displays(L("BranchExpeditionRelayCount")+second);
        bool Indicator(Guid target)=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid id&&id==target&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null});
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey input,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=input});
        void Click(Guid button)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        async Task Approach(Guid actor,Guid interaction,string message)
        {
            Move(PhysicalKey.D,true);
            await Until(()=>Displays(message)&&Marker(actor) is {} player&&Marker(interaction) is {} target&&Center(player)>=Center(target),"Branch expedition guide/console interior unreachable");
            Move(PhysicalKey.D,false);
        }
        async Task Load(Guid sceneId,string goal)
        {
            opened=null;var menu=Launch();
            try
            {
                menu.Show();if(auto.Load().SceneId!=sceneId)throw new Exception("Branch expedition wrong autosave scene");
                menu.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                game=opened??throw new Exception("Branch expedition Continue missing");await Until(()=>Choice(2)&&Displays(goal),"Branch expedition restored choice/goal");
            }finally{if(menu.IsVisible)menu.Close();}
        }
        try
        {
            await Until(()=>Choice(0)&&Displays(L("BranchExpeditionInitial")),"Branch expedition standalone initial camp");
            await Approach(campPlayer,guide.Id,L("BranchExpeditionPrompt"));Click(towerButton.Id);
            await Until(()=>Choice(2)&&Displays(L("BranchExpeditionTowerChoice"))&&Displays(L("BranchExpeditionReady")),"Branch expedition standalone tower choice");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"branch-expedition-camp-small");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().SceneId==camp.SceneId&&auto.Load().ZoneId==campSave.Id&&auto.Load().Session.Any(v=>v.Key==choice&&v.Value==2),"Branch expedition standalone camp autosave");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        try
        {
            await Load(camp.SceneId,L("BranchExpeditionReady"));
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("BranchExpeditionTower"))&&Displays(L("BranchExpeditionTowerInitial"))&&Choice(2)&&Power(0),"Branch expedition restored tower transition");Move(PhysicalKey.D,false);
            if(Indicator(lamp.Id)||Indicator(relayLamp.Id))throw new Exception("Branch expedition initial tower indicator visible");
            await Approach(towerPlayer,console.Id,toggle.NearPrompt);Click(powerButton.Id);
            await Until(()=>Choice(2)&&Power(1)&&Displays(L("BranchExpeditionTowerPartial"))&&Indicator(lamp.Id)&&!Indicator(relayLamp.Id),"Branch expedition standalone first switch/indicator");
            await Approach(towerPlayer,relayConsole.Id,relayToggle.NearPrompt);Click(relayButton.Id);
            await Until(()=>Power(1,1)&&Displays(L("BranchExpeditionTowerReady"))&&Indicator(lamp.Id)&&Indicator(relayLamp.Id),"Branch expedition standalone second switch/indicator");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().SceneId==tower.SceneId&&auto.Load().ZoneId==towerSave.Id&&auto.Load().Session.Any(v=>v.Key==power&&v.Value==1)&&auto.Load().Session.Any(v=>v.Key==relay&&v.Value==1),"Branch expedition standalone tower autosave");Move(PhysicalKey.D,false);
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"branch-expedition-powered-small");
        }finally{game.Close();}
        try
        {
            await Load(tower.SceneId,L("BranchExpeditionTowerReady"));
            await Until(()=>Power(1,1)&&Indicator(lamp.Id)&&Indicator(relayLamp.Id),"Branch expedition restored tower power/indicator");
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("ScriptObjectiveReached"))&&Displays(L("BranchExpeditionTowerVictory"))&&Choice(2)&&Power(1,1),"Branch expedition restored tower victory");Move(PhysicalKey.D,false);
            var outcome=game.GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Name=="GameEndingNotice");
            await Until(()=>outcome.IsEffectivelyVisible&&outcome.Text==L("BranchExpeditionTowerVictory"),"Branch expedition authored ending missing");
            var replay=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameRetryAction");
            await Until(()=>replay.IsEffectivelyVisible&&replay.IsEnabled,"Branch expedition replay unavailable");
            replay.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Choice(0)&&Displays(L("BranchExpeditionCamp")),"Branch expedition replay did not return to fresh choice");
        }finally{game.Close();}
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Branch expedition authored source/template changed during play/export");
    }

    /// <summary>Connect an actual saved two-branch conversation to two exclusive scene destinations.</summary>
    private async Task VerifyChoicePortalRecipeAsync(DirectoryInfo root)
    {
        const string key="Dialogue.Choice",caption="Путь: ",prompt="1 — сад, 2 — башня?",first="Сад выбран.",second="Башня выбрана.",blocked="Сначала поговорите с проводником.",gardenLabel="Вы в саду",towerLabel="Вы в башне";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Маршрут по диалогу");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var garden=await _projectService.CreateSceneAsync(project,"Сад");var tower=await _projectService.CreateSceneAsync(project,"Башня");
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Actor(string name)=>SceneBox2D.Write(Object(name,0),new SceneBox2D(4,4));
        ForgeSceneEntity Zone(string name,double x,int action=0,Guid? dest=null)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action,TargetScene:dest));
        HudText Text(string text,double y,HudBinding? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=420,Height=28,FontSize=18,Color="#FFFFFF",Binding=binding};
        var binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key};
        var player=Actor("Игрок");var npc=SceneBox2D.Write(Object("Проводник",60),new SceneBox2D(24,30,IsTrigger:true));var checkpoint=Zone("Сохранение",100,6);var portal=Zone("Развилка",150);
        HudButton Choice(string title,double x)=>new(){Id=Guid.NewGuid(),Text=title,Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,Width=110,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var firstButton=Choice("Сад",134);var secondButton=Choice("Башня",12);
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,npc,checkpoint,portal]}),
            new HudDocument{Version=1,Texts=[Text(caption,8,binding)],Buttons=[firstButton,secondButton]}),true);
        ForgeSceneManifest Room(ForgeSceneManifest level,string label)
        {
            var actor=Actor("Игрок");var back=Zone("Назад",70,7,scene.SceneId);
            return SceneHud.Write(new ScenePlayer(actor.Id,80).Write(level with{Entities=[actor,back]}),new HudDocument{Version=1,Texts=[Text(label,8),Text(caption,40,binding)]});
        }
        garden=Room(garden,gardenLabel);tower=Room(tower,towerLabel);
        await _projectService.SaveSceneAsync(project,scene);await _projectService.SaveSceneAsync(project,garden);await _projectService.SaveSceneAsync(project,tower);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var initial=SceneGraphDraft.Create("Диалог и маршрут",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        initial.AttachBranchConversation(scene,npc,new(key,prompt,first,second,"1",firstButton.Id,"2",secondButton.Id));
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var settings=new ChoicePortalSettings(key,garden.SceneId,tower.SceneId,blocked);
        var fixture=Draft(source.Document);
        foreach(var bad in new[]{settings with{ChoiceKey="bad key"},settings with{FirstScene=scene.SceneId},settings with{SecondScene=garden.SceneId},settings with{SecondScene=Guid.NewGuid()},settings with{BlockMessage=" "}})
        {
            try{fixture.AttachChoicePortal(portal,bad);throw new Exception("Invalid choice portal accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Invalid choice portal changed draft");
        }
        var preset=MechanicPreset.All.Single(p=>p.Id=="ChoicePortal");
        if(preset.Unavailable(scene,portal,false,false,true) is not null||preset.Unavailable(scene,player,false,false,true) is null||preset.Unavailable(scene,portal,false,false,false) is null)
            throw new Exception("Choice portal catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(portal.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Choice portal picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=15;
            var apply=Find<Button>("TriggerScriptApply");var a=Find<ComboBox>("TriggerChoicePortalFirst");var b=Find<ComboBox>("TriggerChoicePortalSecond");
            await Until(()=>a.IsEffectivelyVisible&&!Find<TextBox>("TriggerBranchState").IsEffectivelyVisible&&!apply.IsEnabled,"Choice portal implicit destination");
            Find<TextBox>("TriggerChoicePortalKey").Text=key;Find<TextBox>("TriggerChoicePortalBlocked").Text=blocked;
            a.SelectedItem=a.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==garden.SceneId);
            b.SelectedItem=b.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==garden.SceneId);await Until(()=>!apply.IsEnabled,"Choice portal accepted same scene");
            b.SelectedItem=b.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==tower.SceneId);
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerChoicePortalPreview").Text is {} preview&&preview.Contains(key)&&preview.Contains(garden.SceneId.ToString("D"))&&preview.Contains(tower.SceneId.ToString("D"))&&preview.Contains(blocked),"Choice portal preview incomplete");
            CaptureTestWindow(picker!,"choice-portal-preview");apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Choice portal picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Choice portal graph missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");if(!undo.IsEnabled)throw new Exception("Choice portal Undo missing");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Choice portal was not one Undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Choice portal redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Choice portal graph save failed");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Choice portal authored graph missing");
        if(source.Document.Connections.Any(e=>!authored.Document.Connections.Contains(e))||
            authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).Any(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt))
            throw new Exception("Choice portal mutated old graph or writes shared state");
        foreach(int value in new[]{int.MinValue,0,1,2,3,int.MaxValue})
        {
            var session=new GraphSessionState();session.TryWrite(key,value);var instance=authored.Compiled.Instantiate(session:session);instance.Start();
            var dispatch=instance.Enter(portal.Id);var transfers=dispatch.Commands.Where(c=>c.Kind==GraphGameCommandKind.ChangeScene).ToArray();
            if(value is 1 or 2?transfers.Length!=1||transfers[0].SceneId!=(value==1?garden.SceneId:tower.SceneId):transfers.Length!=0||dispatch.Message!=blocked)
                throw new Exception("Choice portal exact equality mismatch "+value);
            if(session.Read(key)!=value)throw new Exception("Choice portal changed decision");
        }
        foreach(int selected in new[]{1,2})
        {
            try
            {
                OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Choice portal F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
                void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
                void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<240&&!done()&&ReferenceEquals(_runtimeService,world);i++)Step(1);if(ReferenceEquals(_runtimeService,world))world.SetMovementKey(direction,false);if(!done())throw new Exception("Choice portal F5 route not reached");}
                Walk(3,()=>world.LogicStatus==blocked);if(_runtimeScene?.SceneId!=scene.SceneId||world.SessionState.Read(key)!=0)throw new Exception("Choice portal no-choice entry transitioned");
                Walk(1,()=>world.LogicStatus==prompt&&world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<=60);world.SetGraphKey(selected.ToString(),true);Step(1);world.SetGraphKey(selected.ToString(),false);Step(1);
                if(world.SessionState.Read(key)!=selected)throw new Exception("Choice portal F5 decision missing");
                Guid destination=selected==1?garden.SceneId:tower.SceneId;
                Walk(3,()=>_runtimeScene?.SceneId==destination);
                if(_runtimeService?.SessionState.Read(key)!=selected)throw new Exception("Choice portal F5 lost decision");
            }finally{StopRuntime();}
        }
        string runtime=Path.Combine(root.FullName,"ChoicePortalRuntime"),parent=Path.Combine(root.FullName,"ChoicePortalExport"),saves=Path.Combine(root.FullName,"ChoicePortalSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(PhysicalKey input,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=input});
        void Click(Guid button)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>Displays(caption+"0"),"Choice portal standalone initial state");
            // The swept entry message can be published at the exact collision boundary, where
            // an idle frame is correctly outside. Walk to the actual rendered guide center,
            // not merely the entry message, before releasing movement and selecting a branch.
            Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
            static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
            Move(PhysicalKey.D,true);
            await Until(()=>Displays(prompt)&&Marker(player.Id) is {} actor&&Marker(npc.Id) is {} guide&&Center(actor)>=Center(guide),
                "Choice portal standalone guide interior not reached");Move(PhysicalKey.D,false);
            Click(secondButton.Id);
            try{await Until(()=>Displays(caption+"2")&&Displays(second),"Choice portal standalone branch2 missing");}
            catch
            {
                CaptureTestWindow(game,"choice-portal-branch2-failure");
                string visible=string.Join(" | ",game.GetVisualDescendants().OfType<TextBlock>().Where(t=>t.IsEffectivelyVisible&&!string.IsNullOrEmpty(t.Text)).Select(t=>t.Text));
                throw new Exception("Choice portal standalone branch2 missing; visible: "+visible);
            }
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==2),"Choice portal standalone autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Displays(caption+"0"),"Choice portal standalone reopen fresh");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Choice portal auto load unavailable");load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays(caption+"2"),"Choice portal previous decision not restored");
            Move(PhysicalKey.D,true);await Until(()=>Displays(towerLabel)&&Displays(caption+"2"),"Choice portal wrong restored destination");Move(PhysicalKey.D,false);
            CaptureTestWindow(game,"choice-portal-restored-tower");
            Move(PhysicalKey.D,true);await Until(()=>!Displays(towerLabel)&&Displays(caption+"2"),"Choice portal return lost decision");Move(PhysicalKey.D,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(towerLabel)&&Displays(caption+"2"),"Choice portal repeated branch changed");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        var copied=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия выбора");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copied)??throw new Exception("Choice portal copy graph missing");
        var copyPortal=copied.Entities.Single(e=>e.Name==portal.Name);
        if(copyPortal.Id==portal.Id||!copiedGraph.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==copyPortal.Id)||
            !copiedGraph.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.ChangeScene).Select(n=>SceneGraphDraft.ReadId(n,"scene_id")).OfType<Guid>().ToHashSet().SetEquals([garden.SceneId,tower.SceneId]))
            throw new Exception("Choice portal copy lost local or destination identity");
    }

    /// <summary>Balance a real QuestLab delivery and exact objective HUD together with one graph Undo.</summary>
    private async Task VerifyLinkedQuestMissionHudEditAsync(DirectoryInfo root)
    {
        const string inventory="Quest.Samples",completed="Quest.Delivered",initialCaption="Соберите два кристалла.",readyCaption="Два образца готовы. Сдайте их маяку.",doneCaption="Задание сдано. К выходу!",success="Два образца приняты!";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Balance linked quest HUD",Path.GetFullPath("samples/2D-Demo"),questLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var hud=SceneHud.Read(scene);var button=hud.Buttons.Single();var goal=hud.Texts.Single(t=>t.Text==L("QuestLabInitial"));
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Linked quest graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),
            ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var fixture=Draft(scene,source.Document);var quest=fixture.QuestTurnInEdits(scene).Single();var linked=fixture.LinkedQuestMissionHuds(scene,quest).Single();
        var original=quest.Initial;var edit=new QuestTurnInEditValues(2,original.RewardAmount,success,new(linked.Entry,initialCaption,readyCaption,doneCaption));
        if(quest.StockKey!=inventory||quest.CompletionKey!=completed||quest.Required!=3||linked.Target!=goal.Id||linked.Initial.ProgressThreshold!=3||
            fixture.ApplyQuestTurnInEdit(scene,quest,original)||fixture.CanUndo)throw new Exception("Linked quest identity or no-op incorrect");
        foreach(var invalid in new[]{edit with{Hud=edit.Hud! with{Entry=Guid.NewGuid()}},edit with{Hud=edit.Hud! with{ProgressText=" "}},edit with{Required=0}})
        {
            try{fixture.ApplyQuestTurnInEdit(scene,quest,invalid);throw new Exception("Linked quest invalid HUD accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Linked invalid edit changed graph");
        }
        var wrong=Draft(scene,source.Document);wrong.SetProperties(linked.ReadyCondition,completed,null,2,sessionOperation:"ge");
        var wrongQuest=wrong.QuestTurnInEdits(scene).Single();
        if(wrong.LinkedQuestMissionHuds(scene,wrongQuest).Length!=0)throw new Exception("Linked quest accepted mismatched completion threshold");
        var writer=Draft(scene,source.Document);var write=writer.AddNode(GraphNodeTypes.SetHudText,400,3200);writer.SetProperties(write,"Чужая подпись",goal.Id,0);
        if(writer.LinkedQuestMissionHuds(scene,writer.QuestTurnInEdits(scene).Single()).Length!=0)throw new Exception("Linked quest accepted competing HUD writer");
        var secondText=goal with{Id=Guid.NewGuid(),Text="Другой HUD"};var extended=SceneHud.Write(scene,hud with{Texts=[..hud.Texts,secondText]});
        var two=Draft(extended,source.Document);
        two.InsertMissionHudRecipe(extended,new(completed,1,secondText.Id,"Другой сбор","Другая сдача","Другое завершение",inventory,3));
        var twoQuest=two.QuestTurnInEdits(extended).Single();var targets=two.LinkedQuestMissionHuds(extended,twoQuest);
        if(targets.Length!=2)throw new Exception("Linked quest exact multiple HUDs not offered");
        if(!two.ApplyQuestTurnInEdit(extended,twoQuest,edit with{Hud=edit.Hud! with{Entry=targets.Single(h=>h.Target==secondText.Id).Entry}})||
            two.MissionHudEdits(extended).Single(h=>h.Target==goal.Id).Initial!=linked.Initial||
            two.MissionHudEdits(extended).Single(h=>h.Target==secondText.Id).Initial.ProgressThreshold!=2)throw new Exception("Linked quest changed unselected HUD");

        string runtime=Path.Combine(root.FullName,"LinkedQuestRuntime"),oldParent=Path.Combine(root.FullName,"LinkedQuestOld"),newParent=Path.Combine(root.FullName,"LinkedQuestNew"),saves=Path.Combine(root.FullName,"LinkedQuestSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var store=new CheckpointSaveStore(saves,oldExport.ProjectId,1);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        string near=EditorLocalization.Format("ScriptQuestNearBoth","E");
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int count,int flag)=>Displays(L("QuestLabInventory")+count)&&Displays(L("QuestLabDelivered")+flag);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        Button GameAction(string resource)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>State(0,0)&&Displays(linked.Initial.InitialText),"Linked quest old standalone initial HUD");
            Move(true);await Until(()=>State(3,0)&&Displays(near)&&Displays(linked.Initial.ProgressText),"Linked quest old recipient unreachable");Move(false);
            Pause();game.UpdateLayout();var save=GameAction("GameSaveCheckpoint");
            await Until(()=>save.IsEffectivelyVisible&&save.IsEnabled,"Linked quest old manual save unavailable");save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>store.Exists(),"Linked quest old slot missing");
            var snapshot=store.Load();if(snapshot.Session.Single(v=>v.Key==inventory).Value!=3||snapshot.Session.Any(v=>v.Key==completed&&v.Value!=0))throw new Exception("Linked quest old slot incorrect");
        }finally{game.Close();}
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Linked source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Linked quest graph editor missing");
            var window=graph??throw new Exception("Linked quest graph null");var launch=Find<Button>(window,"GraphQuestTurnInEditButton");
            if(!launch.IsEffectivelyVisible)throw new Exception("Linked quest toolbar action missing");Click(Action(window,"GraphMoreTools"));
            async Task<QuestTurnInEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<QuestTurnInEditWindow>().Any(w=>w.IsVisible),"Linked quest modal missing");
                return window.OwnedWindows.OfType<QuestTurnInEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(QuestTurnInEditWindow dialog)
            {
                Find<TextBox>(dialog,"QuestEditRequired").Text="2";Find<TextBox>(dialog,"QuestEditSuccess").Text=success;
                var pick=Find<ComboBox>(dialog,"QuestEditHudChoice");pick.SelectedItem=pick.Items.Cast<object>().Single(o=>o.ToString()!.Contains(goal.Id.ToString("D")));
                Find<TextBox>(dialog,"QuestEditHudInitial").Text=initialCaption;Find<TextBox>(dialog,"QuestEditHudProgress").Text=readyCaption;Find<TextBox>(dialog,"QuestEditHudReady").Text=doneCaption;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"QuestEditApply");var pick=Find<ComboBox>(modal,"QuestEditHudChoice");
                if(apply.IsEnabled||pick.Items.Count!=2||pick.SelectedIndex!=0||Find<TextBox>(modal,"QuestEditHudInitial").IsEffectivelyVisible)throw new Exception("Linked quest must opt in exact HUD");
                Set(modal);await Until(()=>apply.IsEnabled&&Find<TextBox>(modal,"QuestEditHudProgress").IsEffectivelyVisible,"Linked quest valid settings unavailable");
                Find<TextBox>(modal,"QuestEditHudReady").Text=" ";await Until(()=>!apply.IsEnabled,"Linked quest accepted blank HUD caption");
                Click(Find<Button>(modal,"QuestEditReset"));await Until(()=>!apply.IsEnabled&&pick.SelectedIndex==0&&Find<TextBox>(modal,"QuestEditRequired").Text=="3","Linked quest reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Linked quest settings not restored");Click(Find<Button>(modal,"QuestEditCancel"));await Until(()=>!modal.IsVisible,"Linked quest cancel not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Linked quest cancel changed graph");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"QuestEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"QuestEditPreview").Text is {} preview&&preview.Contains(success)&&preview.Contains(readyCaption)&&preview.Contains(goal.Id.ToString("D"))&&preview.Contains(inventory)&&preview.Contains(completed),"Linked quest preview incomplete");
                CaptureTestWindow(modal,"quest-linked-hud-edit");Click(apply);await Until(()=>!modal.IsVisible,"Linked quest apply not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Linked quest Undo missing");var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Linked quest wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Linked quest not one Undo");
            modal=await Open();
            try
            {
                var pick=Find<ComboBox>(modal,"QuestEditHudChoice");pick.SelectedIndex=1;
                await Until(()=>Find<TextBox>(modal,"QuestEditHudProgress").Text==linked.Initial.ProgressText&&!Find<Button>(modal,"QuestEditApply").IsEnabled,"Linked quest HUD Undo incomplete");
                if(Find<TextBox>(modal,"QuestEditRequired").Text!="3")throw new Exception("Linked quest quantity Undo incorrect");
                Click(Find<Button>(modal,"QuestEditCancel"));await Until(()=>!modal.IsVisible,"Linked quest Undo modal not closed");
            }finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Linked quest redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Linked quest Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var afterDraft=Draft(scene,saved.Document);var afterQuest=afterDraft.QuestTurnInEdits(scene).Single();var afterHud=afterDraft.LinkedQuestMissionHuds(scene,afterQuest).Single();
        if(afterQuest.Initial.Required!=2||afterQuest.Initial.SuccessText!=success||afterHud.Initial!=edit.Hud!.Apply(linked,2)||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Linked quest saved settings/scene incorrect");
        var touched=new[]{quest.Enough,quest.Spend,quest.Missing,quest.Success,linked.ProgressCondition,linked.InitialCaption,linked.ProgressCaption,linked.ReadyCaption}.ToHashSet();
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>touched.Contains(n.Id)?source.Document.Nodes.Single(before=>before.Id==n.Id):n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Linked quest edit changed other graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Linked quest F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            string Goal()=>world.Hud.Texts.Single(t=>t.Id==goal.Id).Text;
            void Walk(Func<bool> done){world.SetMovementKey(3,true);for(int i=0;i<240&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(3,false);if(!done())throw new Exception("Linked quest F5 route not reached");}
            if(Goal()!=initialCaption)throw new Exception("Linked quest F5 initial caption");Walk(()=>world.SessionState.Read(inventory)==2);Step(15);
            if(Goal()!=readyCaption||world.SessionState.Read(completed)!=0)throw new Exception("Linked quest F5 readiness not synchronized");
            Walk(()=>world.LogicStatus==near);world.QueueHudClick(button.Id);Step(15);
            if(Goal()!=doneCaption||world.SessionState.Read(inventory)!=1||world.SessionState.Read(completed)!=1)throw new Exception("Linked quest F5 delivery mismatch");
            world.QueueHudClick(button.Id);Step(15);if(world.SessionState.Read(inventory)!=1)throw new Exception("Linked quest repeated spend");Walk(()=>world.GameWon);
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));var exported=await _projectService.OpenAsync(data);
        if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Linked quest export changed project ID");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>State(0,0)&&Displays(initialCaption),"Linked quest re-export fresh state");
            Pause();game.UpdateLayout();var load=GameAction("GameLoadCheckpoint");await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Linked quest prior slot load missing");
            Click(load);await Until(()=>State(3,0)&&Displays(readyCaption),"Linked quest prior saved stock not restored");
            Move(true);await Until(()=>Displays(near),"Linked quest restored recipient not reached");Move(false);
            var deliver=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id);
            Click(deliver);await Until(()=>State(1,1)&&Displays(doneCaption),"Linked quest standalone new spend or final HUD incorrect");
            Click(deliver);await Until(()=>State(1,1)&&Displays(doneCaption),"Linked quest standalone repeated spend");
            CaptureTestWindow(game,"quest-linked-hud-delivered-small");
        }finally{game.Close();}
    }

    /// <summary>Re-edit a persistent decision without modifying graph identities, its original HUD or already saved choice.</summary>
    private async Task VerifyExistingBranchConversationEditAsync(DirectoryInfo root)
    {
        const string key="Dialogue.Choice",caption="Путь: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Edit branch conversation");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var npc=Zone("Собеседник",60);var checkpoint=Zone("Точка",100,6);
        HudButton Choice(string title,double x)=>new(){Id=Guid.NewGuid(),Text=title,Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,Width=130,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var garden=Choice("Сад",154);var tower=Choice("Башня",12);
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=200,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,npc,checkpoint]}),
            new HudDocument{Version=1,Texts=[text],Buttons=[garden,tower]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),
            ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var initial=SceneGraphDraft.Create("Диалог",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var occupied=initial.AddNode(GraphNodeTypes.KeyDown,40,300);initial.SetProperties(occupied,"F",null,0);
        var unrelated=initial.AddNode(GraphNodeTypes.End,320,300);initial.Connect(occupied,"out",unrelated);
        initial.AttachBranchConversation(scene,npc,new(key,"1 — сад или 2 — башня?","Сад выбран.","Башня выбрана.","1",garden.Id,"2",tower.Id));
        await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Branch edit initial graph missing");
        var fixture=Draft(scene,source.Document);var shape=fixture.BranchConversationEdits(scene).Single();
        var original=shape.Initial;var edited=original with{Prompt="J — сад, K — башня?",First="Новый путь в сад.",Second="Новый путь к башне.",Outside="Сначала подойдите к собеседнику.",Unknown="Незнакомый сохранённый путь.",FirstKey="J",SecondKey="K"};
        if(shape.Trigger!=npc.Id||shape.StateKey!=key||shape.FirstButton!=garden.Id||shape.SecondButton!=tower.Id||original.FirstKey!="1"||original.SecondKey!="2"||
            shape.FreeKeys.Contains("F")||shape.FreeKeys.Contains("W")||fixture.ApplyBranchConversationEdit(scene,shape,original)||fixture.CanUndo||shape.Changes(edited).Length!=7)
            throw new Exception("Branch edit identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{SecondKey="J"},edited with{FirstKey="W"},edited with{FirstKey="F"},edited with{FirstKey=null},edited with{Second=" "}})
        {
            try{fixture.ApplyBranchConversationEdit(scene,shape,invalid);throw new Exception("Branch edit invalid settings accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Branch invalid settings changed graph");
        }
        var stale=Draft(scene,source.Document);var staleShape=stale.BranchConversationEdits(scene).Single();
        stale.SetProperties(staleShape.Prompt,"Новая правка",null,0);var retained=stale.Document;
        try{stale.ApplyBranchConversationEdit(scene,staleShape,edited);throw new Exception("Branch edit stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Branch stale edit changed draft");
        var competing=Draft(scene,source.Document);var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,400,3200);
        competing.SetProperties(writer,key,null,1,sessionOperation:"set");
        if(competing.BranchConversationEdits(scene).Length!=0)throw new Exception("Branch edit competing writer accepted");
        var external=Draft(scene,source.Document);var input=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(input,"G",null,0);
        external.Connect(input,"out",shape.First);
        if(external.BranchConversationEdits(scene).Length!=0)throw new Exception("Branch edit unrelated event jumps into response");
        var altered=Draft(scene,source.Document);var condition=altered.Document.Nodes.First(n=>shape.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.BranchSessionInt);
        altered.SetProperties(condition.Id,key,null,5,sessionOperation:"ge");
        if(altered.BranchConversationEdits(scene).Length!=0)throw new Exception("Branch edit altered condition accepted");
        var otherNpc=npc with{Id=Guid.NewGuid(),Name="Другой собеседник"};var extended=scene with{Entities=[..scene.Entities,otherNpc]};
        var two=Draft(extended,source.Document);two.AttachBranchConversation(extended,otherNpc,new("Dialogue.Other","Другой вопрос","Другой ответ 1","Другой ответ 2","E",null,"R",null));
        var both=two.BranchConversationEdits(extended);
        if(both.Length!=2||both.Single(s=>s.Trigger==npc.Id).Nodes.Overlaps(both.Single(s=>s.Trigger==otherNpc.Id).Nodes))throw new Exception("Branch edit crossed independent choices");
        var otherBefore=both.Single(s=>s.Trigger==otherNpc.Id).Initial;
        if(!two.ApplyBranchConversationEdit(extended,both.Single(s=>s.Trigger==npc.Id),edited)||
            two.BranchConversationEdits(extended).Single(s=>s.Trigger==otherNpc.Id).Initial!=otherBefore)throw new Exception("Branch edit changed other NPC");

        string runtime=Path.Combine(root.FullName,"BranchEditRuntime"),oldParent=Path.Combine(root.FullName,"BranchEditOld"),newParent=Path.Combine(root.FullName,"BranchEditNew"),saves=Path.Combine(root.FullName,"BranchEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Count(int n)=>Displays(caption+n);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey input,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=input});
        void ClickChoice(Guid button)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        async Task Approach(PhysicalKey direction,string message)
        {Move(direction,true);await Until(()=>Displays(message),"Branch edit standalone NPC unreachable");Move(direction,false);}
        try
        {
            SmallWindow();await Until(()=>Count(0),"Branch edit old standalone initial HUD");
            await Approach(PhysicalKey.D,original.Prompt);ClickChoice(tower.Id);await Until(()=>Count(2)&&Displays(original.Second),"Branch edit old second path");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==2),"Branch edit old autosave");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Branch edit source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Branch edit graph editor missing");
            var window=graph??throw new Exception("Branch edit graph null");
            var launch=Find<Button>(window,"GraphBranchConversationEditButton");if(!launch.IsEffectivelyVisible)throw new Exception("Branch edit toolbar action missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<BranchConversationEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<BranchConversationEditWindow>().Any(w=>w.IsVisible),"Branch edit modal missing");
                return window.OwnedWindows.OfType<BranchConversationEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(BranchConversationEditWindow dialog)
            {
                Find<TextBox>(dialog,"BranchEditPrompt").Text=edited.Prompt;Find<TextBox>(dialog,"BranchEditFirst").Text=edited.First;
                Find<TextBox>(dialog,"BranchEditSecond").Text=edited.Second;Find<TextBox>(dialog,"BranchEditOutside").Text=edited.Outside;Find<TextBox>(dialog,"BranchEditUnknown").Text=edited.Unknown;
                Find<ComboBox>(dialog,"BranchEditKey1").SelectedItem=edited.FirstKey;Find<ComboBox>(dialog,"BranchEditKey2").SelectedItem=edited.SecondKey;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"BranchEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"BranchEditIdentity").Text!.Contains(npc.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"BranchEditIdentity").Text!.Contains(key)||Find<ComboBox>(modal,"BranchEditKey1").Items.Cast<object>().Any(o=>o.ToString()=="F"))
                    throw new Exception("Branch edit modal identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Branch edit valid draft rejected");
                Find<ComboBox>(modal,"BranchEditKey2").SelectedItem=edited.FirstKey;await Until(()=>!apply.IsEnabled,"Branch edit accepted duplicate key");
                Find<ComboBox>(modal,"BranchEditKey2").SelectedItem=edited.SecondKey;
                Find<TextBox>(modal,"BranchEditSecond").Text=" ";await Until(()=>!apply.IsEnabled,"Branch edit accepted blank");
                Click(Find<Button>(modal,"BranchEditReset"));await Until(()=>!apply.IsEnabled&&Find<ComboBox>(modal,"BranchEditKey1").SelectedItem?.ToString()==original.FirstKey&&Find<TextBox>(modal,"BranchEditSecond").Text==original.Second,"Branch edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Branch edit valid values not restored");
                Click(Find<Button>(modal,"BranchEditCancel"));await Until(()=>!modal.IsVisible,"Branch edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Branch edit cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"BranchEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"BranchEditPreview").Text is {} preview&&preview.Contains(edited.First)&&preview.Contains(edited.Second)&&preview.Contains(garden.Id.ToString("D"))&&preview.Contains(tower.Id.ToString("D"))&&preview.Contains(edited.Prompt),"Branch edit preview incomplete");
                CaptureTestWindow(modal,"branch-conversation-edit");Click(apply);await Until(()=>!modal.IsVisible,"Branch edit apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Branch edit Undo missing");
            var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Branch edit wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Branch edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"BranchEditSecond").Text!=original.Second||Find<ComboBox>(modal,"BranchEditKey1").SelectedItem?.ToString()!=original.FirstKey)throw new Exception("Branch Undo incorrect");Click(Find<Button>(modal,"BranchEditCancel"));await Until(()=>!modal.IsVisible,"Branch undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Branch redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Branch edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(scene,saved.Document).BranchConversationEdits(scene).Single().Initial;
        if(after!=edited||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Branch edit saved values/scene incorrect");
        var patch=shape.Changes(edited).ToDictionary(change=>change.Id);
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[change.Property]=System.Text.Json.JsonSerializer.SerializeToElement(change.Before)}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Branch edit changed unrelated graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Branch edit F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(string input){world.SetGraphKey(input,true);Step(1);world.SetGraphKey(input,false);Step(1);}
            Press("J");if(world.LogicStatus!=edited.Outside||world.SessionState.Read(key)!=0)throw new Exception("Branch edit F5 outside");
            world.SetMovementKey(3,true);Step(60);world.SetMovementKey(3,false);
            if(world.LogicStatus!=edited.Prompt)throw new Exception("Branch edit F5 prompt");
            Press("1");if(world.SessionState.Read(key)!=0||world.LogicStatus!=edited.Prompt)throw new Exception("Branch edit old key remained active");
            Press("J");if(world.SessionState.Read(key)!=1||world.LogicStatus!=edited.First)throw new Exception("Branch edit new key not active");
            world.QueueHudClick(tower.Id);Step(1);if(world.SessionState.Read(key)!=1||world.LogicStatus!=edited.First)throw new Exception("Branch edit bound HUD changed decision");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Branch edit export changed project ID");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Count(0),"Branch edit re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Branch edit prior autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Count(2),"Branch edit prior decision not restored");
            await Approach(PhysicalKey.A,edited.Second);ClickChoice(garden.Id);await Until(()=>Count(2)&&Displays(edited.Second),"Branch edit retained decision not shown");
            CaptureTestWindow(game,"branch-conversation-edited-restored-small");
        }finally{game.Close();}
    }

    /// <summary>Author one exclusive branch with two distinct inputs, exercise both choices and reopen the saved decision.</summary>
    private async Task VerifyBranchConversationRecipeAsync(DirectoryInfo root)
    {
        const string key="Dialogue.Choice",occupied="Dialogue.Other",prompt="Куда направимся? 1 — сад, 2 — башня.",first="Путь в сад выбран.",second="Путь к башне выбран.",caption="Путь: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Разговор с выбором");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var npc=Zone("Собеседник",60);var checkpoint=Zone("Точка",100,6);
        HudButton Choice(string title,double x)=>new(){Id=Guid.NewGuid(),Text=title,Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,Width=130,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var garden=Choice("1 · Сад",154);var tower=Choice("2 · Башня",12);
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=200,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,npc,checkpoint]}),
            new HudDocument{Version=1,Texts=[text],Buttons=[garden,tower]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var initial=SceneGraphDraft.Create("Диалог",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=initial.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var writer=initial.AddNode(GraphNodeTypes.CommandSessionInt,600,300);initial.SetProperties(writer,occupied,null,1,sessionOperation:"set");
        initial.Connect(start,"out",writer);initial.Connect(writer,"out",continuation);
        var original=initial.Document;var settings=new BranchConversationSettings(key,prompt,first,second,"1",garden.Id,"2",tower.Id);
        foreach(var invalid in new[]{settings with{StateKey=occupied},settings with{FirstKey="2"},settings with{FirstButton=tower.Id},settings with{FirstKey=null,FirstButton=null},settings with{SecondText=" "},settings with{FirstKey="W"},settings with{SecondButton=Guid.NewGuid()},settings with{StateKey=CollectibleScriptSettings.FlagKey(npc.Id)}})
        {
            try{initial.AttachBranchConversation(scene,npc,invalid);throw new Exception("Invalid branch accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(initial.Document,original))throw new Exception("Invalid branch changed graph");
        }
        await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="BranchConversation");
        if(preset.Unavailable(scene,npc,false,false) is not null||preset.Unavailable(scene,player,false,false) is null||preset.Unavailable(scene,checkpoint,false,false) is null)
            throw new Exception("Branch conversation catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<200&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Branch conversation picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=14;
            var apply=Find<Button>("TriggerScriptApply");var resource=Find<TextBox>("TriggerBranchState");
            await Until(()=>resource.IsEffectivelyVisible&&!Find<TextBox>("TriggerStagesKey").IsEffectivelyVisible,"Branch conversation exposed unrelated settings");
            resource.Text=key;Find<TextBox>("TriggerBranchPrompt").Text=prompt;Find<TextBox>("TriggerBranchFirst").Text=first;Find<TextBox>("TriggerBranchSecond").Text=second;
            var inputs1=Find<ComboBox>("TriggerBranchKey1");var inputs2=Find<ComboBox>("TriggerBranchKey2");
            inputs1.SelectedItem=inputs1.Items.Cast<object>().Single(o=>o.ToString()=="1");
            inputs2.SelectedItem=inputs2.Items.Cast<object>().Single(o=>o.ToString()=="2");
            var buttons1=Find<ComboBox>("TriggerBranchButton1");var buttons2=Find<ComboBox>("TriggerBranchButton2");
            buttons1.SelectedItem=buttons1.Items.Cast<object>().Single(o=>o.ToString()!.Contains(garden.Id.ToString("D")));
            buttons2.SelectedItem=buttons2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(tower.Id.ToString("D")));
            await Until(()=>apply.IsEnabled,"Valid branch conversation unavailable");
            resource.Text=occupied;await Until(()=>!apply.IsEnabled,"Branch accepted existing writer");
            resource.Text=key;await Until(()=>apply.IsEnabled,"Branch key not restored");
            inputs2.SelectedItem=inputs2.Items.Cast<object>().Single(o=>o.ToString()=="1");await Until(()=>!apply.IsEnabled,"Branch accepted duplicate key");
            inputs2.SelectedItem=inputs2.Items.Cast<object>().Single(o=>o.ToString()=="2");
            buttons2.SelectedItem=buttons2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(garden.Id.ToString("D")));await Until(()=>!apply.IsEnabled,"Branch accepted duplicate HUD input");
            buttons2.SelectedItem=buttons2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(tower.Id.ToString("D")));
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerBranchPreview").Text is {} preview&&preview.Contains(key)&&preview.Contains(prompt)&&preview.Contains(first)&&preview.Contains(second)&&preview.Contains(garden.Id.ToString("D"))&&preview.Contains(tower.Id.ToString("D")),"Branch preview missing exact choices");
            CaptureTestWindow(picker!,"branch-conversation-preview");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Branch picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Branch graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Branch missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Branch not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Branch redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Branch graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Branch graph missing");
        if(authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Timer or GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)||
            !SceneSessionKeyCatalog.WrittenKeys(scene,authored.Document).SetEquals(new[]{key,occupied}))
            throw new Exception("Branch created unexpected timer, terminal or state");
        foreach(var selected in new[]{1,2})
        {
            var session=new GraphSessionState();var instance=authored.Compiled.Instantiate(session:session);instance.Start();
            Guid chosen=selected==1?garden.Id:tower.Id,other=selected==1?tower.Id:garden.Id;string line=selected==1?first:second;
            if(instance.ClickUi(chosen,GraphCompiler.MaxNodes).Message!=L("ScriptStagesOutside")||session.Read(key)!=0)throw new Exception("Branch outside input");
            if(instance.Enter(npc.Id).Message!=prompt||instance.ClickUi(chosen,GraphCompiler.MaxNodes).Message!=line||session.Read(key)!=selected)throw new Exception("Branch first choice");
            if(instance.ClickUi(other,GraphCompiler.MaxNodes).Message!=line||session.Read(key)!=selected)throw new Exception("Branch changed decision");
            instance.Exit(npc.Id);if(instance.Enter(npc.Id).Message!=line)throw new Exception("Branch reentry did not show result");
            session.TryWrite(key,int.MaxValue);
            if(instance.ClickUi(other,GraphCompiler.MaxNodes).Message!=L("ScriptBranchUnknown")||session.Read(key)!=int.MaxValue)throw new Exception("Branch changed unknown carried state");
        }
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Branch F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Press(string input){world.SetGraphKey(input,true);Step(1);world.SetGraphKey(input,false);Step(1);}
            void Expect(int value,string message){if(world.SessionState.Read(key)!=value||world.LogicStatus!=message||world.GameEnded)throw new Exception("Branch F5 mismatch "+value+"/"+world.SessionState.Read(key)+"/"+world.LogicStatus);}
            Press("1");Expect(0,L("ScriptStagesOutside"));Walk(3,60);Expect(0,prompt);
            world.SetGraphKey("1",true);Step(10);Expect(1,first);world.SetGraphKey("1",false);Step(1);
            world.QueueHudClick(tower.Id);Step(1);Expect(1,first);Walk(3,40);
            var saved=world.CaptureCheckpoint()??throw new Exception("Branch F5 checkpoint missing");
            if(saved.Zone!=checkpoint.Id||saved.SharedState?.Read(key)!=1)throw new Exception("Branch F5 checkpoint decision");
            Press("2");Expect(1,L("ScriptStagesOutside"));Walk(1,40);Expect(1,first);
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"BranchRuntimeFixture"),parent=Path.Combine(root.FullName,"BranchExport"),saves=Path.Combine(root.FullName,"BranchSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Count(int n)=>Displays(caption+n);
        void Move(PhysicalKey input,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=input});
        void Click(Guid button)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        async Task Approach(PhysicalKey direction,string message)
        {Move(direction,true);await Until(()=>Displays(message),"Branch standalone NPC unreachable");Move(direction,false);}
        try
        {
            SmallWindow();await Until(()=>Count(0),"Branch standalone initial HUD");Click(tower.Id);await Until(()=>Count(0)&&Displays(L("ScriptStagesOutside")),"Branch standalone outside input");
            await Approach(PhysicalKey.D,prompt);Click(tower.Id);await Until(()=>Count(2)&&Displays(second),"Branch standalone second path");
            Click(garden.Id);await Until(()=>Count(2)&&Displays(second),"Branch standalone decision changed");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==2),"Branch standalone save");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Count(0),"Branch standalone reopen fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Branch auto load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Count(2),"Branch decision not restored");
            Click(garden.Id);await Until(()=>Count(2)&&Displays(L("ScriptStagesOutside")),"Branch restored outside input");
            await Approach(PhysicalKey.A,second);Click(garden.Id);await Until(()=>Count(2)&&Displays(second),"Branch restored decision overwritten");
            CaptureTestWindow(game,"branch-conversation-restored-small");
        }finally{game.Close();}
    }

    /// <summary>Re-edit existing delivery/exchange costs and rewards, retaining both incomplete and completed old saves.</summary>
    private async Task VerifyExistingQuestTurnInEditAsync(DirectoryInfo root)
    {
        const string stock="EditQuest.Stock",flag="EditQuest.Done",reward="EditQuest.Reward",oldSuccess="Сдано раньше",newSuccess="Новая сдача принята",captionStock="Запас: ",captionFlag="Сдано: ",captionReward="Награда: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Edit quest delivery");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        ForgeSceneEntity Item(string name,double x)=>ForgeSceneSprite2D.Write(Zone(name,x),sprite);
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var early=Item("Первые образцы",25);var before=Zone("Точка до сдачи",55,6);
        var recipient=Zone("Получатель",90);var late=Item("Дополнительные образцы",130);var after=Zone("Точка после сдачи",170,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Сдать",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        HudText Text(string caption,string key,double y)=>new(){Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=y,Width=260,Height=30,FontSize=17,
            Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,early,before,recipient,late,after]}),
            new HudDocument{Version=1,Texts=[Text(captionStock,stock,8),Text(captionFlag,flag,42),Text(captionReward,reward,76)],Buttons=[button]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New(HashSet<Guid>? targets=null)=>SceneGraphDraft.Create("Сдача задания",ProjectService.GraphTriggers(scene),targets??ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var settings=new QuestTurnInSettings(stock,2,flag,oldSuccess,"E",button.Id,QuestTurnInAction.Stay,RewardKey:reward,RewardAmount:3);
        var initialDraft=New();initialDraft.AttachPersistentCollectible(early,new(stock,2,captionStock));initialDraft.AttachPersistentCollectible(late,new(stock,3,captionStock));
        initialDraft.AttachQuestTurnIn(scene,recipient,settings);
        await ProjectService.SaveSceneGraphAsync(project,scene,initialDraft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Quest edit initial graph missing");
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(source.Document);var shape=fixture.QuestTurnInEdits(scene).Single();
        var original=shape.Initial;var edited=new QuestTurnInEditValues(4,5,newSuccess);
        string missing=shape.MissingPrefix(4);
        if(shape.Trigger!=recipient.Id||shape.StockKey!=stock||shape.CompletionKey!=flag||shape.RewardKey!=reward||shape.Repeatable||
            shape.Key!="E"||shape.Button!=button.Id||shape.Action!=QuestTurnInAction.Stay||shape.OtherWrites!=2||
            original!=new QuestTurnInEditValues(2,3,oldSuccess)||fixture.ApplyQuestTurnInEdit(scene,shape,original)||fixture.CanUndo||shape.ChangedCount(edited)!=3)
            throw new Exception("Quest edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{Required=0},edited with{RewardAmount=0},edited with{RewardAmount=1_000_001},edited with{SuccessText=" "}})
        {
            try{fixture.ApplyQuestTurnInEdit(scene,shape,invalid);throw new Exception("Quest edit invalid settings accepted");}catch(InvalidOperationException){}
            if(fixture.CanUndo||!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Quest edit invalid mutated graph");
        }
        var stale=Draft(source.Document);var staleShape=stale.QuestTurnInEdits(scene).Single();
        stale.SetProperties(staleShape.Success,"Свежая правка",null,0);var retained=stale.Document;
        try{stale.ApplyQuestTurnInEdit(scene,staleShape,edited);throw new Exception("Quest edit stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Quest edit stale apply mutated draft");
        var altered=Draft(source.Document);altered.SetProperties(shape.Spend,stock,null,3,sessionOperation:"subtract");
        if(altered.QuestTurnInEdits(scene).Length!=0)throw new Exception("Quest edit mismatched cost accepted");
        Guid capacity=shape.Capacity??throw new Exception("Quest edit reward capacity missing");
        var badCapacity=Draft(source.Document);badCapacity.SetProperties(capacity,reward,null,int.MaxValue,sessionOperation:"le");
        if(badCapacity.QuestTurnInEdits(scene).Length!=0)throw new Exception("Quest edit altered capacity accepted");
        var competing=Draft(source.Document);var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,400,3200);
        competing.SetProperties(writer,flag,null,0,sessionOperation:"set");
        if(competing.QuestTurnInEdits(scene).Length!=0)throw new Exception("Quest edit second completion writer accepted");
        var external=Draft(source.Document);var eventNode=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(eventNode,"F",null,0);
        external.Connect(eventNode,"out",shape.Spend);
        if(external.QuestTurnInEdits(scene).Length!=0)throw new Exception("Quest edit unrelated entry into transaction accepted");
        var custom=Draft(source.Document);var missingNode=source.Document.Nodes.Single(n=>n.Id==shape.Missing);
        custom.SetProperties(missingNode.Id,"Произвольное сообщение",SceneGraphDraft.ReadId(missingNode,"variable_id"),0);
        if(custom.QuestTurnInEdits(scene).Length!=0)throw new Exception("Quest edit arbitrary numerical prefix accepted");

        // The same editor supports repeatable exchange, retaining atomic capacity/quota guards and authored English format.
        var exchange=New();exchange.AttachQuestTurnIn(scene,recipient,settings with{CompletionKey="",Repeatable=true});
        var trade=exchange.QuestTurnInEdits(scene).Single();
        var tradeMissing=exchange.Document.Nodes.Single(n=>n.Id==trade.Missing);
        string english=string.Format(System.Globalization.CultureInfo.InvariantCulture,EditorLocalization.DialogVariants("ScriptQuestMissing")[1],2);
        exchange.SetProperties(tradeMissing.Id,english,SceneGraphDraft.ReadId(tradeMissing,"variable_id"),0);
        trade=exchange.QuestTurnInEdits(scene).Single();
        if(!trade.Repeatable||trade.CompletionKey is not null||!exchange.ApplyQuestTurnInEdit(scene,trade,edited))throw new Exception("Quest edit exchange shape unavailable");
        trade=exchange.QuestTurnInEdits(scene).Single();
        if(trade.MissingPrefix(4)!=string.Format(System.Globalization.CultureInfo.InvariantCulture,EditorLocalization.DialogVariants("ScriptQuestMissing")[1],4))
            throw new Exception("Quest edit exchange language changed");
        var state=new GraphSessionState();state.TryWrite(stock,7);state.TryWrite(reward,int.MaxValue-4);
        var instance=exchange.Compile().Instantiate(session:state);instance.Start();instance.Enter(recipient.Id);
        if(instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=L("ScriptQuestRewardFull")||state.Read(stock)!=7||state.Read(reward)!=int.MaxValue-4)
            throw new Exception("Quest edit exchange overflow spent stock");
        state.TryWrite(reward,int.MaxValue-5);instance.ClickUi(button.Id,GraphCompiler.MaxNodes);
        if(state.Read(stock)!=3||state.Read(reward)!=int.MaxValue)throw new Exception("Quest edit exchange exact capacity failed");
        state.TryWrite(stock,8);state.TryWrite(reward,0);instance.ClickUi(button.Id,GraphCompiler.MaxNodes);instance.ClickUi(button.Id,GraphCompiler.MaxNodes);
        if(state.Read(stock)!=0||state.Read(reward)!=10||instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=trade.MissingPrefix(4)+"0")
            throw new Exception("Quest edit exchange repeated amounts incorrect");
        var quota=new GraphSessionState();quota.TryWrite(stock,4);for(int i=1;i<GraphSessionState.MaxKeys;i++)quota.TryWrite("Quota."+i,1);
        instance=exchange.Compile().Instantiate(session:quota);instance.Start();instance.Enter(recipient.Id);
        try{instance.ClickUi(button.Id,GraphCompiler.MaxNodes);throw new Exception("Quest edit exchange quota fault missing");}catch(GraphDiagnosticException){}
        if(quota.Read(stock)!=4||quota.Read(reward)!=0)throw new Exception("Quest edit exchange quota partial write");
        // Preserve actual transition outcome/target in a generated one-time delivery.
        Guid destination=Guid.NewGuid();var transition=New([destination]);
        transition.AttachQuestTurnIn(scene,recipient,settings with{Action=QuestTurnInAction.ChangeScene,Destination=destination});
        var transitionShape=transition.QuestTurnInEdits(scene).Single();
        if(transitionShape.Destination!=destination||!transition.ApplyQuestTurnInEdit(scene,transitionShape,edited))throw new Exception("Quest edit transition shape unavailable");
        var carried=new GraphSessionState();carried.TryWrite(stock,4);
        instance=transition.Compile().Instantiate(session:carried);instance.Start();instance.Enter(recipient.Id);
        var outcome=instance.ClickUi(button.Id,GraphCompiler.MaxNodes);
        if(!outcome.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==destination)||carried.Read(flag)!=1||carried.Read(reward)!=5)
            throw new Exception("Quest edit transition outcome changed");
        // Existing no-reward recipes remain editable independently of the upgraded rewarded beginner template.
        var labDraft=New();
        labDraft.AttachQuestTurnIn(scene,recipient,settings with{RewardKey=null,RewardAmount=0});
        var labShape=labDraft.QuestTurnInEdits(scene).Single();
        if(labShape.RewardKey is not null||labShape.Capacity.HasValue||!labDraft.ApplyQuestTurnInEdit(scene,labShape,labShape.Initial with{Required=3}))
            throw new Exception("Quest edit no-reward recipe unavailable");

        // Capture separate genuine old standalone checkpoints: unfinished stock and completed old reward.
        string runtime=Path.Combine(root.FullName,"QuestEditRuntime"),oldParent=Path.Combine(root.FullName,"QuestEditOld"),newParent=Path.Combine(root.FullName,"QuestEditNew");
        string pendingSaves=Path.Combine(root.FullName,"QuestEditPendingSaves"),completedSaves=Path.Combine(root.FullName,"QuestEditCompletedSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);
        var pending=CheckpointSaveStore.Autosave(pendingSaves,oldExport.ProjectId);var completed=CheckpointSaveStore.Autosave(completedSaves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,pendingSaves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Counts(int s,int f,int r)=>Displays(captionStock+s)&&Displays(captionFlag+f)&&Displays(captionReward+r);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void ClickDelivery()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        async Task Approach(PhysicalKey direction,string prompt)
        {Move(direction,true);await Until(()=>Displays(prompt),"Quest edit recipient unreachable");Move(direction,false);}
        try
        {
            SmallWindow();await Until(()=>Counts(0,0,0),"Quest edit old pending initial HUD");
            Move(PhysicalKey.D,true);await Until(()=>Counts(2,0,0)&&pending.Exists()&&pending.Load().ZoneId==before.Id,"Quest edit old pending autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(oldData,completedSaves);
        try
        {
            SmallWindow();await Until(()=>Counts(0,0,0),"Quest edit old completion initial HUD");
            await Approach(PhysicalKey.D,settings.NearPrompt);ClickDelivery();await Until(()=>Counts(0,1,3)&&Displays(oldSuccess),"Quest edit old successful delivery");
            Move(PhysicalKey.D,true);await Until(()=>Counts(3,1,3)&&completed.Exists()&&completed.Load().ZoneId==after.Id,"Quest edit old completed autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        var pendingSave=pending.Load();var completedSave=completed.Load();
        int SavedValue(IEnumerable<SavedSessionValue> values,string key)=>values.FirstOrDefault(v=>v.Key==key)?.Value??0;
        if(SavedValue(pendingSave.Session,stock)!=2||SavedValue(pendingSave.Session,flag)!=0||
            SavedValue(completedSave.Session,stock)!=3||SavedValue(completedSave.Session,flag)!=1||SavedValue(completedSave.Session,reward)!=3)
            throw new Exception("Quest edit old saves incorrect");

        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Quest edit graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Quest edit graph editor missing");
            var window=graph??throw new Exception("Quest edit graph null");
            var launch=Find<Button>(window,"GraphQuestTurnInEditButton");if(!launch.IsEffectivelyVisible)throw new Exception("Quest edit toolbar button missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<QuestTurnInEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<QuestTurnInEditWindow>().Any(w=>w.IsVisible),"Quest edit modal missing");
                return window.OwnedWindows.OfType<QuestTurnInEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(QuestTurnInEditWindow dialog)
            {
                Find<TextBox>(dialog,"QuestEditRequired").Text="4";Find<TextBox>(dialog,"QuestEditReward").Text="5";
                Find<TextBox>(dialog,"QuestEditSuccess").Text=newSuccess;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"QuestEditApply");string identity=Find<TextBlock>(modal,"QuestEditIdentity").Text??"";
                if(apply.IsEnabled||!identity.Contains(recipient.Id.ToString("D"))||!identity.Contains(stock)||!identity.Contains(flag)||!identity.Contains(reward)||
                    !identity.Contains(button.Id.ToString("D"))||!Find<TextBlock>(modal,"QuestEditOtherWriters").IsEffectivelyVisible)
                    throw new Exception("Quest edit identity/no-op/other writers incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Quest edit valid draft rejected");
                Find<TextBox>(modal,"QuestEditReward").Text="0";await Until(()=>!apply.IsEnabled,"Quest edit accepted removal of reward");
                Click(Find<Button>(modal,"QuestEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"QuestEditRequired").Text=="2","Quest edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Quest edit valid draft not restored");
                Click(Find<Button>(modal,"QuestEditCancel"));await Until(()=>!modal.IsVisible,"Quest edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Quest edit cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"QuestEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"QuestEditPreview").Text!.Contains(missing)&&
                    Find<TextBlock>(modal,"QuestEditPreview").Text!.Contains((int.MaxValue-5).ToString())&&Find<TextBlock>(modal,"QuestEditChanges").Text!.Contains("2 → 4")&&
                    Find<TextBlock>(modal,"QuestEditChanges").Text!.Contains("3 → 5"),"Quest edit preview capacity/old-new missing");
                CaptureTestWindow(modal,"quest-turn-in-edit-preview");
                Click(apply);await Until(()=>!modal.IsVisible,"Quest edit apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Quest edit missing Undo");
            var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Quest edit apply wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Quest edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"QuestEditRequired").Text!="2"||Find<TextBox>(modal,"QuestEditReward").Text!="3")throw new Exception("Quest edit Undo incorrect");Click(Find<Button>(modal,"QuestEditCancel"));await Until(()=>!modal.IsVisible,"Quest edit undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Quest edit redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Quest edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var afterShape=Draft(saved.Document).QuestTurnInEdits(scene).Single();
        if(afterShape.Initial!=edited||afterShape.StockKey!=stock||afterShape.CompletionKey!=flag||afterShape.RewardKey!=reward||afterShape.Repeatable||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Quest edit saved values/scene incorrect");
        var changed=new Dictionary<Guid,string>{{shape.Enough,"value"},{shape.Spend,"value"},{shape.Missing,"text"},{capacity,"value"},{shape.Award!.Value,"value"},{shape.Success,"text"}};
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>changed.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=source.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Quest edit changed unrelated graph data");

        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Quest edit F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,Func<bool> done,string error)
            {
                world.SetMovementKey(direction,true);for(int i=0;i<260&&!done()&&!world.GameEnded;i++)Step(1);
                world.SetMovementKey(direction,false);if(!done())throw new Exception(error);
            }
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void Expect(int s,int f,int r,string message)
            {if(world.SessionState.Read(stock)!=s||world.SessionState.Read(flag)!=f||world.SessionState.Read(reward)!=r||world.LogicStatus!=message)throw new Exception("Quest edit F5 mismatch "+s+"/"+f+"/"+r+" "+world.LogicStatus);}
            Walk(3,()=>world.LogicStatus==settings.NearPrompt,"Quest edit F5 recipient unreachable");Press();Expect(2,0,0,missing+"2");
            Walk(3,()=>world.SessionState.Read(stock)==5,"Quest edit F5 late sample unreachable");Press();Expect(5,0,0,L("ScriptQuestOutside"));
            Walk(1,()=>world.LogicStatus==settings.NearPrompt,"Quest edit F5 recipient return");
            world.SetGraphKey("E",true);Step(10);Expect(1,1,5,newSuccess);world.SetGraphKey("E",false);Step(1);
            world.QueueHudClick(button.Id);Step(1);Expect(1,1,5,L("ScriptQuestAlready"));
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Quest edit changed export project identity");
        async Task Load(CheckpointSaveStore autosave,int s,int f,int r)
        {
            SmallWindow();await Until(()=>Counts(0,0,0),"Quest edit re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled&&autosave.Exists(),"Quest edit previous autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Counts(s,f,r),"Quest edit previous saved values not restored");
        }
        game=RuntimePreviewWindow.OpenGame(data,pendingSaves);
        try
        {
            await Load(pending,2,0,0);await Approach(PhysicalKey.D,settings.NearPrompt);
            ClickDelivery();await Until(()=>Counts(2,0,0)&&Displays(missing+"2"),"Quest edit restored new requirement denial");
            Move(PhysicalKey.D,true);await Until(()=>Counts(5,0,0),"Quest edit restored late sample");Move(PhysicalKey.D,false);
            await Approach(PhysicalKey.A,settings.NearPrompt);ClickDelivery();
            await Until(()=>Counts(1,1,5)&&Displays(newSuccess),"Quest edit restored new reward/delivery");
            ClickDelivery();await Until(()=>Counts(1,1,5)&&Displays(L("ScriptQuestAlready")),"Quest edit duplicate restored reward");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,completedSaves);
        try
        {
            await Load(completed,3,1,3);await Approach(PhysicalKey.A,L("ScriptQuestAlready"));
            ClickDelivery();await Until(()=>Counts(3,1,3)&&Displays(L("ScriptQuestAlready")),"Quest edit previously completed save re-charged or rewarded");
        }finally{game.Close();}
    }

    /// <summary>Re-edit both composite thresholds and feedback; an older save keeps its counts and faces the new gate checks.</summary>
    private async Task VerifyExistingCompositeGateEditAsync(DirectoryInfo root)
    {
        const string firstKey="Gate.A",secondKey="Gate.B",oldHint="Соберите ресурсы",hintA="Не хватает первых образцов",hintB="Не хватает вторых образцов",successText="Оба новых условия выполнены",captionA="Первые: ",captionB="Вторые: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Edit composite goal");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        ForgeSceneEntity Item(string name,double x)=>ForgeSceneSprite2D.Write(Zone(name,x),sprite);
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var a1=Item("Первые",20);var b1=Item("Вторые",40);
        var checkpoint=Zone("Точка",60,6);var gate=Zone("Цель",85);var a2=Item("Первые дополнительно",120);var b2=Item("Вторые дополнительно",160);
        HudText Text(string caption,string key,double y)=>new(){Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=y,Width=260,Height=30,FontSize=17,
            Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,a1,b1,checkpoint,gate,a2,b2]}),
            new HudDocument{Version=1,Texts=[Text(captionA,firstKey,8),Text(captionB,secondKey,42)]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Составная цель",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var initialDraft=New();initialDraft.AttachPersistentCollectible(a1,new(firstKey,2,captionA));initialDraft.AttachPersistentCollectible(b1,new(secondKey,1,captionB));
        initialDraft.AttachPersistentCollectible(a2,new(firstKey,2,captionA));initialDraft.AttachPersistentCollectible(b2,new(secondKey,2,captionB));
        initialDraft.AttachCompositeGate(gate,new(firstKey,2,secondKey,1,oldHint,ObjectiveGateAction.Win));
        await ProjectService.SaveSceneGraphAsync(project,scene,initialDraft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Composite edit initial graph missing");
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(source.Document);var shape=fixture.CompositeGateEdits(scene).Single();
        var original=shape.Initial;var edited=new CompositeGateEditValues(4,3,hintA,hintB,successText);
        var firstFailure=shape.FirstFailure??throw new Exception("Composite edit AND first failure missing");
        string failA=firstFailure.Prefix(hintA,firstKey,4),failB=shape.SecondFailure.Prefix(hintB,secondKey,3);
        if(shape.Trigger!=gate.Id||shape.FirstKey!=firstKey||shape.SecondKey!=secondKey||!shape.RequireBoth||shape.Action!=ObjectiveGateAction.Win||
            original!=new CompositeGateEditValues(2,1,oldHint,oldHint,L("ScriptObjectiveReached"))||
            fixture.ApplyCompositeGateEdit(scene,shape,original)||fixture.CanUndo||shape.ChangedCount(edited)!=5)
            throw new Exception("Composite edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{FirstThreshold=0},edited with{SecondThreshold=1_000_001},edited with{FirstHint=null},edited with{SecondHint=" "}})
        {
            try{fixture.ApplyCompositeGateEdit(scene,shape,invalid);throw new Exception("Composite edit invalid settings accepted");}catch(InvalidOperationException){}
            if(fixture.CanUndo||!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Composite edit invalid changed graph");
        }
        var stale=Draft(source.Document);var staleShape=stale.CompositeGateEdits(scene).Single();
        stale.SetProperties(staleShape.Success,"Свежая правка",null,0);var retained=stale.Document;
        try{stale.ApplyCompositeGateEdit(scene,staleShape,edited);throw new Exception("Composite edit stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Composite edit stale apply mutated draft");
        var altered=Draft(source.Document);altered.SetProperties(shape.First,firstKey,null,2,sessionOperation:"eq");
        if(altered.CompositeGateEdits(scene).Length!=0)throw new Exception("Composite edit altered comparison accepted");
        var custom=Draft(source.Document);var failure=source.Document.Nodes.Single(n=>n.Id==firstFailure.MessageId);
        custom.SetProperties(failure.Id,"Произвольная подсказка",SceneGraphDraft.ReadId(failure,"variable_id"),0);
        if(custom.CompositeGateEdits(scene).Length!=0)throw new Exception("Composite edit arbitrary failure prefix accepted");
        var external=Draft(source.Document);var eventNode=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(eventNode,"F",null,0);
        external.Connect(eventNode,"out",shape.Second);
        if(external.CompositeGateEdits(scene).Length!=0)throw new Exception("Composite edit unrelated entry accepted");
        // OR has only one failure caption. Preserve its originally authored English suffix even in a Russian editor.
        var any=New();any.AttachCompositeGate(gate,new(firstKey,2,secondKey,1,"Old hint",ObjectiveGateAction.Win,RequireBoth:false));
        var anyShape=any.CompositeGateEdits(scene).Single();
        string english=string.Format(System.Globalization.CultureInfo.InvariantCulture,EditorLocalization.DialogVariants("ScriptCompositeAnyProgress")[1],"Old hint",secondKey,1);
        var anyFailure=any.Document.Nodes.Single(n=>n.Id==anyShape.SecondFailure.MessageId);
        any.SetProperties(anyFailure.Id,english,SceneGraphDraft.ReadId(anyFailure,"variable_id"),0);
        anyShape=any.CompositeGateEdits(scene).Single();
        var anyEdit=new CompositeGateEditValues(3,2,null,"New hint","Any reached");
        if(anyShape.RequireBoth||anyShape.Initial.FirstHint is not null||!any.ApplyCompositeGateEdit(scene,anyShape,anyEdit))
            throw new Exception("Composite edit OR shape/English caption unavailable");
        anyShape=any.CompositeGateEdits(scene).Single();
        string expectedAny=string.Format(System.Globalization.CultureInfo.InvariantCulture,EditorLocalization.DialogVariants("ScriptCompositeAnyProgress")[1],"New hint",secondKey,2);
        foreach(var (a,b,won) in new[]{(0,0,false),(3,0,true),(0,2,true),(3,2,true)})
        {
            var state=new GraphSessionState();state.TryWrite(firstKey,a);state.TryWrite(secondKey,b);
            var instance=any.Compile().Instantiate(session:state);instance.Start();var result=instance.Enter(gate.Id);
            if(result.Commands.Any(c=>c.Kind==GraphGameCommandKind.Win)!=won||result.Message!=(won?"Any reached":expectedAny+b)||
                state.Read(firstKey)!=a||state.Read(secondKey)!=b)throw new Exception("Composite edit OR truth/feedback mismatch");
        }
        // The real Recovery Station includes a terminal HUD caption; recognize it without rewriting that caption.
        var recovery=await _projectService.CreateFromTemplateAsync(root.FullName,"Edit recovery check",Path.GetFullPath("samples/2D-Demo"),recoveryStation:true);
        var recoveryScene=await _projectService.LoadMainSceneAsync(recovery);
        var recoverySource=await ProjectService.ReadSceneGraphSourceAsync(recovery,recoveryScene)??throw new Exception("Composite edit Recovery graph missing");
        var recoveryDraft=new SceneGraphDraft(recoverySource.Document,ProjectService.GraphTriggers(recoveryScene),sceneEntities:ProjectService.GraphEntities(recoveryScene),
            sceneButtons:ProjectService.GraphButtons(recoveryScene),hudElements:ProjectService.GraphHudElements(recoveryScene),hudTexts:ProjectService.GraphHudTexts(recoveryScene));
        var recoveryShape=recoveryDraft.CompositeGateEdits(recoveryScene).Single();
        var victory=recoverySource.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&SceneGraphDraft.ReadValue(n,"text")==L("RecoveryVictory"));
        if(!recoveryDraft.ApplyCompositeGateEdit(recoveryScene,recoveryShape,recoveryShape.Initial with{FirstThreshold=6})||
            !ReferenceEquals(recoveryDraft.Document.Nodes.Single(n=>n.Id==victory.Id),victory))
            throw new Exception("Composite edit Recovery terminal caption changed");

        // Capture a genuine old standalone checkpoint with values that met the previous goal.
        string runtime=Path.Combine(root.FullName,"CompositeEditRuntime"),oldParent=Path.Combine(root.FullName,"CompositeEditOld"),newParent=Path.Combine(root.FullName,"CompositeEditNew"),saves=Path.Combine(root.FullName,"CompositeEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Counts(int a,int b)=>Displays(captionA+a)&&Displays(captionB+b);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>Counts(0,0),"Composite edit old standalone initial HUD");
            Move(PhysicalKey.D,true);await Until(()=>Counts(2,1)&&auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Composite edit old checkpoint missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        var oldSave=auto.Load();if(oldSave.Session.Single(v=>v.Key==firstKey).Value!=2||oldSave.Session.Single(v=>v.Key==secondKey).Value!=1)
            throw new Exception("Composite edit old save counts");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Composite edit graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Composite edit graph editor missing");
            var window=graph??throw new Exception("Composite edit graph null");
            var launch=Find<Button>(window,"GraphCompositeGateEditButton");if(!launch.IsEffectivelyVisible)throw new Exception("Composite edit toolbar button missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<CompositeGateEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<CompositeGateEditWindow>().Any(w=>w.IsVisible),"Composite edit modal missing");
                return window.OwnedWindows.OfType<CompositeGateEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(CompositeGateEditWindow dialog)
            {
                Find<TextBox>(dialog,"CompositeEditFirst").Text="4";Find<TextBox>(dialog,"CompositeEditSecond").Text="3";
                Find<TextBox>(dialog,"CompositeEditFirstHint").Text=hintA;Find<TextBox>(dialog,"CompositeEditSecondHint").Text=hintB;Find<TextBox>(dialog,"CompositeEditSuccess").Text=successText;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"CompositeEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"CompositeEditIdentity").Text!.Contains(gate.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"CompositeEditIdentity").Text!.Contains(L("ScriptCompositeAll")))throw new Exception("Composite edit identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Composite edit valid draft rejected");
                Find<TextBox>(modal,"CompositeEditSecond").Text="0";await Until(()=>!apply.IsEnabled,"Composite edit accepted zero threshold");
                Click(Find<Button>(modal,"CompositeEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"CompositeEditFirst").Text=="2","Composite edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Composite edit valid draft not restored");
                Click(Find<Button>(modal,"CompositeEditCancel"));await Until(()=>!modal.IsVisible,"Composite edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Composite edit cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"CompositeEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"CompositeEditPreview").Text!.Contains(failA)&&
                    Find<TextBlock>(modal,"CompositeEditPreview").Text!.Contains(failB)&&Find<TextBlock>(modal,"CompositeEditChanges").Text!.Contains("2 → 4"),"Composite edit preview exact failure/threshold missing");
                CaptureTestWindow(modal,"composite-gate-edit-preview");
                Click(apply);await Until(()=>!modal.IsVisible,"Composite edit apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Composite edit missing Undo");
            var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Composite edit apply wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Composite edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"CompositeEditFirst").Text!="2"||Find<TextBox>(modal,"CompositeEditSecond").Text!="1")throw new Exception("Composite edit Undo incorrect");Click(Find<Button>(modal,"CompositeEditCancel"));await Until(()=>!modal.IsVisible,"Composite edit undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Composite edit redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Composite edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(saved.Document).CompositeGateEdits(scene).Single();
        if(after.Initial!=edited||after.FirstKey!=firstKey||after.SecondKey!=secondKey||!after.RequireBoth||after.Action!=ObjectiveGateAction.Win||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Composite edit saved values/scene incorrect");
        var changed=new Dictionary<Guid,string>{{shape.First,"value"},{shape.Second,"value"},{firstFailure.MessageId,"text"},{shape.SecondFailure.MessageId,"text"},{shape.Success,"text"}};
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>changed.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=source.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Composite edit changed unrelated graph data");

        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Composite edit F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,Func<bool> done,string error)
            {
                world.SetMovementKey(direction,true);for(int i=0;i<260&&!done()&&!world.GameEnded;i++)Step(1);
                world.SetMovementKey(direction,false);if(!done())throw new Exception(error);
            }
            Walk(3,()=>world.LogicStatus==failA+"2","Composite edit F5 revised first denial");
            var captured=world.CaptureCheckpoint()??throw new Exception("Composite edit F5 checkpoint missing");
            if(captured.SharedState?.Read(firstKey)!=2||captured.SharedState.Read(secondKey)!=1||world.GameEnded)throw new Exception("Composite edit F5 checkpoint/first denial");
            Walk(3,()=>world.SessionState.Read(firstKey)==4,"Composite edit F5 first late sample");
            Walk(1,()=>world.LogicStatus==failB+"1","Composite edit F5 revised second denial");
            Walk(3,()=>world.SessionState.Read(secondKey)==3,"Composite edit F5 second late sample");
            Walk(1,()=>world.GameWon,"Composite edit F5 revised success");
            if(world.GameLost||world.LogicStatus!=successText||world.SessionState.Read(firstKey)!=4||world.SessionState.Read(secondKey)!=3)
                throw new Exception("Composite edit F5 victory/stock incorrect");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Composite edit changed export project identity");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Counts(0,0),"Composite edit re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Composite edit prior autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Counts(2,1),"Composite edit prior saved counts not restored");
            Move(PhysicalKey.D,true);await Until(()=>Displays(failA+"2"),"Composite edit restored first denial");Move(PhysicalKey.D,false);
            Move(PhysicalKey.D,true);await Until(()=>Counts(4,1),"Composite edit restored first late sample");Move(PhysicalKey.D,false);
            Move(PhysicalKey.A,true);await Until(()=>Displays(failB+"1"),"Composite edit restored second denial");Move(PhysicalKey.A,false);
            Move(PhysicalKey.D,true);await Until(()=>Counts(4,3),"Composite edit restored second late sample");Move(PhysicalKey.D,false);
            Move(PhysicalKey.A,true);await Until(()=>Displays(successText)&&Counts(4,3),"Composite edit restored success");Move(PhysicalKey.A,false);
        }finally{game.Close();}
    }

    /// <summary>Re-edit an existing progress zone atomically; retain and resume a real pre-edit checkpoint.</summary>
    private async Task VerifyExistingProgressZoneEditAsync(DirectoryInfo root)
    {
        const string key="Zone.Progress",oldEnter="Начните накопление",oldComplete="Старый предел",newEnter="Продолжите накопление",newAlready="Новый предел уже готов",newComplete="Новый предел достигнут",caption="Прогресс: ";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Edit accumulation zone");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,double width,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(width,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var zone=Zone("Накопление",60,48);var checkpoint=Zone("Точка внутри зоны",65,12,6);
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,zone,checkpoint]}),
            new HudDocument{Version=1,Texts=[text]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var initialDraft=SceneGraphDraft.Create("Накопление",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        initialDraft.AttachProgressZone(scene,zone,new(key,5,2,120,oldEnter,oldComplete));
        await ProjectService.SaveSceneGraphAsync(project,scene,initialDraft.Document,null);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Progress edit initial graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),
            ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var fixture=Draft(scene,source.Document);var shape=fixture.ProgressZoneEdits(scene).Single();
        var original=shape.Initial;var edited=new ProgressZoneEditValues(7,3,30,newEnter,newAlready,newComplete);
        if(shape.Trigger!=zone.Id||shape.CounterKey!=key||shape.OtherWrites!=0||original!=new ProgressZoneEditValues(5,2,120,oldEnter,oldComplete,oldComplete)||
            fixture.ApplyProgressZoneEdit(scene,shape,original)||fixture.CanUndo||shape.ChangedCount(edited)!=6)
            throw new Exception("Progress edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{Target=0},edited with{Gain=8},edited with{IntervalTicks=5},edited with{AlreadyText=" "}})
        {
            try{fixture.ApplyProgressZoneEdit(scene,shape,invalid);throw new Exception("Progress edit invalid settings accepted");}catch(InvalidOperationException){}
            if(fixture.CanUndo||!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Progress edit invalid changed graph");
        }
        var stale=Draft(scene,source.Document);var staleShape=stale.ProgressZoneEdits(scene).Single();
        stale.SetProperties(staleShape.EnterMessage,"Свежая правка",null,0);var retained=stale.Document;
        try{stale.ApplyProgressZoneEdit(scene,staleShape,edited);throw new Exception("Progress edit stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Progress edit stale apply mutated draft");
        var altered=Draft(scene,source.Document);altered.SetProperties(shape.Safe,key,null,2,sessionOperation:"le");
        if(altered.ProgressZoneEdits(scene).Length!=0)throw new Exception("Progress edit altered safe-add guard accepted");
        var external=Draft(scene,source.Document);var eventNode=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(eventNode,"F",null,0);
        external.Connect(eventNode,"out",shape.Add);
        if(external.ProgressZoneEdits(scene).Length!=0)throw new Exception("Progress edit unrelated event jumps into writer");
        // Multiple zones can intentionally contribute to the same shared key. Edit only the selected zone.
        var secondZone=Zone("Другая зона",160,48);var extended=scene with{Entities=[..scene.Entities,secondZone]};
        var two=Draft(extended,source.Document);two.AttachProgressZone(extended,secondZone,new(key,9,1,60,"Другой вход","Другой предел"));
        var both=two.ProgressZoneEdits(extended);
        if(both.Length!=2||both.Any(s=>s.OtherWrites!=2)||both[0].Nodes.Overlaps(both[1].Nodes))throw new Exception("Progress edit shared zones crossed identities");
        var otherBefore=both.Single(s=>s.Trigger==secondZone.Id).Initial;
        if(!two.ApplyProgressZoneEdit(extended,both.Single(s=>s.Trigger==zone.Id),edited)||
            two.ProgressZoneEdits(extended).Single(s=>s.Trigger==secondZone.Id).Initial!=otherBefore)
            throw new Exception("Progress edit changed another zone");

        // Exact compiled arithmetic after editing all linked values, including non-divisible cap and extreme carried values.
        var direct=Draft(scene,source.Document);
        if(!direct.ApplyProgressZoneEdit(scene,direct.ProgressZoneEdits(scene).Single(),edited))throw new Exception("Progress edit direct apply failed");
        var session=new GraphSessionState();session.TryWrite(key,2);var instance=direct.Compile().Instantiate(session:session);instance.Start();instance.Enter(zone.Id);
        void Tick(int ticks){for(int i=0;i<ticks;i++)foreach(var due in instance.AdvanceTimerTick())instance.FireTimer(due,GraphCompiler.MaxNodes);}
        Tick(29);if(session.Read(key)!=2)throw new Exception("Progress edit interval changed early");
        Tick(1);if(session.Read(key)!=5)throw new Exception("Progress edit gain mismatch");
        Tick(30);if(session.Read(key)!=7)throw new Exception("Progress edit cap clamp mismatch");
        session.TryWrite(key,int.MaxValue);Tick(60);if(session.Read(key)!=int.MaxValue)throw new Exception("Progress edit reduced high progress");
        session.TryWrite(key,int.MinValue);Tick(30);if(session.Read(key)!=int.MinValue+3)throw new Exception("Progress edit negative/overflow safety");
        var lower=edited with{Target=3,Gain=2};
        direct.ApplyProgressZoneEdit(scene,direct.ProgressZoneEdits(scene).Single(),lower);
        session.TryWrite(key,7);instance=direct.Compile().Instantiate(session:session);instance.Start();instance.Enter(zone.Id);Tick(60);
        if(session.Read(key)!=7)throw new Exception("Progress edit lowered carried progress");

        // Author a real save in the old exported game before changing the recipe.
        string runtime=Path.Combine(root.FullName,"ProgressEditRuntime"),oldParent=Path.Combine(root.FullName,"ProgressEditOld"),newParent=Path.Combine(root.FullName,"ProgressEditNew"),saves=Path.Combine(root.FullName,"ProgressEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Count(int n)=>Displays(caption+n);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<240&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>Count(0),"Progress edit old standalone initial HUD");
            Move(PhysicalKey.D,true);await Until(()=>Displays(oldEnter),"Progress edit old zone unreachable");Move(PhysicalKey.D,false);
            await Until(()=>Count(2),"Progress edit old first gain");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Progress edit previous autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        int oldProgress=auto.Load().Session.Single(v=>v.Key==key).Value;
        if(oldProgress!=2)throw new Exception("Progress edit old save did not preserve partial amount");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Progress edit graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Progress edit graph editor missing");
            var window=graph??throw new Exception("Progress edit graph null");
            var launch=Find<Button>(window,"GraphProgressZoneEditButton");if(!launch.IsEffectivelyVisible)throw new Exception("Progress edit toolbar button missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<ProgressZoneEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<ProgressZoneEditWindow>().Any(w=>w.IsVisible),"Progress edit modal missing");
                return window.OwnedWindows.OfType<ProgressZoneEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(ProgressZoneEditWindow dialog)
            {
                Find<TextBox>(dialog,"ProgressEditTarget").Text="7";Find<TextBox>(dialog,"ProgressEditGain").Text="3";Find<TextBox>(dialog,"ProgressEditInterval").Text="30";
                Find<TextBox>(dialog,"ProgressEditEnter").Text=newEnter;Find<TextBox>(dialog,"ProgressEditAlready").Text=newAlready;Find<TextBox>(dialog,"ProgressEditComplete").Text=newComplete;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"ProgressEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"ProgressEditIdentity").Text!.Contains(zone.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"ProgressEditIdentity").Text!.Contains(key))throw new Exception("Progress edit identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Progress edit valid draft rejected");
                Find<TextBox>(modal,"ProgressEditGain").Text="8";await Until(()=>!apply.IsEnabled,"Progress edit accepted gain above cap");
                Click(Find<Button>(modal,"ProgressEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"ProgressEditTarget").Text=="5","Progress edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Progress edit valid draft not restored");
                Click(Find<Button>(modal,"ProgressEditCancel"));await Until(()=>!modal.IsVisible,"Progress edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Progress edit cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"ProgressEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"ProgressEditPreview").Text!.Contains("≤ 4")&&
                    Find<TextBlock>(modal,"ProgressEditChanges").Text!.Contains("5 → 7")&&Find<TextBlock>(modal,"ProgressEditPreview").Text!.Contains(newAlready),"Progress edit preview safe-add/old-new missing");
                CaptureTestWindow(modal,"progress-zone-edit-preview");
                Click(apply);await Until(()=>!modal.IsVisible,"Progress edit apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Progress edit missing Undo");
            var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Progress edit apply wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Progress edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"ProgressEditTarget").Text!="5"||Find<TextBox>(modal,"ProgressEditGain").Text!="2")throw new Exception("Progress edit Undo incorrect");Click(Find<Button>(modal,"ProgressEditCancel"));await Until(()=>!modal.IsVisible,"Progress edit undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Progress edit redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Progress edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(scene,saved.Document).ProgressZoneEdits(scene).Single();
        if(after.Initial!=edited||after.CounterKey!=key||after.Timer!=shape.Timer||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Progress edit saved values/scene incorrect");
        var changed=new Dictionary<Guid,string>{{shape.Already,"value"},{shape.Full,"value"},{shape.Safe,"value"},{shape.Add,"value"},{shape.Cap,"value"},{shape.Completed,"value"},
            {shape.Timer,"interval_ticks"},{shape.EnterMessage,"text"},{shape.AlreadyMessage,"text"},{shape.CompleteMessage,"text"}};
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>changed.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=source.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Progress edit changed unrelated graph data");

        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Progress edit F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            Step(60);if(world.SessionState.Read(key)!=0)throw new Exception("Progress edit F5 outside accumulation");
            world.SetMovementKey(3,true);for(int i=0;i<80&&world.LogicStatus!=newEnter;i++)Step(1);world.SetMovementKey(3,false);
            if(world.LogicStatus!=newEnter)throw new Exception("Progress edit F5 revised enter message");
            for(int i=0;i<31&&world.SessionState.Read(key)==0;i++)Step(1);
            if(world.SessionState.Read(key)!=3)throw new Exception("Progress edit F5 first revised gain");
            Step(30);if(world.SessionState.Read(key)!=6)throw new Exception("Progress edit F5 revised rate");
            Step(30);if(world.SessionState.Read(key)!=7||world.LogicStatus!=newComplete)throw new Exception("Progress edit F5 exact cap/message");
            Walk(3,70);Step(60);if(world.SessionState.Read(key)!=7)throw new Exception("Progress edit F5 outside drift");
            Walk(1,70);if(world.SessionState.Read(key)!=7||world.LogicStatus!=newAlready)throw new Exception("Progress edit F5 revised already-complete message");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Progress edit changed export project identity");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Count(0),"Progress edit re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Progress edit prior autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Count(oldProgress),"Progress edit prior partial progress not restored");
            await Until(()=>Count(5),"Progress edit restored revised gain missing");await Until(()=>Count(7)&&Displays(newComplete),"Progress edit restored revised cap missing");
            await Task.Delay(650);if(!Count(7))throw new Exception("Progress edit restored cap repeated");
        }finally{game.Close();}
    }

    /// <summary>Re-edit an existing timer without replacing its graph or increasing a checkpoint's saved remaining seconds.</summary>
    private async Task VerifyExistingTimedActivationEditAsync(DirectoryInfo root)
    {
        const string key="Relay.Seconds",newStart="Новый запуск: девять секунд!",newEnd="Новый таймер истёк.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Edit timed relay",Path.GetFullPath("samples/2D-Demo"),timedRelay:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var console=scene.Entities.Single(e=>e.Name==L("RelayConsole"));var save=scene.Entities.Single(e=>e.Name==L("RelayCheckpoint"));
        var button=SceneHud.Read(scene).Buttons.Single();
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Timed edit initial graph missing");
        SceneGraphDraft Draft(GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(source.Document);var shape=fixture.TimedActivationEdits(scene).Single();
        var initial=shape.Initial;var edited=new TimedActivationEditValues(9,newStart,newEnd);
        var settings=new TimedActivationSettings(key,6,initial.StartText,initial.EndText,"E",button.Id);
        if(shape.Trigger!=console.Id||shape.RemainingKey!=key||shape.Key!="E"||shape.Button!=button.Id||initial.Seconds!=6||
            fixture.ApplyTimedActivationEdit(scene,shape,initial)||fixture.CanUndo||shape.ChangedCount(edited)!=3)
            throw new Exception("Timed edit initial identity or no-op incorrect");
        foreach(var invalid in new[]{edited with{Seconds=0},edited with{Seconds=301},edited with{StartText=" "}})
        {
            try{fixture.ApplyTimedActivationEdit(scene,shape,invalid);throw new Exception("Timed edit invalid settings accepted");}catch(InvalidOperationException){}
            if(fixture.CanUndo||!ReferenceEquals(fixture.Document,source.Document))throw new Exception("Timed edit invalid changed graph");
        }
        var stale=Draft(source.Document);var staleShape=stale.TimedActivationEdits(scene).Single();
        stale.SetProperties(staleShape.StartMessage,"Свежая правка",null,0);var retained=stale.Document;
        try{stale.ApplyTimedActivationEdit(scene,staleShape,edited);throw new Exception("Timed edit stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Timed edit stale apply mutated draft");
        var altered=Draft(source.Document);altered.SetProperties(shape.Timer,"",null,2,repeat:true);
        if(altered.TimedActivationEdits(scene).Length!=0)throw new Exception("Timed edit altered timer accepted");
        var competing=Draft(source.Document);var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,400,3200);
        competing.SetProperties(writer,key,null,1,sessionOperation:"set");
        if(competing.TimedActivationEdits(scene).Length!=0)throw new Exception("Timed edit competing writer accepted");
        var external=Draft(source.Document);var eventNode=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(eventNode,"F",null,0);
        external.Connect(eventNode,"out",shape.StartMessage);
        if(external.TimedActivationEdits(scene).Length!=0)throw new Exception("Timed edit unrelated event jumps into timer");

        // Capture a genuine active countdown in the prior standalone export before editing.
        string runtime=Path.Combine(root.FullName,"TimedEditRuntime"),oldParent=Path.Combine(root.FullName,"TimedEditOld"),newParent=Path.Combine(root.FullName,"TimedEditNew"),saves=Path.Combine(root.FullName,"TimedEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool TimeIs(int seconds)=>Displays(L("RelayCount")+seconds);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void ClickStart()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>TimeIs(0),"Timed edit old standalone initial HUD");
            Move(PhysicalKey.D,true);await Until(()=>Displays(settings.NearPrompt),"Timed edit old console unreachable");Move(PhysicalKey.D,false);
            ClickStart();await Until(()=>TimeIs(6)&&Displays(initial.StartText),"Timed edit old start");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==save.Id,"Timed edit previous autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        int savedSeconds=auto.Load().Session.Single(v=>v.Key==key).Value;
        if(savedSeconds is <4 or >6)throw new Exception("Timed edit old save remaining time");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Timed edit graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Timed edit graph editor missing");
            var window=graph??throw new Exception("Timed edit graph null");
            var launch=Find<Button>(window,"GraphTimedActivationEditButton");if(!launch.IsEffectivelyVisible)throw new Exception("Timed edit toolbar button missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<TimedActivationEditWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<TimedActivationEditWindow>().Any(w=>w.IsVisible),"Timed edit modal missing");
                return window.OwnedWindows.OfType<TimedActivationEditWindow>().Single(w=>w.IsVisible);
            }
            void Set(TimedActivationEditWindow dialog)
            {
                Find<TextBox>(dialog,"TimedEditSeconds").Text="9";Find<TextBox>(dialog,"TimedEditStart").Text=newStart;Find<TextBox>(dialog,"TimedEditEnd").Text=newEnd;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"TimedEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"TimedEditIdentity").Text!.Contains(console.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"TimedEditIdentity").Text!.Contains(key)||!Find<TextBlock>(modal,"TimedEditIdentity").Text!.Contains(button.Id.ToString("D")))
                    throw new Exception("Timed edit identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Timed edit valid draft rejected");
                Find<TextBox>(modal,"TimedEditSeconds").Text="301";await Until(()=>!apply.IsEnabled,"Timed edit accepted excessive duration");
                Click(Find<Button>(modal,"TimedEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"TimedEditSeconds").Text=="6","Timed edit reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Timed edit valid draft not restored");
                Click(Find<Button>(modal,"TimedEditCancel"));await Until(()=>!modal.IsVisible,"Timed edit cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Timed edit cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"TimedEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"TimedEditPreview").Text!.Contains(newStart)&&
                    Find<TextBlock>(modal,"TimedEditChanges").Text!.Contains("6 → 9")&&Find<TextBlock>(modal,"TimedEditChanges").Text!.Contains(newEnd),"Timed edit preview old/new missing");
                CaptureTestWindow(modal,"timed-activation-edit-preview");
                Click(apply);await Until(()=>!modal.IsVisible,"Timed edit apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Timed edit missing Undo");
            var afterApply=await SavedSource();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Timed edit apply wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Timed edit not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"TimedEditSeconds").Text!="6")throw new Exception("Timed edit Undo incorrect");Click(Find<Button>(modal,"TimedEditCancel"));await Until(()=>!modal.IsVisible,"Timed edit undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Timed edit redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Timed edit Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(saved.Document).TimedActivationEdits(scene).Single();
        if(after.Initial!=edited||after.RemainingKey!=key||after.Timer!=shape.Timer||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Timed edit saved values/scene incorrect");
        var changed=new Dictionary<Guid,string>{{shape.StartValue,"value"},{shape.StartMessage,"text"},{shape.EndMessage,"text"}};
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>changed.TryGetValue(n.Id,out string? property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=source.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Timed edit changed unrelated graph data");

        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Timed edit F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            world.SetMovementKey(3,true);for(int i=0;i<120&&world.LogicStatus!=settings.NearPrompt;i++)Step(1);world.SetMovementKey(3,false);
            if(world.LogicStatus!=settings.NearPrompt)throw new Exception("Timed edit F5 console unreachable");
            Press();if(world.SessionState.Read(key)!=9||world.LogicStatus!=newStart)throw new Exception("Timed edit F5 new duration/start message");
            Step(60);Press();if(world.SessionState.Read(key)!=8||world.LogicStatus!=L("ScriptTimedAlready"))throw new Exception("Timed edit F5 active timer reset");
            Step(480);if(world.SessionState.Read(key)!=0||world.LogicStatus!=newEnd||world.GameEnded)throw new Exception("Timed edit F5 expiration message");
            world.QueueHudClick(button.Id);Step(1);if(world.SessionState.Read(key)!=9||world.LogicStatus!=newStart)throw new Exception("Timed edit F5 repeat start");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Timed edit changed export project identity");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>TimeIs(0),"Timed edit re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Timed edit prior autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>TimeIs(savedSeconds)&&Displays(L("RelayActive")),"Timed edit prior remaining seconds not restored");
            if(TimeIs(9))throw new Exception("Timed edit reset existing saved timer");
            Move(PhysicalKey.W,true);await Until(()=>Displays(L("RelayUpperHint")),"Timed edit restored route upper passage");Move(PhysicalKey.W,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("RelayVictory"))&&Displays(L("ScriptObjectiveReached")),"Timed edit restored route did not win");Move(PhysicalKey.D,false);
        }finally{game.Close();}
    }

    /// <summary>Re-edit existing staged lines by exact identity and resume a pre-edit standalone checkpoint in the re-exported game.</summary>
    private async Task VerifyExistingStagedConversationTextAsync(DirectoryInfo root)
    {
        const string key="Expedition.Briefing";
        const string changedNear="Проводник ждёт вас.",changedOutside="Подойдите ближе к проводнику.",changedSecond="Проводник: два образца находятся в лаборатории.",changedRevisit="Проводник: пропуск уже выдан.";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Edit expedition briefing",Path.GetFullPath("samples/2D-Demo"),expeditionPass:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var lab=catalog.Single(s=>s.SceneId!=scene.SceneId);
        var guide=scene.Entities.Single(e=>e.Name==L("ExpeditionGuide"));var checkpoint=scene.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));
        var button=SceneHud.Read(scene).Buttons.Single();
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Staged text initial graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),
            ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var fixture=Draft(scene,source.Document);var shape=fixture.StagedConversationTexts(scene).Single();
        var initial=shape.Initial;var edited=initial with{Near=changedNear,Outside=changedOutside,Lines=[initial.Lines[0],changedSecond,initial.Lines[2]],Revisit=changedRevisit};
        if(shape.Trigger!=guide.Id||shape.ProgressKey!=key||shape.Key!="E"||shape.Button!=button.Id||
            fixture.ApplyStagedConversationText(scene,shape,initial)||fixture.CanUndo||shape.Changes(edited).Length!=4)
            throw new Exception("Staged text initial identity or no-op incorrect");
        var stale=Draft(scene,source.Document);var staleShape=stale.StagedConversationTexts(scene).Single();
        stale.SetProperties(staleShape.Near,"Новая правка",null,0);var retained=stale.Document;
        try{stale.ApplyStagedConversationText(scene,staleShape,edited);throw new Exception("Staged text stale capture accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Staged text stale apply mutated draft");
        var competing=Draft(scene,source.Document);var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,400,3200);
        competing.SetProperties(writer,key,null,1,sessionOperation:"set");
        if(competing.StagedConversationTexts(scene).Length!=0)throw new Exception("Staged text competing writer accepted");
        var external=Draft(scene,source.Document);var eventNode=external.AddNode(GraphNodeTypes.KeyDown,400,3200);external.SetProperties(eventNode,"F",null,0);
        external.Connect(eventNode,"out",shape.Lines[1]);
        if(external.StagedConversationTexts(scene).Length!=0)throw new Exception("Staged text unrelated event jumps into sequence");
        var altered=Draft(scene,source.Document);var condition=altered.Document.Nodes.First(n=>shape.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.BranchSessionInt);
        altered.SetProperties(condition.Id,key,null,8,sessionOperation:"ge");
        if(altered.StagedConversationTexts(scene).Length!=0)throw new Exception("Staged text altered stage condition accepted");
        // Multiple independent conversations keep separate exact entity and node IDs.
        var otherGuide=guide with{Id=Guid.NewGuid(),Name="Другой проводник"};var extended=scene with{Entities=[..scene.Entities,otherGuide]};
        var two=Draft(extended,source.Document);
        two.AttachStagedConversation(extended,otherGuide,new("Dialogue.Other",["Первый","Второй"],"Готово","F",null));
        var both=two.StagedConversationTexts(extended);
        if(both.Length!=2||both.Single(s=>s.Trigger==guide.Id).Nodes.Overlaps(both.Single(s=>s.Trigger==otherGuide.Id).Nodes))
            throw new Exception("Staged text independent conversations crossed identities");
        var otherBefore=both.Single(s=>s.Trigger==otherGuide.Id).Initial;
        if(!two.ApplyStagedConversationText(extended,both.Single(s=>s.Trigger==guide.Id),edited)||
            !two.StagedConversationTexts(extended).Single(s=>s.Trigger==otherGuide.Id).Initial.Lines.SequenceEqual(otherBefore.Lines))
            throw new Exception("Staged text editing another guide changed unrelated conversation");

        // Create a real autosave from the previous authored graph before changing any text.
        string runtime=Path.Combine(root.FullName,"StagesEditRuntime"),oldParent=Path.Combine(root.FullName,"StagesEditOld"),newParent=Path.Combine(root.FullName,"StagesEditNew"),saves=Path.Combine(root.FullName,"StagesEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(oldParent);Directory.CreateDirectory(newParent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string oldData=Data(await ProjectService.ExportGameAsync(runtime,oldParent,project,scene));
        var oldExport=await _projectService.OpenAsync(oldData);var auto=CheckpointSaveStore.Autosave(saves,oldExport.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(oldData,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int read,int count)=>Displays(L("ExpeditionDialogueCount")+read)&&Displays(L("ExpeditionCarryCount")+count);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void ClickTalk()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        async Task Approach(PhysicalKey direction,string prompt)
        {Move(direction,true);await Until(()=>Displays(prompt),"Staged text guide unreachable");Move(direction,false);}
        try
        {
            SmallWindow();await Until(()=>State(0,0),"Staged text old standalone initial HUD");
            await Approach(PhysicalKey.D,initial.Near);ClickTalk();await Until(()=>State(1,0)&&Displays(initial.Lines[0]),"Staged text old first line");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Staged text previous autosave missing");Move(PhysicalKey.D,false);
        }finally{game.Close();}
        var oldSave=auto.Load();if(oldSave.Session.Single(v=>v.Key==key).Value!=1)throw new Exception("Staged text old save progress");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath),graphBefore=source.Bytes.ToArray();
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Staged text graph source disappeared");
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Staged text graph editor missing");
            var window=graph??throw new Exception("Staged text graph null");
            var launch=Find<Button>(window,"GraphStagedConversationTextButton");if(!launch.IsEffectivelyVisible)throw new Exception("Staged text toolbar button missing");
            Click(Action(window,"GraphMoreTools"));
            async Task<StagedConversationTextWindow> Open()
            {
                Click(launch);await Until(()=>window.OwnedWindows.OfType<StagedConversationTextWindow>().Any(w=>w.IsVisible),"Staged text modal missing");
                return window.OwnedWindows.OfType<StagedConversationTextWindow>().Single(w=>w.IsVisible);
            }
            void Set(StagedConversationTextWindow dialog)
            {
                Find<TextBox>(dialog,"StagesEditNear").Text=edited.Near;Find<TextBox>(dialog,"StagesEditOutside").Text=edited.Outside;
                for(int i=0;i<edited.Lines.Length;i++)Find<TextBox>(dialog,"StagesEditLine"+(i+1)).Text=edited.Lines[i];
                Find<TextBox>(dialog,"StagesEditRevisit").Text=edited.Revisit;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"StagesEditApply");
                if(apply.IsEnabled||!Find<TextBlock>(modal,"StagesEditIdentity").Text!.Contains(guide.Id.ToString("D"))||
                    !Find<TextBlock>(modal,"StagesEditIdentity").Text!.Contains(key)||!Find<TextBlock>(modal,"StagesEditIdentity").Text!.Contains(button.Id.ToString("D")))
                    throw new Exception("Staged text identity/no-op incorrect");
                Set(modal);await Until(()=>apply.IsEnabled,"Staged text valid draft rejected");
                Find<TextBox>(modal,"StagesEditLine2").Text=" ";await Until(()=>!apply.IsEnabled,"Staged text accepted blank");
                Click(Find<Button>(modal,"StagesEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"StagesEditLine2").Text==initial.Lines[1],"Staged text reset failed");
                Set(modal);await Until(()=>apply.IsEnabled,"Staged text valid draft not restored");
                Click(Find<Button>(modal,"StagesEditCancel"));await Until(()=>!modal.IsVisible,"Staged text cancel not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(window,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Staged text cancel changed graph/disk");
            modal=await Open();
            try
            {
                Set(modal);var apply=Find<Button>(modal,"StagesEditApply");
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"StagesEditPreview").Text!.Contains(changedSecond)&&
                    Find<TextBlock>(modal,"StagesEditChanges").Text!.Contains(initial.Lines[1])&&Find<TextBlock>(modal,"StagesEditChanges").Text!.Contains(changedSecond),"Staged text preview old/new missing");
                CaptureTestWindow(modal,"staged-conversation-text-edit");
                Click(apply);await Until(()=>!modal.IsVisible,"Staged text apply not closed");
            }
            finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>Action(window,"GraphUndo").IsEnabled,"Staged text missing Undo");
            var afterApply=await SavedSource();
            if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Staged text apply wrote before Save");
            Click(Action(window,"GraphUndo"));await Until(()=>!Action(window,"GraphUndo").IsEnabled&&Action(window,"GraphRedo").IsEnabled,"Staged text not one Undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"StagesEditLine2").Text!=initial.Lines[1])throw new Exception("Staged text Undo incorrect");Click(Find<Button>(modal,"StagesEditCancel"));await Until(()=>!modal.IsVisible,"Staged text undo modal not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(window,"GraphRedo"));await Until(()=>Action(window,"GraphUndo").IsEnabled&&!Action(window,"GraphRedo").IsEnabled,"Staged text redo missing");
            Click(Action(window,"SaveNow"));await Until(()=>!window.IsVisible,"Staged text Save not closed");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var after=Draft(scene,saved.Document).StagedConversationTexts(scene).Single().Initial;
        if(after.Near!=edited.Near||after.Outside!=edited.Outside||after.Revisit!=edited.Revisit||!after.Lines.SequenceEqual(edited.Lines)||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Staged text saved values/scene incorrect");
        var patch=shape.Changes(edited).ToDictionary(change=>change.NodeId);
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){["text"]=System.Text.Json.JsonSerializer.SerializeToElement(change.Before)}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Staged text edit changed non-text graph data");

        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Staged text F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            Press();if(world.LogicStatus!=changedOutside||world.SessionState.Read(key)!=0)throw new Exception("Staged text F5 outside");
            world.SetMovementKey(3,true);for(int i=0;i<120&&world.LogicStatus!=changedNear;i++)Step(1);world.SetMovementKey(3,false);
            if(world.LogicStatus!=changedNear)throw new Exception("Staged text F5 edited prompt");
            Press();if(world.LogicStatus!=edited.Lines[0]||world.SessionState.Read(key)!=1)throw new Exception("Staged text F5 original first line");
            world.QueueHudClick(button.Id);Step(1);if(world.LogicStatus!=changedSecond||world.SessionState.Read(key)!=2)throw new Exception("Staged text F5 edited second line");
            Press();if(world.LogicStatus!=edited.Lines[2]||world.SessionState.Read(key)!=3)throw new Exception("Staged text F5 third line");
            Press();if(world.LogicStatus!=changedRevisit||world.SessionState.Read(key)!=3)throw new Exception("Staged text F5 revisit");
        }finally{StopRuntime();}
        string data=Data(await ProjectService.ExportGameAsync(runtime,newParent,project,scene));
        var exported=await _projectService.OpenAsync(data);if(exported.ProjectId!=oldExport.ProjectId)throw new Exception("Staged text export changed project identity");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>State(0,0),"Staged text re-export fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Staged text prior autosave load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>State(1,0),"Staged text prior save progress not restored");
            await Approach(PhysicalKey.A,changedNear);ClickTalk();await Until(()=>State(2,0)&&Displays(changedSecond),"Staged text restored next edited line");
            ClickTalk();await Until(()=>State(3,0)&&Displays(edited.Lines[2]),"Staged text restored third line");
            ClickTalk();await Until(()=>State(3,0)&&Displays(changedRevisit),"Staged text restored revisit");
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("ExpeditionLab"))&&State(3,0),"Staged text preserved portal transition");Move(PhysicalKey.D,false);
        }finally{game.Close();}
    }

    /// <summary>Play the generated expedition, including partial briefing and completed lab checkpoint reopen in exported Data.</summary>
    private async Task VerifyExpeditionPassTemplateAsync(DirectoryInfo root)
    {
        const string briefing="Expedition.Briefing",samples="Expedition.Samples",stored="Expedition.Stored";
        string L(string resource)=>EditorLocalization.Get(resource);
        string[] lines=[L("ExpeditionLine1"),L("ExpeditionLine2"),L("ExpeditionLine3")];
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Expedition pass",template,expeditionPass:true);
        var camp=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var lab=catalog.Single(s=>s.SceneId!=camp.SceneId);
        var campHud=SceneHud.Read(camp);var labHud=SceneHud.Read(lab);
        var campGoal=campHud.Texts.Single(t=>t.Text==L("ExpeditionInitial")).Id;
        var labGoal=labHud.Texts.Single(t=>t.Text==L("ExpeditionLabInitial")).Id;
        var button=campHud.Buttons.Single();
        var deposit=labHud.Buttons.Single(b=>b.Text==L("ExpeditionDeposit"));
        var withdraw=labHud.Buttons.Single(b=>b.Text==L("ExpeditionWithdraw"));
        var station=lab.Entities.Single(e=>e.Name==L("ExpeditionStorage"));
        var transfer=new StorageTransferSettings(samples,stored,1,1,2,"E",deposit.Id,"Q",withdraw.Id);
        var pickup=new CollectibleScriptSettings(samples,1,L("ExpeditionCarryCount"),1);
        var guide=camp.Entities.Single(e=>e.Name==L("ExpeditionGuide"));
        var campSave=camp.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));
        var labSave=lab.Entities.Single(e=>e.Name==L("ExpeditionCheckpoint"));
        var items=lab.Entities.Where(e=>e.Name==L("ExpeditionSample")).ToArray();
        var conversation=new StagedConversationSettings(briefing,lines,L("ExpeditionRevisit"),"E",button.Id);
        var portal=new ObjectiveGateSettings(briefing,3,L("ExpeditionBlocked"),ObjectiveGateAction.ChangeScene,lab.SceneId);
        if(catalog.Length!=2||guide.Id==ScenePlayer.Read(camp).Id||ForgeSceneSprite2D.ReadAssetPath(guide) is null||items.Length!=2||
            !SceneCheckpointAutosave.Read(camp)||!SceneCheckpointAutosave.Read(lab)||!SceneGameBriefing.Read(camp).HasContent||!SceneGameBriefing.Read(lab).HasContent||
            !ProjectTemplateCatalog.Describe("TemplateExpeditionPassOption",L("TemplateExpeditionPass"),true).Matches("expedition"))
            throw new Exception("Expedition missing guide, samples, saves or catalog metadata");
        var labSource=await ProjectService.LoadSceneGraphAsync(project,lab)??throw new Exception("Expedition lab graph missing");
        var labDraft=new SceneGraphDraft(labSource.Document,ProjectService.GraphTriggers(lab),sceneEntities:ProjectService.GraphEntities(lab),
            sceneButtons:ProjectService.GraphButtons(lab),hudElements:ProjectService.GraphHudElements(lab),hudTexts:ProjectService.GraphHudTexts(lab));
        if(labDraft.CollectibleEdits(lab).Count(p=>p.Initial.Capacity==1&&p.Initial.CounterKey==samples)!=2)
            throw new Exception("Expedition bounded pickups not editable through existing balance tool");
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            EngineRuntimeService World()=>_runtimeService??throw new Exception("Expedition F5 world missing");
            async Task Focus(){if(_runtimePreview is {} view){view.Width=740;view.Height=540;view.UpdateLayout();}await Task.Delay(60);World().SetPreviewFocus(true);}
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(Func<bool> done,string error,int direction=3)
            {
                var old=World();old.SetMovementKey(direction,true);
                for(int i=0;i<280&&!done()&&!World().GameEnded;i++)Step(1);
                if(ReferenceEquals(old,_runtimeService))old.SetMovementKey(direction,false);
                if(!done())throw new Exception(error);
            }
            void Press(string key="E"){World().SetGraphKey(key,true);Step(1);World().SetGraphKey(key,false);Step(16);}
            double X(Guid? actor)=>World().CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX;
            string Goal(Guid id)=>World().Hud.Texts.Single(t=>t.Id==id).Text;
            void Expect(int read,int count,int stock=0){if(World().SessionState.Read(briefing)!=read||World().SessionState.Read(samples)!=count||World().SessionState.Read(stored)!=stock)throw new Exception("Expedition F5 state mismatch");}
            await Focus();Expect(0,0);if(Goal(campGoal)!=L("ExpeditionInitial"))throw new Exception("Expedition F5 initial objective");
            Walk(()=>World().LogicStatus==conversation.NearPrompt&&X(ScenePlayer.Read(camp).Id)>=-175,"Expedition F5 guide unreachable");Press();Expect(1,0);
            if(World().LogicStatus!=lines[0]||Goal(campGoal)!=L("ExpeditionProgress"))throw new Exception("Expedition F5 first line/goal");
            Walk(()=>World().LogicStatus==portal.FailurePrefix+"1","Expedition F5 incomplete portal did not refuse");
            if(_runtimeScene?.SceneId!=camp.SceneId||World().GameEnded)throw new Exception("Expedition F5 incomplete portal transitioned");
            var midway=World().CaptureCheckpoint()??throw new Exception("Expedition F5 partial checkpoint");
            if(midway.Zone!=campSave.Id||midway.SharedState?.Read(briefing)!=1)throw new Exception("Expedition F5 partial briefing save");
            Walk(()=>World().LogicStatus==conversation.NearPrompt&&X(ScenePlayer.Read(camp).Id)<=-175,"Expedition F5 guide return",1);
            Press();Expect(2,0);if(World().LogicStatus!=lines[1])throw new Exception("Expedition F5 second line");
            World().QueueHudClick(button.Id);Step(16);Expect(3,0);
            if(World().LogicStatus!=lines[2]||Goal(campGoal)!=L("ExpeditionReady"))throw new Exception("Expedition F5 pass readiness");
            Press();Expect(3,0);if(World().LogicStatus!=conversation.RevisitText||midway.SharedState.Read(briefing)!=1)throw new Exception("Expedition F5 revisit changed progress");
            Walk(()=>_runtimeScene?.SceneId==lab.SceneId,"Expedition F5 completed portal unreachable");await Focus();Expect(3,0);
            if(Goal(labGoal)!=L("ExpeditionLabInitial"))throw new Exception("Expedition F5 lab initial goal");
            var labActor=ScenePlayer.Read(lab).Id;
            Walk(()=>World().SessionState.Read(samples)==1,"Expedition F5 first sample unreachable");Step(15);Expect(3,1);
            if(Goal(labGoal)!=L("ExpeditionLabProgress"))throw new Exception("Expedition F5 first deposit objective");
            // Carrying one specimen, the next whole pickup is refused and remains visible.
            Walk(()=>X(labActor)>=30&&World().LogicStatus==pickup.FullMessage,"Expedition F5 second pickup did not refuse");
            Expect(3,1);var last=items.OrderBy(e=>ForgeSceneTransform2D.Read(e).PositionX).Last();
            if(!World().CaptureSnapshot().Single(e=>e.Id==last.Id).Visible)throw new Exception("Expedition F5 denied sample vanished");
            Walk(()=>X(labActor)<=-70&&World().LogicStatus==transfer.NearPrompt,"Expedition F5 storage return",1);
            Press();Expect(3,0,1);if(Goal(labGoal)!=L("ExpeditionLabNext"))throw new Exception("Expedition F5 next sample goal");
            Walk(()=>X(labActor)>=30&&World().SessionState.Read(samples)==1,"Expedition F5 second sample unreachable");
            Walk(()=>X(labActor)<=-70&&World().LogicStatus==transfer.NearPrompt,"Expedition F5 second deposit return",1);
            World().QueueHudClick(deposit.Id);Step(16);Expect(3,0,2);
            if(Goal(labGoal)!=L("ExpeditionLabReady"))throw new Exception("Expedition F5 final stored samples goal");
            Press("Q");Expect(3,1,1);
            var exitGate=new ObjectiveGateSettings(stored,2,L("ExpeditionFinishBlocked"),ObjectiveGateAction.Win);
            Walk(()=>World().LogicStatus==exitGate.FailurePrefix+"1","Expedition F5 withdrawn specimen did not block exit");
            if(World().GameEnded)throw new Exception("Expedition F5 exit opened with incomplete storage");
            Walk(()=>X(labActor)<=-70&&World().LogicStatus==transfer.NearPrompt,"Expedition F5 return withdrawn sample",1);
            Press();Expect(3,0,2);
            Walk(()=>World().GameWon,"Expedition F5 finish unreachable");
            var saved=World().CaptureCheckpoint()??throw new Exception("Expedition F5 lab checkpoint");
            if(World().GameLost||Goal(labGoal)!=L("ExpeditionVictory")||saved.Zone!=labSave.Id||
                saved.SharedState?.Read(briefing)!=3||saved.SharedState.Read(samples)!=0||saved.SharedState.Read(stored)!=2)
                throw new Exception("Expedition F5 victory/captured state");
        }
        finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"ExpeditionRuntime"),parent=Path.Combine(root.FullName,"ExpeditionExport"),saves=Path.Combine(root.FullName,"ExpeditionSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,camp),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        RuntimePreviewWindow? opened=null;
        Window Launch()=>RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        var launcher=Launch();
        if(launcher is RuntimePreviewWindow)throw new Exception("Expedition authored briefing missing");
        launcher.Show();
        if(auto.Exists())throw new Exception("Expedition wrote checkpoint before start");
        launcher.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchNew").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var game=opened??throw new Exception("Expedition standalone new game not started");
        if(launcher.IsVisible)launcher.Close();
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int read,int count,int stock=0)=>Displays(L("ExpeditionDialogueCount")+read)&&Displays(L("ExpeditionCarryCount")+count)&&Displays(L("ExpeditionStoredCount")+stock);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Click(Guid id)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool Near(Guid? actor,Guid entity,bool right)=>Marker(actor) is {} p&&Marker(entity) is {} e&&(right?Center(p)>=Center(e):Center(p)<=Center(e));
        async Task WalkGame(PhysicalKey key,Func<bool> ready,string error){Move(key,true);try{await Until(ready,error);}finally{Move(key,false);}}
        async Task Talk(int read,string message)
        {Click(button.Id);await Until(()=>State(read,0)&&Displays(message),"Expedition standalone line "+read);}
        async Task Approach(PhysicalKey direction)
        {await WalkGame(direction,()=>Displays(conversation.NearPrompt)&&Near(ScenePlayer.Read(camp).Id,guide.Id,direction==PhysicalKey.D),"Expedition standalone guide unreachable");}
        async Task Continue(Guid sceneId,int read,int count,int stock,string goal)
        {
            opened=null;var menu=Launch();
            try
            {
                menu.Show();if(auto.Load().SceneId!=sceneId)throw new Exception("Expedition wrong autosave scene");
                menu.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                game=opened??throw new Exception("Expedition Continue missing");
                await Until(()=>State(read,count,stock)&&Displays(goal),"Expedition restored progress/goal");
            }finally{if(menu.IsVisible)menu.Close();}
        }
        try
        {
            await Until(()=>State(0,0)&&Displays(L("ExpeditionInitial"))&&Displays(L("ExpeditionCampLegend")),"Expedition standalone initial HUD");
            await Approach(PhysicalKey.D);await Talk(1,lines[0]);
            await Until(()=>Displays(L("ExpeditionProgress")),"Expedition standalone partial objective");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"expedition-guide-small");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().SceneId==camp.SceneId&&auto.Load().ZoneId==campSave.Id,"Expedition standalone partial autosave");Move(PhysicalKey.D,false);
            if(auto.Load().Session.Single(v=>v.Key==briefing).Value!=1)throw new Exception("Expedition standalone saved wrong partial conversation");
        }
        finally{game.Close();}
        try
        {
            await Continue(camp.SceneId,1,0,0,L("ExpeditionProgress"));await Approach(PhysicalKey.A);await Talk(2,lines[1]);await Talk(3,lines[2]);
            await Until(()=>Displays(L("ExpeditionReady")),"Expedition standalone pass objective");await Talk(3,conversation.RevisitText);
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("ExpeditionLab"))&&Displays(L("ExpeditionLabInitial"))&&Displays(L("ExpeditionLabControls"))&&State(3,0),"Expedition standalone portal transition");Move(PhysicalKey.D,false);
            Guid? labActor=ScenePlayer.Read(lab).Id;
            await WalkGame(PhysicalKey.D,()=>State(3,1)&&Near(labActor,station.Id,true)&&Displays(transfer.NearPrompt),"Expedition standalone first storage unreachable");
            Click(deposit.Id);await Until(()=>State(3,0,1)&&Displays(L("ExpeditionLabNext")),"Expedition standalone first deposit missing");
            await WalkGame(PhysicalKey.D,()=>State(3,1,1),"Expedition standalone second sample missing");
            await WalkGame(PhysicalKey.A,()=>Near(labActor,station.Id,false)&&Displays(transfer.NearPrompt),"Expedition standalone second storage return");
            Click(deposit.Id);await Until(()=>State(3,0,2)&&Displays(L("ExpeditionLabReady")),"Expedition standalone second deposit missing");
            await WalkGame(PhysicalKey.D,()=>auto.Exists()&&auto.Load().SceneId==lab.SceneId&&auto.Load().ZoneId==labSave.Id,"Expedition standalone stored checkpoint missing");
            var saved=auto.Load();if(saved.ZoneId!=labSave.Id||saved.Session.Single(v=>v.Key==briefing).Value!=3||saved.Session.Single(v=>v.Key==samples).Value!=0||saved.Session.Single(v=>v.Key==stored).Value!=2)
                throw new Exception("Expedition standalone lab autosave state");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"expedition-lab-small");
        }
        finally{game.Close();}
        try
        {
            await Continue(lab.SceneId,3,0,2,L("ExpeditionLabReady"));
            if(!Displays(L("ExpeditionLab"))||game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid id&&items.Any(e=>e.Id==id)&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null}))
                throw new Exception("Expedition standalone restored collected samples or wrong scene");
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("ScriptObjectiveReached"))&&Displays(L("ExpeditionVictory"))&&State(3,0,2),"Expedition standalone restored victory");Move(PhysicalKey.D,false);
        }
        finally{game.Close();}
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Expedition source/template changed during play/export");
    }

    /// <summary>Author a four-line conversation and prove fresh inputs, saved progress and post-completion revisit.</summary>
    private async Task VerifyStagedConversationRecipeAsync(DirectoryInfo root)
    {
        const string key="Dialogue.Progress",occupied="Dialogue.Other",revisit="Больше сведений нет",caption="Реплики: ";
        string[] lines=["Здравствуйте, путешественник.","Верхняя тропа свободна.","Не забудьте точку сохранения.","Удачи в пути!"];
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Последовательный диалог");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var npc=Zone("Собеседник",60);var checkpoint=Zone("Точка",100,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Говорить",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,npc,checkpoint]}),
            new HudDocument{Version=1,Texts=[text],Buttons=[button]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var initial=SceneGraphDraft.Create("Диалог",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=initial.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var writer=initial.AddNode(GraphNodeTypes.CommandSessionInt,600,300);initial.SetProperties(writer,occupied,null,1,sessionOperation:"set");
        initial.Connect(start,"out",writer);initial.Connect(writer,"out",continuation);
        var original=initial.Document;var settings=new StagedConversationSettings(key,lines,revisit,"E",button.Id);
        foreach(var invalid in new[]{settings with{ProgressKey=occupied},settings with{Lines=["одна"]},settings with{Lines=["1","2","3","4","5"]},
            settings with{Lines=["1"," "]},settings with{Key=null,Button=null},settings with{ProgressKey=CollectibleScriptSettings.FlagKey(npc.Id)}})
        {
            try{initial.AttachStagedConversation(scene,npc,invalid);throw new Exception("Invalid staged conversation accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(initial.Document,original))throw new Exception("Invalid staged conversation changed graph");
        }
        await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="StagedConversation");
        if(preset.Unavailable(scene,npc,false,false) is not null||preset.Unavailable(scene,player,false,false) is null||preset.Unavailable(scene,checkpoint,false,false) is null)
            throw new Exception("Staged conversation catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(npc.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<200&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Staged conversation picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=13;
            var apply=Find<Button>("TriggerScriptApply");var resource=Find<TextBox>("TriggerStagesKey");var count=Find<ComboBox>("TriggerStagesCount");
            await Until(()=>resource.IsEffectivelyVisible&&!Find<TextBox>("TriggerTimedSeconds").IsEffectivelyVisible,"Staged conversation exposed unrelated settings");
            resource.Text=key;count.SelectedItem=4;
            for(int i=0;i<lines.Length;i++)Find<TextBox>("TriggerStagesLine"+(i+1)).Text=lines[i];
            Find<TextBox>("TriggerStagesRevisit").Text=revisit;
            var buttons=Find<ComboBox>("TriggerStagesButton");buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
            await Until(()=>apply.IsEnabled&&Find<TextBox>("TriggerStagesLine4").IsEffectivelyVisible,"Valid four-line conversation unavailable");
            resource.Text=occupied;await Until(()=>!apply.IsEnabled,"Staged conversation accepted existing writer");
            resource.Text=key;await Until(()=>apply.IsEnabled,"Staged conversation key not restored");
            Find<TextBox>("TriggerStagesLine4").Text=" ";await Until(()=>!apply.IsEnabled,"Staged conversation accepted blank line");
            count.SelectedItem=2;await Until(()=>apply.IsEnabled&&!Find<TextBox>("TriggerStagesLine4").IsEffectivelyVisible,"Hidden unused lines affected two-line conversation");
            count.SelectedItem=4;await Until(()=>!apply.IsEnabled&&Find<TextBox>("TriggerStagesLine4").IsEffectivelyVisible,"Staged conversation ignored blank visible line");
            Find<TextBox>("TriggerStagesLine4").Text=lines[3];
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerStagesPreview").Text is {} preview&&preview.Contains(key)&&
                lines.All(line=>preview.Contains(line))&&preview.Contains(revisit)&&preview.Contains(button.Id.ToString("D")),"Staged conversation preview insufficient");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Staged conversation picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Staged conversation graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Staged conversation missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Staged conversation not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Staged conversation redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Staged conversation graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Staged conversation graph missing");
        if(authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Timer or GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)||
            !SceneSessionKeyCatalog.WrittenKeys(scene,authored.Document).SetEquals(new[]{key,occupied}))
            throw new Exception("Staged conversation generated unexpected timer, terminal or state");
        var session=new GraphSessionState();var instance=authored.Compiled.Instantiate(session:session);instance.Start();
        if(instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=L("ScriptStagesOutside")||session.Read(key)!=0)throw new Exception("Staged conversation direct outside input");
        session.TryWrite(key,int.MinValue);instance.Enter(npc.Id);
        for(int i=0;i<lines.Length;i++)
            if(instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=lines[i]||session.Read(key)!=i+1)
                throw new Exception("Staged conversation direct sequence mismatch");
        if(instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=revisit||session.Read(key)!=4)throw new Exception("Staged conversation direct revisit");
        session.TryWrite(key,int.MaxValue);
        if(instance.ClickUi(button.Id,GraphCompiler.MaxNodes).Message!=revisit||session.Read(key)!=int.MaxValue)throw new Exception("Staged conversation lowered completed state");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Staged conversation F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void ClickInPreview(){world.QueueHudClick(button.Id);Step(1);}
            void Expect(int value,string message){if(world.SessionState.Read(key)!=value||world.LogicStatus!=message||world.GameEnded)throw new Exception("Staged conversation F5 mismatch "+value+"/"+world.SessionState.Read(key)+"/"+world.LogicStatus);}
            Press();Expect(0,L("ScriptStagesOutside"));Walk(3,60);Expect(0,settings.NearPrompt);
            world.SetGraphKey("E",true);Step(10);Expect(1,lines[0]);world.SetGraphKey("E",false);Step(1);
            ClickInPreview();Expect(2,lines[1]);Walk(3,40);
            var midway=world.CaptureCheckpoint()??throw new Exception("Staged conversation F5 midway checkpoint missing");
            if(midway.Zone!=checkpoint.Id||midway.SharedState?.Read(key)!=2)throw new Exception("Staged conversation F5 midway progress");
            Press();Expect(2,L("ScriptStagesOutside"));Walk(1,40);Press();Expect(3,lines[2]);ClickInPreview();Expect(4,lines[3]);Press();Expect(4,revisit);
            Walk(3,40);var completed=world.CaptureCheckpoint()??throw new Exception("Staged conversation F5 completion checkpoint missing");
            if(completed.SharedState?.Read(key)!=4||midway.SharedState.Read(key)!=2)throw new Exception("Staged conversation checkpoint immutability");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"StagesRuntimeFixture"),parent=Path.Combine(root.FullName,"StagesExport"),saves=Path.Combine(root.FullName,"StagesSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Count(int n)=>Displays(caption+n);
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        async Task Talk(int n,string message)
        {Click();await Until(()=>Count(n)&&Displays(message),"Staged conversation standalone line "+n+" missing");}
        async Task Approach(PhysicalKey direction)
        {Move(direction,true);await Until(()=>Displays(settings.NearPrompt),"Staged conversation standalone NPC unreachable");Move(direction,false);}
        async Task Save(int n)
        {Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==n),"Staged conversation standalone save "+n);Move(PhysicalKey.D,false);}
        async Task Load(int n)
        {
            SmallWindow();await Until(()=>Count(0),"Staged conversation standalone reopen fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Staged conversation auto load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>Count(n),"Staged conversation restored progress "+n);
        }
        try
        {
            SmallWindow();await Until(()=>Count(0),"Staged conversation standalone initial HUD");await Talk(0,L("ScriptStagesOutside"));
            await Approach(PhysicalKey.D);await Talk(1,lines[0]);await Talk(2,lines[1]);await Save(2);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            await Load(2);await Approach(PhysicalKey.A);await Talk(3,lines[2]);await Talk(4,lines[3]);await Talk(4,revisit);
            CaptureTestWindow(game,"staged-conversation-complete-small");await Save(4);
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try{await Load(4);await Approach(PhysicalKey.A);await Talk(4,revisit);}
        finally{game.Close();}
    }

    /// <summary>Complete a generated timed route after expiry and retry, then win after reopening the exported checkpoint.</summary>
    private async Task VerifyTimedRelayTemplateAsync(DirectoryInfo root)
    {
        const string key="Relay.Seconds",newInitial="Запустите отсчёт у пульта.",newActive="Маршрут открыт — двигайтесь к зелёному финишу.",newVictory="Эстафета завершена!";
        string L(string resource)=>EditorLocalization.Get(resource);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Timed relay",template,timedRelay:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var hud=SceneHud.Read(scene);var goal=hud.Texts.Single(t=>t.Text==L("RelayInitial")).Id;
        var button=hud.Buttons.Single();var actor=ScenePlayer.Read(scene).Id??throw new Exception("Relay actor missing");
        var lamp=scene.Entities.Single(e=>e.Name==L("RelayLamp"));var checkpoint=scene.Entities.Single(e=>e.Name==L("RelayCheckpoint"));
        var settings=new TimedActivationSettings(key,6,L("RelayStart"),L("RelayExpired"),"E",button.Id);
        var gate=new ObjectiveGateSettings(key,1,L("RelayBlocked"),ObjectiveGateAction.Win);
        if(scene.Name!=L("TemplateTimedRelay")||!SceneCheckpointAutosave.Read(scene)||
            !ProjectTemplateCatalog.Describe("TemplateTimedRelayOption",scene.Name,true).Matches("relay"))
            throw new Exception("Timed relay missing catalog metadata");
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Relay source missing");
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var fixture=Draft(source.Document);var mission=fixture.MissionHudEdits(scene).Single();
        var terminal=mission.TerminalCaption??throw new Exception("Relay exact victory caption not recognized");
        if(mission.Target!=goal||mission.TerminalText!=L("RelayVictory")||fixture.ApplyMissionHudEdit(scene,mission,mission.Initial,mission.TerminalText)||fixture.CanUndo)
            throw new Exception("Relay terminal mission initial/no-op invalid");
        try{fixture.ApplyMissionHudEdit(scene,mission,mission.Initial,"");throw new Exception("Empty relay victory caption accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(fixture.Document,source.Document)||fixture.CanUndo)throw new Exception("Invalid relay caption changed graph");
        var competing=Draft(source.Document);var otherCaption=competing.AddNode(GraphNodeTypes.SetHudText,40,12000);competing.SetProperties(otherCaption,"Чужая надпись",goal,0);
        if(competing.MissionHudEdits(scene).Length!=0)throw new Exception("Relay competing caption accepted");
        var extraEnd=source.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.End);
        var broken=Draft(source.Document with{Connections=[..source.Document.Connections,new GraphConnection
            {Id=Guid.NewGuid(),FromNodeId=terminal,FromPortId="out",ToNodeId=extraEnd.Id,ToPortId="in"}]});
        if(broken.MissionHudEdits(scene).Length!=0)throw new Exception("Relay nonterminal extra edge accepted");
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Relay F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX;
            double Y()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionY;
            string Goal()=>world.Hud.Texts.Single(t=>t.Id==goal).Text;
            bool Lamp()=>world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible;
            void Walk(int direction,Func<bool> done,string error)
            {
                world.SetMovementKey(direction,true);
                for(int i=0;i<260&&!done()&&!world.GameEnded;i++)Step(1);
                world.SetMovementKey(direction,false);if(!done())throw new Exception(error);
            }
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(16);}
            void RouteToUpper()
            {
                Walk(3,()=>X()>=-130,"Relay checkpoint corridor");
                Walk(0,()=>world.LogicStatus==L("RelayUpperHint"),"Relay upper passage");
            }
            if(world.SessionState.Read(key)!=0||Lamp()||Goal()!=L("RelayInitial"))throw new Exception("Relay F5 initial state");
            Walk(3,()=>world.LogicStatus==settings.NearPrompt,"Relay start console");Press();
            if(world.SessionState.Read(key)!=6||!Lamp()||Goal()!=L("RelayActive"))throw new Exception("Relay F5 countdown/HUD");
            Step(360);
            if(world.SessionState.Read(key)!=0||Lamp()||Goal()!=L("RelayInitial")||world.GameEnded||world.LogicStatus!=L("RelayExpired"))
                throw new Exception("Relay expiry must be nonterminal");
            RouteToUpper();
            Walk(3,()=>world.LogicStatus==gate.FailurePrefix+"0","Relay expired finish did not refuse");
            if(world.GameEnded)throw new Exception("Relay expired finish ended game");
            Walk(1,()=>X()<=-130,"Relay return upper corridor");
            Walk(2,()=>Y()>=0,"Relay return save point");
            Walk(1,()=>world.LogicStatus==settings.NearPrompt,"Relay return start console");
            world.QueueHudClick(button.Id);Step(16);
            if(world.SessionState.Read(key)!=6||!Lamp()||Goal()!=L("RelayActive"))throw new Exception("Relay retry did not reactivate");
            RouteToUpper();
            var saved=world.CaptureCheckpoint()??throw new Exception("Relay F5 checkpoint missing");
            if(saved.Zone!=checkpoint.Id||saved.SharedState is not {} state||state.Read(key)<1)
                throw new Exception("Relay checkpoint did not carry positive remaining time");
            Walk(3,()=>world.GameWon,"Relay F5 retry did not win");
            if(world.GameLost||world.SessionState.Read(key)<1||Goal()!=L("RelayVictory"))throw new Exception("Relay F5 victory state");
        }
        finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"RelayRuntime"),parent=Path.Combine(root.FullName,"RelayExport"),saves=Path.Combine(root.FullName,"RelaySaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool TimeIs(int seconds)=>Displays(L("RelayCount")+seconds);
        bool LampVisible()=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid tag&&tag==lamp.Id&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null});
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        int restoredSeconds=0;string oldSlotPath=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");
        byte[] oldSlot;
        try
        {
            SmallWindow();await Until(()=>TimeIs(0)&&Displays(L("RelayInitial"))&&Displays(L("RelayLegend")),"Relay standalone initial HUD");
            Move(PhysicalKey.D,true);await Until(()=>Displays(settings.NearPrompt),"Relay standalone start console");Move(PhysicalKey.D,false);
            Click();await Until(()=>TimeIs(6)&&Displays(L("RelayActive"))&&LampVisible(),"Relay standalone activation");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Relay standalone active autosave");Move(PhysicalKey.D,false);
            restoredSeconds=auto.Load().Session.Single(v=>v.Key==key).Value;
            if(restoredSeconds is <4 or >6)throw new Exception("Relay checkpoint insufficient time");
            oldSlot=File.ReadAllBytes(oldSlotPath);
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"timed-relay-active-small");
        }
        finally{game.Close();}
        // A novice can change the ready-made mission including its final HUD caption, after a real old checkpoint.
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void PressButton(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window window,string resource)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Relay mission graph missing");
            var editor=graph!;PressButton(Action(editor,"GraphMoreTools"));
            var launch=Find<Button>(editor,"GraphMissionEditButton");await Until(()=>launch.IsEffectivelyVisible&&launch.IsEnabled,"Relay mission edit not available");PressButton(launch);
            await Until(()=>editor.OwnedWindows.OfType<MissionHudEditWindow>().Any(w=>w.IsVisible),"Relay mission modal missing");
            var modal=editor.OwnedWindows.OfType<MissionHudEditWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Find<Button>(modal,"MissionEditApply");var victory=Find<TextBox>(modal,"MissionEditTerminal");
                if(apply.IsEnabled||victory.Text!=L("RelayVictory"))throw new Exception("Relay terminal modal initial state incorrect");
                victory.Text="";await Until(()=>!apply.IsEnabled,"Relay terminal invalid caption not rejected");
                PressButton(Find<Button>(modal,"MissionEditReset"));await Until(()=>victory.Text==L("RelayVictory")&&!apply.IsEnabled,"Relay terminal reset failed");
                Find<TextBox>(modal,"MissionEditInitial").Text=newInitial;Find<TextBox>(modal,"MissionEditReady").Text=newActive;victory.Text=newVictory;
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"MissionEditPreview").Text!.Contains(newVictory)&&Find<TextBlock>(modal,"MissionEditPreview").Text!.Contains(newActive),"Relay final caption preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"timed-relay-mission-edit");PressButton(apply);await Until(()=>!modal.IsVisible,"Relay mission apply did not close");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Relay mission edit did not commit");
            var before=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(before?.Digest!=source.Digest)throw new Exception("Relay wrote graph before Save");
            PressButton(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Relay mission not one Undo");
            PressButton(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Relay mission redo failed");
            PressButton(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Relay mission graph not saved");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Relay revised graph missing");
        var after=Draft(revised.Document).MissionHudEdits(scene).Single();
        var touched=new[]{mission.InitialCaption,mission.ReadyCaption,terminal}.ToHashSet();
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>touched.Contains(n.Id)?source.Document.Nodes.Single(old=>old.Id==n.Id):n).ToArray()};
        if(after.TerminalCaption!=terminal||after.TerminalText!=newVictory||after.Initial.InitialText!=newInitial||after.Initial.ReadyText!=newActive||
            after.Target!=goal||after.Function!=mission.Function||!source.Bytes.SequenceEqual(GraphJson.Serialize(reversed))||
            Draft(revised.Document).TimedActivationEdits(scene).Single().Seconds!=6)
            throw new Exception("Relay mission changed unrelated graph/timer/UUID");
        var graphPath=Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,ProjectService.SceneGraphRelative(scene.SceneId).Replace('/',Path.DirectorySeparatorChar));
        authored[graphPath]=revised.Bytes.ToArray();
        // Fresh edited F5 uses the new caption and the untouched original actual duration.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Relay revised F5 absent");await Task.Delay(80);world.SetPreviewFocus(true);
            if(!world.Hud.Texts.Any(t=>t.Text==newInitial))throw new Exception("Relay revised F5 initial caption missing");
            world.SetMovementKey(3,true);for(int i=0;i<160&&world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX < -210;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetMovementKey(3,false);
            world.SetGraphKey("E",true);for(int i=0;i<16;i++)OnStepRuntimeClick(this,new RoutedEventArgs());world.SetGraphKey("E",false);
            if(world.SessionState.Read(key)!=6||!world.Hud.Texts.Any(t=>t.Text==newActive))throw new Exception("Relay edited F5 changed timer or active caption");
        }finally{StopRuntime();}
        string revisedParent=Path.Combine(root.FullName,"RelayRevisedExport");Directory.CreateDirectory(revisedParent);
        exe=await ProjectService.ExportGameAsync(runtime,revisedParent,project,scene);data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try{SmallWindow();await Until(()=>TimeIs(0)&&Displays(newInitial),"Relay revised standalone fresh caption missing");}finally{game.Close();}
        RuntimePreviewWindow? opened=null;
        var startup=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        try
        {
            startup.Show();PressButton(Find<Button>(startup,"GameLaunchContinue"));game=opened??throw new Exception("Relay actual old countdown Continue missing");
            await Until(()=>TimeIs(restoredSeconds)&&Displays(newActive)&&LampVisible(),"Relay restored countdown/new HUD missing");
            if(!oldSlot.SequenceEqual(File.ReadAllBytes(oldSlotPath)))throw new Exception("Relay existing checkpoint rewritten by authoring/Continue");
            Move(PhysicalKey.W,true);await Until(()=>Displays(L("RelayUpperHint")),"Relay restored upper passage");Move(PhysicalKey.W,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(L("ScriptObjectiveReached"))&&Displays(newVictory),"Relay standalone restored route did not show edited win caption");Move(PhysicalKey.D,false);
            if(TimeIs(0))throw new Exception("Relay standalone victory without time");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"timed-relay-edited-victory");
        }finally{opened?.Close();if(startup.IsVisible)startup.Close();}
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Relay source/template changed during play/export");
        await VerifyTimedPuzzleWizardAsync(root);
    }

    /// <summary>Create the same timed core through the actual existing wizard and prove its independent one-Undo F5 route.</summary>
    private async Task VerifyTimedPuzzleWizardAsync(DirectoryInfo root)
    {
        const string key="Relay.Seconds";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Timed puzzle authoring",Path.GetFullPath("samples/2D-Demo"),timedRelay:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var targets=ProjectService.GraphSceneTargets(scene,catalog);var station=scene.Entities.Single(e=>e.Name==L("RelayConsole"));
        var exit=scene.Entities.Single(e=>e.Name==L("RelayFinish"));var lamp=scene.Entities.Single(e=>e.Name==L("RelayLamp"));
        var actor=ScenePlayer.Read(scene).Id??throw new Exception("Timed wizard actor missing");var hud=SceneHud.Read(scene);var button=hud.Buttons.Single();
        var options=new TimedPuzzleSettings(station.Id,lamp.Id,exit.Id,new(key,6,L("RelayStart"),L("RelayExpired"),"E",button.Id),L("RelayBlocked"),ObjectiveGateAction.Win,null);
        var existing=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Timed wizard template source missing");
        var blank=SceneGraphDraft.Create("Timed authoring",ProjectService.GraphTriggers(scene),targets,ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var original=blank.Document;
        foreach(var invalid in new[]{options with{Exit=station.Id},options with{Indicator=actor},options with{Timer=options.Timer with{Seconds=0}},options with{Timer=options.Timer with{Seconds=301}},
            options with{Timer=options.Timer with{Key="W"}},options with{Timer=options.Timer with{Key=null,Button=null}},options with{Action=ObjectiveGateAction.ChangeScene,Destination=Guid.NewGuid()}})
        {
            try{blank.InsertTimedPuzzle(scene,invalid);throw new Exception("Invalid timed puzzle accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(blank.Document,original)||blank.CanUndo)throw new Exception("Invalid timed puzzle partially changed graph");
        }
        var competing=new SceneGraphDraft(original,ProjectService.GraphTriggers(scene),targets,ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,40,3000);competing.SetProperties(writer,key,null,1,sessionOperation:"set");
        if(options.SourcesAvailable(scene,competing.Document,targets))throw new Exception("Timed puzzle accepted occupied countdown key");
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,original,existing.Digest);
        var sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window w,string resource)=>w.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Timed wizard graph missing");
            var editor=graph!;Click(Action(editor,"GraphRecipes"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Timed wizard modal missing");
            var modal=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));
            try
            {
                Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=11;
                var mode=Find<ComboBox>(modal,"SwitchPuzzleMode");var insert=Find<Button>(modal,"GraphRecipeInsert");
                if(mode.SelectedIndex!=0||insert.IsEnabled)throw new Exception("Existing binary wizard default changed");
                mode.SelectedIndex=1;await Until(()=>Find<TextBox>(modal,"SwitchPuzzleSeconds").IsEffectivelyVisible&&!Find<TextBox>(modal,"SwitchPuzzleOn").IsEffectivelyVisible,"Timed wizard mode not explicit");
                void Choose(string name,Guid id){var list=Find<ComboBox>(modal,name);list.SelectedItem=list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D")));}
                Choose("SwitchPuzzleStation",station.Id);Choose("SwitchPuzzleLamp",lamp.Id);Choose("SwitchPuzzleExit",exit.Id);Choose("SwitchPuzzleButton",button.Id);
                Find<ComboBox>(modal,"SwitchPuzzleKey").SelectedItem="E";Find<TextBox>(modal,"SwitchPuzzleState").Text=key;var seconds=Find<TextBox>(modal,"SwitchPuzzleSeconds");
                seconds.Text="0";await Until(()=>!insert.IsEnabled,"Timed wizard accepted zero seconds");seconds.Text="301";await Until(()=>!insert.IsEnabled,"Timed wizard accepted oversized countdown");
                seconds.Text="6";Find<TextBox>(modal,"SwitchPuzzleStart").Text=options.Timer.StartText;Find<TextBox>(modal,"SwitchPuzzleExpired").Text=options.Timer.EndText;
                Find<TextBox>(modal,"SwitchPuzzleBlocked").Text=options.Blocked;
                mode.SelectedIndex=0;await Until(()=>Find<TextBox>(modal,"SwitchPuzzleOn").IsEffectivelyVisible&&!seconds.IsEffectivelyVisible,"Binary mode changed after timed selection");
                mode.SelectedIndex=1;await Until(()=>seconds.IsEffectivelyVisible&&seconds.Text=="6"&&Find<TextBox>(modal,"SwitchPuzzleState").Text==key,"Timed mode lost authored settings");
                await Until(()=>insert.IsEnabled&&new[]{station.Id,lamp.Id,exit.Id,button.Id}.All(id=>Find<TextBlock>(modal,"SwitchPuzzlePreview").Text!.Contains(id.ToString("D")))&&
                    Find<TextBlock>(modal,"SwitchPuzzlePreview").Text!.Contains(key),"Timed wizard exact preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"timed-puzzle-wizard");Click(insert);await Until(()=>!modal.IsVisible,"Timed wizard did not insert");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Timed puzzle Undo missing");
            var before=await ProjectService.ReadSceneGraphSourceAsync(project,scene);if(before?.Digest!=source.Digest)throw new Exception("Timed puzzle wrote before Save");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Timed puzzle not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Timed puzzle Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Timed puzzle save failed");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Timed puzzle saved graph missing");
        var draft=new SceneGraphDraft(saved.Document,ProjectService.GraphTriggers(scene),targets,ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var timer=draft.TimedActivationEdits(scene).Single();var gate=draft.ObjectiveGateEdits(scene).Single();
        if(timer.Trigger!=station.Id||timer.RemainingKey!=key||timer.Seconds!=6||timer.Button!=button.Id||timer.Key!="E"||gate.Trigger!=exit.Id||gate.Threshold!=1||gate.Key!=key||
            gate.Action!=ObjectiveGateAction.Win||saved.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==lamp.Id)!=2||
            draft.SwitchPuzzleEdits(scene).Length!=0||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Timed wizard lost timer editability, exact mode, scene or gate identity");
        var link=draft.LinkedTimedPuzzle(scene,timer)??throw new Exception("Timed linked puzzle edit not recognized");
        var revisedFeedback=link.Initial with{Key="J",Hint="Вернитесь к пульту.",Success="Маршрут завершён!"};
        var revisedValues=new TimedActivationEditValues(8,"Восемь секунд!","Время вышло.",revisedFeedback);
        if(draft.ApplyTimedActivationEdit(scene,timer,timer.Initial with{Puzzle=link.Initial})||draft.CanUndo)throw new Exception("Timed linked no-op mutated graph");
        try{draft.ApplyTimedActivationEdit(scene,timer,revisedValues with{Puzzle=revisedFeedback with{Key="W"}});throw new Exception("Timed linked movement key accepted");}catch(InvalidOperationException){}
        string runtime=Path.Combine(root.FullName,"TimedPuzzleEditRuntime"),parent=Path.Combine(root.FullName,"TimedPuzzleEditOld"),saves=Path.Combine(root.FullName,"TimedPuzzleEditSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string Data(string exe)=>Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        string data=Data(await ProjectService.ExportGameAsync(runtime,parent,project,scene));var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        int oldSeconds;byte[] oldSlot;
        string slotPath=Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>Displays(L("RelayCount")+"0"),"Timed puzzle old game missing");
            Move(PhysicalKey.D,true);await Until(()=>Marker(actor) is {} p&&Marker(station.Id) is {} st&&Center(p)>=Center(st)&&Displays(options.Timer.NearPrompt),"Timed puzzle old station missing");Move(PhysicalKey.D,false);
            Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id));
            await Until(()=>Displays(L("RelayCount")+"6"),"Timed puzzle old activation");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().Session.Any(v=>v.Key==key&&v.Value>=4),"Timed puzzle old checkpoint missing");Move(PhysicalKey.D,false);
            oldSeconds=auto.Load().Session.Single(v=>v.Key==key).Value;oldSlot=File.ReadAllBytes(slotPath);
        }finally{game.Close();}
        await ShowProjectAsync(project);var editing=ShowSceneGraphAsync();GraphEditorWindow? editWindow=null;
        try
        {
            await Until(()=>(editWindow=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Timed linked graph missing");
            var editor=editWindow!;Click(Action(editor,"GraphMoreTools"));var launch=Find<Button>(editor,"GraphTimedActivationEditButton");
            await Until(()=>launch.IsEffectivelyVisible&&launch.IsEnabled,"Timed linked editor unavailable");Click(launch);
            await Until(()=>editor.OwnedWindows.OfType<TimedActivationEditWindow>().Any(w=>w.IsVisible),"Timed linked modal missing");
            var modal=editor.OwnedWindows.OfType<TimedActivationEditWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Find<Button>(modal,"TimedEditApply");if(apply.IsEnabled)throw new Exception("Timed linked implicit apply");
                Find<TextBox>(modal,"TimedEditSeconds").Text="8";Find<TextBox>(modal,"TimedEditStart").Text=revisedValues.StartText;Find<TextBox>(modal,"TimedEditEnd").Text=revisedValues.EndText;
                Find<ComboBox>(modal,"TimedPuzzleEditKey").SelectedItem="J";Find<TextBox>(modal,"TimedPuzzleEditHint").Text=revisedFeedback.Hint;Find<TextBox>(modal,"TimedPuzzleEditSuccess").Text=revisedFeedback.Success;
                await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"TimedEditPreview").Text!.Contains(exit.Id.ToString("D"))&&Find<TextBlock>(modal,"TimedEditPreview").Text!.Contains(revisedFeedback.Success),"Timed linked preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"timed-puzzle-linked-edit");Click(apply);await Until(()=>!modal.IsVisible,"Timed linked apply did not close");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Timed linked Undo missing");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Timed linked not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Timed linked Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Timed linked Save failed");await editing;
        }finally{if(editWindow?.IsVisible==true)editWindow.Close(false);await editing;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Timed linked revised graph missing");
        var next=new SceneGraphDraft(revised.Document,ProjectService.GraphTriggers(scene),targets,ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var after=next.TimedActivationEdits(scene).Single();var afterLink=next.LinkedTimedPuzzle(scene,after)??throw new Exception("Timed linked re-edit not recognized");
        var touched=new[]{timer.StartValue,timer.StartMessage,timer.EndMessage,link.KeyNode!.Value,link.Prompt,link.Gate.Failure,link.Gate.Success}.ToHashSet();
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>touched.Contains(n.Id)?saved.Document.Nodes.Single(old=>old.Id==n.Id):n).ToArray()};
        if(after.Seconds!=8||after.Key!="J"||afterLink.Initial!=revisedFeedback||afterLink.Lamp!=lamp.Id||afterLink.Gate.Entry!=gate.Entry||!saved.Bytes.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Timed linked edit changed unrelated graph");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Timed wizard F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int n=0;n<ticks;n++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX;
            double Y()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionY;
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int n=0;n<260&&!done()&&!world.GameEnded;n++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Timed wizard F5 route not reached");}
            if(world.SessionState.Read(key)!=0||world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible)throw new Exception("Timed wizard initial state");
            Walk(3,()=>X()>=-210);world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);if(world.SessionState.Read(key)!=0)throw new Exception("Timed linked old key still active");
            world.SetGraphKey("J",true);Step(16);world.SetGraphKey("J",false);
            if(world.SessionState.Read(key)!=8||!world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible)throw new Exception("Timed wizard activation failed");
            Walk(3,()=>X()>=-130);Walk(0,()=>Y()<=-85);Walk(3,()=>world.GameWon);
            if(world.SessionState.Read(key)<1||world.GameLost)throw new Exception("Timed wizard F5 gated exit failed");
        }finally{StopRuntime();}
        string revisedParent=Path.Combine(root.FullName,"TimedPuzzleEditNew");Directory.CreateDirectory(revisedParent);
        data=Data(await ProjectService.ExportGameAsync(runtime,revisedParent,project,scene));RuntimePreviewWindow? opened=null;
        var startup=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        try
        {
            startup.Show();Click(Find<Button>(startup,"GameLaunchContinue"));game=opened??throw new Exception("Timed linked old Continue missing");
            await Until(()=>Displays(L("RelayCount")+oldSeconds),"Timed linked old countdown reset to new duration");
            if(!oldSlot.SequenceEqual(File.ReadAllBytes(slotPath)))throw new Exception("Timed linked old save rewritten");
            Move(PhysicalKey.W,true);await Until(()=>Marker(actor) is {} p&&Marker(exit.Id) is {} e&&Canvas.GetTop(p)+p.Height*.5<=Canvas.GetTop(e)+e.Height*.5,"Timed linked upper route missing");Move(PhysicalKey.W,false);
            Move(PhysicalKey.D,true);await Until(()=>Displays(revisedFeedback.Success),"Timed linked old session failed edited exit");Move(PhysicalKey.D,false);
        }finally{opened?.Close();if(startup.IsVisible)startup.Close();}
    }


    /// <summary>Author a proximity countdown via the real picker, verify exact timer events and play/reload exported Data.</summary>
    private async Task VerifyTimedActivationRecipeAsync(DirectoryInfo root)
    {
        const string key="Timer.Remaining",occupied="Timer.Other",startText="Время пошло",endText="Срок истёк",caption="Осталось: ";
        const int seconds=5;
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Активация по времени");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var lever=Zone("Таймер",60);var checkpoint=Zone("Точка рядом",72,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Запустить",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var text=new HudText{Id=Guid.NewGuid(),Text=caption,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,lever,checkpoint]}),
            new HudDocument{Version=1,Texts=[text],Buttons=[button]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var initial=SceneGraphDraft.Create("Таймер",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var start=initial.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var continuation=initial.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        var writer=initial.AddNode(GraphNodeTypes.CommandSessionInt,600,300);initial.SetProperties(writer,occupied,null,1,sessionOperation:"set");
        initial.Connect(start,"out",writer);initial.Connect(writer,"out",continuation);
        var original=initial.Document;var settings=new TimedActivationSettings(key,seconds,startText,endText,"E",button.Id);
        foreach(var invalid in new[]{settings with{RemainingKey=occupied},settings with{Seconds=0},settings with{Seconds=301},settings with{Key=null,Button=null},settings with{RemainingKey=CollectibleScriptSettings.FlagKey(lever.Id)}})
        {
            try{initial.AttachTimedActivation(scene,lever,invalid);throw new Exception("Invalid timed activation accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(initial.Document,original))throw new Exception("Invalid timed activation changed graph");
        }
        await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="TimedActivation");
        if(preset.Unavailable(scene,lever,false,false) is not null||preset.Unavailable(scene,player,false,false) is null||preset.Unavailable(scene,checkpoint,false,false) is null)
            throw new Exception("Timed activation catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(lever.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<200&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Timed activation picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=12;
            var apply=Find<Button>("TriggerScriptApply");var resource=Find<TextBox>("TriggerTimedKey");var duration=Find<TextBox>("TriggerTimedSeconds");
            await Until(()=>resource.IsEffectivelyVisible&&!Find<TextBox>("TriggerProgressGain").IsEffectivelyVisible,"Timed activation exposes unrelated settings");
            resource.Text=key;duration.Text=seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            Find<TextBox>("TriggerTimedStart").Text=startText;Find<TextBox>("TriggerTimedEnd").Text=endText;
            var buttons=Find<ComboBox>("TriggerTimedButton");buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
            await Until(()=>apply.IsEnabled,"Valid timed activation unavailable");
            resource.Text=occupied;await Until(()=>!apply.IsEnabled,"Timed activation accepted existing writer");
            resource.Text=key;await Until(()=>apply.IsEnabled,"Timed activation key not restored");
            duration.Text="301";await Until(()=>!apply.IsEnabled,"Timed activation accepted excessive duration");
            duration.Text=seconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerTimedPreview").Text is {} preview&&preview.Contains(key)&&preview.Contains(seconds.ToString())&&
                preview.Contains(startText)&&preview.Contains(endText)&&preview.Contains(button.Id.ToString("D")),"Timed activation preview insufficient");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Timed activation picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Timed activation graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Timed activation missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Timed activation not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Timed activation redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Timed activation graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Timed activation graph missing");
        if(authored.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.Timer)!=1||
            authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)||
            !TimedActivationSettings.OccupiedKeys(scene,authored.Document).SetEquals(new[]{key,occupied}))
            throw new Exception("Timed activation generated unexpected writes/terminal");
        var session=new GraphSessionState();var instance=authored.Compiled.Instantiate(session:session);instance.Start();
        int expired=0;
        void Tick(int ticks){for(int i=0;i<ticks;i++)foreach(var due in instance.AdvanceTimerTick())if(instance.FireTimer(due,GraphCompiler.MaxNodes).Message==endText)expired++;}
        Tick(120);if(session.Read(key)!=0||session.Count!=1)throw new Exception("Idle timer wrote shared state");
        instance.ClickUi(button.Id,GraphCompiler.MaxNodes);if(session.Read(key)!=0)throw new Exception("Timed activation outside input started");
        session.TryWrite(key,int.MinValue);Tick(60);if(session.Read(key)!=int.MinValue)throw new Exception("Timed activation decremented negative state");
        instance.Enter(lever.Id);instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(session.Read(key)!=5)throw new Exception("Timed activation did not start");
        Tick(59);if(session.Read(key)!=5)throw new Exception("Timed activation decremented early");
        instance.ClickUi(button.Id,GraphCompiler.MaxNodes);Tick(1);
        if(session.Read(key)!=4)throw new Exception("Timed activation active input reset phase");
        instance.Exit(lever.Id);Tick(240);if(session.Read(key)!=0||expired!=1)throw new Exception("Timed activation outside countdown or exact expiration failed");
        Tick(120);if(session.Read(key)!=0||expired!=1)throw new Exception("Timed activation expiration repeated");
        instance.Enter(lever.Id);instance.KeyChanged("E",false,GraphCompiler.MaxNodes);instance.ClickUi(button.Id,GraphCompiler.MaxNodes);
        if(session.Read(key)!=5)throw new Exception("Timed activation did not restart after expiry via HUD");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Timed activation F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void Expect(int value){if(world.SessionState.Read(key)!=value||world.GameEnded)throw new Exception("Timed activation F5 mismatch "+value+"/"+world.SessionState.Read(key));}
            Press();Expect(0);Walk(3,60);Press();Expect(5);Step(60);Expect(4);
            await Task.Delay(200);Expect(4);
            Press();Expect(4);Walk(3,20);var saved=world.CaptureCheckpoint()??throw new Exception("Timed activation checkpoint missing");
            if(saved.Zone!=checkpoint.Id||saved.SharedState?.Read(key)!=4)throw new Exception("Timed activation checkpoint value");
            Step(240);Expect(0);if(world.LogicStatus!=endText)throw new Exception("Timed activation F5 expiration message");
            Press();Expect(0);Walk(1,20);world.QueueHudClick(button.Id);Step(1);Expect(5);
            if(saved.SharedState.Read(key)!=4)throw new Exception("Timed activation rewrote checkpoint snapshot");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"TimedRuntimeFixture"),parent=Path.Combine(root.FullName,"TimedExport"),saves=Path.Combine(root.FullName,"TimedSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool TimeIs(int value)=>Displays(caption+value);
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        int restoredSeconds=0;
        try
        {
            SmallWindow();await Until(()=>TimeIs(0),"Timed activation standalone initial HUD");
            Click();await Until(()=>Displays(L("ScriptTimedOutside"))&&TimeIs(0),"Timed activation standalone outside input");
            Move(true);await Until(()=>Displays(settings.NearPrompt),"Timed activation standalone zone unreachable");Move(false);
            Click();await Until(()=>TimeIs(5)&&Displays(startText),"Timed activation standalone start");
            await Until(()=>TimeIs(4),"Timed activation standalone first decrement");
            Click();await Until(()=>TimeIs(4)&&Displays(L("ScriptTimedAlready")),"Timed activation standalone active reset");
            Move(true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Timed activation standalone autosave missing");Move(false);
            restoredSeconds=auto.Load().Session.Single(v=>v.Key==key).Value;
            if(restoredSeconds is <2 or >4)throw new Exception("Timed activation standalone autosave remaining value");
        }finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>TimeIs(0),"Timed activation standalone reopen fresh state");
            game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});game.UpdateLayout();
            var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;
            var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Timed activation standalone auto load unavailable");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>TimeIs(restoredSeconds),"Timed activation standalone restored whole seconds");
            await Until(()=>Displays(settings.NearPrompt),"Timed activation standalone restore did not reconstruct nearby zone");
            Click();await Until(()=>Displays(L("ScriptTimedAlready")),"Timed activation standalone restored active input");
            await Until(()=>TimeIs(0)&&Displays(endText),"Timed activation standalone restored expiration");
            Click();await Until(()=>TimeIs(5)&&Displays(startText),"Timed activation standalone nearby restart after expiry");
            CaptureTestWindow(game,"timed-activation-restored-small");
        }finally{game.Close();}
    }

    /// <summary>Play the generated recovery puzzle in the actual editor and exported game, including checkpoint reopen.</summary>
    /// <summary>Actual graph recipe picker, atomic insertion, deterministic fractional pose cycles and exported animation.</summary>
    private async Task VerifyDecorativeMotionRecipeAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        const string sprite="Assets/Sprites/crystal.png";
        var project=await _projectService.CreateAsync(root.FullName,"Движущийся декор");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Sprite(string name,double x,double y,double angle=0)=>ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,y,angle,1,1)),sprite);
        var horizontal=Sprite("Горизонталь",-130.375,-30.125,17.25);
        var vertical=Sprite("Вертикаль",0.125,-30.375,4.125);
        var rotation=Sprite("Поворот",130.375,-30.125,33.25);
        var player=Sprite("Игрок",0,120);var physical=SceneBox2D.Write(Sprite("Коллайдер",120,120),new SceneBox2D(8,8));
        var parent=Sprite("Родитель",-130,120);var child=Sprite("Дочерний",-90,120) with{ParentId=parent.Id};
        var preDecor=new SceneDecorBehaviour("rotate",20,0).Write(Sprite("Готовое поведение",80,120));
        scene=new ScenePlayer(player.Id,80).Write(SceneCamera.Default.Write(scene with{Entities=[horizontal,vertical,rotation,player,physical,parent,child,preDecor]}));
        await _projectService.SaveSceneAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Движение",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            transformTargets:ProjectService.GraphTransformTargets(scene));
        var original=New();var source=await ProjectService.SaveSceneGraphAsync(project,scene,original.Document,null);
        var csharp=SceneCSharpBehaviour.Write(Sprite("C#",200,0),new("Game.Decor"));
        var edge=Sprite("Граница",9999.5,0);
        var guardScene=scene with{Entities=[..scene.Entities,csharp,edge]};
        if(!DecorativeMotionRecipeSettings.AvailableTargets(guardScene,original.Document).Select(e=>e.Id).ToHashSet().SetEquals([horizontal.Id,vertical.Id,rotation.Id,edge.Id])||
            new DecorativeMotionRecipeSettings(edge.Id,DecorativeMotionAxis.Horizontal,10,60,true).TargetAvailable(guardScene,original.Document))
            throw new Exception("Decor motion eligibility/boundary failed");
        try{original.InsertDecorativeMotionRecipe(scene,new(physical.Id,DecorativeMotionAxis.Horizontal,20,60,true));throw new Exception("Decor motion accepted physical target");}
        catch(InvalidOperationException){}
        if(original.CanUndo||!ReferenceEquals(original.Document,source.Document)&&!GraphJson.Serialize(original.Document).SequenceEqual(source.Bytes))
            throw new Exception("Decor motion invalid request changed source");
        var tiny=New();tiny.InsertDecorativeMotionRecipe(scene,new(horizontal.Id,DecorativeMotionAxis.Horizontal,1,600,true));
        if(DecorativeMotionRecipeSettings.AvailableTargets(scene,tiny.Document).Any(e=>e.Id==horizontal.Id))
            throw new Exception("Decor motion model did not exclude an inserted writer");
        int addedNodes=tiny.Document.Nodes.Length-original.Document.Nodes.Length;
        var tinyInstance=tiny.Compile().Instantiate();tinyInstance.Start();int tinySum=0,nonzero=0;
        for(int tick=1;tick<=600;tick++)
        {
            foreach(var timer in tinyInstance.AdvanceTimerTick())foreach(var command in tinyInstance.FireTimer(timer,GraphCompiler.MaxNodes).Commands)
            {if(command.Value==0||command.SecondaryValue!=0)throw new Exception("Decor motion zero or wrong-axis dispatch");tinySum+=command.Value;nonzero++;}
            int expected=tick<=300?10*tick/300:10-10*(tick-300)/300;
            if(tinySum!=expected)throw new Exception("Decor motion sparse sub-tenth step distribution wrong");
        }
        if(nonzero!=20)throw new Exception("Decor motion sparse step count wrong");
        var sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> ready,string error){for(int i=0;i<220&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        Button Action(Window editor,string key)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Decor motion editor missing");
            var editor=graph!;Click(Action(editor,"GraphMoreTools"));
            int Cards()=>Find<ScrollViewer>(editor,"GraphCanvasScroll").GetVisualDescendants().OfType<Border>().Count(b=>b.Tag is Guid&&b.Parent is Canvas);
            await Until(()=>Cards()==original.Document.Nodes.Length,"Decor motion initial graph cards missing");
            var remaining=new HashSet<Guid>{horizontal.Id,vertical.Id,rotation.Id};
            async Task<Window> Open()
            {
                await Until(()=>editor.IsEnabled,"Decor motion owner not re-enabled");
                Click(Action(editor,"GraphRecipes"));await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Decor motion recipe missing");
                var dialog=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));Find<ComboBox>(dialog,"GraphRecipeChoice").SelectedIndex=10;return dialog;
            }
            void Configure(Window dialog,Guid target,int axis,int amp,int period,bool positive)
            {
                var choice=Find<ComboBox>(dialog,"DecorMotionTarget");choice.SelectedItem=choice.Items.Cast<object>().Single(o=>o.ToString()!.Contains(target.ToString("D")));
                Find<ComboBox>(dialog,"DecorMotionAxis").SelectedIndex=axis;Find<ComboBox>(dialog,"DecorMotionDirection").SelectedIndex=positive?0:1;
                Find<TextBox>(dialog,"DecorMotionAmplitude").Text=amp.ToString();Find<TextBox>(dialog,"DecorMotionPeriod").Text=period.ToString();
            }
            var modal=await Open();
            try
            {
                var choices=Find<ComboBox>(modal,"DecorMotionTarget");if(choices.Items.Count!=3)throw new Exception("Decor motion target catalog incorrect");
                Configure(modal,horizontal.Id,0,17,60,true);var apply=Find<Button>(modal,"GraphRecipeInsert");await Until(()=>apply.IsEnabled,"Decor motion valid setup disabled");
                Find<TextBox>(modal,"DecorMotionPeriod").Text="31";await Until(()=>!apply.IsEnabled,"Decor motion accepted odd period");
                Find<TextBox>(modal,"DecorMotionPeriod").Text="60";await Until(()=>apply.IsEnabled&&Find<TextBlock>(modal,"DecorMotionPreview").Text!.Contains(horizontal.Id.ToString("D")),"Decor motion preview missing");
                Click(Find<Button>(modal,"GraphRecipeCancel"));await Until(()=>!modal.IsVisible,"Decor motion cancel missing");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action(editor,"GraphUndo").IsEnabled)throw new Exception("Decor motion cancel changed history");
            async Task Insert(Guid target,int axis,int amp,int period,bool positive,int expectedTargets)
            {
                int before=Cards();
                var dialog=await Open();
                try
                {
                    var choices=Find<ComboBox>(dialog,"DecorMotionTarget").Items.Cast<object>().Select(o=>o.ToString()??"").ToArray();
                    if(choices.Length!=expectedTargets||remaining.Count!=expectedTargets||remaining.Any(id=>!choices.Any(label=>label.Contains(id.ToString("D")))))
                        throw new Exception("Decor motion duplicate writer not filtered: expected "+string.Join(", ",remaining)+"; actual "+string.Join(", ",choices));
                    Configure(dialog,target,axis,amp,period,positive);var insert=Find<Button>(dialog,"GraphRecipeInsert");await Until(()=>insert.IsEnabled,"Decor motion insert unavailable");
                    if(expectedTargets==3)CaptureTestWindow(dialog,"decor-motion-recipe");
                    Click(insert);
                    // ShowDialog closure precedes the awaiting recipe handler's private graph commit and Refresh.
                    // Wait for the owner's actual new cards before opening the next recipe against that draft.
                    await Until(()=>!dialog.IsVisible&&editor.IsEnabled&&Cards()==before+addedNodes,"Decor motion recipe graph commit missing (expected "+(before+addedNodes)+" cards)");
                    remaining.Remove(target);
                }finally{if(dialog.IsVisible)dialog.Close();}
            }
            await Insert(horizontal.Id,0,17,60,true,3);
            await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Decor motion missing undo");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled&&Cards()==original.Document.Nodes.Length,"Decor motion not one undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled&&Cards()==original.Document.Nodes.Length+addedNodes,"Decor motion redo missing");
            await Insert(vertical.Id,1,19,60,false,2);await Insert(rotation.Id,2,23,60,false,1);
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Decor motion save missing");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Decor motion saved graph absent");
        if(saved.Document.Nodes.Count(n=>GraphNodeTypes.IsTransformCommand(n.NodeTypeId))!=3||
            DecorativeMotionRecipeSettings.AvailableTargets(scene,saved.Document).Length!=0||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Decor motion changed source pose or failed writer guard");
        var motions=new[]{(horizontal,DecorativeMotionAxis.Horizontal,17,true),(vertical,DecorativeMotionAxis.Vertical,19,false),(rotation,DecorativeMotionAxis.Rotation,23,false)};
        static int Offset(int amplitude,int phase)=>phase<=30?amplitude*10*phase/30:amplitude*10-amplitude*10*(phase-30)/30;
        var instance=saved.Compiled.Instantiate();instance.Start();var sums=motions.ToDictionary(m=>m.Item1.Id,_=>0);
        for(int tick=1;tick<=120;tick++)
        {
            foreach(var timer in instance.AdvanceTimerTick())foreach(var command in instance.FireTimer(timer,GraphCompiler.MaxNodes).Commands)
            {
                if(command.EntityId is not Guid id||!sums.ContainsKey(id))throw new Exception("Decor motion command target wrong");
                var setting=motions.Single(m=>m.Item1.Id==id);
                if(command.Kind!=(setting.Item2==DecorativeMotionAxis.Rotation?GraphGameCommandKind.Rotate2D:GraphGameCommandKind.Translate2D)||
                    setting.Item2==DecorativeMotionAxis.Vertical&&command.Value!=0||setting.Item2==DecorativeMotionAxis.Horizontal&&command.SecondaryValue!=0)
                    throw new Exception("Decor motion command axis wrong");
                sums[id]+=setting.Item2==DecorativeMotionAxis.Vertical?command.SecondaryValue:command.Value;
            }
            foreach(var m in motions)
                if(sums[m.Item1.Id]!=(m.Item4?1:-1)*Offset(m.Item3,tick%60))throw new Exception("Decor motion integer cycle drift");
        }
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(80);
            var world=_runtimeService??throw new Exception("Decor motion F5 missing");world.SetPreviewFocus(true);
            void Step(int count){for(int i=0;i<count;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            int Phase(Guid id)=>world.InspectLogic()!.Variables.Single(v=>v.Name==L("GraphDecorMotionPhase")+" "+id.ToString("N")).Value;
            void Near(double a,double b){if(Math.Abs(a-b)>0.0001)throw new Exception("Decor motion native fractional pose drift "+a+" != "+b);}
            void Check()
            {
                var frame=world.CaptureSnapshot();
                foreach(var m in motions)
                {
                    var before=ForgeSceneTransform2D.Read(m.Item1);var actual=frame.Single(e=>e.Id==m.Item1.Id).Transform;
                    double delta=(m.Item4?1:-1)*Offset(m.Item3,Phase(m.Item1.Id))/10.0;
                    Near(actual.PositionX,before.PositionX+(m.Item2==DecorativeMotionAxis.Horizontal?delta:0));
                    Near(actual.PositionY,before.PositionY+(m.Item2==DecorativeMotionAxis.Vertical?delta:0));
                    Near(actual.RotationDegrees,before.RotationDegrees+(m.Item2==DecorativeMotionAxis.Rotation?delta:0));
                    Near(actual.ScaleX,before.ScaleX);Near(actual.ScaleY,before.ScaleY);
                }
                if(world.InspectLogic()?.Error is not null)throw new Exception("Decor motion F5 graph fault");
            }
            for(int i=0;i<120;i++){Check();Step(1);}Check();
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"DecorMotionRuntime"),export=Path.Combine(root.FullName,"DecorMotionExport"),saves=Path.Combine(root.FullName,"DecorMotionSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(export);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,export,project,scene))!,"Data","Project.forgeproj");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=640;game.Height=420;game.Show();
            Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible&&b.Child is Image{Source:not null});
            await Until(()=>motions.All(m=>Marker(m.Item1.Id) is not null),"Decor motion standalone markers missing");
            double X(Border b)=>Canvas.GetLeft(b)+b.Width*.5;double Y(Border b)=>Canvas.GetTop(b)+b.Height*.5;
            double Angle(Border b)=>(b.RenderTransform as Avalonia.Media.RotateTransform)?.Angle??0;
            var xs=new List<double>();var ys=new List<double>();var angles=new List<double>();
            for(int i=0;i<100;i++)
            {
                xs.Add(X(Marker(horizontal.Id)!));ys.Add(Y(Marker(vertical.Id)!));angles.Add(Angle(Marker(rotation.Id)!));await Task.Delay(20);
            }
            if(xs.Max()-xs.Min()<5||ys.Max()-ys.Min()<5||angles.Max()-angles.Min()<15)throw new Exception("Decor motion standalone cycle not rendered");
            CaptureTestWindow(game,"decor-motion-play");
        }finally{game.Close();}
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Decor motion preview/export wrote authored pose");
    }

    private async Task VerifyRecoveryStationTemplateAsync(DirectoryInfo root)
    {
        const string energy="Station.Energy",parts="Station.Parts",module="Station.Module",power="Station.Power";
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Recovery station",template,recoveryStation:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var hud=SceneHud.Read(scene);
        var goal=hud.Texts.Single(t=>t.Text==L("RecoveryInitial")).Id;
        var button=hud.Buttons.Single(b=>b.Text==L("RecoveryToggle"));
        var craftButton=hud.Buttons.Single(b=>b.Text==L("RecoveryCraft"));
        var lamp=scene.Entities.Single(e=>e.Name==L("RecoveryLamp"));
        var charge=scene.Entities.Single(e=>e.Name==L("RecoveryCharge"));
        var repair=scene.Entities.Single(e=>e.Name==L("RecoveryRepair"));
        var console=scene.Entities.Single(e=>e.Name==L("RecoverySwitch"));
        var spare=scene.Entities.Single(e=>e.Name==L("RecoveryParts"));
        var save=scene.Entities.Single(e=>e.Name==L("RecoveryCheckpoint"));
        var actor=ScenePlayer.Read(scene).Id;
        var gate=new CompositeGateSettings(module,1,power,1,L("RecoveryBlocked"),ObjectiveGateAction.Win);
        var toggle=new SharedSwitchSettings(power,L("RecoveryPowerOn"),L("RecoveryPowerOff"),"E",button.Id);
        var craft=new CraftingSettings(energy,5,parts,2,module,1,L("RecoveryCraftComplete"),"Q",craftButton.Id);
        if(scene.Name!=L("TemplateRecoveryStation")||!SceneCheckpointAutosave.Read(scene)||
            !ProjectTemplateCatalog.Describe("TemplateRecoveryStationOption",scene.Name,true).Matches("recovery")||
            !SceneGameBriefing.Read(scene).HasContent)
            throw new Exception("Recovery station missing catalog metadata, briefing or autosave");
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Recovery F5 missing");
            await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX;
            void Walk(Func<bool> done,string error,int direction=3)
            {
                world.SetMovementKey(direction,true);
                for(int i=0;i<260&&!done()&&!world.GameEnded;i++)Step(1);
                world.SetMovementKey(direction,false);if(!done())throw new Exception(error);
            }
            string Goal()=>world.Hud.Texts.Single(t=>t.Id==goal).Text;
            bool Lamp()=>world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible;
            bool WorldState(int e,int s,int m,int p)=>world.SessionState.Read(energy)==e&&world.SessionState.Read(parts)==s&&world.SessionState.Read(module)==m&&world.SessionState.Read(power)==p;
            void Press(string key){world.SetGraphKey(key,true);Step(1);world.SetGraphKey(key,false);Step(16);}
            Step(60);if(!WorldState(0,0,0,0)||Lamp()||Goal()!=L("RecoveryInitial"))throw new Exception("Recovery F5 initial state");
            Press("E");Press("Q");if(!WorldState(0,0,0,0))throw new Exception("Recovery F5 remote switch/craft");
            // Skip the charging stop on the first pass, proving parts alone cannot be spent.
            Walk(()=>X()>=-25&&world.LogicStatus==craft.NearPrompt,"Recovery F5 workshop unreachable");
            int partial=world.SessionState.Read(energy);
            if(partial>=5||!WorldState(partial,2,0,0))throw new Exception("Recovery F5 partial charge/parts incorrect");
            Press("Q");if(!WorldState(partial,2,0,0)||world.LogicStatus!=craft.Missing(energy,5)+partial)
                throw new Exception("Recovery F5 incomplete craft spent parts");
            Walk(()=>X()<=-195&&world.LogicStatus==L("RecoveryChargeEnter"),"Recovery F5 charge zone unreachable",1);
            Step(180);if(!WorldState(5,2,0,0)||Goal()!=L("RecoveryMakeModule"))throw new Exception("Recovery F5 charge/goal");
            Walk(()=>X()>=-25&&world.LogicStatus==craft.NearPrompt,"Recovery F5 return to workshop");
            world.SetGraphKey("Q",true);Step(16);world.SetGraphKey("Q",false);Step(16);
            if(!WorldState(0,0,1,0)||Goal()!=L("RecoveryReady"))throw new Exception("Recovery F5 crafting/module/goal");
            Press("Q");if(!WorldState(0,0,1,0))throw new Exception("Recovery F5 repeated crafting changed stock");
            Walk(()=>X()>=65&&world.LogicStatus==toggle.NearPrompt,"Recovery F5 console unreachable");
            Press("E");if(!WorldState(0,0,1,1)||!Lamp()||Goal()!=L("RecoveryFullyReady"))throw new Exception("Recovery F5 power/lamp/goal");
            Press("E");if(!WorldState(0,0,1,0)||Lamp()||Goal()!=L("RecoveryReady"))throw new Exception("Recovery F5 off feedback");
            Walk(()=>world.LogicStatus==gate.FailurePrefix(true)+"0","Recovery F5 missing-power exit did not reject");
            if(world.GameEnded)throw new Exception("Recovery F5 incorrect victory");
            Walk(()=>X()<=65&&world.LogicStatus==toggle.NearPrompt,"Recovery F5 return to console",1);
            world.QueueHudClick(button.Id);Step(16);
            if(!WorldState(0,0,1,1)||!Lamp()||Goal()!=L("RecoveryFullyReady"))throw new Exception("Recovery F5 HUD switch");
            Walk(()=>world.GameWon,"Recovery F5 final condition unreachable");
            var snapshot=world.CaptureCheckpoint()??throw new Exception("Recovery F5 missing checkpoint");
            if(world.GameLost||Goal()!=L("RecoveryVictory")||snapshot.Zone!=save.Id||
                snapshot.SharedState?.Read(energy)!=0||snapshot.SharedState.Read(parts)!=0||snapshot.SharedState.Read(module)!=1||snapshot.SharedState.Read(power)!=1)
                throw new Exception("Recovery F5 victory/captured state");
        }
        finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"RecoveryRuntime"),parent=Path.Combine(root.FullName,"RecoveryExport"),saves=Path.Combine(root.FullName,"RecoverySaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        RuntimePreviewWindow? opened=null;
        Window launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        if(launch is RuntimePreviewWindow)throw new Exception("Recovery standalone briefing missing");
        try
        {
            launch.Show();if(auto.Exists())throw new Exception("Recovery standalone published checkpoint before start");
            CaptureTestWindow(launch,"recovery-station-briefing");
            launch.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchNew").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }finally{if(launch.IsVisible)launch.Close();}
        var game=opened??throw new Exception("Recovery standalone did not start");
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int e,int s,int m,int p)=>Displays(L("RecoveryEnergyCount")+e)&&Displays(L("RecoveryPartsCount")+s)&&Displays(L("RecoveryModuleCount")+m)&&Displays(L("RecoveryPowerCount")+p);
        Border? Marker(Guid? id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool At(Guid id)=>Marker(actor) is {} player&&Marker(id) is {} zone&&Center(player)>=Center(zone);
        bool LampVisible()=>Marker(lamp.Id)?.Child is Image{Source:not null};
        // Check real visible sprite ordering at an overlapping interaction, not merely authored layer metadata.
        bool RobotOver(Guid id)=>Marker(actor) is {Child:Image{Source:not null}} player&&Marker(id) is {Child:Image{Source:not null}} zone&&
            player.GetVisualParent() is Canvas canvas&&ReferenceEquals(zone.GetVisualParent(),canvas)&&
            Math.Abs(Center(player)-Center(zone))<(player.Width+zone.Width)*.5&&
            Math.Abs(Canvas.GetTop(player)+player.Height*.5-Canvas.GetTop(zone)-zone.Height*.5)<(player.Height+zone.Height)*.5&&
            player.ZIndex==zone.ZIndex&&canvas.Children.IndexOf(player)>canvas.Children.IndexOf(zone);
        async Task Until(Func<bool> ok,string error){for(int i=0;i<220&&!ok();i++)await Task.Delay(40);if(!ok())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Click(Guid buttonId)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==buttonId).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        async Task WalkRight(Func<bool> ready,string error){Move(true);try{await Until(ready,error);}finally{Move(false);}}
        try
        {
            await Until(()=>State(0,0,0,0)&&Displays(L("RecoveryInitial"))&&Displays(L("RecoveryLegend")),"Recovery standalone initial HUD");
            if(LampVisible())throw new Exception("Recovery standalone initial lamp");
            Click(button.Id);Click(craftButton.Id);await Task.Delay(100);if(!State(0,0,0,0))throw new Exception("Recovery standalone remote switch/craft");
            await WalkRight(()=>At(charge.Id)&&Displays(L("RecoveryChargeEnter")),"Recovery standalone charge unreachable");
            await Until(()=>State(5,0,0,0)&&Displays(L("RecoveryFindParts")),"Recovery standalone charge/goal");
            await WalkRight(()=>At(repair.Id)&&State(5,2,0,0)&&Displays(craft.NearPrompt),"Recovery standalone workshop unreachable");
            await Until(()=>Displays(L("RecoveryMakeModule"))&&RobotOver(repair.Id),"Recovery standalone crafting objective or player foreground");
            if(Marker(spare.Id) is not null)throw new Exception("Recovery standalone spare pickup not hidden");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"recovery-station-crafting-small");
            Click(craftButton.Id);await Until(()=>State(0,0,1,0)&&Displays(L("RecoveryReady")),"Recovery standalone crafting/module/goal");
            Click(craftButton.Id);await Until(()=>State(0,0,1,0)&&Displays(craft.Missing(energy,5)+"0"),"Recovery standalone repeat denial");
            await WalkRight(()=>At(console.Id)&&Displays(toggle.NearPrompt),"Recovery standalone console unreachable");
            Click(button.Id);await Until(()=>State(0,0,1,1)&&Displays(L("RecoveryFullyReady"))&&LampVisible()&&RobotOver(console.Id),"Recovery standalone power/lamp/goal/player foreground");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"recovery-station-ready-small");
            await WalkRight(()=>auto.Exists()&&auto.Load().ZoneId==save.Id,"Recovery standalone autosave missing");
            var saved=auto.Load();if(saved.Session.Single(v=>v.Key==energy).Value!=0||saved.Session.Single(v=>v.Key==parts).Value!=0||
                saved.Session.Single(v=>v.Key==module).Value!=1||saved.Session.Single(v=>v.Key==power).Value!=1)
                throw new Exception("Recovery standalone autosave incorrect");
        }
        finally{game.Close();}
        opened=null;launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        try
        {
            launch.Show();launch.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            game=opened??throw new Exception("Recovery standalone Continue missing");
            try
            {
                await Until(()=>State(0,0,1,1)&&LampVisible()&&Displays(L("RecoveryFullyReady")),"Recovery standalone autosave restore failed");
                if(Marker(spare.Id) is not null)throw new Exception("Recovery standalone restored pickup visibility incorrect");
                await WalkRight(()=>Displays(L("ScriptObjectiveReached"))&&Displays(L("RecoveryVictory"))&&State(0,0,1,1),"Recovery standalone restored victory failed");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Recovery template or authored source changed while playing/exporting");
    }

    /// <summary>Author a periodic progress zone via real picker, prove fixed-tick/cap semantics, and play F5/exported game.</summary>
    private async Task VerifyProgressZoneRecipeAsync(DirectoryInfo root)
    {
        const string key="Zone.Progress",enterText="Оставайтесь здесь",completeText="Зона заполнена";
        var project=await _projectService.CreateAsync(root.FullName,"Зона накопления");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var zone=Zone("Накопление",60);var insideCheckpoint=Zone("Точка внутри",65,6);var checkpoint=Zone("Точка",100,6);
        var text=new HudText{Id=Guid.NewGuid(),Text="Прогресс: ",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,zone,insideCheckpoint,checkpoint]}),new HudDocument{Version=1,Texts=[text]});
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New()=>SceneGraphDraft.Create("Накопление",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var settings=new ProgressZoneSettings(key,5,2,30,enterText,completeText);
        var empty=New();var original=empty.Document;
        foreach(var invalid in new[]{settings with{CounterKey=CollectibleScriptSettings.FlagKey(zone.Id)},settings with{Gain=6},settings with{IntervalTicks=5},settings with{Target=0}})
        {
            try{empty.AttachProgressZone(scene,zone,invalid);throw new Exception("Invalid progress zone accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(empty.Document,original)||empty.CanUndo)throw new Exception("Invalid progress zone changed draft");
        }
        var preset=MechanicPreset.All.Single(p=>p.Id=="ProgressZone");
        if(preset.Unavailable(scene,zone,false,false) is not null||preset.Unavailable(scene,player,false,false) is null||
            preset.Unavailable(scene,checkpoint,false,false) is null)
            throw new Exception("Progress zone catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(zone.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ok,string error){for(int i=0;i<120&&!ok();i++)await Task.Delay(50);if(!ok())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Progress zone picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=11;
            var apply=Find<Button>("TriggerScriptApply");var resource=Find<TextBox>("TriggerProgressKey");
            var target=Find<TextBox>("TriggerProgressTarget");var gain=Find<TextBox>("TriggerProgressGain");var interval=Find<TextBox>("TriggerProgressInterval");
            await Until(()=>resource.IsEffectivelyVisible&&!Find<ComboBox>("TriggerSwitchKey").IsEffectivelyVisible,"Progress zone exposed input binding");
            resource.Text=key;target.Text="5";gain.Text="2";interval.Text="30";
            Find<TextBox>("TriggerProgressEnter").Text=enterText;Find<TextBox>("TriggerProgressComplete").Text=completeText;
            await Until(()=>apply.IsEnabled,"Progress valid settings unavailable");
            gain.Text="6";await Until(()=>!apply.IsEnabled,"Progress accepted gain above cap");
            gain.Text="2";await Until(()=>apply.IsEnabled,"Progress gain not restored");
            interval.Text="0";await Until(()=>!apply.IsEnabled,"Progress accepted zero interval");
            interval.Text="30";
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerProgressPreview").Text is {} preview&&preview.Contains(key)&&preview.Contains("30")&&preview.Contains(enterText)&&preview.Contains(completeText),"Progress preview missing exact terms");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Progress picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Progress graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Progress missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Progress not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Progress redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Progress graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Progress graph missing");
        if(authored.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.Timer)!=1||
            authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene))
            throw new Exception("Progress generated terminal action or duplicate timer");
        var session=new GraphSessionState();var instance=authored.Compiled.Instantiate(session:session);instance.Start();
        void Tick(int ticks){for(int i=0;i<ticks;i++)foreach(var due in instance.AdvanceTimerTick())instance.FireTimer(due,GraphCompiler.MaxNodes);}
        Tick(30);if(session.Read(key)!=0||session.Count!=0)throw new Exception("Progress outside allocated a key");
        instance.Enter(zone.Id);Tick(29);if(session.Read(key)!=0)throw new Exception("Progress early timer");
        Tick(1);if(session.Read(key)!=2)throw new Exception("Progress exact interval");
        instance.Exit(zone.Id);Tick(90);if(session.Read(key)!=2)throw new Exception("Progress outside changed state");
        instance.Enter(zone.Id);Tick(30);if(session.Read(key)!=4)throw new Exception("Progress resume failed");
        Tick(30);if(session.Read(key)!=5)throw new Exception("Progress cap overshot");
        Tick(60);if(session.Read(key)!=5)throw new Exception("Progress cap repeated");
        session.TryWrite(key,int.MaxValue);Tick(30);if(session.Read(key)!=int.MaxValue)throw new Exception("Progress reduced higher state");
        session.TryWrite(key,int.MinValue);Tick(30);if(session.Read(key)!=int.MinValue+2)throw new Exception("Progress overflow safety");
        PreviewCheckpoint? insideSnapshot=null;
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Progress F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Expect(int value){if(world.SessionState.Read(key)!=value||world.GameEnded)throw new Exception("Progress F5 mismatch "+value+"/"+world.SessionState.Read(key));}
            Step(60);Expect(0);Walk(3,60);
            for(int i=0;i<30&&world.SessionState.Read(key)==0;i++)Step(1);
            Expect(2);
            insideSnapshot=world.CaptureCheckpoint()??throw new Exception("Progress inside checkpoint missing");
            if(insideSnapshot.Zone!=insideCheckpoint.Id)throw new Exception("Progress wrong inside checkpoint");
            Walk(1,20);Step(90);Expect(2);
            Walk(3,20);Step(100);Expect(5);
            Walk(3,40);Step(30);Expect(5);
            var captured=world.CaptureCheckpoint()??throw new Exception("Progress checkpoint missing");
            if(captured.SharedState?.Read(key)!=5)throw new Exception("Progress checkpoint mismatch");
        }finally{StopRuntime();}
        // A restored checkpoint retains shared progress, but local presence is reconstructed from
        // actual overlap with the separate progress trigger; it must not wait for a new key or re-entry.
        var saved=insideSnapshot??throw new Exception("Progress checkpoint snapshot unavailable");
        int savedValue=saved.SharedState?.Read(key)??0;
        using(var restored=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,player,60,
            SceneMovementKeys.Read(scene),saved,authored.Compiled,SceneHud.Read(scene)))
        {
            restored.SetPaused(true);restored.SetPreviewFocus(true);
            if(restored.SessionState.Read(key)!=savedValue)throw new Exception("Progress restored shared value mismatch");
            for(int i=0;i<31;i++)restored.Step();
            int expected=Math.Min(5,savedValue+2);
            if(restored.SessionState.Read(key)!=expected)throw new Exception("Progress checkpoint did not reconstruct presence");
            restored.SetMovementKey(1,true);for(int i=0;i<20;i++)restored.Step();restored.SetMovementKey(1,false);
            for(int i=0;i<60;i++)restored.Step();
            if(restored.SessionState.Read(key)!=expected)throw new Exception("Progress restored world continued outside");
        }
        string runtimePath=Path.Combine(root.FullName,"ProgressRuntimeFixture"),parent=Path.Combine(root.FullName,"ProgressExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtimePath);
        var exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"ProgressSaves"));
        try
        {
            game.Show();
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==t);
            void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
            await Until(()=>Displays("Прогресс: 0"),"Progress exported initial HUD");
            Move(true);await Until(()=>Displays(enterText),"Progress exported zone unreachable");Move(false);
            await Until(()=>Displays("Прогресс: 5")&&Displays(completeText),"Progress exported cap unreachable");
            await Task.Delay(650);if(!Displays("Прогресс: 5"))throw new Exception("Progress exported cap repeated");
        }finally{game.Close();}
    }


    /// <summary>Exercise a shared-state toggle through the real recipe picker, native F5 and exported Data.</summary>
    private async Task VerifySharedSwitchRecipeAsync(DirectoryInfo root)
    {
        const string state="Puzzle.Power",on="Энергия включена",off="Энергия выключена";
        var project=await _projectService.CreateAsync(root.FullName,"Общий переключатель");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var toggle=Zone("Рычаг",60);var checkpoint=Zone("Точка",100,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Щёлкнуть",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var text=new HudText{Id=Guid.NewGuid(),Text="Энергия: ",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=state}};
        var hud=new HudDocument{Version=1,Texts=[text],Buttons=[button]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,toggle,checkpoint]}),hud);
        await _projectService.SaveSceneAsync(project,scene);
        var preset=MechanicPreset.All.Single(p=>p.Id=="SharedSwitch");
        if(preset.Unavailable(scene,toggle,false,false) is not null||preset.Unavailable(scene,player,false,false) is null)
            throw new Exception("Switch catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(toggle.Id);
        OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ready,string error){for(int i=0;i<120&&!ready();i++)await Task.Delay(50);if(!ready())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Switch picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=9;
            var apply=Find<Button>("TriggerScriptApply");var key=Find<TextBox>("TriggerSwitchState");
            await Until(()=>key.IsEffectivelyVisible&&!Find<TextBox>("TriggerQuestCompletion").IsEffectivelyVisible,"Switch exposes quest flag");
            key.Text=state;Find<TextBox>("TriggerSwitchOn").Text=on;Find<TextBox>("TriggerSwitchOff").Text=off;
            var buttons=Find<ComboBox>("TriggerSwitchButton");buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
            await Until(()=>apply.IsEnabled,"Valid switch unavailable");
            key.Text=CollectibleScriptSettings.FlagKey(toggle.Id);await Until(()=>!apply.IsEnabled,"Switch accepted reserved pickup key");
            key.Text=state;await Until(()=>apply.IsEnabled,"Switch key not restored");
            Find<TextBox>("TriggerSwitchOff").Text=" ";await Until(()=>!apply.IsEnabled,"Switch accepted empty feedback");
            Find<TextBox>("TriggerSwitchOff").Text=off;
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerSwitchPreview").Text is {} preview&&preview.Contains(state)&&preview.Contains(on)&&preview.Contains(off)&&preview.Contains(button.Id.ToString("D")),"Switch preview missing exact terms");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Switch picker not closed");
        } finally { if(picker?.IsVisible==true)picker.Close(); }
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Switch graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Switch missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Switch not a single undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Switch redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Switch graph not saved");
        } finally { if(graph?.IsVisible==true)graph.Close(false); }
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Switch graph missing");
        var operations=authored.Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt).ToArray();
        if(operations.Length!=2||operations.Any(n=>SceneGraphDraft.ReadValue(n,"key")!=state)||
           authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene))
            throw new Exception("Switch generated unexpected state or terminal action");
        var existing=new GraphSessionState();existing.TryWrite(state,-9);
        var instance=authored.Compiled.Instantiate(session:existing);instance.Start();instance.Enter(toggle.Id);
        instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(existing.Read(state)!=0)throw new Exception("Switch nonzero normalization failed");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Switch F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void Expect(int value){if(world.SessionState.Read(state)!=value||world.GameEnded)throw new Exception("Switch F5 mismatch "+value);}
            Press();Expect(0);world.SetMovementKey(3,true);Step(60);world.SetMovementKey(3,false);Expect(0);
            world.SetGraphKey("E",true);Step(8);Expect(1);world.SetGraphKey("E",false);Step(1);
            if(!world.QueueHudClick(button.Id))throw new Exception("Switch HUD input not bound");Step(1);Expect(0);Press();Expect(1);
            world.SetMovementKey(3,true);Step(40);world.SetMovementKey(3,false);Press();Expect(1);
            var captured=world.CaptureCheckpoint()??throw new Exception("Switch checkpoint missing");
            if(captured.SharedState?.Read(state)!=1)throw new Exception("Switch checkpoint state mismatch");
            world.SetMovementKey(1,true);Step(40);world.SetMovementKey(1,false);Press();Expect(0);
            if(captured.SharedState.Read(state)!=1)throw new Exception("Switch mutated checkpoint snapshot");
        }finally{StopRuntime();}
        string runtimePath=Path.Combine(root.FullName,"SwitchRuntimeFixture"),parent=Path.Combine(root.FullName,"SwitchExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtimePath);
        var exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"SwitchSaves"));
        try
        {
            game.Show();
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==t);
            void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
            void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays("Энергия: 0"),"Switch exported initial HUD");
            Click();await Until(()=>Displays(EditorLocalization.Get("ScriptSwitchOutside")),"Switch exported outside message");
            Move(true);await Until(()=>Displays(EditorLocalization.Format("ScriptSwitchNearBoth","E")),"Switch exported zone unreachable");Move(false);
            Click();await Until(()=>Displays("Энергия: 1")&&Displays(on),"Switch exported on");
            Click();await Until(()=>Displays("Энергия: 0")&&Displays(off),"Switch exported off");
        }finally{game.Close();}
        await VerifySwitchPuzzleRecipeAsync(root);
    }


    /// <summary>Author three linked puzzle objects through one real modal and play both saved states without custom code.</summary>
    private async Task VerifySwitchPuzzleRecipeAsync(DirectoryInfo root)
    {
        const string key="Puzzle.Power",on="Пульт включён",off="Пульт выключен",blocked="Нужна энергия.",count="Энергия: ",
            newOn="Свет включён",newOff="Свет выключен",newHint="Включите освещение.",newSuccess="Путь открыт!";
        string L(string resource)=>EditorLocalization.Get(resource);
        var project=await _projectService.CreateAsync(root.FullName,"Пульт и выход");
        string folder=Path.GetDirectoryName(project.ProjectFilePath)!,asset="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(folder,"Assets/Sprites"));File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(folder,asset));
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x,double y=0)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,y,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(28,32,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));var station=Zone("Пульт",60);var exit=Zone("Выход",170);var checkpoint=Zone("Точка",110,6);
        var lamp=ForgeSceneSprite2D.Write(Object("Лампа",60,-40),asset);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Пульт",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        var replacementButton=button with{Id=Guid.NewGuid(),Text="Новый пульт",OffsetY=60};
        var text=new HudText{Id=Guid.NewGuid(),Text=count,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=8,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,station,exit,checkpoint,lamp]}),
            new HudDocument{Version=1,Texts=[text],Buttons=[button,replacementButton]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var target=await _projectService.CreateSceneAsync(project,"Соседняя комната");
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);var destinations=ProjectService.GraphSceneTargets(scene,catalog);
        var draft=SceneGraphDraft.Create("Головоломка",ProjectService.GraphTriggers(scene),destinations,ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var original=draft.Document;var options=new SwitchPuzzleSettings(station.Id,lamp.Id,exit.Id,new(key,on,off,"E",button.Id),blocked,ObjectiveGateAction.Win,null);
        foreach(var invalid in new[]{options with{Exit=station.Id},options with{Indicator=player.Id},options with{Exit=checkpoint.Id},options with{Switch=options.Switch with{Key="W"}},options with{Switch=options.Switch with{StateKey=CollectibleScriptSettings.FlagKey(station.Id)}},options with{Action=ObjectiveGateAction.ChangeScene,Destination=Guid.NewGuid()}})
        {
            try{draft.InsertSwitchPuzzle(scene,invalid);throw new Exception("Invalid switch puzzle accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(draft.Document,original)||draft.CanUndo)throw new Exception("Invalid puzzle partially committed");
        }
        var competing=new SceneGraphDraft(original,ProjectService.GraphTriggers(scene),destinations,ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var writer=competing.AddNode(GraphNodeTypes.CommandSessionInt,40,3000);competing.SetProperties(writer,key,null,1,sessionOperation:"set");
        if(options.SourcesAvailable(scene,competing.Document,destinations))throw new Exception("Puzzle accepted already controlled key");
        if(!options.SourcesAvailable(scene,original,destinations))throw new Exception("Valid puzzle unavailable");
        // Verify the alternate exact scene outcome using the same ordinary graph compiler, without duplicating GUI routes.
        var alternative=new SceneGraphDraft(original,ProjectService.GraphTriggers(scene),destinations,ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        alternative.InsertSwitchPuzzle(scene,options with{Action=ObjectiveGateAction.ChangeScene,Destination=target.SceneId});
        var instance=alternative.Compile().Instantiate();instance.Start();instance.Enter(station.Id);instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(!instance.Enter(exit.Id).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==target.SceneId))
            throw new Exception("Puzzle alternate target not preserved");
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,original,null);
        var sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        await ShowProjectAsync(project);var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Button Action(Window w,string resource)=>w.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
        try
        {
            await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Puzzle graph unavailable");
            var editor=graph!;Click(Action(editor,"GraphRecipes"));
            await Until(()=>editor.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Puzzle modal unavailable");
            var modal=editor.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));
            try
            {
                Find<ComboBox>(modal,"GraphRecipeChoice").SelectedIndex=11;
                var insert=Find<Button>(modal,"GraphRecipeInsert");if(insert.IsEnabled)throw new Exception("Puzzle implicit choice accepted");
                void Choose(string name,Guid id){var list=Find<ComboBox>(modal,name);list.SelectedItem=list.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D")));}
                Choose("SwitchPuzzleStation",station.Id);Choose("SwitchPuzzleLamp",lamp.Id);Choose("SwitchPuzzleExit",station.Id);
                Find<TextBox>(modal,"SwitchPuzzleState").Text=key;Find<TextBox>(modal,"SwitchPuzzleOn").Text=on;Find<TextBox>(modal,"SwitchPuzzleOff").Text=off;Find<TextBox>(modal,"SwitchPuzzleBlocked").Text=blocked;
                Choose("SwitchPuzzleButton",button.Id);await Until(()=>!insert.IsEnabled,"Puzzle same station/exit accepted");
                Choose("SwitchPuzzleExit",exit.Id);Find<ComboBox>(modal,"SwitchPuzzleKey").SelectedItem="E";
                Choose("SwitchPuzzleDestination",target.SceneId);
                await Until(()=>insert.IsEnabled&&Find<TextBlock>(modal,"SwitchPuzzlePreview").Text!.Contains(target.SceneId.ToString("D")),"Puzzle explicit scene unavailable");
                Find<ComboBox>(modal,"SwitchPuzzleDestination").SelectedIndex=0;
                await Until(()=>insert.IsEnabled&&new[]{station.Id,lamp.Id,exit.Id,button.Id}.All(id=>Find<TextBlock>(modal,"SwitchPuzzlePreview").Text!.Contains(id.ToString("D"))),"Puzzle exact preview missing");
                modal.UpdateLayout();await Task.Delay(100);CaptureTestWindow(modal,"switch-puzzle-preview");Click(insert);await Until(()=>!modal.IsVisible,"Puzzle insert failed");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Puzzle history missing");
            var before=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(before?.Digest!=source.Digest)throw new Exception("Puzzle graph written before Save");
            Click(Action(editor,"GraphUndo"));await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Puzzle not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Puzzle Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Puzzle Save missing");await opening;
        }finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Puzzle saved graph missing");
        SceneGraphDraft EditDraft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),destinations,ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var exact=EditDraft(saved.Document);var shape=exact.SwitchPuzzleEdits(scene).Single();var edit=new SwitchPuzzleEditValues("J",replacementButton.Id,newOn,newOff,newHint,newSuccess);
        if(shape.Station!=station.Id||shape.Lamp!=lamp.Id||shape.Gate.Trigger!=exit.Id||shape.Key!="E"||shape.Button!=button.Id||
            exact.ApplySwitchPuzzleEdit(scene,shape,shape.Initial)||exact.CanUndo)throw new Exception("Puzzle re-edit exact initial/no-op");
        foreach(var invalid in new[]{edit with{Key="W"},edit with{Key=null},edit with{Button=null},edit with{On=""}})
        {
            try{exact.ApplySwitchPuzzleEdit(scene,shape,invalid);throw new Exception("Puzzle invalid re-edit accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(exact.Document,saved.Document)||exact.CanUndo)throw new Exception("Invalid puzzle re-edit changed graph");
        }
        var occupiedDraft=EditDraft(saved.Document);var otherKey=occupiedDraft.AddNode(GraphNodeTypes.KeyDown,40,12000);occupiedDraft.SetProperties(otherKey,"J",null,0);
        occupiedDraft.Connect(otherKey,"out",occupiedDraft.AddNode(GraphNodeTypes.End,320,12000));
        var otherClick=occupiedDraft.AddNode(GraphNodeTypes.UiClick,40,12300);occupiedDraft.SetProperties(otherClick,"",replacementButton.Id,0);
        occupiedDraft.Connect(otherClick,"out",occupiedDraft.AddNode(GraphNodeTypes.End,320,12300));
        var occupied=occupiedDraft.SwitchPuzzleEdits(scene).Single();
        if(occupied.FreeKeys.Contains("J")||occupied.FreeButtons.Contains(replacementButton.Id)||occupied.Accepts(edit))throw new Exception("Puzzle re-edit offered occupied input");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||saved.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==key)!=2||
            saved.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.Win)!=1||saved.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.SetVisible&&SceneGraphDraft.ReadId(n,"entity_id")==lamp.Id)!=2||
            original.Nodes.Any(n=>!saved.Document.Nodes.Any(m=>m.Id==n.Id)))throw new Exception("Puzzle changed existing scene/graph or duplicated actions");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Puzzle F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX;
            bool Lamp()=>world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible;
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<300&&!done()&&!world.GameEnded;i++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Puzzle F5 route not reached");}
            if(Lamp()||world.SessionState.Read(key)!=0)throw new Exception("Puzzle F5 initial state");
            Walk(3,()=>X()>=170);if(world.GameEnded||world.LogicStatus!=options.Gate.FailurePrefix+"0")throw new Exception("Puzzle unpowered gate did not refuse");
            Walk(1,()=>X()<=60);world.SetGraphKey("E",true);Step(16);world.SetGraphKey("E",false);Step(1);
            if(!Lamp()||world.SessionState.Read(key)!=1)throw new Exception("Puzzle F5 toggle on");
            world.QueueHudClick(button.Id);Step(16);if(Lamp()||world.SessionState.Read(key)!=0)throw new Exception("Puzzle F5 toggle off");
            world.QueueHudClick(button.Id);Step(16);if(!Lamp())throw new Exception("Puzzle F5 second activation");
            Walk(3,()=>world.GameWon);if(world.SessionState.Read(key)!=1||world.CaptureCheckpoint()?.SharedState?.Read(key)!=1)throw new Exception("Puzzle F5 win and checkpoint");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"SwitchPuzzleRuntime"),parent=Path.Combine(root.FullName,"SwitchPuzzleExport"),saves=Path.Combine(root.FullName,"SwitchPuzzleSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        bool Lit()=>Marker(lamp.Id)?.Child is Image{Source:not null};
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool At(Guid zone,bool right)=>Marker(player.Id) is {} p&&Marker(zone) is {} z&&(right?Center(p)>=Center(z):Center(p)<=Center(z));
        void Move(PhysicalKey k,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=k});
        void Use(Guid? id=null)=>Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==(id??button.Id)));
        string inactiveSaves=Path.Combine(root.FullName,"SwitchPuzzleInactiveOld");var inactive=CheckpointSaveStore.Autosave(inactiveSaves,exported.ProjectId);
        string Slot(string profile)=>Path.Combine(profile,"ProjectForge","Saves",exported.ProjectId.ToString("N"),"checkpoint-auto.json");
        try
        {
            game.Width=640;game.Height=420;game.Show();await Until(()=>Displays(count+0)&&!Lit(),"Puzzle standalone initial");
            Move(PhysicalKey.D,true);await Until(()=>At(exit.Id,true)&&Displays(options.Gate.FailurePrefix+"0")&&auto.Exists()&&!auto.Load().Session.Any(v=>v.Key==key&&v.Value!=0),"Puzzle standalone unpowered route");Move(PhysicalKey.D,false);inactive.Save(auto.Load());
        }finally{game.Close();}
        RuntimePreviewWindow? opened=null;
        Window Launch()=>RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        var launch=Launch();
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Puzzle inactive Continue missing");
            await Until(()=>Displays(count+0)&&!Lit(),"Puzzle inactive state not restored");
            Move(PhysicalKey.A,true);await Until(()=>At(station.Id,false)&&Displays(options.Switch.NearPrompt),"Puzzle standalone return to station");Move(PhysicalKey.A,false);
            Use();await Until(()=>Displays(count+1)&&Lit(),"Puzzle standalone on");
            Move(PhysicalKey.D,true);await Until(()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id&&auto.Load().Session.Any(v=>v.Key==key&&v.Value==1),"Puzzle active checkpoint");Move(PhysicalKey.D,false);
        }finally{opened?.Close();if(launch.IsVisible)launch.Close();}
        byte[] oldActive=File.ReadAllBytes(Slot(saves)),oldInactive=File.ReadAllBytes(Slot(inactiveSaves));
        // Reconfigure the actual puzzle after both old on/off checkpoints already exist.
        await ShowProjectAsync(project);var editing=ShowSceneGraphAsync();GraphEditorWindow? editWindow=null;
        try
        {
            await Until(()=>(editWindow=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Puzzle re-edit graph missing");
            var editor=editWindow!;Click(Action(editor,"GraphMoreTools"));
            var launchEdit=Find<Button>(editor,"GraphSwitchPuzzleEditButton");await Until(()=>launchEdit.IsEffectivelyVisible&&launchEdit.IsEnabled,"Puzzle re-edit unavailable");Click(launchEdit);
            await Until(()=>editor.OwnedWindows.OfType<SwitchPuzzleEditWindow>().Any(w=>w.IsVisible),"Puzzle re-edit modal missing");
            var modal=editor.OwnedWindows.OfType<SwitchPuzzleEditWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Find<Button>(modal,"SwitchPuzzleEditApply");if(apply.IsEnabled)throw new Exception("Puzzle re-edit implicit changes");
                var newKey=Find<ComboBox>(modal,"SwitchPuzzleEditKey");var newButton=Find<ComboBox>(modal,"SwitchPuzzleEditButton");
                if(newKey.Items.Cast<object>().Any(x=>x.ToString()=="W"))throw new Exception("Puzzle offered movement key");
                newKey.SelectedItem="J";newButton.SelectedItem=newButton.Items.Cast<object>().Single(x=>x.ToString()!.Contains(replacementButton.Id.ToString("D")));
                Find<TextBox>(modal,"SwitchPuzzleEditOn").Text=newOn;Find<TextBox>(modal,"SwitchPuzzleEditOff").Text=newOff;
                Find<TextBox>(modal,"SwitchPuzzleEditHint").Text=newHint;Find<TextBox>(modal,"SwitchPuzzleEditSuccess").Text=newSuccess;
                await Until(()=>apply.IsEnabled&&new[]{station.Id,lamp.Id,exit.Id,button.Id,replacementButton.Id}.All(id=>Find<TextBlock>(modal,"SwitchPuzzleEditPreview").Text!.Contains(id.ToString("D"))),"Puzzle re-edit preview missing identities");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"switch-puzzle-edit-preview");Click(apply);await Until(()=>!modal.IsVisible,"Puzzle re-edit close missing");
            }finally{if(modal.IsVisible)modal.Close();}
            await Until(()=>editor.IsEnabled&&Action(editor,"GraphUndo").IsEnabled,"Puzzle re-edit Undo missing");Click(Action(editor,"GraphUndo"));
            await Until(()=>!Action(editor,"GraphUndo").IsEnabled&&Action(editor,"GraphRedo").IsEnabled,"Puzzle re-edit not one Undo");
            Click(Action(editor,"GraphRedo"));await Until(()=>Action(editor,"GraphUndo").IsEnabled,"Puzzle re-edit Redo missing");
            Click(Action(editor,"SaveNow"));await Until(()=>!editor.IsVisible,"Puzzle re-edit Save missing");await editing;
        }finally{if(editWindow?.IsVisible==true)editWindow.Close(false);await editing;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Puzzle revised graph missing");
        var revisedShape=EditDraft(revised.Document).SwitchPuzzleEdits(scene).Single();
        var touched=new[]{shape.KeyNode!.Value,shape.ButtonNode!.Value,shape.Prompt,shape.OnNode,shape.OffNode,shape.Gate.Failure,shape.Gate.Success}.ToHashSet();
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>touched.Contains(n.Id)?saved.Document.Nodes.Single(old=>old.Id==n.Id):n).ToArray()};
        if(revisedShape.Initial!=edit||revisedShape.Entry!=shape.Entry||revisedShape.Lamp!=shape.Lamp||revisedShape.Gate.Entry!=shape.Gate.Entry||
            revisedShape.StateKey!=key||revisedShape.Gate.Threshold!=1||!saved.Bytes.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Puzzle re-edit changed state/shape or unrelated graph");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());var world=_runtimeService??throw new Exception("Puzzle revised F5 absent");await Task.Delay(80);world.SetPreviewFocus(true);
            void StepEdit(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            world.SetMovementKey(3,true);for(int i=0;i<180&&world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX<60;i++)StepEdit(1);world.SetMovementKey(3,false);
            world.SetGraphKey("E",true);StepEdit(1);world.SetGraphKey("E",false);world.QueueHudClick(button.Id);StepEdit(16);
            if(world.SessionState.Read(key)!=0)throw new Exception("Puzzle old F5 bindings still active");
            world.SetGraphKey("J",true);StepEdit(16);world.SetGraphKey("J",false);if(world.SessionState.Read(key)!=1||!world.CaptureSnapshot().Single(e=>e.Id==lamp.Id).Visible)throw new Exception("Puzzle revised F5 activation");
            world.QueueHudClick(replacementButton.Id);StepEdit(16);if(world.SessionState.Read(key)!=0)throw new Exception("Puzzle revised F5 HUD not bound");
        }finally{StopRuntime();}
        string revisedParent=Path.Combine(root.FullName,"SwitchPuzzleRevised");Directory.CreateDirectory(revisedParent);
        data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,revisedParent,project,scene))!,"Data","Project.forgeproj");
        opened=null;launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},inactiveSaves);
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Puzzle old inactive Continue missing");
            await Until(()=>Displays(count+0)&&!Lit(),"Puzzle old inactive state changed");
            if(!oldInactive.SequenceEqual(File.ReadAllBytes(Slot(inactiveSaves))))throw new Exception("Puzzle old inactive save rewritten");
            Move(PhysicalKey.A,true);await Until(()=>At(station.Id,false)&&Displays(revisedShape.Near(edit)),"Puzzle revised station prompt absent");Move(PhysicalKey.A,false);
            Use(button.Id);await Task.Delay(80);if(!Displays(count+0))throw new Exception("Puzzle old standalone HUD still active");
            Use(replacementButton.Id);await Until(()=>Displays(count+1)&&Displays(newOn)&&Lit(),"Puzzle new standalone HUD not active");
        }finally{opened?.Close();if(launch.IsVisible)launch.Close();}
        opened=null;launch=Launch();
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Puzzle active Continue missing");
            await Until(()=>Displays(count+1)&&Lit(),"Puzzle active state and lamp missing");
            if(!oldActive.SequenceEqual(File.ReadAllBytes(Slot(saves))))throw new Exception("Puzzle old active save rewritten");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"switch-puzzle-restored-small");
            Move(PhysicalKey.D,true);await Until(()=>Displays(newSuccess),"Puzzle standalone restored gate did not win");Move(PhysicalKey.D,false);
        }finally{opened?.Close();if(launch.IsVisible)launch.Close();}
        var afterPlay=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||afterPlay is null||!revised.Bytes.SequenceEqual(afterPlay.Bytes))
            throw new Exception("Puzzle play/export modified authored sources");
    }


    /// <summary>Exercise the separate exchange recipe from its real picker through native F5 and exported Data.</summary>
    /// <summary>Actual no-code two-resource crafting: exact inputs, all-or-none transaction, repeat, save and standalone continuation.</summary>
    /// <summary>Actual two-way storage picker, atomic capacity/stock guards, fixed-step and saved standalone round trip.</summary>
    private async Task VerifyStorageTransferAsync(DirectoryInfo root)
    {
        const string carry="Inventory.Parts",stored="Storage.Parts";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Хранилище");
        var scene=await _projectService.LoadMainSceneAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;const string sprite="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(ForgeSceneEntity e,int action=0,int width=20)=>SceneBox2D.Write(e,new SceneBox2D(width,32,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var item=Zone(ForgeSceneSprite2D.Write(Object("Детали",25),sprite));var extra=Zone(ForgeSceneSprite2D.Write(Object("Запас", -35),sprite));
        var station=Zone(Object("Хранилище",75),width:28);var checkpoint=Zone(Object("Точка",120),6);
        HudText Text(string text,string key,double y)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=260,Height=28,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        HudButton MakeHudButton(string text,int x)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,Width=125,Height=36,FontSize=17,Color="#FFFFFF",Background="#205040"};
        var deposit=MakeHudButton("Положить",150);var withdraw=MakeHudButton("Забрать",12);
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,item,extra,station,checkpoint]}),
            new HudDocument{Version=1,Texts=[Text("С собой: ",carry,8),Text("В сундуке: ",stored,40)],Buttons=[deposit,withdraw]}),true);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Сундук",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        draft.AttachPersistentCollectible(item,new(carry,4,"Собрано: "));draft.AttachPersistentCollectible(extra,new(carry,2,"Собрано: "));
        await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var settings=new StorageTransferSettings(carry,stored,2,4,3,"E",deposit.Id,"Q",withdraw.Id);
        if(!settings.SourcesAvailable(scene,station,draft.Document)||
            (settings with{WithdrawKey="E"}).IsValid||(settings with{WithdrawButton=deposit.Id}).IsValid||
            (settings with{StoredKey=carry}).IsValid||(settings with{StoredCapacity=1}).IsValid)
            throw new Exception("Storage transfer input/capacity guard wrong");
        var preset=MechanicPreset.All.Single(p=>p.Id=="StorageTransfer");
        if(preset.Unavailable(scene,station,false,false) is not null||preset.Unavailable(scene,player,false,false) is null)
            throw new Exception("Storage transfer catalog eligibility wrong");
        byte[] sourceScene=File.ReadAllBytes(scene.SceneFilePath);
        async Task Until(Func<bool> done,string error){for(int i=0;i<220&&!done();i++)await Task.Delay(40);if(!done())throw new Exception(error);}
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Window w,string name)where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        await ShowProjectAsync(project);project=_currentProject!;RefreshHierarchy(station.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
        TriggerScriptPickerWindow? picker=null;await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Storage picker missing");
        try
        {
            var dialog=picker!;Find<ComboBox>(dialog,"TriggerScriptRecipe").SelectedIndex=17;
            Find<TextBox>(dialog,"TriggerStorageCarry").Text=carry;Find<TextBox>(dialog,"TriggerStorageStored").Text=stored;
            Find<TextBox>(dialog,"TriggerStorageCarryCap").Text="4";Find<TextBox>(dialog,"TriggerStorageStoredCap").Text="3";Find<TextBox>(dialog,"TriggerStorageAmount").Text="2";
            var b1=Find<ComboBox>(dialog,"TriggerStorageDepositButton");var b2=Find<ComboBox>(dialog,"TriggerStorageWithdrawButton");
            b1.SelectedItem=b1.Items.Cast<object>().Single(o=>o.ToString()!.Contains(deposit.Id.ToString("D")));
            b2.SelectedItem=b2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(withdraw.Id.ToString("D")));
            var apply=Find<Button>(dialog,"TriggerScriptApply");await Until(()=>apply.IsEnabled,"Storage valid picker unavailable");
            b2.SelectedItem=b2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(deposit.Id.ToString("D")));await Until(()=>!apply.IsEnabled,"Storage duplicate button accepted");
            b2.SelectedItem=b2.Items.Cast<object>().Single(o=>o.ToString()!.Contains(withdraw.Id.ToString("D")));
            Find<TextBox>(dialog,"TriggerStorageCarryCap").Text="1";await Until(()=>!apply.IsEnabled,"Storage accepted too-small capacity");
            Find<TextBox>(dialog,"TriggerStorageCarryCap").Text="4";await Until(()=>apply.IsEnabled&&new[]{carry,stored,deposit.Id.ToString("D"),withdraw.Id.ToString("D")}.All(s=>Find<TextBlock>(dialog,"TriggerStoragePreview").Text!.Contains(s)),"Storage exact preview missing");
            CaptureTestWindow(dialog,"storage-transfer-picker");Click(apply);await Until(()=>!dialog.IsVisible,"Storage picker not closed");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Storage graph missing");
        try
        {
            var editor=graph!;Button Action(string key)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
            Click(Action("GraphUndo"));await Until(()=>!Action("GraphUndo").IsEnabled&&Action("GraphRedo").IsEnabled,"Storage not one Undo");
            Click(Action("GraphRedo"));await Until(()=>Action("GraphUndo").IsEnabled,"Storage redo missing");
            Click(Action("SaveNow"));await Until(()=>!editor.IsVisible,"Storage graph save missing");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Storage graph absent");
        if(authored.Document.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&(SceneGraphDraft.ReadValue(n,"key")==carry||SceneGraphDraft.ReadValue(n,"key")==stored))!=6||
            authored.Document.Nodes.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene))
            throw new Exception("Storage generated unexpected shared writes or terminal");
        var quota=new GraphSessionState();quota.TryWrite(carry,4);
        for(int i=0;i<GraphSessionState.MaxKeys-1;i++)quota.TryWrite("Storage.Fill"+i,0);
        var instance=authored.Compiled.Instantiate(session:quota);instance.Start();instance.Enter(station.Id);
        try{instance.KeyChanged("E",true,GraphCompiler.MaxNodes);throw new Exception("Storage quota failed to deny transfer");}
        catch(GraphDiagnosticException){}
        if(quota.Read(carry)!=4||quota.Read(stored)!=0)throw new Exception("Storage quota spent partial stock");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(80);
            var world=_runtimeService??throw new Exception("Storage F5 missing");world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            double X()=>world.CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX;
            void Walk(int direction,Func<bool> done){world.SetMovementKey(direction,true);for(int i=0;i<350&&!done();i++)Step(1);world.SetMovementKey(direction,false);if(!done())throw new Exception("Storage F5 route unreachable");}
            void State(int a,int b){if(world.SessionState.Read(carry)!=a||world.SessionState.Read(stored)!=b)throw new Exception("Storage F5 stock incorrect "+a+"/"+b);}
            void Press(string key){world.SetGraphKey(key,true);Step(1);world.SetGraphKey(key,false);Step(1);}
            Press("E");Press("Q");State(0,0);Walk(3,()=>X()>=75);State(4,0);
            Press("Q");State(4,0);if(world.LogicStatus!=settings.Missing(false))throw new Exception("Storage empty withdrawal missing denial");
            world.SetGraphKey("E",true);Step(8);State(2,2);world.SetGraphKey("E",false);Step(1);
            Press("E");State(2,2);if(world.LogicStatus!=settings.Full(true))throw new Exception("Storage deposit capacity denial wrong");
            Press("Q");State(4,0);world.QueueHudClick(deposit.Id);Step(1);State(2,2);
            Walk(1,()=>X()<=-35);State(4,2);Walk(3,()=>X()>=75);Press("Q");State(4,2);
            if(world.LogicStatus!=settings.Full(false))throw new Exception("Storage carry capacity denial wrong");
            Walk(3,()=>X()>=120);var capture=world.CaptureCheckpoint()??throw new Exception("Storage F5 checkpoint missing");
            if(capture.SharedState?.Read(carry)!=4||capture.SharedState.Read(stored)!=2)throw new Exception("Storage F5 snapshot wrong");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"StorageRuntime"),parentPath=Path.Combine(root.FullName,"StorageExport"),saves=Path.Combine(root.FullName,"StorageSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parentPath);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parentPath,project,scene))!,"Data","Project.forgeproj");
        var auto=CheckpointSaveStore.Autosave(saves,project.ProjectId);var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool Stocks(int a,int b)=>Displays("С собой: "+a)&&Displays("В сундуке: "+b);
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool Near(bool right)=>Marker(player.Id) is {} p&&Marker(station.Id) is {} s&&(right?Center(p)>=Center(s):Center(p)<=Center(s));
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        async Task WalkGame(PhysicalKey key,Func<bool> ready,string error){Move(key,true);try{await Until(ready,error);}finally{Move(key,false);}}
        void ClickHud(Guid id)=>Click(game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id));
        try
        {
            game.Show();await Until(()=>Stocks(0,0),"Storage standalone initial missing");
            ClickHud(deposit.Id);await Until(()=>Displays(L("ScriptStorageOutside"))&&Stocks(0,0),"Storage standalone outside guard");
            await WalkGame(PhysicalKey.D,()=>Stocks(4,0)&&Near(true)&&Displays(settings.NearPrompt),"Storage standalone station not reached");
            ClickHud(deposit.Id);await Until(()=>Stocks(2,2)&&Displays(settings.Success(true)),"Storage standalone deposit wrong");
            ClickHud(deposit.Id);await Until(()=>Stocks(2,2)&&Displays(settings.Full(true)),"Storage standalone capacity denial");
            await WalkGame(PhysicalKey.D,()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Storage standalone checkpoint missing");
        }finally{game.Close();}
        RuntimePreviewWindow? opened=null;
        var launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        try
        {
            launch.Show();Click(Find<Button>(launch,"GameLaunchContinue"));game=opened??throw new Exception("Storage Continue missing");
            try
            {
                await Until(()=>Stocks(2,2),"Storage restored stocks wrong");
                await WalkGame(PhysicalKey.A,()=>Near(false)&&Displays(settings.NearPrompt),"Storage restored station missing");
                ClickHud(withdraw.Id);await Until(()=>Stocks(4,0)&&Displays(settings.Success(false)),"Storage restored withdrawal wrong");
                ClickHud(withdraw.Id);await Until(()=>Stocks(4,0)&&Displays(settings.Missing(false)),"Storage restored empty guard missing");
                ClickHud(deposit.Id);await Until(()=>Stocks(2,2),"Storage restored redeposit wrong");
                await WalkGame(PhysicalKey.A,()=>Stocks(4,2),"Storage extra pickup missing");
                await WalkGame(PhysicalKey.D,()=>Near(true)&&Displays(settings.NearPrompt),"Storage restored return missing");
                ClickHud(withdraw.Id);await Until(()=>Stocks(4,2)&&Displays(settings.Full(false)),"Storage carry limit denied incorrectly");
                CaptureTestWindow(game,"storage-transfer-full-carry");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        // Rebalance the exact existing station after a genuine original-session checkpoint.
        string autoFile=Path.Combine(saves,"ProjectForge","Saves",project.ProjectId.ToString("N"),"checkpoint-auto.json");
        var oldBytes=File.ReadAllBytes(autoFile);
        var originalSave=auto.Load();
        if(originalSave.Session.Single(v=>v.Key==carry).Value!=2||originalSave.Session.Single(v=>v.Key==stored).Value!=2)
            throw new Exception("Storage edit old checkpoint stock mismatch");
        var beforeEdit=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Storage edit source absent");
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var oldShape=Draft(beforeEdit.Document).StorageTransferEdits(scene).Single();
        if(oldShape.Initial!=settings)throw new Exception("Storage edit recognized settings wrong");
        var custom=beforeEdit.Document with{Nodes=beforeEdit.Document.Nodes.Select(n=>n.Id==oldShape.Deposit.Limit?n with
        {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){["value"]=System.Text.Json.JsonSerializer.SerializeToElement(2)}}:n).ToArray()};
        if(Draft(custom).StorageTransferEdits(scene).Length!=0)throw new Exception("Storage edit accepted customized capacity");
        var privateDraft=Draft(beforeEdit.Document);var privateShape=privateDraft.StorageTransferEdits(scene).Single();
        var unlimited=settings with{CarryCapacity=null,StoredCapacity=null};
        if(!privateDraft.ApplyStorageTransferEdit(scene,privateShape,unlimited)||privateDraft.StorageTransferEdits(scene).Single().Initial!=unlimited)
            throw new Exception("Storage edit unlimited round trip wrong");
        privateDraft.Undo(false);if(privateDraft.CanUndo||!ReferenceEquals(privateDraft.Document,beforeEdit.Document))throw new Exception("Storage edit unlimited not one Undo");
        var updated=settings with{Amount=1,CarryCapacity=3,StoredCapacity=1};
        var opening=ShowSceneGraphAsync();GraphEditorWindow? editGraph=null;
        try
        {
            await Until(()=>(editGraph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Storage edit graph missing");
            var editor=editGraph!;Button Action(string key)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
            Click(Action("GraphMoreTools"));var editButton=Find<Button>(editor,"GraphStorageTransferEditButton");
            async Task<StorageTransferEditWindow> OpenEdit()
            {
                Click(editButton);await Until(()=>editor.OwnedWindows.OfType<StorageTransferEditWindow>().Any(w=>w.IsVisible),"Storage edit modal missing");
                return editor.OwnedWindows.OfType<StorageTransferEditWindow>().Single(w=>w.IsVisible);
            }
            void Configure(StorageTransferEditWindow dialog)
            {
                Find<TextBox>(dialog,"StorageEditAmount").Text="1";Find<TextBox>(dialog,"StorageEditCarryCap").Text="3";Find<TextBox>(dialog,"StorageEditStoredCap").Text="1";
            }
            var modal=await OpenEdit();
            try
            {
                var apply=Find<Button>(modal,"StorageEditApply");if(apply.IsEnabled)throw new Exception("Storage edit no-op enabled");
                Configure(modal);await Until(()=>apply.IsEnabled,"Storage edit valid unavailable");
                Find<TextBox>(modal,"StorageEditAmount").Text="2";await Until(()=>!apply.IsEnabled,"Storage edit accepted insufficient capacity");
                Click(Find<Button>(modal,"StorageEditReset"));await Until(()=>!apply.IsEnabled&&Find<TextBox>(modal,"StorageEditAmount").Text=="2","Storage edit reset missing");
                Click(Find<Button>(modal,"StorageEditCancel"));await Until(()=>!modal.IsVisible&&editor.IsEnabled,"Storage edit cancel missing");
            }finally{if(modal.IsVisible)modal.Close();}
            if(Action("GraphUndo").IsEnabled)throw new Exception("Storage edit cancel changed history");
            modal=await OpenEdit();
            try
            {
                Configure(modal);var apply=Find<Button>(modal,"StorageEditApply");
                await Until(()=>apply.IsEnabled&&new[]{carry,stored,deposit.Id.ToString("D"),withdraw.Id.ToString("D")}.All(key=>Find<TextBlock>(modal,"StorageEditPreview").Text!.Contains(key))&&
                    Find<TextBlock>(modal,"StorageEditChanges").Text!.Contains("2 → 1"),"Storage edit exact preview missing");
                modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"storage-transfer-edit");
                Click(apply);await Until(()=>!modal.IsVisible&&editor.IsEnabled&&Action("GraphUndo").IsEnabled,"Storage edit commit missing");
            }finally{if(modal.IsVisible)modal.Close();}
            var unchanged=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Storage edit source disappeared");
            if(!beforeEdit.Bytes.SequenceEqual(unchanged.Bytes))throw new Exception("Storage edit wrote before Save");
            Click(Action("GraphUndo"));await Until(()=>!Action("GraphUndo").IsEnabled&&Action("GraphRedo").IsEnabled,"Storage edit not one Undo");
            Click(Action("GraphRedo"));await Until(()=>Action("GraphUndo").IsEnabled,"Storage edit redo missing");
            Click(Action("SaveNow"));await Until(()=>!editor.IsVisible,"Storage edit save missing");await opening;
        }finally{if(editGraph?.IsVisible==true)editGraph.Close(false);await opening;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Storage revised source absent");
        var revisedShape=Draft(revised.Document).StorageTransferEdits(scene).Single();
        if(revisedShape.Initial!=updated)throw new Exception("Storage edit saved amounts incorrect");
        var properties=new Dictionary<Guid,string>();
        foreach(var route in new[]{oldShape.Deposit,oldShape.Withdraw})
        {
            foreach(var id in new[]{route.Enough,route.Limit,route.Spend,route.Award})properties.Add(id,"value");
            foreach(var id in new[]{route.Missing,route.Full,route.Success})properties.Add(id,"text");
        }
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>properties.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=beforeEdit.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!beforeEdit.Bytes.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Storage edit changed identities, links or unrelated graph data");
        string revisedData=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parentPath,project,scene))!,"Data","Project.forgeproj");
        opened=null;var revisedLaunch=RuntimePreviewWindow.OpenStandaloneLaunch(revisedData,g=>{opened=g;g.Width=640;g.Height=420;g.Show();},saves);
        try
        {
            revisedLaunch.Show();Click(Find<Button>(revisedLaunch,"GameLaunchContinue"));game=opened??throw new Exception("Storage revised Continue missing");
            try
            {
                await Until(()=>Stocks(2,2),"Storage lower capacity truncated old stock");
                if(!oldBytes.SequenceEqual(File.ReadAllBytes(autoFile)))throw new Exception("Storage edit changed old autoslot on Continue");
                await WalkGame(PhysicalKey.A,()=>Near(false)&&Displays(updated.NearPrompt),"Storage revised station unreachable");
                ClickHud(deposit.Id);await Until(()=>Stocks(2,2)&&Displays(updated.Full(true)),"Storage revised reduced cap accepted excess");
                ClickHud(withdraw.Id);await Until(()=>Stocks(3,1)&&Displays(updated.Success(false)),"Storage revised withdrawal amount wrong");
                ClickHud(withdraw.Id);await Until(()=>Stocks(3,1)&&Displays(updated.Full(false)),"Storage revised carry cap did not deny");
                ClickHud(deposit.Id);await Until(()=>Stocks(3,1)&&Displays(updated.Full(true)),"Storage revised storage cap did not deny");
                if(!oldBytes.SequenceEqual(File.ReadAllBytes(autoFile)))throw new Exception("Storage edit rewrote previous checkpoint");
            }finally{game.Close();}
        }finally{if(revisedLaunch.IsVisible)revisedLaunch.Close();}
        if(!sourceScene.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Storage changed authored scene");
    }

    private async Task VerifyTwoResourceCraftingAsync(DirectoryInfo root)
    {
        const string first="Craft.Wood",second="Craft.Fiber",output="Craft.Kits",success="Набор изготовлен";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Изготовление из двух ресурсов");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(24,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;const string sprite="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var wood=ForgeSceneSprite2D.Write(Zone("Древесина",25),sprite);var bench=Zone("Мастерская",80);
        var fiber=ForgeSceneSprite2D.Write(Zone("Волокно",130),sprite);var checkpoint=Zone("Точка",180,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Изготовить",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=170,Height=40,FontSize=18,Color="#FFFFFF",Background="#205040"};
        HudText Text(string text,string key,double y)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=y,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var hud=new HudDocument{Version=1,Texts=[Text("Древесина: ",first,8),Text("Волокно: ",second,42),Text("Наборы: ",output,76)],Buttons=[button]};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,wood,bench,fiber,checkpoint]}),hud),true);
        await _projectService.SaveSceneAsync(project,scene);
        var draft=SceneGraphDraft.Create("Craft",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        draft.AttachPersistentCollectible(wood,new(first,7,"Собрано: "));draft.AttachPersistentCollectible(fiber,new(second,5,"Собрано: "));
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="TwoResourceCrafting");
        if(preset.Unavailable(scene,bench,false,false) is not null||preset.Unavailable(scene,player,false,false) is null)
            throw new Exception("Craft catalog eligibility wrong");
        await ShowProjectAsync(project);project=_currentProject!;RefreshHierarchy(bench.Id);
        OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Craft picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=16;
            var apply=Find<Button>("TriggerScriptApply");var key1=Find<TextBox>("TriggerCraftFirstKey");var key2=Find<TextBox>("TriggerCraftSecondKey");
            var rewardKey=Find<TextBox>("TriggerCraftOutputKey");
            key1.Text=first;key2.Text=second;rewardKey.Text=output;
            Find<TextBox>("TriggerCraftFirstAmount").Text="3";Find<TextBox>("TriggerCraftSecondAmount").Text="2";Find<TextBox>("TriggerCraftOutputAmount").Text="2";
            Find<TextBox>("TriggerCraftSuccess").Text=success;
            var buttons=Find<ComboBox>("TriggerCraftButton");buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
            await Until(()=>apply.IsEnabled,"Valid craft unavailable");
            key2.Text=first;await Until(()=>!apply.IsEnabled,"Craft accepted duplicate inputs");
            key2.Text=second;rewardKey.Text=second;await Until(()=>!apply.IsEnabled,"Craft accepted output alias");
            rewardKey.Text=output;Find<TextBox>("TriggerCraftOutputAmount").Text="0";await Until(()=>!apply.IsEnabled,"Craft accepted zero output");
            Find<TextBox>("TriggerCraftOutputAmount").Text="2";
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerCraftPreview").Text is {} preview&&preview.Contains(first)&&preview.Contains(second)&&preview.Contains(output)&&preview.Contains(button.Id.ToString("D")),"Craft exact preview missing");
            CaptureTestWindow(picker!,"two-resource-crafting-preview");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Craft picker did not close");
        }finally{if(picker?.IsVisible==true)picker.Close();}
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Craft graph missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");if(!undo.IsEnabled)throw new Exception("Craft missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Craft was not one Undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Craft redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Craft graph not saved");
        }finally{if(graph?.IsVisible==true)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Craft graph absent");
        var own=authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).ToArray();
        if(own.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)||
            own.Count(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt)!=3||
            !own.Where(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt).Select(n=>SceneGraphDraft.ReadValue(n,"key")).ToHashSet().SetEquals([first,second,output]))
            throw new Exception("Craft generated unexpected writes/terminal action");
        void AtomicDenial(int reward,bool quota)
        {
            var state=new GraphSessionState();state.TryWrite(first,7);state.TryWrite(second,5);
            if(quota)for(int i=0;i<GraphSessionState.MaxKeys-2;i++)state.TryWrite("Craft.Fill"+i,0);
            else state.TryWrite(output,reward);
            var instance=authored.Compiled.Instantiate(session:state);instance.Start();instance.Enter(bench.Id);
            if(quota)
            {
                try{instance.KeyChanged("E",true,GraphCompiler.MaxNodes);throw new Exception("Craft quota did not fault");}
                catch(GraphDiagnosticException){}
            }
            else instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
            if(state.Read(first)!=7||state.Read(second)!=5||state.Read(output)!=(quota?0:reward))throw new Exception("Craft denial partially spent resources");
        }
        AtomicDenial(int.MaxValue-1,false);AtomicDenial(0,true);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(100);
            var world=_runtimeService??throw new Exception("Craft F5 missing");world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void WalkF5(int key,int ticks){world.SetMovementKey(key,true);Step(ticks);world.SetMovementKey(key,false);}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void Expect(int a,int b,int c){if(world.SessionState.Read(first)!=a||world.SessionState.Read(second)!=b||world.SessionState.Read(output)!=c||world.GameEnded)throw new Exception("Craft F5 state wrong "+a+"/"+b+"/"+c);}
            Press();Expect(0,0,0);WalkF5(3,80);Expect(7,0,0);Press();Expect(7,0,0);
            if(world.LogicStatus!=EditorLocalization.Format("ScriptCraftMissing",second,2)+"0")throw new Exception("Craft missing second resource message wrong");
            WalkF5(3,50);Expect(7,5,0);WalkF5(1,50);
            world.SetGraphKey("E",true);Step(8);Expect(4,3,2);world.SetGraphKey("E",false);Step(1);
            if(!world.QueueHudClick(button.Id))throw new Exception("Craft HUD input missing");Step(1);Expect(1,1,4);Press();Expect(1,1,4);
            WalkF5(3,100);Press();Expect(1,1,4);
            var captured=world.CaptureCheckpoint()??throw new Exception("Craft F5 checkpoint missing");
            if(captured.SharedState?.Read(first)!=1||captured.SharedState.Read(second)!=1||captured.SharedState.Read(output)!=4)
                throw new Exception("Craft checkpoint wrong");
        }finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"CraftRuntime"),parent=Path.Combine(root.FullName,"CraftExport"),saves=Path.Combine(root.FullName,"CraftSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string data=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        var auto=CheckpointSaveStore.Autosave(saves,project.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsEffectivelyVisible&&label.Text==t);
        bool State(int a,int b,int c)=>Displays("Древесина: "+a)&&Displays("Волокно: "+b)&&Displays("Наборы: "+c);
        void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsEffectivelyVisible);
        static double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool AtBench(bool right)=>Marker(player.Id) is {} p&&Marker(bench.Id) is {} z&&(right?Center(p)>=Center(z):Center(p)<=Center(z))&&Displays(EditorLocalization.Format("ScriptCraftNearBoth","E"));
        async Task Walk(PhysicalKey key,Func<bool> ready,string error){Move(key,true);try{await Until(ready,error);}finally{Move(key,false);}}
        try
        {
            game.Show();await Until(()=>State(0,0,0),"Craft exported initial state missing");
            Click();await Until(()=>Displays(L("ScriptCraftOutside"))&&State(0,0,0),"Craft exported outside guard");
            await Walk(PhysicalKey.D,()=>State(7,0,0)&&AtBench(true),"Craft first approach missing");
            Click();await Until(()=>Displays(EditorLocalization.Format("ScriptCraftMissing",second,2)+"0")&&State(7,0,0),"Craft exported second-resource denial");
            await Walk(PhysicalKey.D,()=>State(7,5,0),"Craft second pickup missing");
            await Walk(PhysicalKey.A,()=>AtBench(false)&&State(7,5,0),"Craft return to station missing");
            Click();await Until(()=>State(4,3,2),"Craft first actual result missing");
            Click();await Until(()=>State(1,1,4),"Craft second actual result missing");
            Click();await Until(()=>State(1,1,4)&&Displays(EditorLocalization.Format("ScriptCraftMissing",first,3)+"1"),"Craft insufficient first resource denial");
            await Walk(PhysicalKey.D,()=>auto.Exists()&&auto.Load().ZoneId==checkpoint.Id,"Craft exported checkpoint missing");
        }finally{game.Close();}
        string slot=Path.Combine(saves,"ProjectForge","Saves",project.ProjectId.ToString("N"),"checkpoint-auto.json");
        var oldBytes=File.ReadAllBytes(slot);RuntimePreviewWindow? opened=null;
        var launch=RuntimePreviewWindow.OpenStandaloneLaunch(data,g=>{opened=g;g.Show();},saves);
        if(launch is RuntimePreviewWindow)throw new Exception("Craft Continue chooser missing");
        try
        {
            launch.Show();launch.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            game=opened??throw new Exception("Craft Continue did not start");
            try
            {
                await Until(()=>State(1,1,4),"Craft saved counters not restored");
                Click();await Until(()=>Displays(L("ScriptCraftOutside"))&&State(1,1,4),"Craft restored outside state wrong");
                if(!oldBytes.SequenceEqual(File.ReadAllBytes(slot)))throw new Exception("Craft restore changed autoslot");
            }finally{game.Close();}
        }finally{if(launch.IsVisible)launch.Close();}
        // Rebalance the existing generated transaction after capturing an actual old standalone inventory.
        var beforeEdit=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Craft source absent");
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var oldShape=Draft(beforeEdit.Document).CraftingEdits(scene).Single();
        var newSettings=oldShape.Initial with{FirstAmount=1,SecondAmount=1,OutputAmount=3,SuccessText="Новый набор изготовлен"};
        var custom=beforeEdit.Document with{Nodes=beforeEdit.Document.Nodes.Select(n=>n.Id==oldShape.FirstSpend?n with
        {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){["value"]=System.Text.Json.JsonSerializer.SerializeToElement(4)}}:n).ToArray()};
        if(Draft(custom).CraftingEdits(scene).Length!=0)throw new Exception("Craft edit accepted custom spend path");
        var opening=ShowSceneGraphAsync();GraphEditorWindow? editGraph=null;
        static T ControlNamed<T>(Window window,string name)where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void ClickEdit(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        try
        {
            await Until(()=>(editGraph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Craft edit graph missing");
            var editor=editGraph!;
            Button EditorAction(string key)=>editor.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
            ClickEdit(EditorAction("GraphMoreTools"));
            var launchEdit=ControlNamed<Button>(editor,"GraphCraftingEditButton");
            async Task<CraftingEditWindow> OpenEdit()
            {
                ClickEdit(launchEdit);await Until(()=>editor.OwnedWindows.OfType<CraftingEditWindow>().Any(w=>w.IsVisible),"Craft edit modal missing");
                return editor.OwnedWindows.OfType<CraftingEditWindow>().Single(w=>w.IsVisible);
            }
            void SetEdit(CraftingEditWindow modal)
            {
                ControlNamed<TextBox>(modal,"CraftEditFirst").Text="1";ControlNamed<TextBox>(modal,"CraftEditSecond").Text="1";
                ControlNamed<TextBox>(modal,"CraftEditOutput").Text="3";ControlNamed<TextBox>(modal,"CraftEditSuccess").Text=newSettings.SuccessText;
            }
            var dialog=await OpenEdit();
            try
            {
                var apply=ControlNamed<Button>(dialog,"CraftEditApply");if(apply.IsEnabled)throw new Exception("Craft edit no-op enabled");
                SetEdit(dialog);await Until(()=>apply.IsEnabled,"Craft edit valid unavailable");
                ControlNamed<TextBox>(dialog,"CraftEditSecond").Text="0";await Until(()=>!apply.IsEnabled,"Craft edit accepted zero");
                ClickEdit(ControlNamed<Button>(dialog,"CraftEditCancel"));await Until(()=>!dialog.IsVisible,"Craft edit cancel missing");
            }finally{if(dialog.IsVisible)dialog.Close();}
            if(EditorAction("GraphUndo").IsEnabled)throw new Exception("Craft edit cancel changed graph");
            dialog=await OpenEdit();
            try
            {
                SetEdit(dialog);var apply=ControlNamed<Button>(dialog,"CraftEditApply");
                await Until(()=>apply.IsEnabled&&ControlNamed<TextBlock>(dialog,"CraftEditPreview").Text!.Contains(button.Id.ToString("D"))&&
                    ControlNamed<TextBlock>(dialog,"CraftEditPreview").Text!.Contains((int.MaxValue-3).ToString())&&
                    ControlNamed<TextBlock>(dialog,"CraftEditChanges").Text!.Contains("3 → 1"),"Craft edit exact preview missing");
                CaptureTestWindow(dialog,"two-resource-crafting-edit-preview");
                ClickEdit(apply);await Until(()=>!dialog.IsVisible,"Craft edit apply missing");
            }finally{if(dialog.IsVisible)dialog.Close();}
            await Until(()=>EditorAction("GraphUndo").IsEnabled,"Craft edit missing Undo");
            ClickEdit(EditorAction("GraphUndo"));await Until(()=>!EditorAction("GraphUndo").IsEnabled&&EditorAction("GraphRedo").IsEnabled,"Craft edit not one Undo");
            ClickEdit(EditorAction("GraphRedo"));await Until(()=>EditorAction("GraphUndo").IsEnabled,"Craft edit Redo missing");
            ClickEdit(EditorAction("SaveNow"));await Until(()=>!editor.IsVisible,"Craft edit save missing");await opening;
        }finally{if(editGraph?.IsVisible==true)editGraph.Close(false);await opening;}
        var revised=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Craft edited source absent");
        var newShape=Draft(revised.Document).CraftingEdits(scene).Single();
        if(newShape.Initial!=newSettings)throw new Exception("Craft edit amounts not saved");
        var properties=new Dictionary<Guid,string>{{oldShape.FirstCondition,"value"},{oldShape.FirstSpend,"value"},{oldShape.FirstMissing,"text"},
            {oldShape.SecondCondition,"value"},{oldShape.SecondSpend,"value"},{oldShape.SecondMissing,"text"},{oldShape.Capacity,"value"},{oldShape.Award,"value"},{oldShape.Success,"text"}};
        var reversed=revised.Document with{Nodes=revised.Document.Nodes.Select(n=>properties.TryGetValue(n.Id,out var property)?n with
            {Properties=new Dictionary<string,System.Text.Json.JsonElement>(n.Properties){[property]=beforeEdit.Document.Nodes.Single(old=>old.Id==n.Id).Properties[property]}}:n).ToArray()};
        if(!beforeEdit.Bytes.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Craft edit changed identities or unrelated graph data");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Task.Delay(100);
            var revisedWorld=_runtimeService??throw new Exception("Craft edited F5 missing");revisedWorld.SetPreviewFocus(true);
            void Tick(int count){for(int i=0;i<count;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            revisedWorld.SetMovementKey(3,true);Tick(130);revisedWorld.SetMovementKey(3,false);
            revisedWorld.SetMovementKey(1,true);Tick(50);revisedWorld.SetMovementKey(1,false);
            revisedWorld.SetGraphKey("E",true);Tick(1);revisedWorld.SetGraphKey("E",false);Tick(1);
            if(revisedWorld.SessionState.Read(first)!=6||revisedWorld.SessionState.Read(second)!=4||revisedWorld.SessionState.Read(output)!=3)
                throw new Exception("Craft edited F5 transaction wrong");
        }finally{StopRuntime();}
        string revisedData=Path.Combine(Path.GetDirectoryName(await ProjectService.ExportGameAsync(runtime,parent,project,scene))!,"Data","Project.forgeproj");
        opened=null;var revisedLaunch=RuntimePreviewWindow.OpenStandaloneLaunch(revisedData,g=>{opened=g;g.Show();},saves);
        try
        {
            revisedLaunch.Show();revisedLaunch.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameLaunchContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            game=opened??throw new Exception("Craft revised Continue missing");
            try
            {
                await Until(()=>State(1,1,4),"Craft revised old inventory missing");
                await Walk(PhysicalKey.A,()=>AtBench(false)&&State(1,1,4),"Craft revised return missing");
                Click();await Until(()=>State(0,0,7)&&Displays(newSettings.SuccessText),"Craft revised transaction wrong");
                Click();await Until(()=>State(0,0,7)&&Displays(EditorLocalization.Format("ScriptCraftMissing",first,1)+"0"),"Craft revised shortage incorrect");
                if(!oldBytes.SequenceEqual(File.ReadAllBytes(slot)))throw new Exception("Craft edit rewrote previous checkpoint");
            }finally{game.Close();}
        }finally{if(revisedLaunch.IsVisible)revisedLaunch.Close();}
    }

    private async Task VerifyRepeatableExchangeRecipeAsync(DirectoryInfo root)
    {
        const string stock="Trade.Stones",reward="Trade.Coins";
        const string success="Обмен принят";
        var project=await _projectService.CreateAsync(root.FullName,"Повторяемый обмен");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action));
        var player=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        const string sprite="Assets/Sprites/crystal.png";
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var pickup=ForgeSceneSprite2D.Write(Zone("Камни",25),sprite);var vendor=Zone("Обмен",80);var checkpoint=Zone("Точка",120,6);
        var button=new HudButton{Id=Guid.NewGuid(),Text="Обменять",Anchor=HudAnchor.TopRight,OffsetX=12,OffsetY=12,Width=160,Height=40,FontSize=16,Color="#FFFFFF",Background="#205040"};
        HudText Text(string text,string key,double y)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=y,Width=260,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        var hud=new HudDocument{Version=1,Texts=[Text("Камни: ",stock,8),Text("Монеты: ",reward,42)],Buttons=[button]};
        scene=SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,pickup,vendor,checkpoint]}),hud);
        await _projectService.SaveSceneAsync(project,scene);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var initial=SceneGraphDraft.Create("Обмен",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
            ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        initial.AttachPersistentCollectible(pickup,new(stock,7,"Собрано: "));
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var preset=MechanicPreset.All.Single(p=>p.Id=="RepeatableExchange");
        if(preset.Unavailable(scene,vendor,false,false) is not null||preset.Unavailable(scene,player,false,false) is null)
            throw new Exception("Exchange catalog eligibility");
        await ShowProjectAsync(project);RefreshHierarchy(vendor.Id);
        OnAttachVisualScriptClick(this,new RoutedEventArgs());
        async Task Until(Func<bool> ready,string error){for(int i=0;i<120&&!ready();i++)await Task.Delay(50);if(!ready())throw new Exception(error);}
        TriggerScriptPickerWindow? picker=null;
        await Until(()=>(picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Exchange picker missing");
        T Find<T>(string name)where T:Control=>picker!.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        try
        {
            var recipes=Find<ComboBox>("TriggerScriptRecipe");recipes.SelectedIndex=8;
            var apply=Find<Button>("TriggerScriptApply");var key=Find<TextBox>("TriggerQuestCounter");
            var rewardKey=Find<TextBox>("TriggerQuestRewardKey");var rewardAmount=Find<TextBox>("TriggerQuestRewardAmount");
            await Until(()=>rewardKey.IsVisible&&!Find<TextBox>("TriggerQuestCompletion").IsVisible&&!Find<ComboBox>("TriggerQuestOutcome").IsVisible,"Exchange exposes quest flag or terminal");
            key.Text=stock;Find<TextBox>("TriggerQuestRequired").Text="3";rewardKey.Text=reward;rewardAmount.Text="2";
            Find<TextBox>("TriggerExchangeSuccess").Text=success;
            var buttons=Find<ComboBox>("TriggerQuestButton");buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
            await Until(()=>apply.IsEnabled,"Valid exchange unavailable");
            rewardKey.Text=stock;await Until(()=>!apply.IsEnabled,"Exchange alias accepted");
            rewardKey.Text=reward;await Until(()=>apply.IsEnabled,"Exchange key not restored");
            rewardAmount.Text="0";await Until(()=>!apply.IsEnabled,"Exchange zero reward accepted");
            rewardAmount.Text="2";
            await Until(()=>apply.IsEnabled&&Find<TextBlock>("TriggerQuestPreview").Text is {} preview&&preview.Contains(stock)&&preview.Contains(reward)&&preview.Contains(button.Id.ToString("D")),"Exchange preview missing exact terms");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!picker!.IsVisible,"Exchange picker did not close");
        } finally { if(picker?.IsVisible==true)picker.Close(); }
        GraphEditorWindow? graph=null;
        await Until(()=>(graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible)) is not null,"Exchange graph editor missing");
        try
        {
            Button Action(string resource)=>graph!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(resource));
            var undo=Action("GraphUndo");var redo=Action("GraphRedo");
            if(!undo.IsEnabled)throw new Exception("Exchange missing undo");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!undo.IsEnabled&&redo.IsEnabled,"Exchange not a single undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>undo.IsEnabled,"Exchange redo missing");
            Action("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>!graph!.IsVisible,"Exchange graph not saved");
        } finally { if(graph?.IsVisible==true)graph.Close(false); }
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Exchange graph missing");
        var own=authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).ToArray();
        if(own.Any(n=>n.NodeTypeId is GraphNodeTypes.Win or GraphNodeTypes.Lose or GraphNodeTypes.ChangeScene)||
           own.Count(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt)!=2||
           own.Where(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt).Any(n=>SceneGraphDraft.ReadValue(n,"key") is not (stock or reward)))
            throw new Exception("Exchange generated a flag or terminal action");
        var state=new GraphSessionState();state.TryWrite(stock,7);state.TryWrite(reward,int.MaxValue-1);
        var instance=authored.Compiled.Instantiate(session:state);instance.Start();instance.Enter(vendor.Id);
        instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(state.Read(stock)!=7||state.Read(reward)!=int.MaxValue-1)throw new Exception("Exchange overflow spent items");
        var quota=new GraphSessionState();quota.TryWrite(stock,7);
        for(int i=0;i<GraphSessionState.MaxKeys-1;i++)quota.TryWrite("Trade.Fill"+i,0);
        instance=authored.Compiled.Instantiate(session:quota);instance.Start();instance.Enter(vendor.Id);
        try{instance.KeyChanged("E",true,GraphCompiler.MaxNodes);throw new Exception("Exchange quota did not fault");}catch(GraphDiagnosticException){}
        if(quota.Read(stock)!=7||quota.Read(reward)!=0)throw new Exception("Exchange fault spent items");
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Exchange F5 missing");await Task.Delay(100);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            void Expect(int a,int b){if(world.SessionState.Read(stock)!=a||world.SessionState.Read(reward)!=b||world.GameEnded)throw new Exception("Exchange F5 mismatch "+a+"/"+b);}
            Press();Expect(0,0);world.SetMovementKey(3,true);Step(80);world.SetMovementKey(3,false);Expect(7,0);
            world.SetGraphKey("E",true);Step(8);Expect(4,2);world.SetGraphKey("E",false);Step(1);
            if(!world.QueueHudClick(button.Id))throw new Exception("Exchange HUD input not bound");Step(1);Expect(1,4);Press();Expect(1,4);
            world.SetMovementKey(3,true);Step(40);world.SetMovementKey(3,false);Press();Expect(1,4);
            var captured=world.CaptureCheckpoint()??throw new Exception("Exchange checkpoint missing");
            if(captured.SharedState?.Read(stock)!=1||captured.SharedState.Read(reward)!=4)throw new Exception("Exchange checkpoint state mismatch");
        }finally{StopRuntime();}
        string runtimePath=Path.Combine(root.FullName,"ExchangeRuntimeFixture"),parent=Path.Combine(root.FullName,"ExchangeExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtimePath);
        var exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"ExchangeSaves"));
        try
        {
            game.Show();
            bool Displays(string t)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==t);
            void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
            void Click()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays("Камни: 0")&&Displays("Монеты: 0"),"Exchange exported initial HUD");
            Move(true);await Until(()=>Displays(EditorLocalization.Format("ScriptExchangeNearBoth","E"))&&Displays("Камни: 7"),"Exchange exported zone unreachable");Move(false);
            Click();await Until(()=>Displays("Камни: 4")&&Displays("Монеты: 2"),"Exchange exported first trade");
            Click();await Until(()=>Displays("Камни: 1")&&Displays("Монеты: 4"),"Exchange exported repeat trade");
            Click();await Until(()=>Displays(EditorLocalization.Format("ScriptQuestMissing",3)+"1"),"Exchange exported insufficient message");
            if(!Displays("Камни: 1")||!Displays("Монеты: 4"))throw new Exception("Exchange exported insufficient trade changed state");
        }finally{game.Close();}
    }


    /// <summary>Author a one-time quest delivery through the mechanics UI and prove atomic, explicit, portable gameplay.</summary>
    private async Task VerifyQuestTurnInRecipeAsync(DirectoryInfo root)
    {
        const string inventory="Inventory.Samples",completed="Quest.Delivered",secondCompleted="Quest.SecondDelivered",reward="Inventory.Coins";
        const string success="Образцы приняты!",finalSuccess="Задание завершено!",initialGoal="Сдайте образцы",readyGoal="Образцы сданы";
        var project=await _projectService.CreateAsync(root.FullName,"Сдача задания");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        var second=await _projectService.CreateSceneAsync(project,"Вторая экспедиция");
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Actor(string name)=>SceneBox2D.Write(Object(name,0),new SceneBox2D(4,4));
        ForgeSceneEntity Zone(string name,double x,int action=0)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(8,20,IsTrigger:true,TriggerAction:action));
        var actor=Actor("Игрок");var pack=SceneBox2D.Write(ForgeSceneSprite2D.Write(Object("Пакет образцов",30),sprite),new SceneBox2D(8,20,IsTrigger:true));
        var pre=Zone("Точка до сдачи",70,6);var recipient=Object("Получатель",110);var post=Zone("Точка после сдачи",170,6);
        var exit=Zone("Закрытый выход",230);var nextActor=Actor("Игрок 2");var finalRecipient=Zone("Второй получатель",80);
        HudBinding supply=new(){Source=HudValueSource.SessionInt,SessionKey=inventory};
        HudBinding flag=new(){Source=HudValueSource.SessionInt,SessionKey=completed};
        HudBinding rewards=new(){Source=HudValueSource.SessionInt,SessionKey=reward};
        HudBinding finalFlag=new(){Source=HudValueSource.SessionInt,SessionKey=secondCompleted};
        HudText Text(string text,double y,HudBinding? binding=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,
            OffsetX=12,OffsetY=y,Width=420,Height=30,FontSize=17,Color="#FFFFFF",Binding=binding};
        HudButton ButtonText(string text,double x)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=12,
            Width=150,Height=40,FontSize=15,Color="#FFFFFF",Background="#205040"};
        var goal=Text("Цель",8);var occupied=ButtonText("Сдать",12);var button=ButtonText("Сдать",180);var finalButton=ButtonText("Сдать последние",12);
        var hud=new HudDocument{Version=1,Texts=[goal,Text("Запас: ",42,supply),Text("Сдано: ",76,flag),Text("Награда: ",110,rewards)],Buttons=[occupied,button]};
        var secondHud=new HudDocument{Version=1,Texts=[Text("Запас: ",8,supply),Text("Первая сдача: ",42,flag),Text("Вторая сдача: ",76,finalFlag),Text("Награда: ",110,rewards)],Buttons=[finalButton]};
        scene=SceneHud.Write(new ScenePlayer(actor.Id,60).Write(scene with{Entities=[actor,pack,pre,recipient,post,exit]}),hud);
        second=SceneHud.Write(new ScenePlayer(nextActor.Id,60).Write(second with{Entities=[nextActor,finalRecipient]}),secondHud);
        await _projectService.SaveSceneAsync(project,scene);await _projectService.SaveSceneAsync(project,second);

        var preset=MechanicPreset.All.Single(p=>p.Id=="QuestTurnIn");
        if(preset.Unavailable(scene,recipient,false,false) is not null||preset.Unavailable(scene,actor,false,false) is null||
            preset.Unavailable(scene,SceneBox2D.Write(recipient,new SceneBox2D(8,20,IsTrigger:true,TriggerAction:5)),false,false)is null||
            preset.Unavailable(scene,SceneBox2D.Write(recipient,new SceneBox2D(8,20)),false,false)is null)
            throw new Exception("Quest catalog allowed protected native action or solid");
        // The real catalog makes a passive zone, with separate scene history and explicit save.
        await ShowProjectAsync(project);RefreshHierarchy(recipient.Id);ResetHistory();RefreshHierarchy(recipient.Id);
        var browse=ShowMechanicsAsync();MechanicsWindow? catalogWindow=null;
        try
        {
            for(int i=0;i<100&&catalogWindow is null;i++){catalogWindow=OwnedWindows.OfType<MechanicsWindow>().SingleOrDefault(w=>w.IsVisible);if(catalogWindow is null)await Task.Delay(20);}
            if(catalogWindow is null)throw new Exception("Quest catalog missing");
            catalogWindow.GetVisualDescendants().OfType<ListBox>().Single(c=>c.Name=="MechanicList").SelectedItem=preset;await Task.Delay(60);
            var apply=catalogWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="MechanicApply");
            if(!apply.IsEnabled||SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==recipient.Id)) is not null)
                throw new Exception("Quest zone preview changed source");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await browse;
        }
        finally{if(catalogWindow?.IsVisible==true)catalogWindow.Close();await browse;}
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==recipient.Id)) is not {IsTrigger:true,TriggerAction:0})throw new Exception("Quest zone not passive");
        MoveHistory(false);if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==recipient.Id)) is not null)throw new Exception("Quest zone undo");
        MoveHistory(true);if(!await SaveCurrentAsync())throw new Exception("Quest zone save");
        scene=_currentScene!;recipient=scene.Entities.Single(e=>e.Id==recipient.Id);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft New(ForgeSceneManifest level)=>SceneGraphDraft.Create("Сдача",ProjectService.GraphTriggers(level),
            ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),
            ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),
            ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),
            ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var initial=New(scene);
        initial.AttachPersistentCollectible(pack,new(inventory,5,"Собрано: "));
        initial.AttachObjectiveGate(exit,new(completed,1,"Сначала сдайте образцы.",ObjectiveGateAction.ChangeScene,second.SceneId));
        initial.InsertMissionHudRecipe(scene,new(completed,1,goal.Id,initialGoal,"В процессе",readyGoal));
        void OriginalInput(string type,string key,Guid? hudButton,double y)
        {
            Guid entry=initial.AddNode(type,40,y);initial.SetProperties(entry,key,hudButton,0);
            Guid message=initial.AddNode(GraphNodeTypes.Message,320,y);initial.SetProperties(message,"Существующее событие",null,0);
            Guid end=initial.AddNode(GraphNodeTypes.End,600,y);initial.Connect(entry,"out",message);initial.Connect(message,"out",end);
        }
        OriginalInput(GraphNodeTypes.KeyDown,"R",null,3500);OriginalInput(GraphNodeTypes.KeyUp,"J",null,3750);
        OriginalInput(GraphNodeTypes.UiClick,"",occupied.Id,4000);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var beforeBytes=source.Bytes.ToArray();var sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        var settings=new QuestTurnInSettings(inventory,3,completed,success,"E",button.Id,QuestTurnInAction.Stay,RewardKey:reward,RewardAmount:7);
        var untouched=Draft(scene,source.Document);var original=untouched.Document;
        foreach(var invalid in new[]{settings with{CounterKey="invalid key"},settings with{CompletionKey=inventory},
            settings with{CompletionKey=CollectibleScriptSettings.FlagKey(pack.Id)},settings with{Required=0},settings with{Required=1_000_001},
            settings with{Key="W"},settings with{Key="R"},settings with{Key="J"},settings with{Button=occupied.Id},settings with{Button=Guid.NewGuid()},
            settings with{Key=null,Button=null},settings with{Action=QuestTurnInAction.ChangeScene,Destination=scene.SceneId},
            settings with{Action=QuestTurnInAction.ChangeScene,Destination=null},settings with{SuccessText=" "},settings with{RewardKey=inventory},settings with{RewardKey=completed},
            settings with{RewardKey=CollectibleScriptSettings.FlagKey(pack.Id)},settings with{RewardAmount=0},
            settings with{RewardAmount=1_000_001},settings with{RewardKey=null}})
        {
            try{untouched.AttachQuestTurnIn(scene,recipient,invalid);throw new Exception("Invalid quest settings accepted");}
            catch(InvalidOperationException){}
            if(!ReferenceEquals(untouched.Document,original)||untouched.CanUndo)throw new Exception("Invalid quest changed graph");
        }
        var incompatible=SceneBox2D.Write(recipient,SceneBox2D.Read(recipient)!.Value with{CollidesWith=0});
        if(QuestTurnInSettings.CanAttach(scene,incompatible,original)||QuestTurnInSettings.CanAttach(new ScenePlayer(null,60).Write(scene),recipient,original))
            throw new Exception("Quest accepted inaccessible zone or absent actor");
        var conflicting=Draft(scene,original);Guid conflictingExit=conflicting.AddNode(GraphNodeTypes.TriggerExit,40,4300);
        conflicting.SetProperties(conflictingExit,"",recipient.Id,0);conflicting.Connect(conflictingExit,"out",conflicting.AddNode(GraphNodeTypes.End,320,4300));
        if(QuestTurnInSettings.CanAttach(scene,recipient,conflicting.Document))throw new Exception("Quest accepted existing exit handler");
        var broken=Draft(scene,original);broken.AddNode(GraphNodeTypes.Message,40,4500);var brokenDocument=broken.Document;
        try{broken.AttachQuestTurnIn(scene,recipient,settings);throw new Exception("Quest accepted incomplete original graph");}
        catch(GraphDiagnosticException){}
        if(!ReferenceEquals(broken.Document,brokenDocument))throw new Exception("Failed quest compile changed graph");

        // Actual attach picker from the selected object. Two same-name HUD buttons remain distinguishable.
        async Task Configure(bool apply)
        {
            RefreshHierarchy(recipient.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());
            TriggerScriptPickerWindow? picker=null;
            for(int i=0;i<100&&picker is null;i++){picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible);if(picker is null)await Task.Delay(20);}
            if(picker is null)throw new Exception("Quest attach picker missing");
            T Find<T>(string name)where T:Control=>picker.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=6;await Task.Delay(60);
                var resource=Find<TextBox>("TriggerQuestCounter");var amount=Find<TextBox>("TriggerQuestRequired");
                var completion=Find<TextBox>("TriggerQuestCompletion");var key=Find<ComboBox>("TriggerQuestKey");
                var buttons=Find<ComboBox>("TriggerQuestButton");var outcome=Find<ComboBox>("TriggerQuestOutcome");
                var destination=Find<ComboBox>("TriggerQuestDestination");var preview=Find<TextBlock>("TriggerQuestPreview");
                var suggestions=Find<ComboBox>("TriggerQuestSuggestions");var save=Find<Button>("TriggerScriptApply");
                if(!save.IsEnabled||key.SelectedItem?.ToString()!="E"||key.Items.Cast<object>().Any(o=>o.ToString() is "W" or "A" or "S" or "D" or "R" or "J")||
                    buttons.Items.Count!=2||buttons.Items.Cast<object>().Any(o=>o.ToString()!.Contains(occupied.Id.ToString("D")))||
                    suggestionContainsPrivate(suggestions))throw new Exception("Quest picker offered occupied controls or private keys");
                // Selection/TextChanged notifications run on the UI dispatcher. Wait for the
                // exact displayed key before testing alias rejection, not a fixed render delay.
                async Task UntilPicker(Func<bool> ready,string error)
                {
                    for(int i=0;i<60&&!ready();i++)await Task.Delay(50);
                    if(!ready())throw new Exception(error+$" ({resource.Text}/{completion.Text}, apply={save.IsEnabled})");
                }
                suggestions.SelectedItem=suggestions.Items.Cast<object>().Single(o=>o.ToString()==inventory);
                await UntilPicker(()=>resource.Text==inventory,"Quest suggestion did not select the exact shared key");
                completion.Text=inventory;await UntilPicker(()=>!save.IsEnabled,"Quest accepted aliased state key");
                completion.Text=completed;await UntilPicker(()=>save.IsEnabled,"Quest valid completion not restored");
                amount.Text="0";await UntilPicker(()=>!save.IsEnabled,"Quest accepted zero quantity");
                amount.Text="3";Find<TextBox>("TriggerQuestSuccess").Text=success;
                await UntilPicker(()=>save.IsEnabled,"Quest valid base values not applied");
                var rewardKey=Find<TextBox>("TriggerQuestRewardKey");var rewardAmount=Find<TextBox>("TriggerQuestRewardAmount");
                if(rewardAmount.IsEnabled)throw new Exception("Quest optional reward must be off by default");
                rewardKey.Text=reward;await UntilPicker(()=>save.IsEnabled,"Quest valid reward not applied");
                rewardKey.Text=inventory;await UntilPicker(()=>!save.IsEnabled,"Quest accepted stock as reward");
                rewardKey.Text=reward;await UntilPicker(()=>save.IsEnabled,"Quest valid reward not restored");
                rewardKey.Text=completed;await UntilPicker(()=>!save.IsEnabled,"Quest accepted completion as reward");
                rewardKey.Text=reward;await UntilPicker(()=>save.IsEnabled,"Quest valid reward not restored");
                rewardAmount.Text="0";await UntilPicker(()=>!save.IsEnabled,"Quest accepted zero reward");
                rewardAmount.Text="7";await UntilPicker(()=>save.IsEnabled,"Quest valid reward quantity not restored");
                buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
                outcome.SelectedIndex=2;await Task.Delay(60);if(save.IsEnabled||!destination.IsVisible)throw new Exception("Quest transition accepted no destination");
                destination.SelectedIndex=0;await Task.Delay(60);
                if(!save.IsEnabled||preview.Text?.Contains(second.SceneId.ToString("D"))!=true)throw new Exception("Quest transition preview omitted exact scene");
                outcome.SelectedIndex=0;await Task.Delay(60);
                if(!save.IsEnabled||destination.IsVisible||preview.Text is not { } text||!text.Contains(inventory)||!text.Contains(completed)||
                    !text.Contains(button.Id.ToString("D"))||!text.Contains(success)||!text.Contains(reward)||!text.Contains("7"))throw new Exception("Quest preview omitted exact inputs/keys");
                if(apply)CaptureTestWindow(picker,"quest-delivery-preview");
                Find<Button>(apply?"TriggerScriptApply":"TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100&&picker.IsVisible;i++)await Task.Delay(20);
                if(picker.IsVisible)throw new Exception("Quest picker did not close");
            }
            finally{if(picker.IsVisible)picker.Close();}
            static bool suggestionContainsPrivate(ComboBox combo)=>combo.Items.Cast<object>().Any(o=>o.ToString()!.StartsWith(CollectibleScriptSettings.FlagPrefix,StringComparison.Ordinal));
        }
        await Configure(false);await Task.Delay(100);
        var canceled=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(canceled is null||!beforeBytes.SequenceEqual(canceled.Bytes)||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible))throw new Exception("Quest cancellation changed source");
        await Configure(true);
        GraphEditorWindow? graph=null;
        for(int i=0;i<100&&graph is null;i++){graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible);if(graph is null)await Task.Delay(20);}
        if(graph is null)throw new Exception("Quest did not open graph editor");
        try
        {
            Button Find(string label)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(label));
            await Task.Delay(70);var undo=Find("GraphUndo");var redo=Find("GraphRedo");
            var unsaved=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!undo.IsEnabled||unsaved is null||!beforeBytes.SequenceEqual(unsaved.Bytes))throw new Exception("Quest insertion saved prematurely");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Quest insertion not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);
            Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&graph.IsVisible;i++)await Task.Delay(30);
            if(graph.IsVisible)throw new Exception("Quest graph did not save");
        }
        finally{if(graph.IsVisible)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Quest saved graph missing");
        if(source.Document.Connections.Any(edge=>!authored.Document.Connections.Contains(edge))||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Quest rewrote graph edges or scene");
        var duplicateDraft=Draft(scene,authored.Document);var duplicateOriginal=duplicateDraft.Document;
        try{duplicateDraft.AttachQuestTurnIn(scene,recipient,settings);throw new Exception("Quest overwrote existing handler");}
        catch(InvalidOperationException){}
        if(!ReferenceEquals(duplicateDraft.Document,duplicateOriginal))throw new Exception("Repeat authoring changed original");

        // Both writes must roll back if a session has no available key slot for the completion flag.
        var full=new GraphSessionState();full.TryWrite(inventory,3);
        for(int i=0;i<GraphSessionState.MaxKeys-1;i++)full.TryWrite("Fill."+i,0);
        var instance=authored.Compiled.Instantiate(session:full);instance.Start();instance.Enter(recipient.Id);
        try{instance.KeyChanged("E",true,GraphCompiler.MaxNodes);throw new Exception("Quest quota failure did not fault");}
        catch(GraphDiagnosticException){}
        if(full.Count!=GraphSessionState.MaxKeys||full.Read(inventory)!=3||full.Read(completed)!=0||full.Read(reward)!=0)throw new Exception("Quest atomic rollback lost inventory");
        // Even when the completion key fits, the final reward write can exhaust the quota.
        var rewardFull=new GraphSessionState();rewardFull.TryWrite(inventory,3);rewardFull.TryWrite(completed,0);
        for(int i=0;i<GraphSessionState.MaxKeys-2;i++)rewardFull.TryWrite("Fill."+i,0);
        instance=authored.Compiled.Instantiate(session:rewardFull);instance.Start();instance.Enter(recipient.Id);
        try{instance.KeyChanged("E",true,GraphCompiler.MaxNodes);throw new Exception("Quest reward quota failure did not fault");}
        catch(GraphDiagnosticException){}
        if(rewardFull.Read(inventory)!=3||rewardFull.Read(completed)!=0||rewardFull.Read(reward)!=0||rewardFull.Count!=GraphSessionState.MaxKeys)
            throw new Exception("Quest reward fault did not roll back spending and completion");
        var overflowState=new GraphSessionState();overflowState.TryWrite(inventory,5);overflowState.TryWrite(reward,int.MaxValue-6);
        instance=authored.Compiled.Instantiate(session:overflowState);instance.Start();instance.Enter(recipient.Id);
        var overflow=instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(overflowState.Read(inventory)!=5||overflowState.Read(completed)!=0||overflowState.Read(reward)!=int.MaxValue-6||
            overflow.Message!=EditorLocalization.Get("ScriptQuestRewardFull"))throw new Exception("Quest reward overflow spent items");
        overflowState.TryWrite(reward,int.MaxValue-7);instance.KeyChanged("E",false,GraphCompiler.MaxNodes);
        instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(overflowState.Read(inventory)!=2||overflowState.Read(completed)!=1||overflowState.Read(reward)!=int.MaxValue)
            throw new Exception("Quest reward exact representable limit rejected");
        var advanced=new GraphSessionState();advanced.TryWrite(inventory,5);advanced.TryWrite(completed,int.MaxValue);
        instance=authored.Compiled.Instantiate(session:advanced);instance.Start();instance.Enter(recipient.Id);
        var advancedResult=instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(advanced.Read(inventory)!=5||advanced.Read(completed)!=int.MaxValue||advanced.Read(reward)!=0||advancedResult.Message!=EditorLocalization.Get("ScriptQuestAlready"))
            throw new Exception("Quest overwrote an already advanced completion state");

        var transition=Draft(scene,source.Document);
        transition.AttachQuestTurnIn(scene,recipient,settings with{Action=QuestTurnInAction.ChangeScene,Destination=second.SceneId});
        var transitionState=new GraphSessionState();transitionState.TryWrite(inventory,3);
        instance=transition.Compile().Instantiate(session:transitionState);instance.Start();instance.Enter(recipient.Id);
        var transitionResult=instance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(transitionState.Read(inventory)!=0||transitionState.Read(completed)!=1||transitionState.Read(reward)!=7||
            !transitionResult.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==second.SceneId))
            throw new Exception("Quest explicit scene transition did not commit before terminal command");

        var nextDraft=New(second);nextDraft.AttachQuestTurnIn(second,finalRecipient,settings with
        {Required=2,CompletionKey=secondCompleted,Key=null,Button=finalButton.Id,Action=QuestTurnInAction.Win,SuccessText=finalSuccess,RewardKey=null,RewardAmount=0});
        var nextGraph=await ProjectService.SaveSceneGraphAsync(project,second,nextDraft.Document,null);
        EngineRuntimeService Start(ForgeSceneManifest level,CompiledGraph logic,GraphSessionState? state=null,PreviewCheckpoint? snapshot=null,string? dir=null)
        {
            var owner=ScenePlayer.Read(level);
            var world=EngineRuntimeService.StartScene(dir??directory,level.Entities,level.Entities.Single(e=>e.Id==owner.Id),owner.Speed,
                SceneMovementKeys.Read(level),snapshot,logic,SceneHud.Read(level),state);
            world.SetPaused(true);world.SetPreviewFocus(true);return world;
        }
        static void Move(EngineRuntimeService world,int direction,int ticks)
        {world.SetMovementKey(direction,true);for(int i=0;i<ticks&&!world.GameEnded&&world.PendingScene is null;i++)world.Step();world.SetMovementKey(direction,false);}
        static void Press(EngineRuntimeService world)
        {if(!world.SetGraphKey("E",true))throw new Exception("Quest hotkey not bound");world.Step();world.SetGraphKey("E",false);world.Step();}
        static void Click(EngineRuntimeService world,Guid id)
        {if(!world.QueueHudClick(id))throw new Exception("Quest click not bound");world.Step();}
        void Expect(EngineRuntimeService world,int stock,int delivered)
        {
            if(world.SessionState.Read(inventory)!=stock||world.SessionState.Read(completed)!=delivered||world.ReadHudValue(supply)!=stock||
                world.ReadHudValue(flag)!=delivered||world.SessionState.Read(reward)!=delivered*7||world.ReadHudValue(rewards)!=delivered*7||world.InspectLogic()?.Error is not null)throw new Exception($"Quest shared stock/flag/HUD mismatch {stock}/{delivered}");
        }

        // Real editor F5/F6, including visible mission caption driven by the completion flag.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var runtime=_runtimeService??throw new Exception("Quest F5 missing");var view=_runtimePreview??throw new Exception("Quest F5 window missing");
            await Task.Delay(80);runtime.SetPreviewFocus(true);runtime.SetMovementKey(3,true);
            for(int i=0;i<110;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            runtime.SetMovementKey(3,false);runtime.SetGraphKey("E",true);OnStepRuntimeClick(this,new RoutedEventArgs());runtime.SetGraphKey("E",false);
            for(int i=0;i<15;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            Expect(runtime,2,1);
            if(!view.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==readyGoal))
                throw new Exception("Quest mission HUD not updated in F5");
            CaptureTestWindow(view,"quest-delivery-f5");
            // Victory in the second room must start a fresh run in the actual F5 launch scene.
            runtime.SetMovementKey(3,true);
            for(int i=0;i<240&&_runtimeScene?.SceneId!=second.SceneId;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            if(ReferenceEquals(runtime,_runtimeService))runtime.SetMovementKey(3,false);
            if(_runtimeScene?.SceneId!=second.SceneId)throw new Exception("Quest F5 second room unreachable");
            var terminalWorld=_runtimeService??throw new Exception("Quest F5 terminal world missing");
            var terminalView=_runtimePreview??throw new Exception("Quest F5 terminal window missing");
            await Task.Delay(80);terminalWorld.SetPreviewFocus(true);
            terminalWorld.SetMovementKey(3,true);
            for(int i=0;i<80;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
            terminalWorld.SetMovementKey(3,false);
            if(!terminalWorld.QueueHudClick(finalButton.Id))throw new Exception("Quest F5 terminal delivery unavailable");
            OnStepRuntimeClick(this,new RoutedEventArgs());
            if(!terminalWorld.GameWon||terminalWorld.SessionState.Read(inventory)!=0||
                terminalWorld.SessionState.Read(secondCompleted)!=1||terminalWorld.SessionState.Read(reward)!=7)throw new Exception("Quest F5 terminal victory missing");
            var restart=terminalView.GetVisualDescendants().OfType<Button>()
                .Single(b=>b.Content?.ToString()==EditorLocalization.Get("GameRetry"));
            if(!restart.IsEffectivelyVisible||!restart.IsEnabled)throw new Exception("Quest F5 victory restart unavailable");
            restart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            OnPauseRuntimeClick(this,new RoutedEventArgs());
            var restarted=_runtimeService??throw new Exception("Quest F5 restarted world missing");
            if(_runtimeScene?.SceneId!=scene.SceneId||restarted.SessionState.Read(secondCompleted)!=0)
                throw new Exception("Quest F5 victory restart did not return to launch scene");
            Expect(restarted,0,0);
        }
        finally{StopRuntime();}

        GraphSessionState carried;PreviewCheckpoint previous,deliveredCheckpoint;
        using(var world=Start(scene,authored.Compiled))
        {
            Press(world);Click(world,button.Id);Expect(world,0,0);
            if(world.LogicStatus!=EditorLocalization.Get("ScriptQuestOutside")||world.SessionState.Count!=0)
                throw new Exception("Quest outside wrote state");
            Move(world,3,75);Expect(world,5,0);
            previous=world.CaptureCheckpoint()??throw new Exception("Quest pre-delivery checkpoint missing");
            if(previous.SharedState?.Read(inventory)!=5||previous.SharedState.Read(completed)!=0||previous.SharedState.Read(reward)!=0)throw new Exception("Quest pre-delivery snapshot mismatch");
            Move(world,3,35);Expect(world,5,0); // Entering is not delivery.
            world.SessionState.TryWrite(inventory,2);Press(world);Expect(world,2,0);
            if(world.LogicStatus!=settings.MissingPrefix+"2"||world.SessionState.Inspect().Any(pair=>pair.Key==completed))
                throw new Exception("Quest insufficient input changed completion");
            world.SessionState.TryWrite(inventory,5);
            // All independently queued edges in one fixed tick must see the same committed completion.
            world.SetGraphKey("E",true);
            if(!world.QueueHudClick(button.Id)||!world.QueueHudClick(button.Id))throw new Exception("Quest same-tick clicks unavailable");
            world.Step();Expect(world,2,1);
            world.SetGraphKey("E",true);world.Step();Expect(world,2,1);
            world.SetGraphKey("E",false);world.Step();Click(world,button.Id);Expect(world,2,1);
            if(world.LogicStatus!=EditorLocalization.Get("ScriptQuestAlready"))throw new Exception("Quest repeated input did not report completed");
            Move(world,3,65);deliveredCheckpoint=world.CaptureCheckpoint()??throw new Exception("Quest post-delivery checkpoint missing");
            if(deliveredCheckpoint.SharedState?.Read(inventory)!=2||deliveredCheckpoint.SharedState.Read(completed)!=1||deliveredCheckpoint.SharedState.Read(reward)!=7)
                throw new Exception("Quest post-delivery snapshot mismatch");
            Move(world,3,80);if(world.PendingScene!=second.SceneId||world.GameEnded)throw new Exception("Quest completion gate did not transition");
            carried=world.SessionState;
        }
        using(var world=Start(second,nextGraph.Compiled,carried))
        {
            Expect(world,2,1);Move(world,3,80);Click(world,finalButton.Id);
            if(!world.GameWon||world.GameLost||world.SessionState.Read(inventory)!=0||world.ReadHudValue(finalFlag)!=1||world.SessionState.Read(reward)!=7)
                throw new Exception("Quest second delivery did not finish");
        }
        // The direct terminal variant is also executed in a real native world, not only inspected as a compiled command.
        var directState=new GraphSessionState();directState.TryWrite(inventory,3);
        using(var world=Start(scene,transition.Compile(),directState))
        {
            Move(world,0,40);Move(world,3,110);Move(world,2,40);Press(world);
            Expect(world,0,1);
            if(world.PendingScene!=second.SceneId||world.GameEnded)throw new Exception("Quest delivery did not transition in actual runtime");
        }
        var store=new ProjectForge.Gameplay.CheckpointSaveStore(Path.Combine(root.FullName,"QuestSaves"),project.ProjectId);
        store.Save(GameCheckpointPersistence.Capture(project.ProjectId,scene.SceneId,previous));
        var restored=GameCheckpointPersistence.Restore(project.ProjectId,catalog,store.Load());
        using(var world=Start(restored.Scene,authored.Compiled,snapshot:restored.Checkpoint))
        {
            Expect(world,5,0);Move(world,3,50);Click(world,button.Id);Expect(world,2,1);
            if(carried.Read(inventory)!=0)throw new Exception("Quest restore changed unrelated session");
        }
        store.Save(GameCheckpointPersistence.Capture(project.ProjectId,scene.SceneId,deliveredCheckpoint));
        restored=GameCheckpointPersistence.Restore(project.ProjectId,catalog,store.Load());
        using(var world=Start(restored.Scene,authored.Compiled,snapshot:restored.Checkpoint))
        {Expect(world,2,1);Move(world,1,50);Press(world);Expect(world,2,1);}

        // Standalone uses normal exported Data and a fresh session. The player delivers in both rooms.
        string runtimePath=Path.Combine(root.FullName,"QuestRuntimeFixture"),parent=Path.Combine(root.FullName,"QuestExport");
        Directory.CreateDirectory(Path.Combine(runtimePath,"Engine"));Directory.CreateDirectory(Path.Combine(runtimePath,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtimePath,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtimePath,"Engine/forge_abi.dll"),"fixture");
        WriteRuntimeFixtureManifest(runtimePath);
        string exe=await ProjectService.ExportGameAsync(runtimePath,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"QuestGameSaves"));
        try
        {
            game.Show();
            bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
            async Task Until(Func<bool> ready,string error){for(int i=0;i<160&&!ready();i++)await Task.Delay(50);if(!ready())throw new Exception(error);}
            void MoveKey(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
            async Task CompleteQuest()
            {
                await Until(()=>Displays("Запас: 0")&&Displays("Сдано: 0")&&Displays("Награда: 0"),"Exported quest initial HUD");
                MoveKey(true);await Until(()=>Displays(settings.NearPrompt)&&Displays("Запас: 5"),"Exported quest recipient not reached");MoveKey(false);
                game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Displays("Сдано: 1")&&Displays("Запас: 2")&&Displays("Награда: 7"),"Exported quest delivery failed");
                MoveKey(true);await Until(()=>game.GameSceneIdForTest==second.SceneId&&game.Title==project.Name&&Displays("Первая сдача: 1")&&Displays("Запас: 2")&&Displays("Награда: 7"),
                    "Exported quest gate/second scene failed");MoveKey(false);
                MoveKey(true);await Until(()=>Displays(EditorLocalization.Get("ScriptQuestNearButton")),"Second quest recipient not reached");MoveKey(false);
                game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==finalButton.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Displays("Вторая сдача: 1")&&Displays("Запас: 0")&&Displays("Награда: 7")&&Displays(finalSuccess),"Exported quest victory HUD missing");
            }
            await CompleteQuest();
            var restart=game.GetVisualDescendants().OfType<Button>()
                .Single(b=>b.Content?.ToString()==EditorLocalization.Get("GameRetry"));
            if(!restart.IsEffectivelyVisible||!restart.IsEnabled)
                throw new Exception("Exported winning quest restart unavailable");
            restart.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>game.GameSceneIdForTest==scene.SceneId&&game.Title==project.Name&&
                Displays("Запас: 0")&&Displays("Сдано: 0")&&Displays("Награда: 0")&&!Displays("Вторая сдача: 0"),
                "Victory restart did not return to first quest room with a fresh session");
            await CompleteQuest();
        }
        finally{game.Close();}
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия получателя");
        var copyGraph=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Copied quest graph missing");
        var copyRecipient=copy.Entities.Single(e=>e.Name==recipient.Name);
        if(copyRecipient.Id==recipient.Id||!copyGraph.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==copyRecipient.Id)||
            !copyGraph.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(n,"key")==completed))
            throw new Exception("Copied quest lost local zone or shared completion key");
        var copiedState=new GraphSessionState();copiedState.TryWrite(inventory,2);copiedState.TryWrite(completed,1);copiedState.TryWrite(reward,7);
        using(var world=Start(copy,copyGraph.Compiled,copiedState))
        {Move(world,0,40);Move(world,3,110);Move(world,2,40);Press(world);Expect(world,2,1);}
        var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(disk is null||!authored.Bytes.SequenceEqual(disk.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Quest runtime/export changed source");
    }
}

public partial class MainWindow
{
    /// <summary>Open the ready quest template and play the actual F5 and exported standalone route.</summary>
    private async Task VerifyQuestLabTemplateAsync(DirectoryInfo root)
    {
        const string inventory="Quest.Samples",completed="Quest.Delivered",reward="Quest.Reward";
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Готовое задание",template,questLab:true);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var hud=SceneHud.Read(scene);
        Guid goal=hud.Texts.Single(t=>t.Text==L("QuestLabInitial")).Id;
        var button=hud.Buttons.Single(b=>b.Text==L("QuestLabDeliver"));
        if(scene.Name!=L("TemplateQuestLab")||scene.Entities.Count(e=>e.Name==L("QuestLabCrystal"))!=3||
            scene.Entities.Count(e=>SceneBox2D.Read(e)?.TriggerAction==6)!=2||
            !ProjectTemplateCatalog.Describe("TemplateQuestLabOption",scene.Name,true).Matches("quest"))
            throw new Exception("Quest template catalog or generated room incomplete");
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Quest starter graph missing");
        var editable=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var delivery=editable.QuestTurnInEdits(scene).Single();
        if(editable.CollectibleEdits(scene).Length!=3||delivery.RewardKey!=reward||delivery.RewardAmount!=3||
            editable.LinkedQuestMissionHuds(scene,delivery).Single().Target!=goal||editable.ObjectiveGateEdits(scene).Length!=1||
            !hud.Texts.Any(t=>t.Binding?.SessionKey==reward&&t.Text==L("QuestLabReward")))
            throw new Exception("Quest starter does not expose editable complete quest and reward HUD");
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Quest template F5 missing");
            var view=_runtimePreview??throw new Exception("Quest template viewport missing");
            await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(Func<bool> done,string error)
            {
                world.SetMovementKey(3,true);
                for(int i=0;i<240&&!done()&&!world.GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
                world.SetMovementKey(3,false);
                if(!done())throw new Exception(error);
            }
            string Goal()=>world.Hud.Texts.Single(t=>t.Id==goal).Text;
            if(Goal()!=L("QuestLabInitial")||world.SessionState.Read(inventory)!=0||world.SessionState.Read(reward)!=0)throw new Exception("Quest template fresh goal");
            Walk(()=>world.SessionState.Read(inventory)==3,"Quest template crystals not reachable");Step(15);
            if(Goal()!=L("QuestLabReady"))throw new Exception("Quest template did not show delivery instruction");
            await Task.Delay(80);CaptureTestWindow(view,"quest-lab-ready");
            Walk(()=>world.LogicStatus==EditorLocalization.Format("ScriptQuestNearBoth","E")&&world.CaptureSnapshot().Single(e=>e.Id==ScenePlayer.Read(scene).Id).Transform.PositionX>=95,"Quest template recipient not reachable");
            var before=world.CaptureCheckpoint()??throw new Exception("Quest template before checkpoint missing");
            if(before.SharedState?.Read(inventory)!=3||before.SharedState.Read(completed)!=0||before.SharedState.Read(reward)!=0)throw new Exception("Quest template before checkpoint incorrect");
            world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(15);
            if(world.SessionState.Read(inventory)!=0||world.SessionState.Read(completed)!=1||world.SessionState.Read(reward)!=3||Goal()!=L("QuestLabDone"))
                throw new Exception("Quest template delivery or final goal incorrect");
            await Task.Delay(80);CaptureTestWindow(view,"quest-lab-delivered");
            Walk(()=>world.GameWon,"Quest template exit not reachable");
            var after=world.CaptureCheckpoint()??throw new Exception("Quest template after checkpoint missing");
            if(world.GameLost||world.CheckpointRevision<2||after.SharedState?.Read(completed)!=1||after.SharedState.Read(inventory)!=0||after.SharedState.Read(reward)!=3)
                throw new Exception("Quest template final checkpoint incorrect");
        }
        finally{StopRuntime();}

        string runtime=Path.Combine(root.FullName,"QuestLabRuntimeFixture"),parent=Path.Combine(root.FullName,"QuestLabExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");
        WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),saves=Path.Combine(root.FullName,"QuestLabSaves");
        var exported=await _projectService.OpenAsync(data);
        var authoredBytes=Directory.EnumerateFiles(Path.GetDirectoryName(data)!,"*",SearchOption.AllDirectories)
            .ToDictionary(path=>path,File.ReadAllBytes);
        var firstStore=new CheckpointSaveStore(saves,exported.ProjectId,1);
        var secondStore=new CheckpointSaveStore(saves,exported.ProjectId,2);
        var firstZone=scene.Entities.Single(e=>e.Name==L("QuestLabBefore")).Id;
        var secondZone=scene.Entities.Single(e=>e.Name==L("QuestLabAfter")).Id;
        var recipient=scene.Entities.Single(e=>e.Name==L("QuestLabRecipient")).Id;
        var player=ScenePlayer.Read(scene).Id??throw new Exception("Quest template has no designated player");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        // Every interaction uses the real standalone window. The files are inspected only to assert what the UI saved.
        Button Control(string key)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        ComboBox Slots()=>game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
        bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.IsVisible&&label.Text==text);
        bool State(int count,int flag)=>Displays(L("QuestLabInventory")+count)&&Displays(L("QuestLabDelivered")+flag)&&Displays(L("QuestLabReward")+(flag==1?3:0));
        async Task Until(Func<bool> ready,string error){for(int i=0;i<180&&!ready();i++)await Task.Delay(50);if(!ready())throw new Exception(error);}
        void MoveKey(bool down,PhysicalKey key=PhysicalKey.D)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        bool InWindow(Control control)=>control.IsEffectivelyVisible&&control.Bounds.Width>0&&control.Bounds.Height>0&&
            control.TranslatePoint(default,game) is {} p&&p.X>=-.5&&p.Y>=-.5&&
            p.X+control.Bounds.Width<=game.Bounds.Width+.5&&p.Y+control.Bounds.Height<=game.Bounds.Height+.5;
        async Task MenuFits()
        {
            game.UpdateLayout();
            await Until(()=>InWindow(Slots())&&InWindow(Control("GameSaveCheckpoint"))&&InWindow(Control("GameLoadCheckpoint")),
                "Quest compact pause menu controls lie outside the visible window");
            // Layout may finish before the compositor publishes its new hit-test tree. Wait for
            // the same real pointer hit predicate, not a fixed render delay or a geometry-only substitute.
            var enabled=new Control[]{Slots(),Control("GameSaveCheckpoint"),Control("GameLoadCheckpoint")}.Where(c=>c.IsEnabled).ToArray();
            string? Obscured()
            {
                game.UpdateLayout();
                foreach(var control in enabled)
                {
                    var center=control.TranslatePoint(new Point(control.Bounds.Width/2,control.Bounds.Height/2),game);
                    var hit=center is Point point?game.InputHitTest(point) as Visual:null;
                    if(hit is null||!(ReferenceEquals(hit,control)||hit.GetVisualAncestors().Contains(control)))
                        return "Quest compact pause menu control is obscured: "+control.GetType().Name+" "+center+" hit "+hit?.GetType().Name;
                }
                return null;
            }
            string? obstruction=Obscured();
            for(int frame=0;frame<60&&obstruction is not null;frame++)
            {
                await Task.Delay(50);
                obstruction=Obscured();
            }
            if(obstruction is not null)throw new Exception(obstruction);
        }
        void Click(string key)=>Control(key).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Deliver()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
        double Center(Border visual)=>Canvas.GetLeft(visual)+visual.Width*.5;
        bool AtOrPast(Guid id)=>Marker(player) is {} actor&&Marker(id) is {} zone&&Center(actor)>=Center(zone);
        string SavePath(int slot)=>Path.Combine(saves,"ProjectForge","Saves",exported.ProjectId.ToString("N"),slot==1?"checkpoint.json":$"checkpoint-{slot}.json");
        void AssertSave(CheckpointSave saved,Guid zone,int amount,int flag)
        {
            int Read(string key)=>saved.Session.SingleOrDefault(value=>value.Key==key)?.Value??0;
            if(saved.ProjectId!=exported.ProjectId||saved.SceneId!=scene.SceneId||saved.ZoneId!=zone||
                Read(inventory)!=amount||Read(completed)!=flag||Read(reward)!=(flag==1?3:0)||saved.Session.Count(value=>value.Key.StartsWith("ForgePickup.",StringComparison.Ordinal)&&value.Value==1)!=3)
                throw new Exception("Quest standalone saved unexpected mission or pickup state");
        }
        async Task OpenFresh()
        {
            game=RuntimePreviewWindow.OpenGame(data,saves);game.Width=640;game.Height=420;game.Show();
            await Until(()=>Displays(L("QuestLabInitial"))&&State(0,0),"Reopened Quest game did not start a fresh run");
        }
        try
        {
            game.Width=640;game.Height=420;game.Show();
            await Until(()=>Displays(L("QuestLabInitial"))&&Displays(L("QuestLabControls"))&&Displays(L("QuestLabLegend")),"Quest standalone initial instructions missing");
            // Wait for the first laid-out native sprite frame; the initial HUD can render before the world canvas is measured.
            await Until(()=>game.GetVisualDescendants().OfType<Border>().Count(b=>b.Tag is Guid&&b.Child is Image{Source:not null})>=5,
                "Quest standalone room sprites not rendered");
            await Task.Delay(80);
            var overlay=game.GetVisualDescendants().OfType<HudPreviewCanvas>().Single();
            var elements=overlay.Children.Where(c=>c.IsVisible&&c.Tag is Guid).ToArray();
            foreach(var marker in game.GetVisualDescendants().OfType<Border>().Where(b=>b.Tag is Guid&&b.Child is Image{Source:not null}))
                foreach(var element in elements)
                {
                    var a=marker.Bounds;var b=element.Bounds;
                    if(Math.Min(a.Right,b.Right)-Math.Max(a.X,b.X)>.5&&Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Y,b.Y)>.5)
                        throw new Exception("Quest small-window HUD overlaps a world sprite");
                }
            CaptureTestWindow(game,"quest-lab-game-small");
            Pause();await MenuFits();
            if(!Slots().IsVisible||Control("GameSaveCheckpoint").IsEnabled||Control("GameLoadCheckpoint").IsEnabled)
                throw new Exception("Quest empty slot offered save/load before a checkpoint");
            Pause();
            MoveKey(true);
            await Until(()=>Displays(EditorLocalization.Format("ScriptQuestNearBoth","E"))&&State(3,0),"Quest standalone recipient missing");
            MoveKey(false);Pause();await MenuFits();
            if(!Control("GameSaveCheckpoint").IsEnabled)throw new Exception("Quest first checkpoint cannot be saved from pause");
            Click("GameSaveCheckpoint");
            if(!Displays(L("GameSaveDone"))||!Control("GameLoadCheckpoint").IsEnabled||secondStore.Exists())
                throw new Exception("Quest first slot save controls or isolation incorrect");
            AssertSave(firstStore.Load(),firstZone,3,0);
            await MenuFits();CaptureTestWindow(game,"quest-lab-saved-before");
        }
        finally{game.Close();}
        byte[] firstBytes=File.ReadAllBytes(SavePath(1));

        // Closing and reopening with the same root keeps slots but does not silently load them.
        await OpenFresh();
        try
        {
            Pause();await MenuFits();
            if(Slots().SelectedIndex!=0||!Control("GameLoadCheckpoint").IsEnabled||Control("GameSaveCheckpoint").IsEnabled)
                throw new Exception("Quest first slot unavailable after reopen");
            Click("GameLoadCheckpoint");
            await Until(()=>!Slots().IsVisible&&State(3,0)&&Displays(L("QuestLabReady")),"Quest first slot failed to restore ready mission");
            MoveKey(true);await Until(()=>Displays(EditorLocalization.Format("ScriptQuestNearBoth","E"))&&AtOrPast(recipient),"Quest restored recipient not reached");MoveKey(false);
            Deliver();
            await Until(()=>Displays(L("QuestLabDone"))&&State(0,1),"Quest restored delivery failed");
            // The after-checkpoint is physically beyond the recipient but before the finish.
            MoveKey(true);await Until(()=>AtOrPast(secondZone),"Quest second checkpoint not reached");MoveKey(false);Pause();await MenuFits();
            Slots().SelectedIndex=1;
            if(Control("GameLoadCheckpoint").IsEnabled||!Control("GameSaveCheckpoint").IsEnabled)
                throw new Exception("Quest second slot not independently empty");
            Click("GameSaveCheckpoint");
            if(!Displays(L("GameSaveDone"))||!Control("GameLoadCheckpoint").IsEnabled)
                throw new Exception("Quest second checkpoint save not confirmed");
            AssertSave(secondStore.Load(),secondZone,0,1);
            if(!firstBytes.SequenceEqual(File.ReadAllBytes(SavePath(1))))throw new Exception("Quest second slot overwrote first slot");
            await MenuFits();CaptureTestWindow(game,"quest-lab-saved-after");
        }
        finally{game.Close();}
        byte[] secondBytes=File.ReadAllBytes(SavePath(2));
        await OpenFresh();
        try
        {
            Pause();await MenuFits();Slots().SelectedIndex=1;Click("GameLoadCheckpoint");
            await Until(()=>!Slots().IsVisible&&State(0,1)&&Displays(L("QuestLabDone")),"Quest second slot failed to restore completed mission");
            MoveKey(true,PhysicalKey.A);await Until(()=>Displays(L("ScriptQuestAlready")),"Restored quest recipient did not remember delivery");MoveKey(false,PhysicalKey.A);
            // Try both genuine action sources again at the actual recipient after restoring from disk.
            MoveKey(true,PhysicalKey.E);await Task.Delay(100);MoveKey(false,PhysicalKey.E);Deliver();await Task.Delay(100);
            await Until(()=>Displays(L("ScriptQuestAlready"))&&State(0,1),"Quest duplicate delivery spent items or changed completion");
            if(Marker(recipient) is null||scene.Entities.Where(e=>e.Name==L("QuestLabCrystal")).Any(e=>Marker(e.Id) is not null))
                throw new Exception("Quest restored pickups were visible again");
            Pause();await MenuFits();Slots().SelectedIndex=2;
            if(Control("GameLoadCheckpoint").IsEnabled)throw new Exception("Quest third slot not empty");
            // A well-formed save belonging to a different project and a malformed save must both be rejected in place.
            Guid foreign=Guid.NewGuid();var foreignSave=secondStore.Load() with { ProjectId=foreign };
            File.WriteAllBytes(SavePath(3),CheckpointSaveCodec.Encode(foreignSave,foreign));
            foreach(bool corrupt in new[]{false,true})
            {
                if(corrupt)File.WriteAllText(SavePath(3),"{bad");
                byte[] rejected=File.ReadAllBytes(SavePath(3));
                Slots().SelectedIndex=1;Slots().SelectedIndex=2;
                if(!Control("GameLoadCheckpoint").IsEnabled)throw new Exception("Quest invalid slot absent from menu");
                var actor=Marker(player)??throw new Exception("Quest restored player marker missing");
                double x=Center(actor);
                Click("GameLoadCheckpoint");
                string failure=EditorLocalization.Format("GameLoadFailed","");
                if(!Slots().IsVisible||!State(0,1)||!Displays(L("QuestLabDone"))||Marker(player)!=actor||Center(actor)!=x||
                    !game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text?.StartsWith(failure,StringComparison.Ordinal)==true)||
                    !rejected.SequenceEqual(File.ReadAllBytes(SavePath(3))))
                    throw new Exception("Invalid quest save replaced the paused world or damaged the slot");
            }
            if(!firstBytes.SequenceEqual(File.ReadAllBytes(SavePath(1)))||!secondBytes.SequenceEqual(File.ReadAllBytes(SavePath(2))))
                throw new Exception("Rejected quest save damaged a valid slot");
            await MenuFits();CaptureTestWindow(game,"quest-lab-invalid-save");
            Pause();MoveKey(true);await Until(()=>Displays(L("ScriptObjectiveReached")),"Quest standalone restored finish missing");MoveKey(false);
            if(!State(0,1)||!Displays(L("QuestLabDone")))throw new Exception("Quest victory lost restored mission state");
        }
        finally{game.Close();}
        if(!authoredBytes.Keys.ToHashSet().SetEquals(Directory.EnumerateFiles(Path.GetDirectoryName(data)!,"*",SearchOption.AllDirectories))||
            authoredBytes.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Quest standalone save/load modified exported Data");
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))throw new Exception("Quest template source modified");

        // Normal edited re-export retains project/checkpoint UUIDs, but old first slot's pose
        // can no longer touch the moved checkpoint. A hazard there makes accidental acceptance observable.
        var oldSave=firstStore.Load();
        var oldZone=scene.Entities.Single(e=>e.Id==firstZone);
        var movedZone=ForgeSceneTransform2D.Write(oldZone,ForgeSceneTransform2D.Read(oldZone) with{PositionX=220});
        var oldSpawnHazard=SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Changed level hazard"},
            new ForgeTransform2D(oldSave.X,oldSave.Y,0,1,1)),new SceneBox2D(30,30,IsTrigger:true,TriggerAction:2));
        var updatedScene=scene with{Entities=[..scene.Entities.Select(e=>e.Id==firstZone?movedZone:e),oldSpawnHazard]};
        var sourceBeforeReexport=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories)
            .ToDictionary(path=>path,File.ReadAllBytes);
        string updatedParent=Path.Combine(root.FullName,"QuestUpdatedExport");
        Directory.CreateDirectory(updatedParent);
        string updatedExe=await ProjectService.ExportGameAsync(runtime,updatedParent,project,updatedScene);
        string updatedData=Path.Combine(Path.GetDirectoryName(updatedExe)!,"Data","Project.forgeproj");
        var updatedProject=await _projectService.OpenAsync(updatedData);
        if(updatedProject.ProjectId!=project.ProjectId||!firstStore.Exists()||!secondStore.Exists())
            throw new Exception("Updated quest did not retain project/slot identity");
        var updatedBytes=Directory.EnumerateFiles(Path.GetDirectoryName(updatedData)!,"*",SearchOption.AllDirectories)
            .ToDictionary(path=>path,File.ReadAllBytes);
        game=RuntimePreviewWindow.OpenGame(updatedData,saves);
        try
        {
            game.Width=640;game.Height=420;game.Show();
            await Until(()=>State(0,0)&&Displays(L("QuestLabInitial")),"Updated quest fresh state missing");
            Pause();await MenuFits();
            if(!Control("GameLoadCheckpoint").IsEnabled||Slots().SelectedIndex!=0)
                throw new Exception("Stale but well-formed first slot not available for explicit load");
            var actor=Marker(player)??throw new Exception("Updated quest paused actor missing");
            double x=Center(actor);
            Click("GameLoadCheckpoint");
            if(!Slots().IsVisible||!State(0,0)||Marker(player)!=actor||Center(actor)!=x)
            {
                for(int i=0;i<80&&!Displays(L("GameLost"));i++)await Task.Delay(50);
                throw new Exception("Moved checkpoint slot replaced active World; defeat="+Displays(L("GameLost")));
            }
            if(!Displays(L("QuestLabInitial"))||!game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==
                    EditorLocalization.Format("GameLoadFailed",L("GameCheckpointPositionIncompatible")))||
                !firstBytes.SequenceEqual(File.ReadAllBytes(SavePath(1))))
                throw new Exception("Moved checkpoint rejection did not preserve paused World and slot");
            Slots().SelectedIndex=1;
            if(!Control("GameLoadCheckpoint").IsEnabled)throw new Exception("Compatible old second slot unavailable");
            Click("GameLoadCheckpoint");
            await Until(()=>!Slots().IsVisible&&State(0,1)&&Displays(L("QuestLabDone")),"Compatible old slot did not restore after stale rejection");
            MoveKey(true);await Until(()=>Displays(L("ScriptObjectiveReached")),"Updated quest compatible checkpoint could not win");MoveKey(false);
            if(!firstBytes.SequenceEqual(File.ReadAllBytes(SavePath(1)))||!secondBytes.SequenceEqual(File.ReadAllBytes(SavePath(2))))
                throw new Exception("Updated quest load altered original slots");
        }
        finally{game.Close();}
        if(updatedBytes.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||
            sourceBeforeReexport.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||
            authoredBytes.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||
            originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Updated quest load mutated export or authored project");
        VerifyCheckpointPoseCompatibility(root);
    }
}

public partial class MainWindow
{
    /// <summary>Author explicit non-consuming access and play through the locked portal twice in actual editor/game worlds.</summary>
    private async Task VerifyLockedPortalRecipeAsync(DirectoryInfo root)
    {
        const string inventory="Inventory.Keys",blocked="Нужны ключи.",stock="Ключи: ",targetLabel="Вы вошли в комнату";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Портал по ключам");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        const string sprite="Assets/Sprites/crystal.png";
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,sprite));
        var scene=await _projectService.LoadMainSceneAsync(project);
        var target=await _projectService.CreateSceneAsync(project,"Комната доступа");
        var decoy=await _projectService.CreateSceneAsync(project,"Другая комната");
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        ForgeSceneEntity Zone(string name,double x,int action=0,Guid? destination=null)=>SceneBox2D.Write(Object(name,x),new SceneBox2D(12,30,IsTrigger:true,TriggerAction:action,TargetScene:destination));
        var actor=SceneBox2D.Write(Object("Игрок",0),new SceneBox2D(4,4));
        var portal=Object("Запертый портал",80);var pickup=ForgeSceneSprite2D.Write(Zone("Ключи",150),sprite);
        var otherActor=SceneBox2D.Write(Object("Игрок в комнате",0),new SceneBox2D(4,4));
        var back=Zone("Назад",60,7,scene.SceneId);
        var binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=inventory};
        HudText Text(string text,double y,HudBinding? value=null)=>new(){Id=Guid.NewGuid(),Text=text,Anchor=HudAnchor.TopLeft,OffsetX=8,OffsetY=y,Width=420,Height=28,FontSize=18,Color="#FFFFFF",Binding=value};
        HudButton ButtonText(double x)=>new(){Id=Guid.NewGuid(),Text="Войти",Anchor=HudAnchor.TopRight,OffsetX=x,OffsetY=8,Width=100,Height=35,FontSize=15,Color="#FFFFFF",Background="#205040"};
        var occupied=ButtonText(8);var button=ButtonText(116);
        scene=SceneHud.Write(new ScenePlayer(actor.Id,100).Write(scene with{Entities=[actor,portal,pickup]}),new HudDocument{Version=1,Texts=[Text(stock,8,binding)],Buttons=[occupied,button]});
        target=SceneHud.Write(new ScenePlayer(otherActor.Id,100).Write(target with{Entities=[otherActor,back]}),new HudDocument{Version=1,Texts=[Text(targetLabel,8),Text(stock,40,binding)]});
        await _projectService.SaveSceneAsync(project,scene);await _projectService.SaveSceneAsync(project,target);
        var preset=MechanicPreset.All.Single(p=>p.Id=="LockedPortal");
        if(preset.Unavailable(scene,portal,false,false,true) is not null||preset.Unavailable(scene,portal,false,false,false) is null||
            preset.Unavailable(scene,actor,false,false,true) is null||preset.Unavailable(scene,Zone("Native",10,7,target.SceneId),false,false,true) is null)
            throw new Exception("Locked portal catalog did not protect invalid bodies, scenes or native portal");
        await ShowProjectAsync(project);RefreshHierarchy(portal.Id);ResetHistory();RefreshHierarchy(portal.Id);
        var browse=ShowMechanicsAsync();MechanicsWindow? catalogWindow=null;
        try
        {
            for(int i=0;i<100&&catalogWindow is null;i++){catalogWindow=OwnedWindows.OfType<MechanicsWindow>().SingleOrDefault(w=>w.IsVisible);if(catalogWindow is null)await Task.Delay(20);}
            if(catalogWindow is null)throw new Exception("Locked portal catalog not opened");
            catalogWindow.GetVisualDescendants().OfType<ListBox>().Single(c=>c.Name=="MechanicList").SelectedItem=preset;await Task.Delay(60);
            var apply=catalogWindow.GetVisualDescendants().OfType<Button>().Single(c=>c.Name=="MechanicApply");
            if(!apply.IsEnabled||SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==portal.Id)) is not null)throw new Exception("Locked portal catalog draft mutated scene");
            apply.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await browse;
        }
        finally{if(catalogWindow?.IsVisible==true)catalogWindow.Close();await browse;}
        if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==portal.Id)) is not {IsTrigger:true,TriggerAction:0})throw new Exception("Locked portal was not passive");
        MoveHistory(false);if(SceneBox2D.Read(_currentScene!.Entities.Single(e=>e.Id==portal.Id)) is not null)throw new Exception("Locked portal collider undo");
        MoveHistory(true);if(!await SaveCurrentAsync())throw new Exception("Locked portal collider save");
        scene=_currentScene!;portal=scene.Entities.Single(e=>e.Id==portal.Id);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),ProjectService.GraphSceneTargets(level,catalog),ProjectService.GraphEntities(level),ProjectService.GraphButtons(level),ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var initial=SceneGraphDraft.Create("Доступ",ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        initial.AttachPersistentCollectible(pickup,new(inventory,3,stock));
        void Existing(string type,Guid? id,string key,double y)
        {
            var entry=initial.AddNode(type,40,y);initial.SetProperties(entry,key,id,0);initial.Connect(entry,"out",initial.AddNode(GraphNodeTypes.End,320,y));
        }
        Existing(GraphNodeTypes.KeyDown,null,"R",3000);Existing(GraphNodeTypes.UiClick,occupied.Id,"",3240);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,initial.Document,null);
        var before=source.Bytes.ToArray();var sceneBefore=File.ReadAllBytes(scene.SceneFilePath);
        var settings=new LockedPortalSettings(inventory,2,blocked,"E",button.Id,target.SceneId);
        var untouched=Draft(scene,source.Document);var original=untouched.Document;
        foreach(var bad in new[]{settings with{CounterKey="bad key"},settings with{CounterKey=CollectibleScriptSettings.FlagKey(pickup.Id)},settings with{Required=0},settings with{Required=1_000_001},settings with{Key="W"},settings with{Key="R"},settings with{Button=occupied.Id},settings with{Button=Guid.NewGuid()},settings with{Key=null,Button=null},settings with{Destination=scene.SceneId},settings with{Destination=Guid.NewGuid()},settings with{BlockMessage=" "}})
        {
            try{untouched.AttachLockedPortal(scene,portal,bad);throw new Exception("Invalid locked portal accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(untouched.Document,original)||untouched.CanUndo)throw new Exception("Invalid locked portal changed draft");
        }
        async Task Configure(bool apply)
        {
            RefreshHierarchy(portal.Id);OnAttachVisualScriptClick(this,new RoutedEventArgs());TriggerScriptPickerWindow? picker=null;
            for(int i=0;i<100&&picker is null;i++){picker=OwnedWindows.OfType<TriggerScriptPickerWindow>().SingleOrDefault(w=>w.IsVisible);if(picker is null)await Task.Delay(20);}
            if(picker is null)throw new Exception("Locked portal picker missing");
            T Find<T>(string name)where T:Control=>picker.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            try
            {
                Find<ComboBox>("TriggerScriptRecipe").SelectedIndex=7;await Task.Delay(70);
                var save=Find<Button>("TriggerScriptApply");var goal=Find<ComboBox>("TriggerQuestDestination");var key=Find<ComboBox>("TriggerQuestKey");var buttons=Find<ComboBox>("TriggerQuestButton");
                var preview=Find<TextBlock>("TriggerQuestPreview");var counter=Find<TextBox>("TriggerQuestCounter");var amount=Find<TextBox>("TriggerQuestRequired");
                if(save.IsEnabled||!goal.IsVisible||goal.Items.Count!=2||Find<TextBox>("TriggerQuestCompletion").IsVisible||Find<ComboBox>("TriggerQuestOutcome").IsVisible||key.SelectedItem?.ToString()!="E"||key.Items.Cast<object>().Any(o=>o.ToString() is "R" or "W")||buttons.Items.Count!=2)
                    throw new Exception("Locked portal picker allowed implicit target, conflicting input or spending fields");
                counter.Text=inventory;amount.Text="2";Find<TextBox>("TriggerLockedPortalBlockedText").Text=blocked;
                buttons.SelectedItem=buttons.Items.Cast<object>().Single(o=>o.ToString()!.Contains(button.Id.ToString("D")));
                goal.SelectedItem=goal.Items.OfType<PortalRepairWindow.Destination>().Single(d=>d.Id==target.SceneId);await Task.Delay(80);
                if(!save.IsEnabled||preview.Text is not { } text||!text.Contains(target.SceneId.ToString("D"))||!text.Contains(inventory)||!text.Contains(button.Id.ToString("D"))||!text.Contains(blocked))throw new Exception("Locked portal preview omitted exact choices");
                if(apply)CaptureTestWindow(picker,"locked-portal-preview");
                Find<Button>(apply?"TriggerScriptApply":"TriggerScriptCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100&&picker.IsVisible;i++)await Task.Delay(20);
            }
            finally{if(picker.IsVisible)picker.Close();}
        }
        await Configure(false);await Task.Delay(80);
        var canceled=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(canceled is null||!before.SequenceEqual(canceled.Bytes)||OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible))throw new Exception("Locked portal cancel rewrote graph");
        await Configure(true);GraphEditorWindow? graph=null;
        for(int i=0;i<100&&graph is null;i++){graph=OwnedWindows.OfType<GraphEditorWindow>().SingleOrDefault(w=>w.IsVisible);if(graph is null)await Task.Delay(20);}
        if(graph is null)throw new Exception("Locked portal graph editor missing");
        try
        {
            Button Find(string key)=>graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
            await Task.Delay(70);var undo=Find("GraphUndo");var redo=Find("GraphRedo");var unsaved=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!undo.IsEnabled||unsaved is null||!before.SequenceEqual(unsaved.Bytes))throw new Exception("Locked portal saved prematurely");
            undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);if(undo.IsEnabled||!redo.IsEnabled)throw new Exception("Locked portal is not one undo");
            redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(60);Find("SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&graph.IsVisible;i++)await Task.Delay(30);if(graph.IsVisible)throw new Exception("Locked portal graph save failed");
        }
        finally{if(graph.IsVisible)graph.Close(false);}
        var authored=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Locked portal graph absent");
        if(source.Document.Connections.Any(edge=>!authored.Document.Connections.Contains(edge))||!sceneBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            authored.Document.Nodes.Where(n=>!source.Document.Nodes.Any(old=>old.Id==n.Id)).Any(n=>n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt))
            throw new Exception("Locked portal changed original graph or writes shared inventory");
        var duplicate=Draft(scene,authored.Document);var previous=duplicate.Document;
        try{duplicate.AttachLockedPortal(scene,portal,settings);throw new Exception("Locked portal overwrote handler");}catch(InvalidOperationException){}
        if(!ReferenceEquals(previous,duplicate.Document))throw new Exception("Locked portal duplicate mutated draft");
        var state=new GraphSessionState();state.TryWrite(inventory,3);var instance=authored.Compiled.Instantiate(session:state);instance.Start();
        if(instance.KeyChanged("E",true,GraphCompiler.MaxNodes).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene))throw new Exception("Locked portal outside transitioned");
        instance.KeyChanged("E",false,GraphCompiler.MaxNodes);instance.Enter(portal.Id);instance.Exit(portal.Id);
        if(instance.KeyChanged("E",true,GraphCompiler.MaxNodes).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene))throw new Exception("Locked portal exited zone still transitioned");
        instance.KeyChanged("E",false,GraphCompiler.MaxNodes);instance.Enter(portal.Id);
        if(!instance.KeyChanged("E",true,GraphCompiler.MaxNodes).Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==target.SceneId)||state.Read(inventory)!=3)
            throw new Exception("Locked portal wrong target or spent keys");
        var exact=new GraphSessionState();exact.TryWrite(inventory.ToLowerInvariant(),3);
        var exactInstance=authored.Compiled.Instantiate(session:exact);exactInstance.Start();exactInstance.Enter(portal.Id);
        var denied=exactInstance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(denied.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene)||denied.Message!=settings.Gate.FailurePrefix+"0"||exact.Count!=1)
            throw new Exception("Locked portal confused differently cased key or wrote missing state");
        exactInstance.KeyChanged("E",false,GraphCompiler.MaxNodes);exact.TryWrite(inventory,2);
        for(int i=0;i<GraphSessionState.MaxKeys-2;i++)exact.TryWrite("Fill."+i,0);
        var exactResult=exactInstance.KeyChanged("E",true,GraphCompiler.MaxNodes);
        if(exactResult.Commands.Count(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==target.SceneId)!=1||exact.Read(inventory)!=2||exact.Count!=GraphSessionState.MaxKeys)
            throw new Exception("Locked portal exact threshold or full session read-only access failed");

        // Actual editor F5/F6: denied below threshold, enter again with stock, transition and retain it.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Locked portal F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Move(int direction,int ticks){world.SetMovementKey(direction,true);Step(ticks);world.SetMovementKey(direction,false);}
            void Press(){world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);}
            Press();if(world.LogicStatus!=L("ScriptLockedPortalOutside"))throw new Exception("Locked portal F5 outside not denied");
            Move(3,48);Press();if(world.LogicStatus!=settings.Gate.FailurePrefix+"0"||_runtimeScene?.SceneId!=scene.SceneId)throw new Exception("Locked portal F5 insufficient not denied");
            Move(3,45);if(world.SessionState.Read(inventory)!=3)throw new Exception("Locked portal F5 pickup missing");
            Move(1,45);if(_runtimeScene?.SceneId!=scene.SceneId||world.LogicStatus!=settings.NearPrompt)throw new Exception("Locked portal automatic entry or reentry prompt wrong");
            world.SetGraphKey("E",true);world.QueueHudClick(button.Id);Step(1);
            if(_runtimeScene?.SceneId!=target.SceneId||_runtimeService?.SessionState.Read(inventory)!=3)throw new Exception("Locked portal F5 failed explicit transition or spent key");
        }
        finally{StopRuntime();}
        // Exported Data: use actual window controls, return to the original room and use the same key again.
        string runtime=Path.Combine(root.FullName,"LockedPortalRuntime"),parent=Path.Combine(root.FullName,"LockedPortalExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"LockedPortalSaves"));
        try
        {
            game.Show();bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
            async Task Until(Func<bool> ready,string error){for(int i=0;i<180&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
            void Key(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
            void Enter()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays(stock+"0"),"Locked portal standalone initial HUD");Enter();await Until(()=>Displays(L("ScriptLockedPortalOutside")),"Locked portal standalone outside denied");
            Key(PhysicalKey.D,true);await Until(()=>Displays(settings.NearPrompt),"Locked portal standalone zone missing");Key(PhysicalKey.D,false);Enter();
            await Until(()=>Displays(settings.Gate.FailurePrefix+"0"),"Locked portal standalone insufficient not denied");
            Key(PhysicalKey.D,true);await Until(()=>Displays(stock+"3"),"Locked portal standalone keys not collected");Key(PhysicalKey.D,false);
            Key(PhysicalKey.A,true);await Until(()=>Displays(settings.NearPrompt),"Locked portal standalone reentry missing");Key(PhysicalKey.A,false);Enter();
            await Until(()=>Displays(targetLabel)&&Displays(stock+"3"),"Locked portal standalone target/stock wrong");CaptureTestWindow(game,"locked-portal-destination");
            Key(PhysicalKey.D,true);await Until(()=>!Displays(targetLabel)&&Displays(stock+"3"),"Locked portal standalone did not return with stock");Key(PhysicalKey.D,false);
            Key(PhysicalKey.D,true);await Until(()=>Displays(settings.NearPrompt),"Locked portal returned scene gate missing");Key(PhysicalKey.D,false);
            Key(PhysicalKey.E,true);await Until(()=>Displays(targetLabel)&&Displays(stock+"3"),"Locked portal standalone second access failed");Key(PhysicalKey.E,false);
        }
        finally{game.Close();}
        var copied=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия портала");
        var copiedGraph=await ProjectService.LoadSceneGraphAsync(project,copied)??throw new Exception("Locked portal copy missing graph");
        var copiedPortal=copied.Entities.Single(e=>e.Name==portal.Name);
        if(copiedPortal.Id==portal.Id||!copiedGraph.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&SceneGraphDraft.ReadId(n,"entity_id")==copiedPortal.Id)||
            !copiedGraph.Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.ChangeScene&&SceneGraphDraft.ReadId(n,"scene_id")==target.SceneId))throw new Exception("Locked portal copy lost local or destination identity");
        var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
        if(disk is null||!authored.Bytes.SequenceEqual(disk.Bytes)||!sceneBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Locked portal runtime changed authored files");
    }
}

public partial class MainWindow
{
    /// <summary>Play the generated two-room escape with actual F5 and exported standalone autosave/reopen.</summary>
    private async Task VerifyVaultEscapeTemplateAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys",core="Vault.Core";
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Ядро хранилища",template,vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);
        var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);
        var campHud=SceneHud.Read(camp);var vaultHud=SceneHud.Read(vault);
        var campGoal=campHud.Texts.Single(t=>t.Text==L("VaultEscapeStart")).Id;
        var vaultGoal=vaultHud.Texts.Single(t=>t.Text==L("VaultEscapeFind")).Id;
        var button=campHud.Buttons.Single(b=>b.Text==L("VaultEscapeButton"));
        var artifact=vault.Entities.Single(e=>e.Name==L("VaultEscapeCore"));
        var crystals=camp.Entities.Where(e=>e.Name==L("VaultEscapeKey")).ToArray();
        var gate=camp.Entities.Single(e=>e.Name==L("VaultEscapeGate"));
        var vaultSave=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var campSave=camp.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==6);
        var access=new LockedPortalSettings(keys,2,L("VaultEscapeBlocked"),"E",button.Id,vault.SceneId);
        if(catalog.Length!=2||camp.Name!=L("VaultEscapeCamp")||vault.Name!=L("VaultEscapeVault")||crystals.Length!=2||
            !SceneCheckpointAutosave.Read(camp)||!SceneCheckpointAutosave.Read(vault)||SceneBox2D.Read(gate) is not {IsTrigger:true,TriggerAction:0}||
            !ProjectTemplateCatalog.Describe("TemplateVaultEscapeOption",L("TemplateVaultEscape"),true).Matches("vault"))
            throw new Exception("Vault escape missing scenes, key access, autosave or catalog metadata");
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            EngineRuntimeService World()=>_runtimeService??throw new Exception("Vault F5 world missing");
            async Task Focus(){if(_runtimePreview is {} view){view.Width=740;view.Height=540;view.UpdateLayout();}await Task.Delay(60);World().SetPreviewFocus(true);}
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            void Walk(Func<bool> done,string error,int direction=3)
            {
                var world=World();world.SetMovementKey(direction,true);
                for(int i=0;i<280&&!done()&&!World().GameEnded;i++)OnStepRuntimeClick(this,new RoutedEventArgs());
                if(ReferenceEquals(world,_runtimeService))world.SetMovementKey(direction,false);
                if(!done())throw new Exception(error);
            }
            string Goal(Guid id)=>World().Hud.Texts.Single(t=>t.Id==id).Text;
            void Expect(int stock,int found){if(World().SessionState.Read(keys)!=stock||World().SessionState.Read(core)!=found)throw new Exception("Vault F5 shared inventory mismatch");}
            await Focus();Expect(0,0);if(Goal(campGoal)!=L("VaultEscapeStart"))throw new Exception("Vault F5 initial objective missing");
            // Bypass the keys above the corridor to demonstrate the locked gate really refuses access.
            var world=World();world.SetMovementKey(0,true);Step(34);world.SetMovementKey(0,false);
            world.SetMovementKey(3,true);Step(118);world.SetMovementKey(3,false);
            world.SetMovementKey(2,true);Step(34);world.SetMovementKey(2,false);
            if(world.LogicStatus!=access.NearPrompt)throw new Exception("Vault F5 bypass did not reach portal");
            world.SetGraphKey("E",true);Step(1);world.SetGraphKey("E",false);Step(1);
            if(world.LogicStatus!=access.Gate.FailurePrefix+"0"||_runtimeScene?.SceneId!=camp.SceneId)throw new Exception("Vault F5 unqualified portal did not refuse");
            Walk(()=>World().SessionState.Read(keys)==2,"Vault F5 keys unreachable",1);Step(15);Expect(2,0);
            if(Goal(campGoal)!=L("VaultEscapeReady"))throw new Exception("Vault F5 ready objective missing");
            Walk(()=>World().LogicStatus==access.NearPrompt,"Vault F5 portal reentry unreachable");
            var before=World().CaptureCheckpoint()??throw new Exception("Vault F5 station checkpoint missing");
            if(before.Zone!=campSave.Id||before.SharedState?.Read(keys)!=2||before.SharedState.Read(core)!=0)throw new Exception("Vault F5 station checkpoint snapshot incorrect");
            // Explicit key takes the player to the exact destination; merely entering did not.
            World().SetGraphKey("E",true);Step(1);if(_runtimeScene?.SceneId!=vault.SceneId)throw new Exception("Vault F5 E transition failed");await Focus();Expect(2,0);
            Walk(()=>World().SessionState.Read(core)==1,"Vault F5 core not reachable");Step(15);Expect(2,1);
            if(Goal(vaultGoal)!=L("VaultEscapeBack"))throw new Exception("Vault F5 return objective missing");
            Walk(()=>World().HasCheckpoint,"Vault F5 vault checkpoint unreachable");
            var after=World().CaptureCheckpoint()??throw new Exception("Vault F5 vault checkpoint missing");
            if(after.Zone!=vaultSave.Id||after.SharedState?.Read(keys)!=2||after.SharedState.Read(core)!=1)throw new Exception("Vault F5 core save snapshot incorrect");
            Walk(()=>_runtimeScene?.SceneId==camp.SceneId,"Vault F5 return unreachable");await Focus();Expect(2,1);
            if(Goal(campGoal)!=L("VaultEscapeDone")||World().CaptureSnapshot().Any(e=>crystals.Any(c=>c.Id==e.Id)&&e.Visible))throw new Exception("Vault F5 returned objective/keys restored incorrectly");
            // Revisit deliberately; the reusable keys remain and the collected core remains hidden.
            Walk(()=>World().LogicStatus==access.NearPrompt,"Vault F5 revisit portal unreachable");World().QueueHudClick(button.Id);Step(1);
            if(_runtimeScene?.SceneId!=vault.SceneId)throw new Exception("Vault F5 HUD revisit failed");await Focus();Expect(2,1);
            if(World().CaptureSnapshot().Single(e=>e.Id==artifact.Id).Visible||Goal(vaultGoal)!=L("VaultEscapeBack"))throw new Exception("Vault F5 core respawned on revisit");
            Walk(()=>_runtimeScene?.SceneId==camp.SceneId,"Vault F5 revisit return unreachable");await Focus();Expect(2,1);
            Walk(()=>World().GameWon,"Vault F5 finished exit unreachable");if(World().GameLost||Goal(campGoal)!=L("VaultEscapeVictory"))throw new Exception("Vault F5 final condition/caption incorrect");
        }
        finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"VaultEscapeRuntime"),parent=Path.Combine(root.FullName,"VaultEscapeExport"),saves=Path.Combine(root.FullName,"VaultEscapeSaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,camp),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);var auto=CheckpointSaveStore.Autosave(saves,exported.ProjectId);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
        bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
        async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(40);if(!ready())throw new Exception(error);}
        void Move(bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D});
        void Enter()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Pause()=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
        void SmallWindow(){game.Width=640;game.Height=420;game.Show();}
        try
        {
            SmallWindow();await Until(()=>Displays(L("VaultEscapeStart"))&&State(0,0)&&Displays(L("VaultEscapeControls"))&&Displays(L("VaultEscapeLegendCamp")),"Vault standalone initial instructions missing");
            await Until(()=>game.GetVisualDescendants().OfType<Border>().Count(b=>b.Tag is Guid&&b.Child is Image{Source:not null})>=4,"Vault standalone sprites missing");
            game.UpdateLayout();await Task.Delay(80);
            var overlay=game.GetVisualDescendants().OfType<HudPreviewCanvas>().Single();
            foreach(var marker in game.GetVisualDescendants().OfType<Border>().Where(b=>b.Tag is Guid&&b.Child is Image{Source:not null}))
                foreach(var element in overlay.Children.Where(c=>c.IsVisible&&c.Tag is Guid))
                {
                    var a=marker.Bounds;var b=element.Bounds;
                    if(Math.Min(a.Right,b.Right)-Math.Max(a.X,b.X)>.5&&Math.Min(a.Bottom,b.Bottom)-Math.Max(a.Y,b.Y)>.5)
                        throw new Exception("Vault small-window HUD overlaps a world sprite");
                }
            CaptureTestWindow(game,"vault-escape-start-small");
            Move(true);await Until(()=>Displays(access.NearPrompt)&&State(2,0)&&Displays(L("VaultEscapeReady")),"Vault standalone keys/portal unreachable");Move(false);
            await Until(()=>auto.Exists()&&auto.Load().SceneId==camp.SceneId,"Vault standalone station autosave missing");Enter();
            await Until(()=>Displays(L("VaultEscapeVault"))&&Displays(L("VaultEscapeFind"))&&State(2,0),"Vault standalone explicit portal failed");
            await Until(()=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.Tag is Guid id&&id==artifact.Id&&b.Child is Image{Source:not null}),"Vault standalone core sprite missing");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"vault-escape-vault-small");
            Move(true);await Until(()=>Displays(L("VaultEscapeBack"))&&State(2,1)&&auto.Exists()&&auto.Load().SceneId==vault.SceneId,"Vault standalone core/checkpoint not reached");Move(false);
            var saved=auto.Load();if(saved.ZoneId!=vaultSave.Id||saved.Session.Single(v=>v.Key==keys).Value!=2||saved.Session.Single(v=>v.Key==core).Value!=1)
                throw new Exception("Vault standalone autosave did not persist inventory/core");
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"vault-escape-core-small");
        }
        finally{game.Close();}
        game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            SmallWindow();await Until(()=>Displays(L("VaultEscapeStart"))&&State(0,0),"Vault standalone reopen fresh state missing");
            Pause();game.UpdateLayout();var slots=game.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="GameSaveSlotChoice");
            slots.SelectedIndex=CheckpointSaveStore.SlotCount;var load=game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameLoadCheckpoint"));
            await Until(()=>load.IsEffectivelyVisible&&load.IsEnabled,"Vault standalone autosave load unavailable");load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>Displays(L("VaultEscapeVault"))&&Displays(L("VaultEscapeBack"))&&State(2,1),"Vault standalone autosave restore failed");
            Move(true);await Until(()=>Displays(L("VaultEscapeCamp"))&&Displays(L("VaultEscapeDone"))&&State(2,1),"Vault standalone return from restored checkpoint failed");Move(false);
            Move(true);await Until(()=>Displays(L("ScriptObjectiveReached"))&&Displays(L("VaultEscapeVictory"))&&State(2,1),"Vault standalone restored exit failed");Move(false);
            game.UpdateLayout();await Task.Delay(80);CaptureTestWindow(game,"vault-escape-victory-small");
        }
        finally{game.Close();}
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Vault template or project changed while playing/exporting");
    }
}

public partial class MainWindow
{
    /// <summary>Release acceptance: change actual authoring controls in a playable project, close/reopen and play the changed exported game.</summary>
    private async Task VerifyPlayableAuthoringRoundTripAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Release authoring round trip",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var scene=await _projectService.LoadMainSceneAsync(project);var originalPlayer=ScenePlayer.Read(scene);
        Guid actor=originalPlayer.Id??throw new Exception("Acceptance player missing");
        var catalog=await _projectService.LoadSceneCatalogAsync(project);var vault=catalog.Single(s=>s.SceneId!=scene.SceneId);
        var gate=scene.Entities.Single(e=>e.Name==L("VaultEscapeGate"));var button=SceneHud.Read(scene).Buttons.Single();
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Acceptance graph missing");
        var condition=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(n,"key")==keys&&
            source.Document.Connections.Any(edge=>edge.FromNodeId==n.Id&&edge.FromPortId=="true"&&source.Document.Nodes.Any(target=>target.Id==edge.ToNodeId&&target.NodeTypeId==GraphNodeTypes.ChangeScene)));
        string Value(GraphDocument graph)=>SceneGraphDraft.ReadValue(graph.Nodes.Single(n=>n.Id==condition.Id),"value");
        if(Value(source.Document)!="2"||originalPlayer.Speed!=180)throw new Exception("Acceptance initial template parameter changed");
        async Task<MainWindow> OpenEditor()
        {
            var editor=new MainWindow();editor.Opened-=editor.RunSceneSmoke;editor.Show();
            try{await editor.ShowProjectAsync(await _projectService.OpenAsync(project.ProjectFilePath));return editor;}
            catch{editor.Close();throw;}
        }
        static Button Find(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get(key));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(30);if(!ready())throw new Exception(error);}
        var first=await OpenEditor();
        try
        {
            // Actual inspector saves a new player speed, with one Undo/Redo and the same designated actor.
            first.RefreshHierarchy(actor);first.PlayerSpeed.Text="240";first.AssignPlayer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(ScenePlayer.Read(first._currentScene)!=new ScenePlayer(actor,240)||!first.HasChanges||!first._history.CanUndo)throw new Exception("Acceptance speed inspector did not apply");
            first.MoveHistory(false);if(ScenePlayer.Read(first._currentScene)!=originalPlayer||first.HasChanges)throw new Exception("Acceptance speed undo lost original scene");
            first.MoveHistory(true);if(ScenePlayer.Read(first._currentScene).Speed!=240||!first.HasChanges||!await first.SaveCurrentAsync())throw new Exception("Acceptance speed redo/save failed");
            if(first.HasChanges)throw new Exception("Acceptance scene still dirty after save");
            var graph=new GraphEditorWindow(first._currentProject!,first._currentScene! with {SourceRevision=first._savedSceneRevision},source,catalog,initialNode:condition.Id);
            var opened=graph.ShowDialog<bool>(first);
            try
            {
                TextBox Literal()=>graph.GetVisualDescendants().OfType<TextBox>().Single(box=>box.Name=="GraphSessionLiteral");
                await Until(()=>graph.GetVisualDescendants().OfType<TextBox>().Any(box=>box.Name=="GraphSessionLiteral"&&box.Text=="2"),"Acceptance gate property not shown");
                Literal().Text="1";Find(graph,"GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(70);
                var undo=Find(graph,"GraphUndo");var redo=Find(graph,"GraphRedo");
                if(!undo.IsEnabled||Literal().Text!="1")throw new Exception("Acceptance gate threshold edit not applied");
                undo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(50);if(Literal().Text!="2"||!redo.IsEnabled)throw new Exception("Acceptance graph undo failed");
                redo.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Task.Delay(50);if(Literal().Text!="1")throw new Exception("Acceptance graph redo failed");
                Find(graph,"SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(await Task.WhenAny(opened,Task.Delay(5000))!=opened||!await opened)throw new Exception("Acceptance graph did not save");
            }
            finally{if(graph.IsVisible)graph.Close(false);}
            var disk=await ProjectService.ReadSceneGraphSourceAsync(project,first._currentScene!)??throw new Exception("Acceptance saved graph missing");
            if(Value(disk.Document)!="1")throw new Exception("Acceptance saved gate threshold wrong");
        }
        finally{first.Close();}
        if(first.IsVisible)throw new Exception("Acceptance edited clean editor did not close");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var saved=Directory.EnumerateFiles(directory,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var reopened=await OpenEditor();
        try
        {
            scene=reopened._currentScene??throw new Exception("Acceptance reopened scene missing");project=reopened._currentProject!;
            var reopenedGraph=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Acceptance reopened graph missing");
            if(scene.SceneId!=project.DefaultScene||ScenePlayer.Read(scene)!=new ScenePlayer(actor,240)||Value(reopenedGraph.Document)!="1"||reopened.HasChanges||reopened._history.CanUndo)throw new Exception("Acceptance reopen did not acquire saved values and fresh history");
            // A new edit after reloading can be undone/redone against the newly saved snapshot.
            reopened.RefreshHierarchy(actor);reopened.PlayerSpeed.Text="300";reopened.AssignPlayer.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            reopened.MoveHistory(false);if(ScenePlayer.Read(reopened._currentScene).Speed!=240||reopened.HasChanges)throw new Exception("Acceptance reopened undo baseline incorrect");
            reopened.MoveHistory(true);if(ScenePlayer.Read(reopened._currentScene).Speed!=300||!reopened.HasChanges)throw new Exception("Acceptance reopened redo incorrect");
            reopened.MoveHistory(false);if(reopened.HasChanges||!await reopened.SaveCurrentAsync())throw new Exception("Acceptance clean save after reopen history failed");
            // Real F5/F6 measures authored movement and the changed lock with just one key.
            try
            {
                reopened.OnRunClick(reopened,new RoutedEventArgs());reopened.OnPauseRuntimeClick(reopened,new RoutedEventArgs());
                var world=reopened._runtimeService??throw new Exception("Acceptance F5 missing");await Task.Delay(80);world.SetPreviewFocus(true);
                void Step(int ticks){for(int i=0;i<ticks;i++)reopened.OnStepRuntimeClick(reopened,new RoutedEventArgs());}
                double X()=>world.CaptureSnapshot().Single(e=>e.Id==actor).Transform.PositionX;
                double start=X();world.SetMovementKey(3,true);Step(10);world.SetMovementKey(3,false);
                if(Math.Abs(X()-start-40)>.2)throw new Exception("Acceptance edited speed not used in F5");
                world.SetMovementKey(3,true);for(int i=0;i<60&&world.SessionState.Read(keys)==0;i++)Step(1);world.SetMovementKey(3,false);
                if(world.SessionState.Read(keys)!=1)throw new Exception("Acceptance did not collect exactly one key");
                world.SetMovementKey(0,true);Step(25);world.SetMovementKey(0,false);
                world.SetMovementKey(3,true);for(int i=0;i<130&&X()<70;i++)Step(1);world.SetMovementKey(3,false);
                world.SetMovementKey(2,true);Step(25);world.SetMovementKey(2,false);
                if(world.SessionState.Read(keys)!=1||world.LogicStatus!=EditorLocalization.Format("ScriptLockedPortalNearBoth","E"))throw new Exception("Acceptance bypass failed to approach edited gate with one key");
                world.SetGraphKey("E",true);Step(1);
                if(reopened._runtimeScene?.SceneId!=vault.SceneId||reopened._runtimeService?.SessionState.Read(keys)!=1)throw new Exception("Acceptance edited threshold did not control actual F5 transition");
            }
            finally{reopened.StopRuntime();}
            if(reopened.HasChanges||!ReferenceEquals(reopened._currentScene,reopened._savedScene))throw new Exception("Acceptance F5 modified authored scene");
            string runtime=Path.Combine(root.FullName,"AcceptanceRuntime"),parent=Path.Combine(root.FullName,"AcceptanceExport");
            Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
            File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
            string exe=await ProjectService.ExportGameAsync(runtime,parent,project,reopened._currentScene!);
            string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");var exported=await _projectService.OpenAsync(data);
            var exportedScene=await _projectService.LoadMainSceneAsync(exported);var exportedGraph=await ProjectService.ReadSceneGraphSourceAsync(exported,exportedScene)??throw new Exception("Acceptance exported graph missing");
            if(ScenePlayer.Read(exportedScene)!=new ScenePlayer(actor,240)||Value(exportedGraph.Document)!="1")throw new Exception("Acceptance export lost authored edits");
            var game=RuntimePreviewWindow.OpenGame(data,Path.Combine(root.FullName,"AcceptanceSaves"));
            try
            {
                game.Width=740;game.Height=540;game.Show();
                bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
                Border? Marker(Guid id)=>game.GetVisualDescendants().OfType<Border>().FirstOrDefault(b=>b.Tag is Guid tag&&tag==id&&b.IsVisible);
                double CX(Border b)=>Canvas.GetLeft(b)+b.Width/2;double CY(Border b)=>Canvas.GetTop(b)+b.Height/2;
                void Key(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
                await Until(()=>Displays(L("VaultEscapeKeys")+"0")&&Marker(actor) is not null&&Marker(gate.Id) is not null,"Acceptance standalone start missing");
                Key(PhysicalKey.D,true);await Until(()=>Displays(L("VaultEscapeKeys")+"1"),"Acceptance standalone first key missing");Key(PhysicalKey.D,false);
                Key(PhysicalKey.W,true);await Until(()=>Marker(actor) is {} p&&Marker(gate.Id) is {} g&&CY(g)-CY(p)>65,"Acceptance standalone bypass up missing");Key(PhysicalKey.W,false);
                Key(PhysicalKey.D,true);await Until(()=>Marker(actor) is {} p&&Marker(gate.Id) is {} g&&CX(p)>=CX(g),"Acceptance standalone bypass right missing");Key(PhysicalKey.D,false);
                Key(PhysicalKey.S,true);await Until(()=>Displays(EditorLocalization.Format("ScriptLockedPortalNearBoth","E")),"Acceptance standalone edited gate not reached");Key(PhysicalKey.S,false);
                if(!Displays(L("VaultEscapeKeys")+"1"))throw new Exception("Acceptance standalone bypass collected two keys");
                game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==button.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                await Until(()=>Displays(L("VaultEscapeVault"))&&Displays(L("VaultEscapeKeys")+"1"),"Acceptance standalone did not use edited threshold");
                game.UpdateLayout();CaptureTestWindow(game,"release-authoring-exported-edit");
            }
            finally{game.Close();}
        }
        finally{reopened.Close();}
        if(reopened.IsVisible||saved.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))throw new Exception("Acceptance reopen/F5/export changed saved authored project bytes");
    }
}

public partial class MainWindow
{
    /// <summary>A death before the first local checkpoint must not erase the inventory required to leave a later scene.</summary>
    private async Task VerifyCrossSceneRetrySessionAsync(DirectoryInfo root)
    {
        const string keys="Vault.Keys",core="Vault.Core";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Retry session acceptance",Path.GetFullPath("samples/2D-Demo"),vaultEscape:true);
        var camp=await _projectService.LoadMainSceneAsync(project);
        var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var vault=catalog.Single(s=>s.SceneId!=camp.SceneId);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,vault)??throw new Exception("Retry fixture graph missing");
        var portal=vault.Entities.Single(e=>SceneBox2D.Read(e)?.TriggerAction==7);
        var gate=SceneBox2D.Write(portal,(SceneBox2D.Read(portal)??throw new Exception("Retry fixture gate collider missing")) with{TriggerAction=0,TargetScene=null});
        // A genuine hazard above the core is avoidable on the straight route; the exit deliberately
        // requires both inherited keys, which cannot be found anywhere in this room.
        var hazard=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Retry hazard"},
            new ForgeTransform2D(-65,-80,0,1,1)),new SceneBox2D(100,30,IsTrigger:true,TriggerAction:2));
        vault=vault with{Entities=[..vault.Entities.Select(e=>e.Id==gate.Id?gate:e),hazard]};
        await _projectService.SaveSceneAsync(project,vault);
        var draft=new SceneGraphDraft(source.Document,ProjectService.GraphTriggers(vault),new HashSet<Guid>{camp.SceneId},
            ProjectService.GraphEntities(vault),ProjectService.GraphButtons(vault),ProjectService.GraphHudElements(vault),hudTexts:ProjectService.GraphHudTexts(vault));
        draft.AttachObjectiveGate(gate,new(keys,2,"Required inherited keys",ObjectiveGateAction.ChangeScene,camp.SceneId));
        await ProjectService.SaveSceneGraphAsync(project,vault,draft.Document,source.Digest);
        var control=SceneHud.Read(camp).Buttons.Single();
        var artifact=vault.Entities.Single(e=>e.Name==L("VaultEscapeCore"));
        var gatePrompt=new LockedPortalSettings(keys,2,L("VaultEscapeBlocked"),"E",control.Id,vault.SceneId).NearPrompt;
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var authored=Directory.EnumerateFiles(directory,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var failures=new List<string>();
        await ShowProjectAsync(project);
        try
        {
            EngineRuntimeService World()=>_runtimeService??throw new Exception("Retry F5 world missing");
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            async Task Focus(){await Task.Delay(60);World().SetPreviewFocus(true);}
            void Walk(int direction,Func<bool> done,string error)
            {
                var old=World();old.SetMovementKey(direction,true);
                for(int i=0;i<280&&!done()&&!World().GameEnded;i++)Step(1);
                if(ReferenceEquals(old,_runtimeService))old.SetMovementKey(direction,false);
                if(!done())throw new Exception(error);
            }
            void Expect(int stock,int found,string stage)
            {
                if(World().SessionState.Read(keys)!=stock||World().SessionState.Read(core)!=found)
                    throw new Exception(stage+": expected "+stock+"/"+found+", got "+World().SessionState.Read(keys)+"/"+World().SessionState.Read(core));
            }
            void Retry()
            {
                var button=_runtimePreview!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameRetry"));
                if(!button.IsVisible)throw new Exception("Retry F5 button hidden");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                OnPauseRuntimeClick(this,new RoutedEventArgs());
            }
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Focus();
            Walk(3,()=>World().LogicStatus==gatePrompt,"Retry F5 key portal unreachable");
            Expect(2,0,"F5 inherited keys at first gate");
            World().QueueHudClick(control.Id);Step(1);
            if(_runtimeScene?.SceneId!=vault.SceneId)throw new Exception("Retry F5 vault entry failed");
            await Focus();
            for(int attempt=0;attempt<2;attempt++)
            {
                Walk(3,()=>World().SessionState.Read(core)==1,"Retry F5 core unreachable");
                Walk(0,()=>World().GameLost,"Retry F5 hazard not reached");
                if(World().HasCheckpoint)throw new Exception("Retry fixture unexpectedly reached a checkpoint");
                Expect(2,1,"F5 before loss");
                Retry();await Focus();
                if(_runtimeScene?.SceneId!=vault.SceneId)throw new Exception("F5 retry changed level");
                Expect(2,0,"F5 retry entry state");
                if(!World().CaptureSnapshot().Single(e=>e.Id==artifact.Id).Visible)throw new Exception("F5 retry core remained hidden");
            }
            Walk(3,()=>_runtimeScene?.SceneId==camp.SceneId,"F5 retry cannot leave vault with inherited keys");await Focus();
            Expect(2,1,"F5 return after retry");
            Walk(3,()=>World().GameWon,"F5 retry victory unreachable");
            Retry();await Focus();Expect(0,0,"F5 victory restart fresh state");
            StopRuntime();OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Focus();
            Expect(0,0,"Independent F5 fresh state");
            Console.WriteLine("Cross-scene retry: F5 inherited keys, rollback and victory PASS");
        }
        catch(Exception error){failures.Add("F5: "+error.Message);}
        finally{StopRuntime();}

        string runtime=Path.Combine(root.FullName,"RetryRuntime"),parent=Path.Combine(root.FullName,"RetryExport"),saves=Path.Combine(root.FullName,"RetrySaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,camp),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=Directory.EnumerateFiles(Path.GetDirectoryName(data)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=740;game.Height=540;game.Show();
            bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
            bool State(int stock,int found)=>Displays(L("VaultEscapeKeys")+stock)&&Displays(L("VaultEscapeCoreCount")+found);
            async Task Until(Func<bool> done,string error){for(int i=0;i<200&&!done();i++)await Task.Delay(40);if(!done())throw new Exception(error);}
            void Move(PhysicalKey key,bool down)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
            async Task Walk(PhysicalKey key,Func<bool> done,string error){Move(key,true);try{await Until(done,error);}finally{Move(key,false);}}
            Button Retry()=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameRetry"));
            await Until(()=>State(0,0)&&Displays(L("VaultEscapeStart")),"Standalone retry initial state");
            await Walk(PhysicalKey.D,()=>Displays(gatePrompt)&&State(2,0),"Standalone retry first gate");
            game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid id&&id==control.Id).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>State(2,0)&&Displays(L("VaultEscapeVault")),"Standalone retry vault entry");
            for(int attempt=0;attempt<2;attempt++)
            {
                await Walk(PhysicalKey.D,()=>State(2,1),"Standalone retry core unreachable");
                await Walk(PhysicalKey.W,()=>Displays(L("GameLost")),"Standalone retry hazard not reached");
                if(!Retry().IsVisible)throw new Exception("Standalone retry button hidden");
                Retry().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                // Render is synchronous on retry. Do not mask a zeroed inherited session with another pickup.
                if(!State(2,0)||!Displays(L("VaultEscapeVault")))
                    throw new Exception("Standalone retry did not retain keys and roll back the core");
                await Until(()=>game.GetVisualDescendants().OfType<Border>().Any(b=>b.IsVisible&&b.Tag is Guid id&&id==artifact.Id),
                    "Standalone retry core remained hidden");
            }
            await Walk(PhysicalKey.D,()=>State(2,1)&&Displays(L("VaultEscapeCamp")),"Standalone retry cannot leave vault");
            await Walk(PhysicalKey.D,()=>Displays(L("VaultEscapeVictory"))&&State(2,1),"Standalone retry victory unreachable");
            Retry().RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>State(0,0)&&Displays(L("VaultEscapeStart")),"Standalone victory restart not fresh");
            Console.WriteLine("Cross-scene retry: standalone inherited keys, rollback and victory PASS");
        }
        catch(Exception error){failures.Add("Standalone: "+error.Message);}
        finally{game.Close();}
        if(authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||exported.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Retry changed authored or exported Data");
        if(failures.Count>0)throw new Exception(string.Join(" | ",failures));
    }
}

public partial class MainWindow
{
    /// <summary>A checkpoint saved at swept contact must not emit a phantom exit or award another entry on restore.</summary>
    private async Task VerifyCheckpointBoundaryRestoreAsync(DirectoryInfo root)
    {
        const string visits="Checkpoint.Visits",exits="Checkpoint.Exits";
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Checkpoint boundary acceptance");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var next=await _projectService.CreateSceneAsync(project,"Checkpoint destination");
        ForgeSceneEntity Object(string name,double x,double y=0)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},
            new ForgeTransform2D(x,y,0,1,1));
        ForgeSceneEntity Actor(string name)=>SceneBox2D.Write(Object(name,0),new SceneBox2D(12,12));
        var player=Actor("Checkpoint player");
        var checkpoint=SceneBox2D.Write(Object("Checkpoint",80),new SceneBox2D(28,32,IsTrigger:true,TriggerAction:6));
        var hazard=SceneBox2D.Write(Object("Hazard",80,-70),new SceneBox2D(70,24,IsTrigger:true,TriggerAction:2));
        var portal=SceneBox2D.Write(Object("Next",200),new SceneBox2D(20,40,IsTrigger:true,TriggerAction:7,TargetScene:next.SceneId));
        var other=Actor("Destination player");
        HudText Count(string title,string key,double y)=>new(){Id=Guid.NewGuid(),Text=title,Anchor=HudAnchor.TopLeft,
            OffsetX=12,OffsetY=y,Width=280,Height=30,FontSize=17,Color="#FFFFFF",Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=key}};
        HudDocument Hud()=>new(){Version=1,Texts=[Count("Visits: ",visits,8),Count("Exits: ",exits,40)]};
        scene=SceneCheckpointAutosave.Write(SceneHud.Write(new ScenePlayer(player.Id,120).Write(scene with{Entities=[player,checkpoint,hazard,portal]}),Hud()),true);
        next=SceneHud.Write(new ScenePlayer(other.Id,120).Write(next with{Entities=[other]}),Hud());
        await _projectService.SaveSceneAsync(project,scene);await _projectService.SaveSceneAsync(project,next);
        var draft=SceneGraphDraft.Create("Checkpoint counter",ProjectService.GraphTriggers(scene),new HashSet<Guid>{next.SceneId},ProjectService.GraphEntities(scene));
        void CountEvent(string eventType,string key,double y)
        {
            var entry=draft.AddNode(eventType,40,y);draft.SetProperties(entry,"",checkpoint.Id,0);
            var count=draft.AddNode(GraphNodeTypes.CommandSessionInt,340,y);draft.SetProperties(count,key,null,1,sessionOperation:"add");
            var done=draft.AddNode(GraphNodeTypes.End,620,y);draft.Connect(entry,"out",count);draft.Connect(count,"out",done);
        }
        CountEvent(GraphNodeTypes.TriggerEnter,visits,220);CountEvent(GraphNodeTypes.TriggerExit,exits,400);
        await ProjectService.SaveSceneGraphAsync(project,scene,draft.Document,null);
        var authored=Directory.EnumerateFiles(Path.GetDirectoryName(project.ProjectFilePath)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var failures=new List<string>();
        await ShowProjectAsync(project);
        try
        {
            EngineRuntimeService World()=>_runtimeService??throw new Exception("Boundary F5 world missing");
            void Step(int ticks){for(int i=0;i<ticks;i++)OnStepRuntimeClick(this,new RoutedEventArgs());}
            async Task Focus(){await Task.Delay(60);World().SetPreviewFocus(true);}
            double X()=>World().CaptureSnapshot().Single(e=>e.Id==player.Id).Transform.PositionX;
            void Walk(int direction,Func<bool> done,string error)
            {
                var old=World();old.SetMovementKey(direction,true);
                for(int i=0;i<240&&!done()&&!World().GameEnded;i++)Step(1);
                if(ReferenceEquals(old,_runtimeService))old.SetMovementKey(direction,false);
                if(!done())throw new Exception(error);
            }
            void Expect(int count,int exit,ulong revision,string stage)
            {
                if(World().SessionState.Read(visits)!=count||World().SessionState.Read(exits)!=exit||World().CheckpointRevision!=revision)
                    throw new Exception(stage+": expected "+count+"/"+exit+"/"+revision+", got "+World().SessionState.Read(visits)+"/"+World().SessionState.Read(exits)+"/"+World().CheckpointRevision);
            }
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());await Focus();
            Walk(3,()=>World().HasCheckpoint,"Boundary F5 checkpoint unreachable");Expect(1,0,1,"F5 initial checkpoint");
            var reached=World().CaptureCheckpoint()??throw new Exception("Boundary F5 checkpoint missing");
            if(Math.Abs(reached.Position.X-60)>.001)throw new Exception("Boundary fixture did not capture swept contact: "+reached.Position.X);
            Walk(0,()=>World().GameLost,"Boundary F5 hazard unreachable");
            var retry=_runtimePreview!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L("GameCheckpointRetry"));
            if(!retry.IsVisible)throw new Exception("Boundary F5 retry button hidden");
            retry.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));OnPauseRuntimeClick(this,new RoutedEventArgs());await Focus();
            Step(4);
            var idle=$"{World().SessionState.Read(visits)}/{World().SessionState.Read(exits)}/{World().CheckpointRevision}";
            Walk(3,()=>X()>=80,"Boundary F5 inward movement failed");
            Expect(1,0,0,"F5 after restore/inward (idle "+idle+")");
            Walk(1,()=>X()<45,"Boundary F5 genuine departure failed");Expect(1,1,0,"F5 genuine departure");
            Walk(3,()=>World().CheckpointRevision==1,"Boundary F5 genuine reentry failed");Expect(2,1,1,"F5 genuine reentry");
            Walk(3,()=>_runtimeScene?.SceneId==next.SceneId,"Boundary F5 scene transition failed");await Focus();
            if(World().SessionState.Read(visits)!=2||World().SessionState.Read(exits)!=2)
                throw new Exception("Boundary F5 scene transfer changed visit/exit counts");
            Console.WriteLine("Checkpoint boundary: F5 retry, genuine departure/reentry and scene transfer PASS");
        }
        catch(Exception error){failures.Add("F5: "+error.Message);}
        finally{StopRuntime();}

        string runtime=Path.Combine(root.FullName,"BoundaryRuntime"),parent=Path.Combine(root.FullName,"BoundaryExport"),saves=Path.Combine(root.FullName,"BoundarySaves");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");WriteRuntimeFixtureManifest(runtime);
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene),data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=Directory.EnumerateFiles(Path.GetDirectoryName(data)!,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var auto=CheckpointSaveStore.Autosave(saves,project.ProjectId);var manual=new CheckpointSaveStore(saves,project.ProjectId);
        string slots=Path.Combine(saves,"ProjectForge","Saves",project.ProjectId.ToString("N"));
        string autoPath=Path.Combine(slots,"checkpoint-auto.json"),manualPath=Path.Combine(slots,"checkpoint.json");
        RuntimePreviewWindow? game=null;
        try
        {
            void Open(){game=RuntimePreviewWindow.OpenGame(data,saves);game.Width=740;game.Height=540;game.Show();}
            bool Displays(string text)=>game!.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==text);
            bool State(int count,int exit)=>Displays("Visits: "+count)&&Displays("Exits: "+exit);
            async Task Until(Func<bool> done,string error){for(int i=0;i<200&&!done();i++)await Task.Delay(40);if(!done())throw new Exception(error);}
            void Move(PhysicalKey key,bool down)=>game!.RaiseEvent(new KeyEventArgs{RoutedEvent=down?KeyDownEvent:KeyUpEvent,PhysicalKey=key});
            async Task Walk(PhysicalKey key,Func<bool> done,string error){Move(key,true);try{await Until(done,error);}finally{Move(key,false);}}
            void Pause()=>game!.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,Key=Key.Escape});
            Button FindButton(string key)=>game!.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
            double Center(Guid id)
            {
                var marker=game!.GetVisualDescendants().OfType<Border>().Single(b=>b.IsVisible&&b.Tag is Guid tag&&tag==id);
                return Canvas.GetLeft(marker)+marker.Width/2;
            }
            int Value(CheckpointSave saved,string key)=>saved.Session.SingleOrDefault(p=>p.Key==key)?.Value??0;
            Open();await Until(()=>State(0,0),"Boundary standalone fresh state");
            await Walk(PhysicalKey.D,()=>State(1,0)&&auto.Exists(),"Boundary standalone checkpoint/autosave");
            Pause();await Until(()=>FindButton("GameSaveCheckpoint").IsEnabled,"Boundary manual save unavailable");
            FindButton("GameSaveCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!manual.Exists()||Value(manual.Load(),visits)!=1||Value(manual.Load(),exits)!=0||Math.Abs(manual.Load().X-60)>.001)
                throw new Exception("Boundary real manual checkpoint data mismatch");
            byte[] originalAuto=File.ReadAllBytes(autoPath),originalManual=File.ReadAllBytes(manualPath);
            game!.Close();game=null;
            Open();await Until(()=>State(0,0),"Boundary standalone reopened fresh state");
            Pause();await Until(()=>FindButton("GameLoadCheckpoint").IsEnabled,"Boundary manual slot unavailable after reopen");
            FindButton("GameLoadCheckpoint").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(160);
            bool idle=State(1,0);
            await Walk(PhysicalKey.D,()=>Center(player.Id)>=Center(checkpoint.Id),"Boundary standalone inward movement");
            if(!idle||!State(1,0)||!originalAuto.SequenceEqual(File.ReadAllBytes(autoPath))||!originalManual.SequenceEqual(File.ReadAllBytes(manualPath)))
                throw new Exception("Standalone restore emitted a phantom event or rewrote autosave (idle intact="+idle+", visits="+State(1,0)+")");
            await Walk(PhysicalKey.A,()=>Center(player.Id)<Center(checkpoint.Id)-35,"Boundary standalone true departure");
            await Until(()=>State(1,1),"Boundary standalone true exit event missing");
            await Walk(PhysicalKey.D,()=>State(2,1)&&Value(auto.Load(),visits)==2,"Boundary standalone true reentry/autosave missing");
            if(!originalManual.SequenceEqual(File.ReadAllBytes(manualPath))||originalAuto.SequenceEqual(File.ReadAllBytes(autoPath)))
                throw new Exception("Boundary true reentry did not update only autosave");
            await Walk(PhysicalKey.D,()=>game is {} active&&active.GameSceneIdForTest==next.SceneId&&active.Title==project.Name,"Boundary standalone scene transition");
            await Until(()=>State(2,2),"Boundary standalone scene transfer changed state");
            Console.WriteLine("Checkpoint boundary: standalone save/reopen, real inward move, true departure/reentry, autosave and transition PASS");
        }
        catch(Exception error){failures.Add("Standalone: "+error.Message);}
        finally{game?.Close();}
        if(authored.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key)))||exported.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))
            throw new Exception("Boundary test mutated authored/exported files");
        if(failures.Count>0)throw new Exception(string.Join(" | ",failures));
    }
}

public partial class MainWindow
{
    /// <summary>Real captures through both kinematic and supported native paths remain compatible with save v1.</summary>
    private static void VerifyCheckpointPoseCompatibility(DirectoryInfo root)
    {
        Guid project=Guid.NewGuid();
        ForgeSceneEntity Object(string name,ForgeTransform2D pose,SceneBox2D shape)=>
            SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},pose),shape);
        void Case(string name,ForgeTransform2D playerPose,SceneBox2D playerShape,ForgeTransform2D zonePose,SceneBox2D zoneShape,
            double speed,bool initialNative=false,bool rotatedDynamic=false)
        {
            var actor=Object("Player",playerPose,playerShape);
            var zone=Object("Checkpoint",zonePose,zoneShape);
            var scene=new ScenePlayer(actor.Id,speed).Write(new ForgeSceneManifest
            {SceneId=Guid.NewGuid(),Name=name,Entities=[actor,zone]});
            CheckpointSave save;
            using(var world=EngineRuntimeService.StartScene(root.FullName,scene.Entities,actor,speed,"WASD"))
            {
                if(initialNative&&!world.HasCheckpoint)throw new Exception(name+" native startup didn't capture initial overlap");
                world.SetPaused(true);world.SetPreviewFocus(true);
                if(!world.HasCheckpoint)
                {
                    if(name!="initial kinematic")world.SetMovementKey(3,true);
                    for(int i=0;i<240&&!world.HasCheckpoint;i++)world.Step();
                    world.SetMovementKey(3,false);
                }
                var captured=world.CaptureCheckpoint()??throw new Exception(name+" failed real checkpoint capture");
                if(captured.Zone!=zone.Id)throw new Exception(name+" wrong checkpoint identity");
                if(rotatedDynamic&&Math.Abs(world.CaptureSnapshot().Single(e=>e.Id==actor.Id).Transform.RotationDegrees-playerPose.RotationDegrees)<.1)
                    throw new Exception(name+" native actor didn't rotate before capture");
                save=GameCheckpointPersistence.Capture(project,scene.SceneId,captured);
            }
            save=CheckpointSaveCodec.Decode(CheckpointSaveCodec.Encode(save,project),project);
            void Accept(ForgeSceneManifest catalogScene)
            {
                var restored=GameCheckpointPersistence.Restore(project,[catalogScene],save);
                if(restored.Scene.SceneId!=scene.SceneId||restored.Checkpoint.Zone!=zone.Id||
                    restored.Checkpoint.Position!=new Vector(save.X,save.Y))
                    throw new Exception(name+" valid v1 checkpoint rejected or changed");
            }
            Accept(scene);
            // A modest authoring change toward saved pose remains inside conservative envelope.
            var nearby=ForgeSceneTransform2D.Write(zone,zonePose with
            {PositionX=zonePose.PositionX+(save.X-zonePose.PositionX)*.1,PositionY=zonePose.PositionY+(save.Y-zonePose.PositionY)*.1});
            Accept(scene with{Entities=[actor,nearby]});
            var moved=ForgeSceneTransform2D.Write(zone,zonePose with{PositionX=zonePose.PositionX+1000,PositionY=zonePose.PositionY+1000});
            try
            {
                _=GameCheckpointPersistence.Restore(project,[scene with{Entities=[actor,moved]}],save);
                throw new Exception(name+" impossible moved checkpoint accepted");
            }
            catch(InvalidDataException error) when(error.Message==EditorLocalization.Get("GameCheckpointPositionIncompatible")){}
            Console.WriteLine("Checkpoint pose compatibility: "+name+" PASS");
        }
        var normal=new SceneBox2D(12,12);
        var checkpoint=new SceneBox2D(28,32,IsTrigger:true,TriggerAction:6);
        Case("initial kinematic",new(75,0,0,1,1),normal,new(80,0,0,1,1),checkpoint,120);
        Case("swept fast pass",new(0,0,0,1,1),normal,new(80,0,0,1,1),checkpoint,3600);
        string halfMask=new(Enumerable.Range(0,1024).Select(i=>i%32<16?'1':'0').ToArray());
        Case("rotated scaled masked offset",new(0,0,33,1.3,.8),new SceneBox2D(20,18,Mask:halfMask,OffsetX:5,OffsetY:-3),
            new(80,0,-28,1.1,1.2),new SceneBox2D(38,60,OffsetX:-4,OffsetY:3,IsTrigger:true,TriggerAction:6),120);
        try
        {
            Case("native initial overlap",new(80,0,0,1,1),new SceneBox2D(12,12,Dynamic:true,Gravity:0),
                new(80,0,0,1,1),checkpoint,120,initialNative:true);
            Case("native rotating actor",new(0,0,0,1.2,.9),new SceneBox2D(14,18,OffsetX:4,OffsetY:-2,Dynamic:true,Gravity:0,InitialAngularVelocity:45),
                new(100,0,25,1,1),new SceneBox2D(40,70,IsTrigger:true,TriggerAction:6),120,rotatedDynamic:true);
        }
        catch(NotSupportedException error) when(error.Message==EditorLocalization.Get("PhysicsBuildRequired"))
        {Console.WriteLine("Checkpoint pose compatibility: native cases require actual Box2D ON build");}
    }
}
