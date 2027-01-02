using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author a real dialogue in a blank project; verify modal preview, one Undo, exact runtime branching and carried state.</summary>
    private async Task VerifyMultiStepDialogueAsync(DirectoryInfo root)
    {
        const string key="Dialogue.Progress";
        var project=await _projectService.CreateAsync(root.FullName,"Multi-step dialogue authoring");
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x,SceneBox2D box)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1)),box);
        var player=Entity("Игрок",0,new(20,20));
        var zone=SceneTriggerZone2D.Write(Entity("Зона разговора",100,new(20,20,OffsetY:100)),new(70,80));
        var legacyZone=Entity("Старая зона",300,new(70,80,IsTrigger:true));
        var incompatible=SceneTriggerZone2D.Write(Entity("Недоступная зона",500,new(20,20)),new(70,80,CollidesWith:0));
        var caption=new HudText{Id=Guid.NewGuid(),Text="Диалог",Anchor=HudAnchor.BottomLeft,OffsetX=16,OffsetY=80,
            Width=500,Height=60,FontSize=18,Color="#FFFFFF",HiddenAtStart=true};
        var a=new HudButton{Id=Guid.NewGuid(),Text="Ответ 1",Anchor=HudAnchor.BottomLeft,OffsetX=16,OffsetY=24,
            Width=230,Height=44,FontSize=18,Color="#FFFFFF",Background="#405A78",HiddenAtStart=true};
        var b=a with{Id=Guid.NewGuid(),Text="Ответ 2",OffsetX=260};
        var busy=a with{Id=Guid.NewGuid(),Text="Открытая кнопка",OffsetX=510,HiddenAtStart=false};
        scene=new ScenePlayer(player.Id,180).Write(scene with{Entities=[player,zone,legacyZone,incompatible]});
        scene=SceneHud.Write(scene,HudDocument.Empty with{Texts=[caption],Buttons=[a,b,busy]});
        await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,MessageGraph("Existing scene"),null);
        var before=saved.Bytes.ToArray();var sceneBefore=File.ReadAllBytes(scene.SceneFilePath);
        var eligible=MultiStepDialogueSettings.AvailableTriggers(scene,saved.Document).Select(e=>e.Id).ToHashSet();
        if(!eligible.SetEquals(new[]{zone.Id,legacyZone.Id}))throw new Exception("Dialogue did not honor independent/legacy trigger ownership and reciprocal layers.");
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var window=new GraphEditorWindow(project,scene,new SceneGraphSource(saved.Document,saved.Bytes),catalog);
        var opening=window.ShowDialog<bool>(this);
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Find<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        GraphDocument authored;
        try
        {
            await Until(()=>window.IsVisible,"Dialogue graph window did not open.");
            async Task Configure(bool apply)
            {
                Click(Find<Button>(window,"GraphMultiDialogueButton"));
                await Until(()=>window.OwnedWindows.OfType<MultiStepDialogueWindow>().Any(w=>w.IsVisible),"Dialogue authoring modal missing.");
                var modal=window.OwnedWindows.OfType<MultiStepDialogueWindow>().Single(w=>w.IsVisible);
                try
                {
                    if(Find<ComboBox>(modal,"MultiDialogueFirstButton").Items.Cast<object>().Any(o=>o.ToString()!.Contains(busy.Id.ToString("D"))))
                        throw new Exception("Visible or busy HUD sources were offered.");
                    void SelectId(string control,Guid id)
                    {
                        var picker=Find<ComboBox>(modal,control);picker.SelectedItem=picker.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D")));
                    }
                    SelectId("MultiDialogueZone",zone.Id);SelectId("MultiDialogueText",caption.Id);
                    SelectId("MultiDialogueFirstButton",a.Id);SelectId("MultiDialogueSecondButton",b.Id);
                    var firstKey=Find<ComboBox>(modal,"MultiDialogueFirstKey");
                    firstKey.SelectedItem=firstKey.Items.Cast<object>().Single(o=>o.ToString()=="E");
                    var secondKey=Find<ComboBox>(modal,"MultiDialogueSecondKey");
                    secondKey.SelectedItem=secondKey.Items.Cast<object>().Single(o=>o.ToString()=="Q");
                    Find<ComboBox>(modal,"MultiDialogueStageCount").SelectedItem=4;
                    var state=Find<TextBox>(modal,"MultiDialogueStateKey");state.Text="ForgePickup.Bad";
                    var button=Find<Button>(modal,"MultiDialogueApply");
                    await Until(()=>!button.IsEnabled,"Reserved state key accepted.");
                    state.Text=key;
                    Find<TextBox>(modal,"MultiDialogueText0").Text="Начало";
                    Find<TextBox>(modal,"MultiDialogueText1").Text="Второй этап";
                    Find<TextBox>(modal,"MultiDialogueText2").Text="Концовка 2";
                    Find<TextBox>(modal,"MultiDialogueText3").Text="Концовка 3";
                    Find<ComboBox>(modal,"MultiDialogueMode1").SelectedIndex=1;
                    var target=Find<ComboBox>(modal,"MultiDialogueFirstDestination1");
                    target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Format("ScriptMultiDialogueStage",0));
                    await Until(()=>!button.IsEnabled,"Cyclic dialogue accepted.");
                    target.SelectedItem=target.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Format("ScriptMultiDialogueStage",3));
                    await Until(()=>button.IsEnabled,"Valid four-stage dialogue rejected.");
                    Click(Find<Button>(modal,"MultiDialoguePreviewChoice1"));
                    if(Find<TextBlock>(modal,"MultiDialoguePreviewLine").Text!="Второй этап")
                        throw new Exception("Interactive preview did not follow first exact destination.");
                    Click(Find<Button>(modal,"MultiDialoguePreviewChoice1"));
                    if(Find<TextBlock>(modal,"MultiDialoguePreviewLine").Text!="Концовка 3"||
                        Find<Button>(modal,"MultiDialoguePreviewChoice1").IsVisible||Find<Button>(modal,"MultiDialoguePreviewChoice2").IsVisible)
                        throw new Exception("Interactive preview did not reach ending.");
                    Click(Find<Button>(modal,"MultiDialoguePreviewReset"));
                    if(apply)
                    {
                        Find<TextBox>(modal,"MultiDialogueText0").BringIntoView();await Task.Delay(80);
                        CaptureTestWindow(modal,"studio-multistep-dialogue");
                    }
                    Click(apply?button:Find<Button>(modal,"MultiDialogueCancel"));
                    await Until(()=>!modal.IsVisible,"Dialogue authoring did not close.");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Configure(false);
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>(window,"GraphUndoButton").IsEnabled)
                throw new Exception("Cancelled dialogue modified draft.");
            await Configure(true);
            await Until(()=>Find<Button>(window,"GraphUndoButton").IsEnabled,"Dialogue insertion failed.");
            authored=window.ObjectScriptDocumentForSmoke;
            var sourceAfterInsert=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(authored.Nodes.Length<=saved.Document.Nodes.Length||sourceAfterInsert is null||!before.SequenceEqual(sourceAfterInsert.Bytes))
                throw new Exception("Dialogue was missing or auto-saved.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>(window,"GraphUndoButton").IsEnabled)
                throw new Exception("Dialogue is not one undo.");
            Click(window.GetVisualDescendants().OfType<Button>().Single(x=>Equals(x.Content,EditorLocalization.Get("GraphRedo"))));
            if(!GraphJson.Serialize(authored).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Dialogue redo changed UUIDs or nodes.");
            // Edit the already authored independent-zone dialogue through the real toolbar and the same preview modal.
            var shape=Draft(authored).MultiStepDialogueEdits(scene).Single();
            if(shape.Initial.TriggerId!=zone.Id||shape.Initial.StateKey!=key||shape.Stages.Length!=4)
                throw new Exception("Existing dialogue shape lost exact zone/state identities.");
            async Task Edit(bool apply)
            {
                var editButton=Find<Button>(window,"GraphMultiDialogueEditButton");
                await Until(()=>editButton.IsEffectivelyVisible,"Existing dialogue edit action missing.");
                Click(editButton);
                await Until(()=>window.OwnedWindows.OfType<MultiStepDialogueWindow>().Any(w=>w.IsVisible),"Existing dialogue editor missing.");
                var modal=window.OwnedWindows.OfType<MultiStepDialogueWindow>().Single(w=>w.IsVisible);
                try
                {
                    var applyButton=Find<Button>(modal,"MultiDialogueApply");
                    await Until(()=>applyButton.IsEnabled,"Exact existing dialogue could not be edited.");
                    if(Find<ComboBox>(modal,"MultiDialogueZone").IsEnabled||Find<ComboBox>(modal,"MultiDialogueStageCount").IsEnabled||
                        Find<ComboBox>(modal,"MultiDialogueMode1").IsEnabled||!Find<TextBox>(modal,"MultiDialogueStateKey").IsReadOnly||
                        Find<TextBox>(modal,"MultiDialogueText1").Text!="Второй этап")
                        throw new Exception("Existing dialogue did not preserve fixed structure and current captions.");
                    Find<TextBox>(modal,"MultiDialogueText1").Text="Изменённый этап";
                    Find<TextBox>(modal,"MultiDialogueFirst0").Text="Новый ответ";
                    void Target(string name,int state)
                    {
                        var picker=Find<ComboBox>(modal,name);
                        picker.SelectedItem=picker.Items.Cast<object>().Single(o=>o.ToString()==EditorLocalization.Format("ScriptMultiDialogueStage",state));
                    }
                    Target("MultiDialogueFirstDestination1",0);
                    await Until(()=>!applyButton.IsEnabled,"Re-edit allowed a cyclic route.");
                    Target("MultiDialogueFirstDestination1",2);Target("MultiDialogueSecondDestination0",3);
                    await Until(()=>applyButton.IsEnabled,"Valid rerouting was rejected.");
                    Click(Find<Button>(modal,"MultiDialoguePreviewChoice1"));
                    if(Find<TextBlock>(modal,"MultiDialoguePreviewLine").Text!="Изменённый этап")throw new Exception("Edited stage preview failed.");
                    Click(Find<Button>(modal,"MultiDialoguePreviewChoice1"));
                    if(Find<TextBlock>(modal,"MultiDialoguePreviewLine").Text!="Концовка 2")throw new Exception("Edited route preview failed.");
                    if(apply)CaptureTestWindow(modal,"studio-multistep-dialogue-edit");
                    Click(apply?applyButton:Find<Button>(modal,"MultiDialogueCancel"));
                    await Until(()=>!modal.IsVisible,"Existing dialogue edit did not close.");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Edit(false);
            if(!ReferenceEquals(authored,window.ObjectScriptDocumentForSmoke))throw new Exception("Cancelled existing dialogue edit mutated draft.");
            await Edit(true);
            await Until(()=>!ReferenceEquals(authored,window.ObjectScriptDocumentForSmoke),"Existing dialogue Apply did not update draft.");
            var edited=window.ObjectScriptDocumentForSmoke;
            var knownChanges=new[]{shape.Stages[0].Labels[0],shape.Stages[1].Caption,shape.Stages[0].Destinations[1],shape.Stages[1].Destinations[0]}.ToHashSet();
            if(!authored.Nodes.Select(node=>node.Id).SequenceEqual(edited.Nodes.Select(node=>node.Id))||
                !ReferenceEquals(authored.Connections,edited.Connections)||!ReferenceEquals(authored.Events,edited.Events)||!ReferenceEquals(authored.Variables,edited.Variables)||
                !edited.Nodes.Where(node=>!ReferenceEquals(node,authored.Nodes.Single(old=>old.Id==node.Id))).Select(node=>node.Id).ToHashSet().SetEquals(knownChanges))
                throw new Exception("Existing dialogue edit replaced unrelated nodes or identities.");
            var editedDraft=Draft(edited);
            var recognized=editedDraft.MultiStepDialogueEdits(scene).Single();
            if(recognized.Initial.Stages[1].Text!="Изменённый этап"||recognized.Initial.Stages[1].Choices[0].Destination!=2||
                recognized.Initial.Stages[0].Choices[1].Destination!=3)throw new Exception("Existing dialogue re-recognition lost edited literals.");
            try{editedDraft.ApplyMultiStepDialogueEdit(scene,shape,shape.Initial);throw new Exception("Stale edit shape accepted.");}catch(InvalidOperationException){}
            var editedGraph=editedDraft.Compile().Instantiate();editedGraph.Start();editedGraph.Enter(zone.Id);
            if(!editedGraph.ClickUi(a.Id,256).Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==caption.Id&&c.HudText=="Изменённый этап")||
                !editedGraph.ClickUi(a.Id,256).Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==caption.Id&&c.HudText=="Концовка 2"))
                throw new Exception("Actual edited dialogue did not follow new branch.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!ReferenceEquals(authored,window.ObjectScriptDocumentForSmoke))throw new Exception("Existing dialogue edit was not one Undo.");
            Click(window.GetVisualDescendants().OfType<Button>().Single(x=>Equals(x.Content,EditorLocalization.Get("GraphRedo"))));
            if(!ReferenceEquals(edited,window.ObjectScriptDocumentForSmoke))throw new Exception("Existing dialogue Redo changed exact snapshot.");
            Click(Find<Button>(window,"GraphUndoButton")); // Preserve original downstream runtime/export fixtures.
            var currentFile=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(!ReferenceEquals(authored,window.ObjectScriptDocumentForSmoke)||currentFile is null||!before.SequenceEqual(currentFile.Bytes)||
                !sceneBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Existing dialogue draft auto-saved.");
        }
        finally{window.Close(false);await opening;}
        var reopened=Draft(GraphJson.Parse(GraphJson.Serialize(authored)));
        var compiled=reopened.Compile();
        var session=new GraphSessionState();var graph=compiled.Instantiate(session:session);graph.Start();
        bool Shows(GraphDispatchResult result,string line)=>result.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==caption.Id&&c.HudText==line);
        bool Visible(GraphDispatchResult result,Guid id,bool shown)=>result.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.HudElementId==id&&c.Visible==shown);
        if(graph.ClickUi(a.Id,256).Commands.Length!=0||session.Read(key)!=0||!Shows(graph.Enter(zone.Id),"Начало"))
            throw new Exception("Outside dialogue changed progress or opening not rendered.");
        var response=graph.ClickUi(a.Id,256);
        if(session.Read(key)!=1||!Shows(response,"Второй этап")||!Visible(response,b.Id,false)||graph.ClickUi(b.Id,256).Commands.Length!=0)
            throw new Exception("First branch or missing second option was not respected.");
        var exit=graph.Exit(zone.Id);
        if(!Visible(exit,caption.Id,false)||graph.KeyChanged("E",true,256).Commands.Length!=0||session.Read(key)!=1)
            throw new Exception("Outside input or exit changed dialogue progress.");
        var restored=compiled.Instantiate(session:session.Clone());restored.Start();
        if(!Shows(restored.Enter(zone.Id),"Второй этап")||!Shows(restored.KeyChanged("E",true,256),"Концовка 3")||
            restored.ClickUi(a.Id,256).Commands.Length!=0||restored.ClickUi(b.Id,256).Commands.Length!=0)
            throw new Exception("Carried stage or persistent ending failed.");
        var fresh=compiled.Instantiate();fresh.Start();fresh.Enter(zone.Id);
        if(!Shows(fresh.ClickUi(b.Id,256),"Концовка 2"))
            throw new Exception("Alternate ending missing.");
        var unknown=GraphSessionState.FromValues([new(key,99)]);var guarded=compiled.Instantiate(session:unknown);guarded.Start();
        var unavailable=guarded.Enter(zone.Id);
        if(!Visible(unavailable,a.Id,false)||!Visible(unavailable,b.Id,false)||guarded.ClickUi(a.Id,256).Commands.Length!=0||unknown.Read(key)!=99)
            throw new Exception("Unknown saved stage was reset or accepted input.");
        await ProjectService.SaveSceneGraphAsync(project,scene,authored,saved.Digest);
        if(!sceneBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Dialogue graph changed scene/HUD file.");
        // One actual native world: approach the author-selected zone, use HUD then key, and leave the terminal.
        using (var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,
            scene.Entities.Single(e=>e.Id==player.Id),180,SceneMovementKeys.Read(scene),graph:compiled,hud:SceneHud.Read(scene)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.IsHudVisible(caption.Id)||world.QueueHudClick(a.Id))throw new Exception("Dialogue was active on distant new world.");
            world.SetMovementKey(3,true);for(int i=0;i<40;i++)world.Step();world.SetMovementKey(3,false);
            if(!world.IsHudVisible(caption.Id)||!world.QueueHudClick(a.Id))throw new Exception("Player did not reach available dialogue zone.");
            world.Step();
            if(world.SessionState.Read(key)!=1||world.IsHudVisible(b.Id)||world.QueueHudClick(b.Id))throw new Exception("Native HUD branch failed.");
            world.SetGraphKey("E",true);world.Step();world.SetGraphKey("E",false);
            if(world.SessionState.Read(key)!=3||world.IsHudVisible(a.Id)||world.IsHudVisible(b.Id))throw new Exception("Native terminal did not disable choices.");
            world.SetMovementKey(3,true);for(int i=0;i<50;i++)world.Step();world.SetMovementKey(3,false);
            if(world.IsHudVisible(caption.Id)||world.SessionState.Read(key)!=3)throw new Exception("Leaving native zone did not preserve ending.");
        }
        await VerifyStagedQuestAsync(root);
        await VerifyEncounterAnimationAsync(root);
    }

    /// <summary>Use the actual quest wizard, then execute its saved graph with persistent stock, progression and guarded reward.</summary>
    private async Task VerifyStagedQuestAsync(DirectoryInfo root)
    {
        const string progress="Quest.Ordered",a="Inventory.A",b="Inventory.B",coins="Inventory.Coins";
        var project=await _projectService.CreateAsync(root.FullName,"Staged quest");
        var scene=await _projectService.LoadMainSceneAsync(project);
        var destination=await _projectService.CreateSceneAsync(project,"Quest destination");
        ForgeSceneEntity Entity(string name,double x,SceneBox2D box)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1)),box);
        var player=Entity("Игрок",0,new(20,20));var zone=SceneTriggerZone2D.Write(Entity("Задания",100,new(20,20,OffsetY:100)),new(70,80));
        scene=new ScenePlayer(player.Id,180).Write(scene with{Entities=[player,zone]});
        var hud=new HudText{Id=Guid.NewGuid(),Text="Статус заданий",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=12,Width=320,Height=50,FontSize=18,Color="#FFFFFF"};
        var counter=new HudText{Id=Guid.NewGuid(),Text="Запас: ",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=68,Width=320,Height=40,FontSize=18,Color="#FFFFFF",
            Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=a}};
        HudButton Control(string title,double x,double y,bool hidden=false)=>new(){Id=Guid.NewGuid(),Text=title,Anchor=HudAnchor.TopLeft,OffsetX=x,OffsetY=y,Width=140,Height=42,FontSize=16,Color="#FFFFFF",Background="#323B48",HiddenAtStart=hidden};
        var opener=Control("Открыть",740,10);var closer=Control("Закрыть",190,120,true);var use=Control("Использовать",12,120);
        scene=SceneHud.Write(scene,new HudDocument{Version=1,Texts=[hud,counter],Buttons=[opener,closer,use]});
        await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var seed=new SceneGraphDraft(MessageGraph("Existing quest scene"),ProjectService.GraphTriggers(scene),
            sceneEntities:ProjectService.GraphEntities(scene),sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        Guid useEntry=seed.CreateHudButtonEvent(use.Id,40,300,600,action:HudButtonAction.Message,text:"Existing use",actionX:320);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,seed.Document,null);
        var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var before=saved.Bytes.ToArray();var window=new GraphEditorWindow(project,scene,new SceneGraphSource(saved.Document,saved.Bytes),catalog);
        var opening=window.ShowDialog<bool>(this);GraphDocument authored;
        static T Find<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        try
        {
            await Until(()=>window.IsVisible,"Quest graph window missing.");
            async Task Configure(bool apply)
            {
                Click(Find<Button>(window,"GraphStagedQuestButton"));
                await Until(()=>window.OwnedWindows.OfType<StagedQuestWindow>().Any(w=>w.IsVisible),"Staged quest wizard missing.");
                var modal=window.OwnedWindows.OfType<StagedQuestWindow>().Single(w=>w.IsVisible);
                try
                {
                    Find<ComboBox>(modal,"StagedQuestCount").SelectedItem=3;
                    Find<TextBox>(modal,"StagedQuestState").Text=progress;
                    for(int i=0;i<3;i++)
                    {
                        Find<TextBox>(modal,"StagedQuestTitle"+i).Text="Задание "+i;
                        Find<TextBox>(modal,"StagedQuestStock"+i).Text=i==1?b:a;
                        Find<TextBox>(modal,"StagedQuestRequired"+i).Text=(i==0?2:i==1?3:1).ToString();
                    }
                    Find<TextBox>(modal,"StagedQuestReward2").Text=coins;
                    Find<TextBox>(modal,"StagedQuestRewardAmount2").Text="7";
                    Find<ComboBox>(modal,"StagedQuestOutcome").SelectedIndex=2;
                    var dest=Find<ComboBox>(modal,"StagedQuestDestination");
                    dest.SelectedItem=dest.Items.Cast<object>().Single(x=>x.ToString()!.Contains(destination.SceneId.ToString("D")));
                    var ready=Find<Button>(modal,"StagedQuestApply");
                    Find<TextBox>(modal,"StagedQuestState").Text=a;
                    await Until(()=>!ready.IsEnabled,"Quest accepted progress as stock.");
                    Find<TextBox>(modal,"StagedQuestState").Text=progress;
                    await Until(()=>ready.IsEnabled,"Valid staged quest not accepted.");
                    var tryStep=Find<Button>(modal,"StagedQuestPreviewTry");
                    Find<TextBox>(modal,"StagedQuestPreviewStock").Text="1";Click(tryStep);
                    if(!Find<TextBlock>(modal,"StagedQuestPreviewMessage").Text!.Contains("Задание 0"))throw new Exception("Preview skipped an unpaid stage.");
                    Find<TextBox>(modal,"StagedQuestPreviewStock").Text="3";Click(tryStep);
                    if(!Find<TextBlock>(modal,"StagedQuestPreviewMessage").Text!.Contains("Задание 1"))throw new Exception("Preview did not advance one stage.");
                    Find<TextBox>(modal,"StagedQuestPreviewStock").Text="3";Click(tryStep);
                    if(Find<TextBox>(modal,"StagedQuestPreviewStock").Text!="1")throw new Exception("Preview did not retain repeated stock balance.");
                    Find<TextBox>(modal,"StagedQuestPreviewReward").Text=int.MaxValue.ToString();Click(tryStep);
                    if(!tryStep.IsEnabled)throw new Exception("Overflow preview advanced final stage.");
                    Find<TextBox>(modal,"StagedQuestPreviewReward").Text="0";Click(tryStep);
                    if(tryStep.IsEnabled)throw new Exception("Preview did not finish exact chain.");
                    Click(Find<Button>(modal,"StagedQuestPreviewReset"));
                    if(apply)CaptureTestWindow(modal,"studio-graph-staged-quest");
                    Click(apply?ready:Find<Button>(modal,"StagedQuestCancel"));
                    await Until(()=>!modal.IsVisible,"Quest wizard did not close.");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Configure(false);
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>(window,"GraphUndoButton").IsEnabled)
                throw new Exception("Cancelled quest modified graph.");
            await Configure(true);
            await Until(()=>Find<Button>(window,"GraphUndoButton").IsEnabled,"Quest draft not inserted.");
            authored=window.ObjectScriptDocumentForSmoke;
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Quest insertion was not one Undo.");
            Click(window.GetVisualDescendants().OfType<Button>().Single(x=>Equals(x.Content,EditorLocalization.Get("GraphRedo"))));
            if(!GraphJson.Serialize(authored).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Quest redo lost identity.");
            var editButton=Find<Button>(window,"GraphStagedQuestEditButton");
            await Until(()=>editButton.IsEffectivelyVisible,"Quest edit action unavailable.");
            Click(editButton);
            await Until(()=>window.OwnedWindows.OfType<StagedQuestWindow>().Any(w=>w.IsVisible),"Quest edit window missing.");
            var edit=window.OwnedWindows.OfType<StagedQuestWindow>().Single(w=>w.IsVisible);
            try
            {
                var ready=Find<Button>(edit,"StagedQuestApply");
                await Until(()=>ready.IsEnabled,"Recognized quest was not editable.");
                if(Find<ComboBox>(edit,"StagedQuestZone").IsEnabled||Find<ComboBox>(edit,"StagedQuestCount").IsEnabled||
                    !Find<TextBox>(edit,"StagedQuestState").IsReadOnly||!Find<TextBox>(edit,"StagedQuestStock0").IsReadOnly||
                    Find<TextBox>(edit,"StagedQuestRequired0").Text!="2")throw new Exception("Quest edit lost fixed identities or quantities.");
                Find<TextBox>(edit,"StagedQuestRequired0").Text="4";
                Find<TextBox>(edit,"StagedQuestTitle0").Text="Новый этап";
                Find<TextBox>(edit,"StagedQuestRewardAmount2").Text="9";
                Find<TextBox>(edit,"StagedQuestComplete").Text="Обновлено";
                await Until(()=>ready.IsEnabled&&Find<TextBlock>(edit,"StagedQuestPreviewMessage").Text!.Contains("Новый этап"),"Quest edit values or preview rejected.");
                CaptureTestWindow(edit,"studio-graph-staged-quest-edit");Click(ready);
                await Until(()=>!edit.IsVisible,"Quest edit did not close.");
                await Until(()=>!GraphJson.Serialize(authored).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)),"Quest edit not applied.");
            }
            finally{if(edit.IsVisible)edit.Close();}
            var revised=window.ObjectScriptDocumentForSmoke;
            if(!authored.Nodes.Select(n=>n.Id).SequenceEqual(revised.Nodes.Select(n=>n.Id))||!authored.Connections.SequenceEqual(revised.Connections)||
                !authored.Events.SequenceEqual(revised.Events)||!authored.Variables.SequenceEqual(revised.Variables))
                throw new Exception("Quest edit replaced graph identities.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(authored).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Quest edit was not one Undo.");
            Click(Find<Button>(window,"GraphStageHudButton"));
            await Until(()=>window.OwnedWindows.OfType<StageHudWindow>().Any(w=>w.IsVisible),"Stage HUD wizard missing.");
            var stageHud=window.OwnedWindows.OfType<StageHudWindow>().Single(w=>w.IsVisible);
            try
            {
                var ready=Find<Button>(stageHud,"StageHudApply");
                if(!Equals(Find<ComboBox>(stageHud,"StageHudKey").SelectedItem,progress)||!Equals(Find<ComboBox>(stageHud,"StageHudCount").SelectedItem,3))
                    throw new Exception("Quest state was not suggested.");
                Click(Find<Button>(stageHud,"StageHudUseQuest"));
                var originalShape=new SceneGraphDraft(authored,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),
                    ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene)).StagedQuestEdits(scene).Single();
                if(!Find<TextBox>(stageHud,"StageHudCaption1").Text!.Contains("Задание 1")||Find<TextBox>(stageHud,"StageHudCaption3").Text!=originalShape.Initial.CompletionText)
                    throw new Exception("Stage HUD did not reuse authored quest titles.");
                Find<TextBox>(stageHud,"StageHudCaption2").Text="Два этапа";
                Find<ComboBox>(stageHud,"StageHudPreviewValue").SelectedIndex=2;
                await Until(()=>ready.IsEnabled&&Find<TextBlock>(stageHud,"StageHudPreview").Text=="Два этапа","Stage HUD preview mismatch.");
                CaptureTestWindow(stageHud,"studio-graph-stage-hud");Click(ready);
                await Until(()=>!stageHud.IsVisible,"Stage HUD did not close.");
                await Until(()=>window.ObjectScriptDocumentForSmoke.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudText),"Stage HUD not inserted.");
            }
            finally{if(stageHud.IsVisible)stageHud.Close();}
            var hudGraph=window.ObjectScriptDocumentForSmoke;
            var compiledHud=new SceneGraphDraft(hudGraph,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
                ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene)).Compile();
            var hudSession=GraphSessionState.FromValues([new(progress,2)]);
            var live=compiledHud.Instantiate(session:hudSession);
            if(live.Start().Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="Два этапа")throw new Exception("Stage HUD ignored carried state.");

            Click(Find<Button>(window,"GraphHudPanelButton"));
            await Until(()=>window.OwnedWindows.OfType<HudPanelWindow>().Any(w=>w.IsVisible),"HUD panel wizard missing.");
            var panel=window.OwnedWindows.OfType<HudPanelWindow>().Single(w=>w.IsVisible);
            try
            {
                var ready=Find<Button>(panel,"HudPanelApply");
                if(ready.IsEnabled)throw new Exception("HUD panel accepted an empty group.");
                CheckBox Pick(Guid id)=>Find<CheckBox>(panel,"HudPanelElement_"+id.ToString("N"));
                foreach(var id in new[]{hud.Id,counter.Id,closer.Id,use.Id})Pick(id).IsChecked=true;
                var key=Find<ComboBox>(panel,"HudPanelKey");key.SelectedItem=key.Items.Cast<object>().Single(x=>x.ToString()=="I");
                var openChoice=Find<ComboBox>(panel,"HudPanelOpen");openChoice.SelectedItem=openChoice.Items.Cast<object>().Single(x=>x.ToString()!.Contains(opener.Id.ToString("D")));
                var closeChoice=Find<ComboBox>(panel,"HudPanelClose");closeChoice.SelectedItem=closeChoice.Items.Cast<object>().Single(x=>x.ToString()!.Contains(closer.Id.ToString("D")));
                if(openChoice.Items.Cast<object>().Any(x=>x.ToString()!.Contains(use.Id.ToString("D"))))throw new Exception("Existing button handler offered as panel controller.");
                Pick(opener.Id).IsChecked=true;await Until(()=>!ready.IsEnabled,"HUD panel accepted its own opener.");
                Pick(opener.Id).IsChecked=false;
                await Until(()=>ready.IsEnabled,"Valid HUD panel rejected.");
                Click(Find<Button>(panel,"HudPanelPreviewToggle"));
                if(Find<TextBlock>(panel,"HudPanelPreviewState").Text!=EditorLocalization.Get("HudPanelPreviewOpened"))throw new Exception("HUD preview did not open.");
                Find<TextBox>(panel,"HudPanelSearch").Text="no-match";if(!ready.IsEnabled)throw new Exception("HUD search lost checked items.");
                Find<TextBox>(panel,"HudPanelSearch").Text="";
                CaptureTestWindow(panel,"studio-graph-hud-panel");Click(ready);
                await Until(()=>!panel.IsVisible,"HUD panel wizard did not close.");
                await Until(()=>window.ObjectScriptDocumentForSmoke.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible),"HUD panel not added.");
            }
            finally{if(panel.IsVisible)panel.Close();}
            var panelGraph=window.ObjectScriptDocumentForSmoke;
            if(!panelGraph.Nodes.Any(n=>n.Id==useEntry))throw new Exception("HUD panel replaced existing click.");
            var panelCompiled=new SceneGraphDraft(panelGraph,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
                ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene)).Compile();
            var panelSession=GraphSessionState.FromValues([new(progress,2),new(a,25)]);
            var panelLive=panelCompiled.Instantiate(session:panelSession);
            var expected=new[]{hud.Id,counter.Id,closer.Id,use.Id}.ToHashSet();
            void VerifyVisibility(GraphDispatchResult result,bool visible)
            {
                var commands=result.Commands.Where(c=>c.Kind==GraphGameCommandKind.SetHudVisible).ToArray();
                if(commands.Length!=expected.Count||commands.Any(c=>c.Visible!=visible||c.HudElementId is not Guid id||!expected.Contains(id)))
                    throw new Exception("HUD panel did not update its exact group.");
            }
            var started=panelLive.Start();VerifyVisibility(started,false);
            if(started.Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="Два этапа"||started.Message!="Existing quest scene")throw new Exception("HUD panel lost caption or existing Start.");
            VerifyVisibility(panelLive.ClickUi(opener.Id,256),true);
            if(panelLive.ClickUi(use.Id,256).Message!="Existing use")throw new Exception("HUD panel changed existing button action.");
            VerifyVisibility(panelLive.ClickUi(closer.Id,256),false);
            VerifyVisibility(panelLive.KeyChanged("I",true,256),true);panelLive.KeyChanged("I",false,256);
            VerifyVisibility(panelLive.KeyChanged("I",true,256),false);
            if(panelSession.Read(progress)!=2||panelSession.Read(a)!=25)throw new Exception("HUD panel modified shared progress.");

            // Edit a status inside an already authored panel. Its independent visibility and exact Start chain must survive.
            var statusEditButton=Find<Button>(window,"GraphStageHudEditButton");
            if(!statusEditButton.IsVisible)throw new Exception("Stage HUD edit not recognized after panel authoring.");
            Click(statusEditButton);
            await Until(()=>window.OwnedWindows.OfType<StageHudWindow>().Any(w=>w.IsVisible),"Stage HUD edit window missing.");
            var stageEdit=window.OwnedWindows.OfType<StageHudWindow>().Single(w=>w.IsVisible);
            try
            {
                var ready=Find<Button>(stageEdit,"StageHudApply");
                if(Find<ComboBox>(stageEdit,"StageHudKey").IsEnabled||Find<ComboBox>(stageEdit,"StageHudTarget").IsEnabled||
                    Find<ComboBox>(stageEdit,"StageHudCount").IsEnabled||Find<TextBox>(stageEdit,"StageHudCaption2").Text!="Два этапа")
                    throw new Exception("Stage HUD edit lost exact identities or prior captions.");
                Find<TextBox>(stageEdit,"StageHudCaption2").Text="Остался один этап";
                Find<TextBox>(stageEdit,"StageHudUnknown").Text="Неизвестный этап";
                Find<ComboBox>(stageEdit,"StageHudPreviewValue").SelectedIndex=2;
                await Until(()=>ready.IsEnabled&&Find<TextBlock>(stageEdit,"StageHudPreview").Text=="Остался один этап","Edited Stage HUD preview mismatch.");
                CaptureTestWindow(stageEdit,"studio-graph-stage-hud-edit");Click(ready);
                await Until(()=>!stageEdit.IsVisible,"Stage HUD edit did not close.");
                await Until(()=>!ReferenceEquals(panelGraph,window.ObjectScriptDocumentForSmoke),"Stage HUD edit not applied.");
            }
            finally{if(stageEdit.IsVisible)stageEdit.Close();}
            var editedPanel=window.ObjectScriptDocumentForSmoke;
            if(!panelGraph.Nodes.Select(n=>n.Id).SequenceEqual(editedPanel.Nodes.Select(n=>n.Id))||
                !panelGraph.Connections.SequenceEqual(editedPanel.Connections)||!panelGraph.Events.SequenceEqual(editedPanel.Events)||
                !panelGraph.Variables.SequenceEqual(editedPanel.Variables))throw new Exception("Status edit replaced graph identities.");
            var editedInstance=new SceneGraphDraft(editedPanel,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
                ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene))
                .Compile().Instantiate(session:GraphSessionState.FromValues([new(progress,2)]));
            var editedStart=editedInstance.Start();
            VerifyVisibility(editedStart,false);
            if(editedStart.Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="Остался один этап")
                throw new Exception("Status edit changed visibility or ignored carried stage.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(panelGraph).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Stage HUD edit was not one Undo.");

            var panelEditButton=Find<Button>(window,"GraphHudPanelEditButton");
            if(!panelEditButton.IsVisible)throw new Exception("Panel edit missing.");
            Click(panelEditButton);
            await Until(()=>window.OwnedWindows.OfType<HudPanelWindow>().Any(w=>w.IsVisible),"HUD panel edit missing.");
            var panelEdit=window.OwnedWindows.OfType<HudPanelWindow>().Single(w=>w.IsVisible);
            try
            {
                var ready=Find<Button>(panelEdit,"HudPanelApply");
                if(!ready.IsEnabled||Find<ComboBox>(panelEdit,"HudPanelKey").IsEnabled||Find<ComboBox>(panelEdit,"HudPanelOpen").IsEnabled||
                    Find<ComboBox>(panelEdit,"HudPanelClose").IsEnabled||Find<CheckBox>(panelEdit,"HudPanelElement_"+hud.Id.ToString("N")).IsEnabled||
                    Find<CheckBox>(panelEdit,"HudPanelInitial").IsChecked==true)throw new Exception("Panel edit did not preserve existing group and inputs.");
                Find<CheckBox>(panelEdit,"HudPanelInitial").IsChecked=true;
                await Until(()=>ready.IsEnabled&&Find<TextBlock>(panelEdit,"HudPanelPreviewState").Text==EditorLocalization.Get("HudPanelPreviewOpened"),"Panel edit preview mismatch.");
                CaptureTestWindow(panelEdit,"studio-graph-hud-panel-edit");Click(ready);
                await Until(()=>!panelEdit.IsVisible,"Panel edit window not closed.");
                await Until(()=>!ReferenceEquals(panelGraph,window.ObjectScriptDocumentForSmoke),"Panel initial visibility edit not applied.");
            }
            finally{if(panelEdit.IsVisible)panelEdit.Close();}
            var newPanel=window.ObjectScriptDocumentForSmoke;
            if(!panelGraph.Nodes.SequenceEqual(newPanel.Nodes)||!panelGraph.Connections.SequenceEqual(newPanel.Connections)||
                !panelGraph.Events.SequenceEqual(newPanel.Events)||!panelGraph.Variables.Select(v=>v.Id).SequenceEqual(newPanel.Variables.Select(v=>v.Id)))
                throw new Exception("Panel edit changed graph topology.");
            var newInstance=new SceneGraphDraft(newPanel,ProjectService.GraphTriggers(scene),ProjectService.GraphSceneTargets(scene,catalog),
                ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene))
                .Compile().Instantiate(session:GraphSessionState.FromValues([new(progress,2)]));
            VerifyVisibility(newInstance.Start(),true);VerifyVisibility(newInstance.ClickUi(closer.Id,256),false);
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(panelGraph).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Panel initial visibility edit was not one Undo.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(hudGraph).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("HUD panel was not one Undo.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(authored).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Stage HUD was not one Undo.");
            var disk=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(disk is null||!before.SequenceEqual(disk.Bytes))throw new Exception("Quest wizard auto-saved.");
        }
        finally{window.Close(false);await opening;}
        var reopened=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(authored)),ProjectService.GraphTriggers(scene),
            ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        VerifyStagedQuestRuntime(reopened.Compile(),zone.Id,destination.SceneId);
    }

    /// <summary>Run the same graph invariant checks locally without the window or native runtime.</summary>
    internal static void VerifyStagedQuestCoreForSmoke()
    {
        const string progress="Quest.Ordered",a="Inventory.A",b="Inventory.B",coins="Inventory.Coins";
        ForgeSceneEntity Entity(string name,double x,SceneBox2D box)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(
            new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1)),box);
        var player=Entity("Player",0,new(20,20));var zone=SceneTriggerZone2D.Write(Entity("Quest",100,new(20,20,OffsetY:100)),new(70,80));
        var scene=new ScenePlayer(player.Id,180).Write(new ForgeSceneManifest{SceneId=Guid.NewGuid(),Entities=[player,zone]});
        Guid destination=Guid.NewGuid();
        var draft=new SceneGraphDraft(MessageGraph("Existing quest"),ProjectService.GraphTriggers(scene),new HashSet<Guid>{destination},ProjectService.GraphEntities(scene));
        var options=new StagedQuestSettings(zone.Id,progress,[new("A",a,2,null,0),new("B",b,3,null,0),new("A",a,1,coins,7)],
            "E",null,"Complete",QuestTurnInAction.ChangeScene,destination);
        var report=new ProjectSharedKeyReport([],1,1,0,false);
        if(!options.ProjectKeysAvailable(report)||options.ProjectKeysAvailable(report with{UnreadableGraphs=1})||
            options.ProjectKeysAvailable(report with{Rows=[new(progress,[],1)]})||
            (options with{StateKey=a}).IsValid)throw new Exception("Staged quest accepted unsafe project state.");
        draft.AttachStagedQuest(scene,options);
        VerifyStagedQuestRuntime(draft.Compile(),zone.Id,destination);
        var original=draft.Document;var shape=draft.StagedQuestEdits(scene).Single();
        // Another graph action referencing the private proximity local is no longer the exact generated shape.
        var enterSet=original.Nodes.Single(n=>n.Id==original.Connections.Single(e=>e.FromNodeId==shape.Entry).ToNodeId);
        var variable=SceneGraphDraft.ReadId(enterSet,"variable_id")!.Value;
        var external=original.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.Message&&!shape.Nodes.Contains(n.Id));
        var externalUse=external with{Properties=new Dictionary<string,System.Text.Json.JsonElement>(external.Properties)
            {["variable_id"]=System.Text.Json.JsonSerializer.SerializeToElement(variable)}};
        var altered=original with{Nodes=original.Nodes.Select(n=>n.Id==external.Id?externalUse:n).ToArray()};
        var unrecognized=new SceneGraphDraft(altered,ProjectService.GraphTriggers(scene),new HashSet<Guid>{destination},ProjectService.GraphEntities(scene));
        if(unrecognized.StagedQuestEdits(scene).Length!=0)throw new Exception("Quest accepted an external private variable reference.");
        if(shape.Initial.StateKey!=progress||shape.Initial.Steps.Length!=3||shape.Initial.Steps[0].Required!=2||
            draft.ApplyStagedQuestEdit(scene,shape,shape.Initial))throw new Exception("Quest edit recognition or no-op failed.");
        var replacement=shape.Initial.Steps.ToArray();replacement[0]=replacement[0] with{Title="New objective",Required=4};
        replacement[2]=replacement[2] with{Required=2,RewardAmount=8};
        var changed=shape.Initial with{Steps=replacement,CompletionText="Updated"};
        if(!draft.ApplyStagedQuestEdit(scene,shape,changed))throw new Exception("Quest edit failed.");
        if(!original.Nodes.Select(n=>n.Id).SequenceEqual(draft.Document.Nodes.Select(n=>n.Id))||
            !original.Connections.SequenceEqual(draft.Document.Connections)||!original.Variables.SequenceEqual(draft.Document.Variables))
            throw new Exception("Quest edit changed exact identities.");
        var revised=draft.StagedQuestEdits(scene).Single();
        if(revised.Initial.Steps[0].Title!="New objective"||revised.Initial.Steps[0].Required!=4||revised.Initial.Steps[2].RewardAmount!=8||
            revised.Initial.CompletionText!="Updated")throw new Exception("Edited quest was not recognized.");
        var carried=GraphSessionState.FromValues([new(progress,2),new(a,2),new(coins,0)]);
        var edited=draft.Compile().Instantiate(session:carried);edited.Start();edited.Enter(zone.Id);
        var result=edited.KeyChanged("E",true,256);
        if(carried.Read(progress)!=3||carried.Read(a)!=0||carried.Read(coins)!=8||result.Message!="Updated"||
            !result.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==destination))
            throw new Exception("Edited quest did not preserve carried stage and exact final action.");
        try{draft.ApplyStagedQuestEdit(scene,shape,changed);throw new Exception("Stale quest shape accepted.");}
        catch(InvalidOperationException){}
        VerifyStageHudCoreForSmoke();
        VerifyHudPanelCoreForSmoke();
    }

    /// <summary>Exercise the generated panel with both input modes, preserving existing click and independent captions.</summary>
    internal static void VerifyHudPanelCoreForSmoke()
    {
        const string key="Quest.Stage";
        var text=new HudText{Id=Guid.NewGuid(),Text="Status",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=12,Width=320,Height=50,FontSize=18,Color="#FFFFFF",HiddenAtStart=true};
        HudButton Button(string label,double x,bool hidden=false)=>new(){Id=Guid.NewGuid(),Text=label,Anchor=HudAnchor.TopLeft,OffsetX=x,OffsetY=70,Width=120,Height=40,FontSize=16,Color="#FFFFFF",Background="#303030",HiddenAtStart=hidden};
        var open=Button("Open",400);var close=Button("Close",220,true);var use=Button("Use",12);
        var scene=SceneHud.Write(new ForgeSceneManifest{SceneId=Guid.NewGuid()},new HudDocument{Version=1,Texts=[text],Buttons=[open,close,use]});
        SceneGraphDraft New(GraphDocument document)=>new(document,[],[],[],ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var draft=New(MessageGraph("Existing start"));
        draft.CreateHudButtonEvent(use.Id,40,400,600,HudButtonAction.Message,text:"Use",actionX:320);
        var original=draft.Document;
        var options=new HudPanelSettings([text.Id,close.Id,use.Id],"I",open.Id,close.Id,false);
        foreach(var invalid in new[]{options with{Elements=[text.Id,open.Id]},options with{Elements=[text.Id,text.Id]},options with{OpenButton=use.Id},options with{CloseButton=open.Id},options with{Elements=[text.Id,use.Id]},options with{ToggleKey=null,OpenButton=null}})
        {
            try{draft.InsertHudPanel(scene,invalid);throw new Exception("Invalid panel accepted.");}catch(InvalidOperationException){}
            if(!ReferenceEquals(draft.Document,original))throw new Exception("Invalid panel altered graph.");
        }
        draft.InsertHudPanel(scene,options);var authored=draft.Document;
        try{draft.InsertHudPanel(scene,options);throw new Exception("Duplicate panel owners accepted.");}catch(InvalidOperationException){}
        if(!ReferenceEquals(authored,draft.Document))throw new Exception("Duplicate panel changed draft.");
        draft.InsertStageHud(scene,new(key,text.Id,["Zero","One","Two"],"Unknown"));
        var session=GraphSessionState.FromValues([new(key,2)]);var live=draft.Compile().Instantiate(session:session);
        void Visible(GraphDispatchResult result,bool visible)
        {
            var commands=result.Commands.Where(c=>c.Kind==GraphGameCommandKind.SetHudVisible).ToArray();
            if(commands.Length!=3||commands.Any(c=>c.Visible!=visible||c.HudElementId is not Guid id||!options.Elements.Contains(id)))
                throw new Exception("Panel visibility failed.");
        }
        var result=live.Start();Visible(result,false);
        if(result.Message!="Existing start"||result.Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="Two")
            throw new Exception("Closed panel lost independent caption or Start.");
        session.TryWrite(key,1);
        var due=live.AdvanceTimerTick();if(due.Length!=1||live.FireTimer(due[0],256).Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="One")
            throw new Exception("Hidden caption did not update.");
        Visible(live.ClickUi(open.Id,256),true);
        if(live.ClickUi(use.Id,256).Message!="Use")throw new Exception("Existing input lost.");
        Visible(live.ClickUi(close.Id,256),false);
        Visible(live.KeyChanged("I",true,256),true);live.KeyChanged("I",false,256);Visible(live.KeyChanged("I",true,256),false);
        if(session.Read(key)!=1)throw new Exception("Local panel state changed shared data.");
        var withCaption=draft.Document;var edit=draft.HudPanelEdits(scene).Single();
        if(edit.Initial.InitiallyVisible||!edit.Initial.Elements.SequenceEqual(options.Elements)||edit.Initial.ToggleKey!=options.ToggleKey||
            edit.Initial.OpenButton!=options.OpenButton||edit.Initial.CloseButton!=options.CloseButton||draft.EditHudPanel(scene,edit,false))
            throw new Exception("Panel initial visibility recognition/no-op failed.");
        if(!draft.EditHudPanel(scene,edit,true))throw new Exception("Panel initial visibility edit failed.");
        var edited=draft.Document;
        if(!withCaption.Nodes.SequenceEqual(edited.Nodes)||!withCaption.Connections.SequenceEqual(edited.Connections)||
            !withCaption.Events.SequenceEqual(edited.Events)||!withCaption.Variables.Select(v=>v.Id).SequenceEqual(edited.Variables.Select(v=>v.Id)))
            throw new Exception("Panel edit replaced IDs.");
        var editedLive=draft.Compile().Instantiate(session:session.Clone());Visible(editedLive.Start(),true);
        Visible(editedLive.ClickUi(close.Id,256),false);
        if(!New(GraphJson.Parse(GraphJson.Serialize(edited))).HudPanelEdits(scene).Single().Initial.InitiallyVisible)
            throw new Exception("Panel edit not recognized after reload.");
        try{draft.EditHudPanel(scene,edit,false);throw new Exception("Stale panel edit accepted.");}catch(InvalidOperationException){}
        draft.Undo(false);if(!ReferenceEquals(withCaption,draft.Document))throw new Exception("Panel edit was not one Undo.");
        draft.Undo(false);if(!ReferenceEquals(authored,draft.Document))throw new Exception("Caption Undo lost panel.");
        draft.Undo(false);if(!ReferenceEquals(original,draft.Document))throw new Exception("Panel was not one Undo.");
        var reopened=New(GraphJson.Parse(GraphJson.Serialize(authored))).Compile().Instantiate(session:session.Clone());Visible(reopened.Start(),false);
        var buttonsOnly=New(original);buttonsOnly.InsertHudPanel(scene,options with{ToggleKey=null,InitiallyVisible=true});
        Visible(buttonsOnly.Compile().Instantiate().Start(),true);
        if(!buttonsOnly.EditHudPanel(scene,buttonsOnly.HudPanelEdits(scene).Single(),false))throw new Exception("Button-only panel edit failed.");
        Visible(buttonsOnly.Compile().Instantiate().Start(),false);
    }

    /// <summary>Exercise the actual shared watcher, carried values, unknown values and unchanged state.</summary>
    internal static void VerifyStageHudCoreForSmoke()
    {
        const string key="Quest.Stage";
        var text=new HudText{Id=Guid.NewGuid(),Text="Status",Anchor=HudAnchor.TopLeft,OffsetX=12,OffsetY=12,Width=320,Height=50,FontSize=18,Color="#FFFFFF"};
        var scene=SceneHud.Write(new ForgeSceneManifest{SceneId=Guid.NewGuid()},new HudDocument{Version=1,Texts=[text]});
        var draft=new SceneGraphDraft(MessageGraph("Existing start"),[],[],[],hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        var original=draft.Document;var options=new StageHudSettings(key,text.Id,["Zero","One","Two"],"Unknown");
        draft.InsertStageHud(scene,options);var authored=draft.Document;
        try{draft.InsertStageHud(scene,options);throw new Exception("Stage HUD took over already owned text.");}catch(InvalidOperationException){}
        if(!ReferenceEquals(authored,draft.Document))throw new Exception("Rejected Stage HUD modified draft.");
        var state=GraphSessionState.FromValues([new(key,1)]);var live=draft.Compile().Instantiate(session:state);
        var start=live.Start();
        if(start.Message!="Existing start"||start.Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==text.Id).HudText!="One")
            throw new Exception("Stage HUD lost existing Start or carried value.");
        if(live.AdvanceTimerTick().Length!=0)throw new Exception("Stage HUD polled unchanged state.");
        foreach(var value in new[]{2,-1,int.MaxValue,0})
        {
            state.TryWrite(key,value);var due=live.AdvanceTimerTick();
            if(due.Length!=1||live.SessionWatchKey(due[0])!=key||
                live.FireTimer(due[0],256).Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudElementId==text.Id).HudText!=options.Caption(value)||
                state.Read(key)!=value||live.AdvanceTimerTick().Length!=0)
                throw new Exception("Stage HUD changed progress or missed next-tick caption.");
        }
        var edit=draft.StageHudEdits(scene).Single();
        if(edit.Initial.Key!=options.Key||edit.Initial.Target!=options.Target||!edit.Initial.Captions.SequenceEqual(options.Captions)||
            edit.Initial.Unknown!=options.Unknown||draft.EditStageHud(scene,edit,edit.Initial))
            throw new Exception("Stage HUD recognition or no-op failed.");
        var changed=options with{Captions=["Zero updated","One updated","Two updated"],Unknown="Unknown updated"};
        foreach(var invalid in new[]{changed with{Key="Other.Key"},changed with{Target=Guid.NewGuid()},changed with{Captions=["Zero","One","Two","Three"]}})
        {
            try{draft.EditStageHud(scene,edit,invalid);throw new Exception("Invalid Stage HUD edit accepted.");}catch(InvalidOperationException){}
        }
        if(!ReferenceEquals(authored,draft.Document)||!draft.EditStageHud(scene,edit,changed))throw new Exception("Stage HUD edit not atomic.");
        var edited=draft.Document;
        if(!authored.Nodes.Select(n=>n.Id).SequenceEqual(edited.Nodes.Select(n=>n.Id))||
            !authored.Connections.SequenceEqual(edited.Connections)||!authored.Events.SequenceEqual(edited.Events)||
            !authored.Variables.SequenceEqual(edited.Variables))throw new Exception("Stage HUD edit changed graph topology.");
        var editedLive=draft.Compile().Instantiate(session:GraphSessionState.FromValues([new(key,1)]));
        if(editedLive.Start().Commands.Single(c=>c.Kind==GraphGameCommandKind.SetHudText).HudText!="One updated")
            throw new Exception("Stage HUD edit ignored preserved state.");
        try{draft.EditStageHud(scene,edit,changed);throw new Exception("Stale Stage HUD edit accepted.");}catch(InvalidOperationException){}
        var reopened=new SceneGraphDraft(GraphJson.Parse(GraphJson.Serialize(edited)),[],[],[],hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene));
        if(!reopened.StageHudEdits(scene).Single().Initial.Captions.SequenceEqual(changed.Captions))
            throw new Exception("Stage HUD edit not recognized after reopening.");
        draft.Undo(false);if(!ReferenceEquals(authored,draft.Document))throw new Exception("Stage HUD edit was not one Undo.");
        draft.Undo(false);if(!ReferenceEquals(original,draft.Document))throw new Exception("Stage HUD was not one Undo.");
    }

    /// <summary>One isolated NPC, four distinct eligible clips and two incompatible alternatives.</summary>
    private static (ForgeSceneManifest Scene,ForgeSceneEntity Player,ForgeSceneEntity Npc,Guid[] Clips) EncounterAnimationFixture(ForgeSceneManifest scene)
    {
        // Exercise the same movement and clip transitions on the baseline and Box2D runners.
        var player=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="Player"},new ForgeTransform2D(210,0,0,1,1));
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")=="1")
            player=SceneBox2D.Write(player,new SceneBox2D(12,12,Dynamic:true));
        var npc=ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name="NPC"},new ForgeTransform2D(0,0,0,1,1));
        npc=new SceneDecorBehaviour("encounter",30,100,ApproachSpeed:80,DetectionRadius:100,StopDistance:12,ActivationKey:"Npc.Active",StateKey:"Npc.State").Write(npc);
        var ids=Enumerable.Range(0,6).Select(_=>Guid.NewGuid()).ToArray();
        string[] names=["Patrol","Approach","Return","Pause","Motion only","Transition"];
        var clips=ids.Select((id,i)=>new NamedSpriteClip(id,names[i],new SceneSpriteAnimation([$"Assets/Sprites/npc-{i%4}.png",$"Assets/Sprites/npc-{i%4}.png"],30,i!=3&&i!=5,MotionOnly:i==4),i==5?ids[0]:null)).ToArray();
        npc=new SceneAnimationLibrary(ids[0],clips).Write(npc);
        return(new ScenePlayer(player.Id,300).Write(scene with{Entities=[player,npc]}),player,npc,ids);
    }

    private static SceneGraphDraft EncounterAnimationDraft(ForgeSceneManifest scene,GraphDocument source)=>new(source,ProjectService.GraphTriggers(scene),
        sceneEntities:ProjectService.GraphEntities(scene),sceneAnimations:ProjectService.GraphAnimations(scene),animationClips:ProjectService.GraphAnimationClips(scene));

    /// <summary>Exact graph commands, one undo, carried state, known writer identity and missing-default fallback.</summary>
    internal static void VerifyEncounterAnimationCoreForSmoke()
    {
        var (scene,player,npc,ids)=EncounterAnimationFixture(new ForgeSceneManifest{SceneId=Guid.NewGuid(),Name="NPC"});
        var source=MessageGraph("Existing NPC scene");var draft=EncounterAnimationDraft(scene,source);
        var options=new EncounterAnimationSettings(npc.Id,"Npc.State",ids.Take(4).ToArray());
        if(!options.SourcesAvailable(scene,source)||!EncounterAnimationSettings.AvailableClips(npc).Select(c=>c.Id).SequenceEqual(ids.Take(4))||
            (options with{Clips=[ids[0],ids[1],ids[2],ids[4]]}).SourcesAvailable(scene,source))throw new Exception("NPC clip eligibility");
        var clone=npc with{Id=Guid.NewGuid()};
        if(options.SourcesAvailable(scene with{Entities=[player,npc,clone]},source)||options.SourcesAvailable(scene with{Entities=[player,npc with{Enabled=false}]},source))
            throw new Exception("NPC duplicate key or disabled owner accepted");
        var owner=new ProjectSharedKeyReference(scene.SceneId,scene.Name,"main",new("Npc.State",BehaviourWrites:1),
            [new("Npc.State",npc.Id,"SharedKeySiteBehaviour","NPC",false,true)]);
        var report=new ProjectSharedKeyReport([new("Npc.State",[owner])],1,1,0,false);
        if(!EncounterAnimationWindow.ProjectKeyAvailable(report,scene.SceneId,npc.Id,options.StateKey)||
            EncounterAnimationWindow.ProjectKeyAvailable(report,scene.SceneId,clone.Id,options.StateKey)||
            EncounterAnimationWindow.ProjectKeyAvailable(report with{UnreadableGraphs=1},scene.SceneId,npc.Id,options.StateKey)||
            EncounterAnimationWindow.ProjectKeyAvailable(report with{Rows=[new("Npc.State",[owner,owner with{SceneId=Guid.NewGuid()}])]},scene.SceneId,npc.Id,options.StateKey))
            throw new Exception("NPC project key ownership accepted ambiguity");
        var original=draft.Document;draft.InsertEncounterAnimation(scene,options);
        if(options.SourcesAvailable(scene,draft.Document))throw new Exception("NPC accepted second animation writer");
        var session=GraphSessionState.FromValues([new(options.StateKey,2)]);var live=draft.Compile().Instantiate(session:session);
        var started=live.Start();var start=started.Commands.Single(c=>c.Kind==GraphGameCommandKind.SelectAnimation);
        if(start.EntityId!=npc.Id||start.AnimationClipId!=ids[2]||started.Message!="Existing NPC scene"||session.Read(options.StateKey)!=2)
            throw new Exception("NPC wizard lost original Start or carried state");
        foreach(int state in new[]{3,0,1,2,99})
        {
            session.TryWrite(options.StateKey,state);var due=live.AdvanceTimerTick();
            if(due.Length!=1||live.SessionWatchKey(due[0])!=options.StateKey)throw new Exception("NPC watcher missing");
            var commands=live.FireTimer(due[0],256).Commands;
            if(commands.Length!=1||commands[0].Kind!=GraphGameCommandKind.SelectAnimation||commands[0].EntityId!=npc.Id||
                commands[0].AnimationClipId!=ids[state==99?0:state]||session.Read(options.StateKey)!=state||live.AdvanceTimerTick().Length!=0)
                throw new Exception("NPC state command missing, wrong or polling");
        }
        var reopened=EncounterAnimationDraft(scene,GraphJson.Parse(GraphJson.Serialize(draft.Document)));
        if(reopened.Compile().Instantiate(session:GraphSessionState.FromValues([new(options.StateKey,1)])).Start().Commands.Single(c=>c.Kind==GraphGameCommandKind.SelectAnimation).AnimationClipId!=ids[1])
            throw new Exception("NPC graph changed after serialization");
        draft.Undo(false);if(!ReferenceEquals(draft.Document,original))throw new Exception("NPC wizard is not one Undo");
        var library=SceneAnimationLibrary.Read(npc)!;var invalidDefault=(library with{DefaultId=ids[4]}).Write(npc);
        var noFallback=scene with{Entities=[player,invalidDefault]};var noFallbackDraft=EncounterAnimationDraft(noFallback,source);
        noFallbackDraft.InsertEncounterAnimation(noFallback,options);
        if(noFallbackDraft.Compile().Instantiate(session:GraphSessionState.FromValues([new(options.StateKey,99)])).Start().Commands.Any(c=>c.Kind==GraphGameCommandKind.SelectAnimation))
            throw new Exception("NPC unknown state selected ineligible default");
    }

    /// <summary>Use the actual graph toolbar and modal, then run the saved generated graph in the real fixed-step world.</summary>
    private async Task VerifyEncounterAnimationAsync(DirectoryInfo root)
    {
        VerifyEncounterAnimationCoreForSmoke();
        var project=await _projectService.CreateAsync(root.FullName,"NPC state animation authoring");
        var initial=await _projectService.LoadMainSceneAsync(project);
        var (scene,player,npc,ids)=EncounterAnimationFixture(initial);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var colors=new[]{SkiaSharp.SKColors.Goldenrod,SkiaSharp.SKColors.MediumSeaGreen,SkiaSharp.SKColors.SteelBlue,SkiaSharp.SKColors.Plum};
        for(int i=0;i<4;i++)
        {
            string path=Path.Combine(directory,$"Assets/Sprites/npc-{i}.png");Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var bitmap=new SkiaSharp.SKBitmap(16,16);bitmap.Erase(colors[i]);using var image=SkiaSharp.SKImage.FromBitmap(bitmap);
            using var bytes=image.Encode(SkiaSharp.SKEncodedImageFormat.Png,100);File.WriteAllBytes(path,bytes.ToArray());
        }
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,MessageGraph("Existing NPC scene"),null);
        var sceneBytes=File.ReadAllBytes(scene.SceneFilePath);var catalog=await _projectService.LoadSceneCatalogAsync(project,scene);
        var window=new GraphEditorWindow(project,scene,new SceneGraphSource(saved.Document,saved.Bytes),catalog);
        var opening=window.ShowDialog<bool>(this);GraphDocument authored;
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        try
        {
            await Until(()=>window.IsVisible,"NPC graph didn't open");Click(Pick<Button>(window,"GraphEncounterAnimationButton"));
            await Until(()=>window.OwnedWindows.OfType<EncounterAnimationWindow>().Any(w=>w.IsVisible),"NPC animation modal missing");
            var modal=window.OwnedWindows.OfType<EncounterAnimationWindow>().Single(w=>w.IsVisible);
            try
            {
                var apply=Pick<Button>(modal,"EncounterAnimationApply");
                if(apply.IsEnabled||Pick<ComboBox>(modal,"EncounterAnimationNpc").Items.Count!=1)throw new Exception("NPC wizard accepted incomplete clips or wrong owner");
                for(int i=0;i<4;i++)
                {
                    var picker=Pick<ComboBox>(modal,"EncounterAnimationClip"+i);
                    if(picker.Items.Count!=4)throw new Exception("NPC wizard offered incompatible clips");
                    picker.SelectedItem=picker.Items.Cast<object>().Single(c=>c.ToString()!.Contains(ids[i].ToString("N")[..8]));
                }
                await Until(()=>apply.IsEnabled&&Enumerable.Range(0,5).All(i=>Pick<Image>(modal,"EncounterAnimationImage"+i).Source is not null),"NPC preview or valid selection missing");
                await Task.Delay(100);CaptureTestWindow(modal,"studio-graph-npc-animations");Click(apply);
                await Until(()=>!modal.IsVisible&&window.ObjectScriptDocumentForSmoke.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SelectAnimation),"NPC graph not applied");
            }
            finally{if(modal.IsVisible)modal.Close();}
            authored=window.ObjectScriptDocumentForSmoke;
            Click(Pick<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(saved.Document).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("NPC modal was not one Undo");
            if(!File.ReadAllBytes(scene.SceneFilePath).SequenceEqual(sceneBytes)||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=saved.Digest)
                throw new Exception("NPC wizard automatically saved user files");
        }
        finally{window.Close(false);await opening;}
        var compiled=EncounterAnimationDraft(scene,GraphJson.Parse(GraphJson.Serialize(authored))).Compile();
        var session=GraphSessionState.FromValues([new("Npc.Active",1),new("Npc.State",3)]);
        using var world=EngineRuntimeService.StartScene(directory,scene.Entities,scene.Entities.Single(e=>e.Id==player.Id),300,SceneMovementKeys.Default,graph:compiled,session:session);
        world.SetPaused(true);world.SetPreviewFocus(true);var reader=(IGraphAnimationStateReader)world;
        bool Is(int value)=>session.Read("Npc.State")==value&&reader.TryReadAnimationState(npc.Id,out var state)&&state.ClipId==ids[value];
        void StepUntil(int value,int ticks)
        {
            for(int i=0;i<ticks&&!Is(value);i++)world.Step();
            if(!Is(value))throw new Exception($"Live NPC state/clip {value} missing; actual state {session.Read("Npc.State")}");
        }
        StepUntil(0,5);world.SetMovementKey(1,true);StepUntil(1,60);world.SetMovementKey(1,false);
        for(int i=0;i<16;i++)world.Step();session.TryWrite("Npc.Active",0);StepUntil(3,5);
        session.TryWrite("Npc.Active",1);world.SetMovementKey(3,true);StepUntil(2,90);world.SetMovementKey(3,false);StepUntil(0,240);
    }

    /// <summary>Check exact input, carried state, stock, overflow, terminal command and atomic rollback.</summary>
    private static void VerifyStagedQuestRuntime(CompiledGraph compiled,Guid zone,Guid destination)
    {
        const string progress="Quest.Ordered",a="Inventory.A",b="Inventory.B",coins="Inventory.Coins";
        var session=GraphSessionState.FromValues([new(a,1),new(b,3)]);
        var graph=compiled.Instantiate(session:session);graph.Start();
        GraphDispatchResult Press(){graph.KeyChanged("E",false,256);return graph.KeyChanged("E",true,256);}
        if(Press().Commands.Length!=0||session.Read(a)!=1||session.Read(progress)!=0)throw new Exception("Outside quest changed stock.");
        graph.Enter(zone);Press();
        if(session.Read(a)!=1||session.Read(progress)!=0)throw new Exception("Insufficient stock was consumed.");
        session.TryWrite(a,3);Press();
        if(session.Read(a)!=1||session.Read(b)!=3||session.Read(progress)!=1)throw new Exception("One input spent multiple stages.");
        graph.Exit(zone);Press();
        if(session.Read(progress)!=1||session.Read(b)!=3)throw new Exception("Outside second stage consumed stock.");
        graph.Enter(zone);Press();
        if(session.Read(progress)!=2||session.Read(b)!=0)throw new Exception("Second stage missed exact stock.");
        session=session.Clone();graph=compiled.Instantiate(session:session);graph.Start();graph.Enter(zone);
        session.TryWrite(coins,int.MaxValue-6);Press();
        if(session.Read(progress)!=2||session.Read(a)!=1||session.Read(coins)!=int.MaxValue-6)throw new Exception("Overflow consumed final stock.");
        session.TryWrite(coins,0);var result=Press();
        if(session.Read(progress)!=3||session.Read(a)!=0||session.Read(coins)!=7||
            result.Commands.Count(c=>c.Kind==GraphGameCommandKind.ChangeScene&&c.SceneId==destination)!=1)
            throw new Exception("Quest finish did not atomically reward and transition.");
        graph=compiled.Instantiate(session:session.Clone());graph.Start();graph.Enter(zone);
        if(Press().Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeScene))throw new Exception("Completed quest repeated terminal action.");
        var unknown=GraphSessionState.FromValues([new(progress,99),new(a,10)]);
        graph=compiled.Instantiate(session:unknown);graph.Start();graph.Enter(zone);Press();
        if(unknown.Read(progress)!=99||unknown.Read(a)!=10)throw new Exception("Unknown quest state was overwritten.");
        var full=GraphSessionState.FromValues([new(progress,2),new(a,1)]);
        for(int i=0;i<GraphSessionState.MaxKeys-2;i++)full.TryWrite("Fill."+i,0);
        graph=compiled.Instantiate(session:full);graph.Start();graph.Enter(zone);
        try{Press();throw new Exception("Missing reward slot did not fault.");}catch(GraphDiagnosticException){}
        if(full.Read(a)!=1||full.Read(progress)!=2||full.Read(coins)!=0||full.Count!=GraphSessionState.MaxKeys)
            throw new Exception("Reward quota did not roll back whole stage.");
    }
}
