using Avalonia.Input;
using Avalonia.VisualTree;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Security.Cryptography;
using System.Text.Json;
using ProjectForge.VisualLogic;
using ProjectForge.Gameplay;
using ProjectForge.GameUI;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Interactivity;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Verify the actual published dependency closure and notice hashes survive the real game export.</summary>
    private static void VerifyExportedNotices(string runtime, string game, bool published)
    {
        string source=Path.Combine(runtime,"Editor","ThirdPartyNotices");
        string target=Path.Combine(game,"Editor","ThirdPartyNotices");
        var notices=Directory.GetFiles(source,"*",SearchOption.AllDirectories)
            .Select(path=>Path.GetRelativePath(source,path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var copied=Directory.GetFiles(target,"*",SearchOption.AllDirectories)
            .Select(path=>Path.GetRelativePath(target,path)).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if(notices.Count==0 || !notices.SetEquals(copied) ||
            notices.Any(relative=>!File.ReadAllBytes(Path.Combine(source,relative)).SequenceEqual(File.ReadAllBytes(Path.Combine(target,relative)))))
            throw new Exception("Exported runtime notices were missing or changed");
        if(!published) return;
        using var deps=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(runtime,"Editor","ProjectForge.Editor.deps.json")));
        using var index=JsonDocument.Parse(File.ReadAllBytes(Path.Combine(target,"index.json")));
        var expected=deps.RootElement.GetProperty("libraries").EnumerateObject()
            .Where(item=>item.Value.GetProperty("type").GetString()!="project").Select(item=>item.Name).ToHashSet(StringComparer.Ordinal);
        var actual=new HashSet<string>(StringComparer.Ordinal);
        var referenced=new HashSet<string>(StringComparer.OrdinalIgnoreCase){"index.json"};
        foreach(var package in index.RootElement.GetProperty("Packages").EnumerateArray())
        {
            if(!actual.Add(package.GetProperty("Package").GetString()+"/"+package.GetProperty("Version").GetString()))
                throw new Exception("Duplicate package notice entry");
            var files=package.GetProperty("Notices");
            if(files.GetArrayLength()==0) throw new Exception("Published dependency lacks notices");
            foreach(var file in files.EnumerateArray())
            {
                string relative=file.GetProperty("File").GetString()!.Replace('/',Path.DirectorySeparatorChar);
                if(!notices.Contains(relative)) throw new Exception("Unknown indexed notice");
                var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(target,relative)))).ToLowerInvariant();
                if(hash!=file.GetProperty("Sha256").GetString()) throw new Exception("Invalid notice hash");
                referenced.Add(relative);
            }
        }
        if(index.RootElement.TryGetProperty("RendererNotices",out var renderer))
            foreach(var file in renderer.EnumerateArray())
            {
                string relative=file.GetProperty("File").GetString()!.Replace('/',Path.DirectorySeparatorChar);
                if(!notices.Contains(relative)) throw new Exception("Unknown indexed renderer notice");
                var hash=Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(target,relative)))).ToLowerInvariant();
                if(hash!=file.GetProperty("Sha256").GetString()) throw new Exception("Invalid renderer notice hash");
                referenced.Add(relative);
            }
        if(!actual.SetEquals(expected) || !referenced.SetEquals(notices))
            throw new Exception("Notice index does not cover the published dependency closure");
    }

    /// <summary>Edit a copied adventure through actual dialogs, F5/F6, then export from a different active scene.</summary>
    private async Task VerifyEditedAdventureExportAsync(DirectoryInfo root, string? publishedRuntime = null, string? exportParent = null)
    {
        const string savedLabel="СКЛАД · РЕДАКЦИЯ", exportedLabel="СКЛАД · ЭКСПОРТ";
        const string labObjective="Цель: соберите 2 кристалла. Синий портал справа.",
            storageObjective="Цель: соберите 2 кристалла. Затем идите к маяку справа.";
        var sample=Path.GetFullPath("samples/Adventure");
        var originals=Directory.EnumerateFiles(sample,"*",SearchOption.AllDirectories)
            .ToDictionary(path=>path,File.ReadAllBytes);
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Экспедиция — проверка экспорта",sample);
        const string initialKey="Test.StartStock";
        ForgeSessionDefault[] initialDefaults=[new(initialKey,7),new("test.StartStock",-2)];
        if(ForgeSessionDefaults.CreateSession(project) is not null)
            throw new Exception("Legacy project unexpectedly seeded a session.");
        void RejectSeed(ForgeSessionDefault[] rows)
        {
            try { ForgeSessionDefaults.Validate(rows);throw new Exception("Invalid initial values accepted."); }
            catch(InvalidDataException){}
        }
        RejectSeed([new(initialKey,1),new(initialKey,2)]);
        RejectSeed([new("ForgePickup.private",1)]);
        RejectSeed([new("bad/key",1)]);
        RejectSeed([null!]);
        RejectSeed(Enumerable.Range(0,ForgeSessionDefaults.MaxEntries+1).Select(i=>new ForgeSessionDefault("Test."+i,0)).ToArray());
        var staleProject=project;
        await ShowProjectAsync(project);
        OnSessionDefaultsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="SessionDefaultsWindow"),"Initial resources window");
        var defaultsWindow=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="SessionDefaultsWindow");
        T ControlNamed<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        var defaultsKey=ControlNamed<TextBox>(defaultsWindow,"SessionDefaultsKey");
        var defaultsValue=ControlNamed<TextBox>(defaultsWindow,"SessionDefaultsValue");
        var defaultsList=ControlNamed<ListBox>(defaultsWindow,"SessionDefaultsList");
        var defaultsSet=ControlNamed<Button>(defaultsWindow,"SessionDefaultsSet");
        var defaultsSave=ControlNamed<Button>(defaultsWindow,"SessionDefaultsSave");
        var defaultsRevert=ControlNamed<Button>(defaultsWindow,"SessionDefaultsRevert");
        defaultsKey.Text=initialDefaults[0].Key;
        defaultsValue.Text=initialDefaults[0].Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Until(()=>defaultsSet.IsEnabled&&defaultsSave.IsEnabled,"Public initial value cannot be saved directly.");
        defaultsSet.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ControlNamed<Button>(defaultsWindow,"SessionDefaultsNew").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        defaultsValue.Text="-";
        defaultsList.SelectedItem=defaultsList.Items.Cast<object>().Single(o=>o.ToString()!.Contains(initialKey,StringComparison.Ordinal));
        if(defaultsKey.Text!=""||defaultsValue.Text!="-"||defaultsSave.IsEnabled||!defaultsRevert.IsEnabled)
            throw new Exception("Invalid pending initial-value input was lost on selection or could be saved.");
        defaultsRevert.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        defaultsKey.Text=initialDefaults[1].Key;
        defaultsValue.Text=initialDefaults[1].Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
        await Until(()=>defaultsSave.IsEnabled,"Valid current initial value cannot be saved without Set.");
        if((await _projectService.OpenAsync(project.ProjectFilePath)).SessionDefaults is {Length:>0})
            throw new Exception("Initial value draft was written before explicit Save.");
        await Task.Delay(150);CaptureTestWindow(defaultsWindow,"game-session-defaults");
        defaultsSave.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!_switching&&_currentProject?.SessionDefaults?.SequenceEqual(initialDefaults)==true,"Initial values were not saved by Studio.");
        project=_currentProject!;
        if((await _projectService.OpenAsync(project.ProjectFilePath)).SessionDefaults?.SequenceEqual(initialDefaults)!=true)
            throw new Exception("Initial values did not round-trip by exact case-sensitive key.");
        try { await ProjectService.UpdateSessionDefaultsAsync(staleProject,[]);throw new Exception("Stale seed update accepted."); }
        catch(ForgeWriteConflictException){}
        OnSessionDefaultsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.Any(w=>w.IsVisible&&w.Name=="SessionDefaultsWindow"),"Reopen initial resources");
        defaultsWindow=OwnedWindows.Single(w=>w.IsVisible&&w.Name=="SessionDefaultsWindow");
        defaultsList=ControlNamed<ListBox>(defaultsWindow,"SessionDefaultsList");
        defaultsKey=ControlNamed<TextBox>(defaultsWindow,"SessionDefaultsKey");
        defaultsValue=ControlNamed<TextBox>(defaultsWindow,"SessionDefaultsValue");
        void SelectInitial(string key)=>defaultsList.SelectedItem=defaultsList.Items.Cast<object>().Single(o=>o.ToString()!.Contains(key,StringComparison.Ordinal));
        SelectInitial(initialKey);
        if(!defaultsKey.IsReadOnly)throw new Exception("Existing exact session key can be accidentally renamed.");
        defaultsValue.Text="99";
        SelectInitial(initialDefaults[1].Key);
        SelectInitial(initialKey);
        if(defaultsKey.Text!=initialKey||defaultsValue.Text!="99")
            throw new Exception("Switching parameters lost a valid staged value.");
        var defaultsSearch=ControlNamed<TextBox>(defaultsWindow,"SessionDefaultsSearch");
        defaultsSearch.Text="not-a-matching-key";
        await Until(()=>defaultsList.Items.Count==0,"Session default filter retained unrelated rows.");
        if(defaultsKey.Text!=initialKey||defaultsValue.Text!="99")
            throw new Exception("Search removed the selected parameter's draft.");
        defaultsSearch.Text="";
        await Until(()=>defaultsList.SelectedItem?.ToString()?.Contains(initialKey,StringComparison.Ordinal)==true,"Session default search lost exact selection.");
        ControlNamed<Button>(defaultsWindow,"SessionDefaultsCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!defaultsWindow.IsVisible&&!_switching,"Cancel initial resources");
        if((await _projectService.OpenAsync(project.ProjectFilePath)).SessionDefaults?.SequenceEqual(initialDefaults)!=true)
            throw new Exception("Canceled initial values changed project bytes.");
        var main=_currentScene!;
        var catalog=await _projectService.LoadSceneCatalogAsync(project);
        var storage=catalog.Single(level=>level.SceneId!=main.SceneId);
        if(main.SceneId!=project.DefaultScene) throw new Exception("Adventure copy default");
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Button Find(Window window,string key)=>window.GetVisualDescendants().OfType<Button>()
            .Single(button=>button.Content?.ToString()==EditorLocalization.Get(key));
        bool Displays(Window window,string text)=>window.GetVisualDescendants().OfType<TextBlock>()
            .Any(block=>block.IsVisible && block.Text==text);
        async Task Until(Func<bool> ready,string error)
        {
            for(int i=0;i<100 && !ready();i++) await Task.Delay(50);
            if(!ready()) throw new Exception(error);
        }

        // A real inspector opt-in; independent sprite does not change any collision or graph fixture.
        Guid rememberedId=Guid.NewGuid();
        string rememberedAsset=main.Entities.Select(ForgeSceneSprite2D.ReadAssetPath).First(a=>a is not null)!;
        var remembered=ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=rememberedId,Name="Remembered sprite"},
            new ForgeTransform2D(210,55,0,1,1)),rememberedAsset);
        RememberScene();_currentScene=main with{Entities=main.Entities.Append(remembered).ToArray()};
        RefreshHierarchy(rememberedId);
        if(!PersistWorldCheck.IsVisible||!PersistWorldCheck.IsEnabled)throw new Exception("World persistence inspector opt-in unavailable.");
        PersistWorldCheck.IsChecked=true;OnPersistWorldClick(this,new RoutedEventArgs());
        if(!ForgeSceneTransform2D.PersistWorld(_currentScene!.Entities.Single(e=>e.Id==rememberedId)))throw new Exception("World object marker not applied.");
        MoveHistory(false);
        if(ForgeSceneTransform2D.PersistWorld(_currentScene!.Entities.Single(e=>e.Id==rememberedId)))throw new Exception("World marker undo failed.");
        MoveHistory(true);
        if(!ForgeSceneTransform2D.PersistWorld(_currentScene!.Entities.Single(e=>e.Id==rememberedId)))throw new Exception("World marker redo failed.");
        CaptureTestWindow(this,"adventure-edited-world-object");
        if(!await SaveCurrentAsync())throw new Exception("World marker save failed.");
        main=_currentScene! with{SourceRevision=_savedSceneRevision};catalog=await _projectService.LoadSceneCatalogAsync(project);
        if(!ForgeSceneTransform2D.PersistWorld(catalog.Single(s=>s.SceneId==main.SceneId).Entities.Single(e=>e.Id==rememberedId)))
            throw new Exception("World marker roundtrip failed.");
        static void ChangeRemembered(EngineRuntimeService runtime,Guid id)
        {
            if(!runtime.TryReadPreviewTrialPose(id,out var before)||
                !runtime.TryApplyPreviewTrialPose(id,before,before with{PositionX=218,PositionY=71,RotationDegrees=37.5,ScaleX=1.5,ScaleY=.75}))
                throw new Exception("Cannot move marked object in live world.");
            runtime.SetPreviewVisibility(id,false);
        }
        bool RememberedState(SavedWorldObject[]? state)=>state?.Any(v=>v.SceneId==main.SceneId&&v.EntityId==rememberedId&&v.X==218&&v.Y==71&&!v.Visible&&v.Pose is {RotationDegrees:37.5,ScaleX:1.5,ScaleY:.75})==true;

        // Edit the portal's shared integer using the same node search and property editor as the user.
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,main) ?? throw new Exception("Adventure source graph");
        var node=source.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SetInt &&
            SceneGraphDraft.ReadValue(n,"value")=="2");
        var graphDialog=new GraphEditorWindow(project,main,source,catalog);
        var graphOpened=graphDialog.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            var search=graphDialog.GetVisualDescendants().OfType<TextBox>().Single(box=>box.Name=="FindGraphNodeText");
            search.Text=node.Id.ToString("D"); await Task.Delay(60);
            Find(graphDialog,"GraphFindGo").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            var value=graphDialog.GetVisualDescendants().OfType<TextBox>().Single(box=>box.IsVisible && box.Text=="2");
            value.Text="7";
            Find(graphDialog,"GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find(graphDialog,"GraphCheck").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(!Displays(graphDialog,EditorLocalization.Get("GraphValid"))) throw new Exception("Edited portal graph invalid");
            Find(graphDialog,"SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(await Task.WhenAny(graphOpened,Task.Delay(5000))!=graphOpened || !await graphOpened)
                throw new Exception("Edited adventure graph did not save: "+string.Join(" | ",graphDialog.GetVisualDescendants().OfType<TextBlock>().Where(b=>b.IsVisible&&!string.IsNullOrWhiteSpace(b.Text)).Select(b=>b.Text).TakeLast(20)));
        }
        finally { if(graphDialog.IsVisible) graphDialog.Close(false); }
        var modified=await ProjectService.ReadSceneGraphSourceAsync(project,main) ?? throw new Exception("Edited graph missing");
        if(SceneGraphDraft.ReadValue(modified.Document.Nodes.Single(n=>n.Id==node.Id),"value")!="7")
            throw new Exception("Edited graph round trip");

        async Task EditHud(string label)
        {
            var scene=_currentScene!;
            var graph=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            var dialog=new HudEditorWindow(SceneHud.Read(scene),graph?.Document.Variables,directory);
            var opened=dialog.ShowDialog<HudDocument?>(this);
            try
            {
                await Task.Delay(100);
                dialog.GetVisualDescendants().OfType<ListBox>().Single().SelectedIndex=0;
                var text=dialog.GetVisualDescendants().OfType<TextBox>().Single(box=>box.MaxLength==300);
                text.Text=label;
                Find(dialog,"GraphApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await Task.Delay(60);
                if(!Displays(dialog,label)) throw new Exception("Edited Cyrillic HUD preview");
                Find(dialog,"SaveNow").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(await Task.WhenAny(opened,Task.Delay(5000))!=opened || await opened is not { } result)
                    throw new Exception("Edited HUD did not save");
                RememberScene(); _currentScene=SceneHud.Write(scene,result);
            }
            finally { if(dialog.IsVisible) dialog.Close(null); }
        }
        if(!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(storage.SceneFilePath))))
            throw new Exception("Open storage");
        await EditHud(savedLabel);
        await VerifyTileMapAuthoringAsync(project);
        var regionEntity=await VerifyStaticSpriteRegionAsync(project);
        var animationAtlasEntity=await VerifyAnimationAtlasAsync(project);
        await VerifyRegionAuthoringAsync(project, animationAtlasEntity);
        var particleEntity = await VerifyParticleAuthoringAsync(project);
        var lightEntity = await VerifyLightingAuthoringAsync(project);
        var shadowEntity = await VerifyShadowAuthoringAsync(project);
        var appearanceAsset = _currentScene!.Entities.Select(ForgeSceneSprite2D.ReadAssetPath).First(path => path is not null)!;
        await VerifySpritePresentationAuthoringAsync(appearanceAsset, _currentScene!);
        await VerifySpriteMirrorAuthoringAsync(project);
        await VerifySpriteTintAsync(project);
        await VerifySpriteBlendAsync(project);
        Console.WriteLine("2D depth sort: opt-in inspector, stable baseline, context picking, undo/redo, persistence and live movement PASS");
        if(!await SaveCurrentAsync()) throw new Exception("Save edited HUD");
        if(!await SwitchSceneAsync(()=>_projectService.LoadMainSceneAsync(project))) throw new Exception("Return to first scene");

        // F5 uses the saved graph and switches the live world while leaving the editor's active scene intact.
        try
        {
            OnRunClick(this,new RoutedEventArgs()); OnPauseRuntimeClick(this,new RoutedEventArgs());
            var runtime=_runtimeService ?? throw new Exception("Adventure F5 failed");
            var startingBinding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=initialKey};
            if(runtime.SessionState.Read(initialKey)!=7||runtime.SessionState.Read("test.StartStock")!=-2||
                runtime.ReadHudValue(startingBinding)!=7||!runtime.SessionState.TryWrite(initialKey,10))
                throw new Exception("F5 did not initialize the exact public values before HUD/graph execution.");
            ChangeRemembered(runtime,rememberedId);
            runtime.SetPreviewFocus(true); runtime.SetMovementKey(3,true);
            for(int tick=0;tick<240 && _runtimeScene?.SceneId!=storage.SceneId;tick++) OnStepRuntimeClick(this,new RoutedEventArgs());
            if (_runtimeScene?.SceneId == storage.SceneId) OnStepRuntimeClick(this, new RoutedEventArgs());
            if(_runtimeScene?.SceneId!=storage.SceneId || !_runtimePaused || _currentScene?.SceneId!=main.SceneId ||
                _runtimeService?.SessionState.Read("Экспедиция.Этап")!=7 ||
                _runtimeService?.SessionState.Read(initialKey)!=10 ||
                _runtimeService is not {} destinationRuntime || !RememberedState(destinationRuntime.CaptureWorldObjects()) ||
                _runtimePreview is null || !Displays(_runtimePreview,savedLabel) || !Displays(_runtimePreview,"Этап: 7") ||
                !Displays(_runtimePreview,storageObjective) || Displays(_runtimePreview,labObjective) ||
                destinationRuntime.TileMap.Cells.Count!=4 ||
                destinationRuntime.ParticleCount < 1 ||
                destinationRuntime.AmbientLight != 35 || destinationRuntime.CaptureLights(destinationRuntime.CaptureSnapshot()).Length != 1 ||
                !_runtimePreview.GetVisualDescendants().OfType<Image>().Any(i => Equals(i.Tag, "forge.light-overlay")) ||
                !_runtimePreview.GetVisualDescendants().OfType<ParticleCanvas>().Any(c => c.Count > 0) ||
                destinationRuntime.CaptureSnapshot().Single(e=>e.Id==regionEntity).Region!=new TileSourceRect(8,0,8,16) ||
                !destinationRuntime.CaptureSnapshot().Single(e=>e.Id==animationAtlasEntity).Region.HasValue ||
                !_runtimePreview.GetVisualDescendants().OfType<Image>().Any(i=>i.Source is Avalonia.Media.Imaging.CroppedBitmap) ||
                !_runtimePreview.GetVisualDescendants().OfType<TileMapCanvas>().Select(c=>c.Foreground).SequenceEqual([false,true]))
                throw new Exception("Edited Adventure F5/F6 cross-scene state");
            CaptureTestWindow(_runtimePreview,"adventure-edited-f5");
        }
        finally { StopRuntime(); }

        if(!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,Path.GetFileName(storage.SceneFilePath))))
            throw new Exception("Open storage for export");
        await EditHud(exportedLabel); // Intentionally unsaved: export must include this snapshot.
        var active=_currentScene!;
        if(!HasChanges || SceneHud.Read(await _projectService.LoadSceneAsync(project,Path.GetFileName(storage.SceneFilePath))).Texts[0].Text!=savedLabel)
            throw new Exception("Unsaved HUD snapshot isolation");
        // On Windows CI the runtime comes from the actual package; local headless uses inert placeholders.
        var runtimeRoot=publishedRuntime ?? Path.Combine(root.FullName,"RuntimeFixture");
        if(publishedRuntime is null)
        {
            Directory.CreateDirectory(Path.Combine(runtimeRoot,"Engine"));
            Directory.CreateDirectory(Path.Combine(runtimeRoot,"Editor"));
            File.WriteAllText(Path.Combine(runtimeRoot,"Project Forge.exe"),"fixture");
            File.WriteAllText(Path.Combine(runtimeRoot,"Engine","forge_abi.dll"),"fixture");
            var noticeFixture=Path.Combine(runtimeRoot,"Editor","ThirdPartyNotices","Fixture");
            Directory.CreateDirectory(noticeFixture);
            File.WriteAllText(Path.Combine(noticeFixture,"LICENSE.txt"),"Nested notice fixture");
            WriteRuntimeFixtureManifest(runtimeRoot, "ThirdPartyNotices/Fixture/LICENSE.txt");
        }
        var readiness=await ProjectService.InspectGameExportAsync(runtimeRoot,project,active,true);
        if(!readiness.CanExport) throw new Exception("Adventure preflight unexpectedly blocked: "+
            string.Join(", ",readiness.Issues.Select(issue=>issue.Code+" "+issue.Location)));
        GameExportReadinessWindow Selector()=>new(_=>Task.FromResult(readiness),true);
        var selector=Selector();
        var selected=selector.ShowDialog<GameExportReadinessDecision?>(this);
        await Until(()=>Find(selector,"ExportContinue").IsEnabled,"Export readiness report");
        var combo=selector.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="ExportReadinessEntry");
        if(combo.Items.Count!=2 || combo.SelectedIndex!=0 || combo.SelectedItem?.ToString()?.Contains(main.Name)!=true)
            throw new Exception("Export defaults to project start rather than active storage");
        CaptureTestWindow(selector,"adventure-export-start");
        Find(selector,"ExportContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(await Task.WhenAny(selected,Task.Delay(5000))!=selected || (await selected)?.Entry!=main.SceneId)
            throw new Exception("Select project start");
        var alternative=Selector();
        var chosen=alternative.ShowDialog<GameExportReadinessDecision?>(this);
        await Until(()=>Find(alternative,"ExportContinue").IsEnabled,"Alternate export readiness report");
        alternative.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="ExportReadinessEntry").SelectedIndex=1;
        Find(alternative,"ExportContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(await Task.WhenAny(chosen,Task.Delay(5000))!=chosen || (await chosen)?.Entry!=storage.SceneId)
            throw new Exception("Select explicit alternate start");
        var cancelled=Selector();
        var cancelResult=cancelled.ShowDialog<GameExportReadinessDecision?>(this);
        await Task.Delay(80); Find(cancelled,"Cancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if(await Task.WhenAny(cancelResult,Task.Delay(5000))!=cancelResult || await cancelResult is not null)
            throw new Exception("Export start cancellation");

        var parent=exportParent ?? Path.Combine(root.FullName,"Export");
        Directory.CreateDirectory(parent);
        try { _=await ProjectService.ExportGameAsync(runtimeRoot,parent,project,active,Guid.NewGuid()); throw new Exception("Unknown export entry accepted"); }
        catch(InvalidDataException) { }
        if(Directory.EnumerateFileSystemEntries(parent).Any()) throw new Exception("Invalid export left partial output");
        string exe=await ProjectService.ExportGameAsync(runtimeRoot,parent,project,active,main.SceneId);
        VerifyExportedNotices(runtimeRoot,Path.GetDirectoryName(exe)!,publishedRuntime is not null);
        var data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj");
        var exported=await _projectService.OpenAsync(data);
        var levels=await _projectService.LoadSceneCatalogAsync(exported);
        if(exported.DefaultScene!=main.SceneId || levels.Length!=2 ||
            exported.SessionDefaults?.SequenceEqual(initialDefaults)!=true ||
            SceneHud.Read(levels.Single(level=>level.SceneId==storage.SceneId)).Texts[0].Text!=exportedLabel ||
            SceneTileMap.Read(levels.Single(level=>level.SceneId==storage.SceneId)).Cells.Count!=4 ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,"Assets/Sprites/tile-only.png")) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,"Assets/Sprites/foreground-only.png")) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,"Assets/Sprites/tile-atlas.png")) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,SpriteRegionTestAsset)) ||
            !File.Exists(Path.Combine(Path.GetDirectoryName(data)!,AnimationAtlasTestAsset)) ||
            SceneParticleEmitter.Read(levels.Single(level => level.SceneId == storage.SceneId).Entities.Single(e => e.Id == particleEntity)) is not { Rate: 60, Rgb: 0xFFAA00 } ||
            SceneLighting2D.Ambient(levels.Single(level => level.SceneId == storage.SceneId)) != 35 ||
            SceneLighting2D.Read(levels.Single(level => level.SceneId == storage.SceneId).Entities.Single(e => e.Id == lightEntity)) is not { Radius: 200, Intensity: 100 } ||
            SceneShadow2D.Read(levels.Single(level => level.SceneId == storage.SceneId).Entities.Single(e => e.Id == shadowEntity)) != new ShadowBox2D(40, 70, 3, -5) ||
            SceneAnimationLibrary.AllVisualFrames(levels.Single(level=>level.SceneId==storage.SceneId).Entities.Single(e=>e.Id==animationAtlasEntity)).Count(f=>f.Region.HasValue)!=2 ||
            SceneSpriteRegion.Read(levels.Single(level=>level.SceneId==storage.SceneId).Entities.Single(e=>e.Id==regionEntity))!=new TileSourceRect(8,0,8,16) ||
            File.Exists(Path.Combine(Path.GetDirectoryName(data)!,"Assets/Sprites/brush-only.png")) ||
            File.Exists(Path.Combine(Path.GetDirectoryName(data)!,TileBrushStore.RelativePath)) ||
            SceneTileMap.Read(levels.Single(level=>level.SceneId==storage.SceneId)).Cells.Single(c=>c.Layer==3).Region!=new TileSourceRect(4,0,4,2) ||
            SceneTileMap.Read(levels.Single(level=>level.SceneId==storage.SceneId)).Cells.Single(c=>c.Layer==3).Orientation!=new TileOrientation(1,true,true) ||
            SceneHud.Read(await _projectService.LoadSceneAsync(project,Path.GetFileName(storage.SceneFilePath))).Texts[0].Text!=savedLabel)
            throw new Exception("Export start and unsaved storage snapshot");
        var savedRoot=Path.Combine(root.FullName,"Saves");
        var game=RuntimePreviewWindow.OpenGame(data,savedRoot);
        try
        {
            game.Show();
            await Until(()=>Displays(game,SceneHud.Read(main).Texts[0].Text) && Displays(game,labObjective),"Exported game initial HUD");
            if(game.GameSessionStateForTest.Read(initialKey)!=7||!game.GameSessionStateForTest.TryWrite(initialKey,10))
                throw new Exception("Exported game did not initialize an independent new session.");
            void Move(bool held)=>game.RaiseEvent(new KeyEventArgs { RoutedEvent=held?KeyDownEvent:KeyUpEvent,PhysicalKey=PhysicalKey.D });
            Move(true);
            await Until(()=>game.GameCheckpointRefreshAvailableForTest,"Exported live checkpoint overlap");
            Move(false);
            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            var save=Find(game,"GameSaveCheckpoint"); var load=Find(game,"GameLoadCheckpoint");
            var refresh=Find(game,"GameRefreshCheckpoint");
            var slot=new ProjectForge.Gameplay.CheckpointSaveStore(savedRoot,exported.ProjectId);
            var prior=game.GameCheckpointForTest??throw new Exception("Exported reached snapshot unavailable.");
            if(!refresh.IsVisible||!refresh.IsEnabled||prior.SharedState?.Read(initialKey)!=10||
                !game.GameSessionStateForTest.TryWrite(initialKey,11))throw new Exception("Exported refresh unavailable or initial snapshot wrong.");
            ChangeRemembered(game.GameRuntimeForTest,rememberedId);
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(prior.SharedState?.Read(initialKey)!=10||game.GameCheckpointForTest?.SharedState?.Read(initialKey)!=11||!RememberedState(game.GameCheckpointForTest?.WorldObjects)||slot.Exists())
                throw new Exception("Manual refresh mutated prior snapshot or wrote a slot without Save.");
            // Move outside the zone before saving. Later live changes must not replace the reached snapshot.
            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            Move(true);
            await Until(()=>!game.GameCheckpointRefreshAvailableForTest&&game.GameSceneIdForTest==main.SceneId,"Exported departure from checkpoint");
            Move(false);
            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            if(refresh.IsEnabled||!save.IsEnabled||!save.IsVisible||!game.GameSessionStateForTest.TryWrite(initialKey,99))
                throw new Exception("Outside-zone manual snapshot guard.");
            refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(game.GameCheckpointForTest?.SharedState?.Read(initialKey)!=11)throw new Exception("Outside refresh changed the snapshot.");
            save.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!slot.Exists() || slot.Load().SceneId!=main.SceneId || !slot.Load().Session.Any(v=>v.Key==initialKey&&v.Value==11)||!RememberedState(slot.Load().WorldObjects))
                throw new Exception("Exported checkpoint omitted refreshed stock or replaced it outside the zone.");
            if(!game.GameSessionStateForTest.TryWrite(initialKey,11))throw new Exception("Cannot restore expected live stock.");
            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            Move(true);
            await Until(()=>game.GameSceneIdForTest==storage.SceneId && game.Title==exported.Name && Displays(game,exportedLabel) && Displays(game,"Этап: 7") &&
                Displays(game,storageObjective) && !Displays(game,labObjective) &&
                game.GetVisualDescendants().OfType<TileMapCanvas>().Select(c=>c.Foreground).SequenceEqual([false,true]) &&
                game.GetVisualDescendants().OfType<ParticleCanvas>().Any(c=>c.Count>0) &&
                game.GetVisualDescendants().OfType<Image>().Any(i => Equals(i.Tag, "forge.light-overlay")),
                "Exported game edited HUD and portal behavior");
            if(!game.GetVisualDescendants().OfType<Image>().Any(i=>i.Source is Avalonia.Media.Imaging.CroppedBitmap))
                throw new Exception("Exported game static atlas region missing");
            if(!RememberedState(game.GameRuntimeForTest.CaptureWorldObjects()))throw new Exception("Exported portal lost world object state.");
            CaptureTestWindow(game,"adventure-edited-game");
            Move(false);
            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            if(!load.IsEnabled || game.GameSessionStateForTest.Read(initialKey)!=11 || !game.GameSessionStateForTest.TryWrite(initialKey,99)) throw new Exception("Exported transition reset the initial stock or checkpoint was unavailable.");
            load.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>game.GameSceneIdForTest==main.SceneId && game.Title==exported.Name && Displays(game,"Этап: 1") &&
                Displays(game,labObjective) && !Displays(game,storageObjective),"Exported game restored checkpoint");
            if(!Displays(game,SceneHud.Read(main).Texts[0].Text) || game.GetVisualDescendants().OfType<TileMapCanvas>().Any() || game.GetVisualDescendants().OfType<ParticleCanvas>().Any() || game.GetVisualDescendants().OfType<Image>().Any(i => Equals(i.Tag, "forge.light-overlay"))) throw new Exception("Restored main HUD or effect isolation missing");
            if(game.GameSessionStateForTest.Read(initialKey)!=11)throw new Exception("Load reapplied the seed rather than the refreshed checkpoint.");
            var liveRemembered=game.GameRuntimeForTest.CaptureSnapshot().Single(e=>e.Id==rememberedId);
            if(liveRemembered.Transform.PositionX!=218||liveRemembered.Transform.PositionY!=71||liveRemembered.Transform.RotationDegrees!=37.5||
                liveRemembered.Transform.ScaleX!=1.5||liveRemembered.Transform.ScaleY!=.75||liveRemembered.Visible)
                throw new Exception("Loaded world object position or visibility wrong.");
            var stale=levels.Select(l=>l.SceneId==main.SceneId?l with{Entities=l.Entities.Where(e=>e.Id!=rememberedId).ToArray()}:l).ToArray();
            try{_=GameCheckpointPersistence.Restore(exported.ProjectId,stale,slot.Load());throw new Exception("Removed marked object accepted.");}
            catch(InvalidDataException){}

            game.RaiseEvent(new KeyEventArgs { RoutedEvent=KeyDownEvent,Key=Key.Escape });
            Find(game,"GameNewSession").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>game.OwnedWindows.Any(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GameNewSessionTitle")),"New game confirmation");
            var confirm=game.OwnedWindows.Single(w=>w.IsVisible&&w.Title==EditorLocalization.Get("GameNewSessionTitle"));
            confirm.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GameNewSessionConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Until(()=>game.GameSessionStateForTest.Read(initialKey)==7,"Explicit new game did not recreate the seed.");
            if(!slot.Load().Session.Any(v=>v.Key==initialKey&&v.Value==11))
                throw new Exception("New game rewrote a saved checkpoint.");
            var freshRemembered=game.GameRuntimeForTest.CaptureSnapshot().Single(e=>e.Id==rememberedId);
            if(freshRemembered.Transform.PositionX!=210||freshRemembered.Transform.PositionY!=55||freshRemembered.Transform.RotationDegrees!=0||
                freshRemembered.Transform.ScaleX!=1||freshRemembered.Transform.ScaleY!=1||!freshRemembered.Visible)
                throw new Exception("New game reused a previously saved object.");

        }
        finally { game.Close(); }
        if(originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))) ||
            !ReferenceEquals(_currentScene,active) || !HasChanges)
            throw new Exception("Adventure template or editor snapshot changed during export");
        // A persistent startup selection changes just the project UUID, never renaming scenes or saving dirty edits.
        var authored = Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories)
            .Where(path => path != project.ProjectFilePath).ToDictionary(path => path, File.ReadAllBytes);
        var originalMainFile = Path.GetFileName(main.SceneFilePath);
        var storageFile = Path.GetFileName(storage.SceneFilePath);
        if (!SetLeftRailMode(LeftRailMode.Project)) throw new Exception("Could not open project/scenes rail.");
        await Until(() => ProjectScenesList.IsEffectivelyVisible, "Scene browser did not become visible.");
        ProjectScenesList.SelectedItem = ProjectScenesList.Items.OfType<SceneChoice>().Single(row => row.File == storageFile);
        SetProjectStartSceneButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(() => !_switching && _currentProject?.DefaultScene == storage.SceneId, "Persist alternate project start");
        var updated = await _projectService.OpenAsync(project.ProjectFilePath);
        if (updated.DefaultScene != storage.SceneId || !ReferenceEquals(_currentScene, active) || !HasChanges ||
            authored.Any(pair => !pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))) ||
            ProjectStartSceneText.Text?.Contains(storage.Name) != true)
            throw new Exception("Startup setting rewrote authored data or dirty snapshot");
        var updatedCatalog = await _projectService.LoadSceneCatalogAsync(updated, active);
        if (updatedCatalog.Length != 2 || (await _projectService.LoadMainSceneAsync(updated)).SceneId != storage.SceneId ||
            (await _projectService.LoadSceneAsync(updated, originalMainFile)).SceneId != main.SceneId ||
            (await _projectService.InspectProjectAsync(updated, active)).Issues.Any(issue =>
                issue.Code == "PI_SCENE_INVALID" || issue.Code == "PI_MAIN_MISSING" || issue.Code == "PI_START_MISSING"))
            throw new Exception("Alternate startup scene identity or diagnostics");
        try { await _projectService.SetDefaultSceneAsync(project, main.SceneId); throw new Exception("Stale startup setting accepted"); }
        catch (InvalidDataException) { }
        try { await _projectService.SetDefaultSceneAsync(updated, Guid.NewGuid()); throw new Exception("Unknown startup scene accepted"); }
        catch (InvalidDataException) { }
        var invalid = updated with { DefaultScene = Guid.NewGuid() };
        if (!(await _projectService.InspectProjectAsync(invalid)).Issues.Any(issue => issue.Code == "PI_START_MISSING"))
            throw new Exception("Missing alternate startup not diagnosed");
        try { await _projectService.LoadMainSceneAsync(invalid); throw new Exception("Missing startup accepted"); }
        catch (InvalidDataException) { }
        if ((await _projectService.OpenAsync(project.ProjectFilePath)).DefaultScene != storage.SceneId)
            throw new Exception("Rejected startup changed disk manifest");

        // Reopening now starts Storage; F5 still uses the active scene even when it is different from the chosen startup.
        _currentScene = _savedScene; ResetHistory();
        await ShowProjectAsync(updated);
        if (!SetLeftRailMode(LeftRailMode.Project)) throw new Exception("Could not reopen project/scenes rail.");
        await Until(() => ProjectScenesList.IsEffectivelyVisible, "Reopened scene browser did not become visible.");
        if (_currentScene?.SceneId != storage.SceneId || HasChanges)
            throw new Exception("Reopen did not use startup UUID");
        if (!await SwitchSceneAsync(() => _projectService.LoadSceneAsync(updated, originalMainFile)))
            throw new Exception("Open non-startup main");
        try
        {
            OnRunClick(this, new RoutedEventArgs()); OnPauseRuntimeClick(this, new RoutedEventArgs());
            if (_runtimeScene?.SceneId != main.SceneId || SetProjectStartSceneButton.IsEnabled)
                throw new Exception("F5 should preview the open scene, not project startup");
        }
        finally { StopRuntime(); }
        var updatedReadiness = await ProjectService.InspectGameExportAsync(runtimeRoot, updated, _currentScene!, true);
        if(!updatedReadiness.CanExport) throw new Exception("Updated startup preflight blocked");
        var newStart = new GameExportReadinessWindow(_=>Task.FromResult(updatedReadiness),false);
        var newStartOpened = newStart.ShowDialog<GameExportReadinessDecision?>(this);
        await Until(()=>Find(newStart,"ExportContinue").IsEnabled,"Updated startup readiness");
        if (newStart.GetVisualDescendants().OfType<ComboBox>().Single(c=>c.Name=="ExportReadinessEntry").SelectedItem?.ToString()?.Contains(storage.Name) != true)
            throw new Exception("Export ignored persistent startup scene");
        CaptureTestWindow(newStart, "adventure-persistent-start");
        Find(newStart, "ExportContinue").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (await Task.WhenAny(newStartOpened, Task.Delay(5000)) != newStartOpened || (await newStartOpened)?.Entry != storage.SceneId)
            throw new Exception("New export default selection");
        CaptureEditorView("adventure-scene-start");

        // Human-readable names remain distinct from filenames; the active scene can be renamed, undone and saved.
        var openMain = _currentScene!;
        var sceneBytes = File.ReadAllBytes(openMain.SceneFilePath);
        var graphBefore = await ProjectService.ReadSceneGraphSourceAsync(updated, openMain);
        const string renamed = "Лаборатория · учебный уровень";
        NewSceneNameInput.Text = renamed;
        RenameSceneButton.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (_currentScene?.Name != renamed || _currentScene.SceneId != openMain.SceneId ||
            _currentScene.SceneFilePath != openMain.SceneFilePath || !HasChanges ||
            ProjectScenesList.SelectedItem is not SceneChoice label || !label.Label.Contains(renamed) ||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(openMain.SceneFilePath)))
            throw new Exception("Scene browser rename snapshot");
        MoveHistory(false);
        if (!ReferenceEquals(_currentScene, openMain) || HasChanges ||
            ProjectScenesList.SelectedItem is not SceneChoice undone || !undone.Label.Contains(openMain.Name))
            throw new Exception("Scene browser rename undo");
        MoveHistory(true);
        if (_currentScene?.Name != renamed || !HasChanges || !await SaveCurrentAsync())
            throw new Exception("Scene browser rename redo/save");
        var reloaded = await _projectService.LoadSceneAsync(updated, originalMainFile);
        var graphAfter = await ProjectService.ReadSceneGraphSourceAsync(updated, reloaded);
        if (reloaded.Name != renamed || reloaded.SceneId != main.SceneId || reloaded.SceneFilePath != openMain.SceneFilePath ||
            graphBefore?.Document.GraphId != graphAfter?.Document.GraphId ||
            (await _projectService.LoadMainSceneAsync(updated)).SceneId != storage.SceneId ||
            !_projectService.ListSceneFiles(updated).Contains(originalMainFile))
            throw new Exception("Scene rename persistence or graph identity");
        try { ProjectService.RenameScene(reloaded, "\n"); throw new Exception("Blank scene name accepted"); }
        catch (ArgumentException) { }
        await RefreshSceneListAsync();
        if (ProjectScenesList.Items.OfType<SceneChoice>().Count() != 2 ||
            !ProjectScenesList.Items.OfType<SceneChoice>().Single(row => row.File == storageFile).Label.StartsWith("★ ") ||
            !ProjectScenesList.Items.OfType<SceneChoice>().Single(row => row.File == originalMainFile).Label.Contains(renamed))
            throw new Exception("Scene browser labels after reload");
        await Until(() => ProjectScenesList.GetVisualDescendants().OfType<TextBlock>()
            .Any(block => block.IsEffectivelyVisible && block.Text?.Contains(renamed) == true), "Scene browser selected name is rendered");
        CaptureEditorView("adventure-scene-rename");

        // A connection overview includes both direct portal directions, unsaved disabled state, and graph source nodes.
        var sourcePortal = reloaded.Entities.Single(entity => SceneBox2D.Read(entity) is { TriggerAction: 7 });
        var disabled = reloaded with { Entities = reloaded.Entities.Select(entity => entity.Id == sourcePortal.Id
            ? entity with { Enabled = false } : entity).ToArray() };
        string graphFile = Path.Combine(directory, ProjectService.SceneGraphRelative(reloaded.SceneId));
        byte[] sourceBytes = File.ReadAllBytes(graphFile);
        var graphNodeId = Guid.NewGuid(); var invalidId = Guid.NewGuid();
        GraphNode LinkNode(Guid id, Guid target) => new()
        {
            Id = id, NodeTypeId = GraphNodeTypes.ChangeScene, NodeVersion = 1, Position = new GraphPosition { X = 0, Y = 0 },
            Properties = new() { ["scene_id"] = JsonSerializer.SerializeToElement(target) }
        };
        try
        {
            var graphDocument = graphAfter!.Document with { Nodes = graphAfter.Document.Nodes
                .Concat([LinkNode(graphNodeId, storage.SceneId), LinkNode(invalidId, Guid.NewGuid())]).ToArray() };
            File.WriteAllBytes(graphFile, GraphJson.Serialize(graphDocument));
            var map = await _projectService.ReadSceneConnectionsAsync(updated, disabled);
            if (map.Truncated || map.UnreadableGraphs.Length != 0 ||
                !map.Links.Any(link => link.ReferenceId == sourcePortal.Id && link.Disabled && !link.Invalid && link.TargetId == storage.SceneId) ||
                !map.Links.Any(link => link.SourceId == storage.SceneId && link.TargetId == reloaded.SceneId && !link.Graph) ||
                !map.Links.Any(link => link.ReferenceId == graphNodeId && link.Graph && !link.Invalid) ||
                !map.Links.Any(link => link.ReferenceId == invalidId && link.Graph && link.Invalid))
                throw new Exception("Scene connection snapshot and broken graph reference");
            var connectionDialog = new SceneConnectionsWindow(map, reloaded.SceneId);
            var connectionOpen = connectionDialog.ShowDialog<SceneMapNavigation?>(this);
            await Task.Delay(100);
            var filterBox = connectionDialog.GetVisualDescendants().OfType<ComboBox>().Single(box => box.Name == "ConnectionFilter");
            var listBox = connectionDialog.GetVisualDescendants().OfType<ListBox>().Single(box => box.Name == "ConnectionList");
            filterBox.SelectedIndex = 2;
            if (listBox.Items.Count != 1) throw new Exception("Incoming scene connection filter");
            await Task.Delay(100);
            CaptureTestWindow(connectionDialog, "adventure-scene-connections");
            connectionDialog.GetVisualDescendants().OfType<Button>().Single(button => button.Name == "ConnectionOpenSource")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if (await Task.WhenAny(connectionOpen, Task.Delay(5000)) != connectionOpen ||
                (await connectionOpen)?.Node.Id != storage.SceneId)
                throw new Exception("Connection source navigation selection");
        }
        finally { File.WriteAllBytes(graphFile, sourceBytes); }
        await VerifySceneArchiveAsync(updated, reloaded);
        await VerifyGraphTransformAsync(updated, reloaded);
        await VerifyGraphDecorTemplateAsync(root);
        await VerifyTileRoutePreviewAsync(root);
        await VerifyAutoTerrainAsync(root);
        await VerifyTerrainExampleAsync(root);
        await VerifyTileNavigationSdkAsync(root);
        await VerifyTileRouteDecorationAsync(root);
        await VerifyTileRouteDiagnosticsAsync(root);
        await VerifyTileNavigationGraphAsync(root);
        await VerifyTileMazeExampleAsync(root);
        await VerifyTileRouteLabAsync(root);
        await VerifyTileRoutePickerAsync(root);
        await VerifyTileRouteGuideAsync(root);
        await VerifyParticleExampleAsync(root);
        await VerifyGardenExampleAsync(root);
        await VerifyNightGardenAsync(root);
        await VerifyLightGraphAsync(root);
        await VerifySpriteMirrorGraphAsync(root);
        await VerifySpriteTintGraphAsync(root);
        Console.WriteLine("Edited Adventure: graph, Cyrillic HUD, F5, export, checkpoint round trip PASS");
    }
}
