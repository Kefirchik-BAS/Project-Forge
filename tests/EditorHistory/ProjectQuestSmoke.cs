using Avalonia.Controls;
using ProjectForge.GameUI;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Existing dialogue result, owned item and real zone enter drive one persistent quest with capacity-safe reward.</summary>
    private async Task VerifyProjectQuestAsync(DirectoryInfo root)
    {
        const string resultKey="Quest.Talked",itemKey="Quest.Gem",rewardKey="Quest.Reward",stateKey="Quest.Progress",bonusKey="Quest.Bonus",currencyKey="Quest.Cash";
        var project=await _projectService.CreateAsync(root.FullName,"Quest chain authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(resultKey,0),new(itemKey,2),new(rewardKey,2),new(bonusKey,3),new(currencyKey,int.MaxValue)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var item=new ForgeItemDefinition(Guid.NewGuid(),"Gem",itemKey,InventoryTestAsset,1,6,"none",0,0);
        var reward=new ForgeItemDefinition(Guid.NewGuid(),"Reward",rewardKey,InventoryTestAsset,1,2,"none",0,0);
        var bonus=new ForgeItemDefinition(Guid.NewGuid(),"Bonus",bonusKey,InventoryTestAsset,1,3,"none",0,0);
        project=await ProjectService.UpdateItemsAsync(project,[item,reward,bonus]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=true},new ForgeTransform2D(x,0,0,1,1)),new SceneBox2D(20,20));
        var player=Entity("Player",0);
        var zone=SceneBox2D.Write(Entity("Quest zone",100),new SceneBox2D(32,32,IsTrigger:true));
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",240),new SceneBox2D(24,30,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,zone,checkpoint]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var prior=MessageGraph("Quest prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,prior,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var settings=new ProjectQuestSettings(stateKey,[new("Talk",resultKey,1,Exact:true),new("Collect",itemKey,2,item),new("Reach",null,0,TriggerId:zone.Id)],reward,1);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,prior,[scene]);
        if(!settings.SourcesAvailable(scene,prior,report,[item,reward])||
            (settings with{StateKey=itemKey}).IsValid||
            (settings with{Reward=item}).IsValid||
            (settings with{AdditionalRewards=[new(reward,1)]}).IsValid||
            (settings with{AdditionalRewards=[new(bonus,4)]}).IsValid||
            (settings with{ParameterRewardKey=resultKey,ParameterRewardAmount=5}).IsValid||
            (settings with{ParameterRewardKey=rewardKey,ParameterRewardAmount=5}).IsValid||
            !(settings with{ParameterRewardKey=currencyKey,ParameterRewardAmount=5}).SourcesAvailable(scene,prior,report,[item,reward,bonus])||
            !(settings with{AdditionalRewards=[new(bonus,2)]}).SourcesAvailable(scene,prior,report,[item,reward,bonus])||
            (settings with{Goals=[new("Reach",null,0,TriggerId:zone.Id),new("Again",null,0,TriggerId:zone.Id)]}).IsValid)
            throw new Exception("Quest accepted aliased state/reward or duplicate trigger.");
        // A single objective with no reward needs neither an item definition nor a free stack.
        var simple=settings with{StateKey="Quest.Simple",Goals=[new("Talk",resultKey,1,Exact:true)],Reward=null,RewardAmount=0};
        if(!simple.SourcesAvailable(scene,prior,report,[])||(simple with{RewardAmount=1}).IsValid||
            !(simple with{Goals=[new("Reach",null,0,TriggerId:zone.Id)]}).IsValid)throw new Exception("Optional reward or one objective rejected.");
        var noRewardPlan=ProjectQuestAuthoring.Create(scene,simple);
        var noRewardGraph=ProjectQuestAuthoring.Prepare(noRewardPlan,[scene],source).Draft.Compile();
        var simpleState=GraphSessionState.FromValues([new(resultKey,1),new(rewardKey,2)]);
        noRewardGraph.Instantiate(session:simpleState).Start();
        if(simpleState.Read(simple.StateKey)!=2||simpleState.Read(rewardKey)!=2)throw new Exception("Unrewarded quest failed to finish automatically.");
        // Six distinct named HUD placements may coexist; occupied coordinates are rejected
        // without changing existing HUD UUIDs or the current graph.
        var layoutScene=scene;
        for(int i=0;i<ProjectQuestSettings.PositionCount;i++)
        {
            if(!ProjectQuestAuthoring.PositionAvailable(layoutScene,i))throw new Exception("Free quest HUD position rejected.");
            layoutScene=ProjectQuestAuthoring.Create(layoutScene,settings with{StateKey="Quest.Layout"+i,HudPosition=i,Title="Quest "+i}).Scene;
            if(ProjectQuestAuthoring.PositionAvailable(layoutScene,i))throw new Exception("Occupied quest HUD position accepted.");
        }
        if(Enumerable.Range(0,ProjectQuestSettings.PositionCount).Any(i=>ProjectQuestAuthoring.PositionAvailable(layoutScene,i)))
            throw new Exception("Six quest HUD panels do not reserve their exact geometry.");
        var namedScreens=ProjectQuestEdit.NamedScreens(layoutScene);
        if(namedScreens.Length!=ProjectQuestSettings.PositionCount||Enumerable.Range(0,ProjectQuestSettings.PositionCount)
            .Any(i=>!namedScreens.Contains((ProjectQuestAuthoring.Screen("Quest.Layout"+i),"Quest "+i))))
            throw new Exception("Existing quests were not identified by their authored names.");
        var plan=ProjectQuestAuthoring.Create(scene,settings);var prepared=ProjectQuestAuthoring.Prepare(plan,[scene],source);var authored=prepared.Draft.Document;
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Quest was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Quest redo changed identities.");
        var editShape=ProjectQuestEdit.Recognize(plan.Scene,authored,ProjectQuestAuthoring.Screen(stateKey),[item,reward,bonus])
            ??throw new Exception("Existing quest was not recognized.");
        var editedValues=editShape.Initial with{Title="Updated quest",GoalText=["Talk again","Collect gems","Reach zone"],GoalAmount=[2,2,0],RewardAmount=[2]};
        if(!editShape.Accepts(editedValues)||editShape.Accepts(editedValues with{RewardAmount=[3]}))throw new Exception("Quest edit bounds invalid.");
        var editedScene=editShape.UpdateScene(plan.Scene,editedValues);
        prepared.Draft.UpdateProjectQuest(editShape,editedValues);
        if(!authored.Nodes.Select(n=>n.Id).SequenceEqual(prepared.Draft.Document.Nodes.Select(n=>n.Id))||
            !authored.Connections.SequenceEqual(prepared.Draft.Document.Connections)||
            ProjectQuestEdit.Recognize(editedScene,prepared.Draft.Document,ProjectQuestAuthoring.Screen(stateKey),[item,reward,bonus])?.Title!="Updated quest")
            throw new Exception("Quest edit rebuilt identities or failed to reopen.");
        var editedDocument=prepared.Draft.Document;
        var editedGraph=prepared.Draft.Compile();
        var delayed=GraphSessionState.FromValues([new(resultKey,1),new(itemKey,2)]);
        editedGraph.Instantiate(session:delayed).Start();
        if(delayed.Read(stateKey)!=0)throw new Exception("Edited threshold did not prevent early advance.");
        var completed=GraphSessionState.FromValues([new(stateKey,3),new(rewardKey,0)]);
        editedGraph.Instantiate(session:completed).Start();
        if(completed.Read(stateKey)!=4||completed.Read(rewardKey)!=2)throw new Exception("Edited reward did not apply exactly.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Quest edit was not one Undo.");
        var editWindow=new ProjectQuestEditWindow(editShape,_=>{});
        var editDialog=editWindow.ShowDialog<QuestEditValues?>(this);
        await Task.Delay(150);editWindow.UpdateLayout();CaptureTestWindow(editWindow,"quest-edit-authoring");
        editWindow.Close(null);await editDialog;
        var gatedSettings=settings with{StateKey="Quest.AcceptedStory",AcceptanceKey=currencyKey,AcceptanceValue=1};
        if(!gatedSettings.SourcesAvailable(scene,source.Document,report,[item,reward,bonus])||
            (gatedSettings with{AcceptanceValue=0}).IsValid)throw new Exception("Quest acceptance source validation failed.");
        var gated=ProjectQuestAuthoring.Create(scene,gatedSettings);
        var gatedDraft=ProjectQuestAuthoring.Prepare(gated,[scene],source).Draft;
        if(!SceneHud.Read(gated.Scene).Texts.Where(t=>gated.Elements.Contains(t.Id)).All(t=>t.HiddenAtStart)||
            ProjectQuestEdit.Recognize(gated.Scene,gatedDraft.Document,ProjectQuestAuthoring.Screen(gatedSettings.StateKey),[item,reward,bonus]) is null)
            throw new Exception("Accepted quest was visible before acceptance or not editable.");
        var gatedSession=GraphSessionState.FromValues([new(resultKey,1),new(itemKey,2),new(rewardKey,0),new(currencyKey,0)]);
        var gatedGraph=gatedDraft.Compile();var process=gatedGraph.Instantiate(session:gatedSession);
        process.Start();process.Enter(zone.Id);
        if(gatedSession.Read(gatedSettings.AcceptedKey)!=0||gatedSession.Read(gatedSettings.StateKey)!=0)
            throw new Exception("Dormant quest advanced before dialogue result.");
        gatedSession.TryWrite(currencyKey,1);
        for(int tick=0;tick<4;tick++)foreach(Guid timer in process.AdvanceTimerTick())process.FireTimer(timer,GraphCompiler.MaxExecutionSteps);
        if(gatedSession.Read(gatedSettings.AcceptedKey)!=1||gatedSession.Read(gatedSettings.StateKey)!=2)
            throw new Exception("Dialogue result did not accept and advance quest.");
        gatedSession.TryWrite(currencyKey,0);
        var gatedRestored=gatedGraph.Instantiate(session:gatedSession);gatedRestored.Start();gatedRestored.Enter(zone.Id);
        if(gatedSession.Read(gatedSettings.AcceptedKey)!=1||gatedSession.Read(gatedSettings.StateKey)!=4||gatedSession.Read(rewardKey)!=1)
            throw new Exception("Accepted quest failed after signal reset and reload.");
        var compiled=prepared.Draft.Compile();
        var unknown=GraphSessionState.FromValues([new(stateKey,99),new(rewardKey,0)]);
        var started=compiled.Instantiate(session:unknown).Start();
        if(unknown.Read(stateKey)!=99||unknown.Read(rewardKey)!=0||!started.Commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudText&&c.HudText==ProjectQuestAuthoring.Unknown))
            throw new Exception("Unknown quest state was reset or accepted reward.");
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(player.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        // A journal on another scene displays real persistent quest state, without executing the source quest graph.
        var remote=gated.Scene with{SceneId=Guid.NewGuid(),Name="Remote quest scene"};
        var journalScene=scene with{SceneId=Guid.NewGuid(),Name="Journal scene"};
        ForgeSceneManifest[] journalCatalog=[plan.Scene,remote,journalScene];
        var journalGraphs=new Dictionary<Guid,GraphDocument>{{plan.Scene.SceneId,authored},{remote.SceneId,gatedDraft.Document},{journalScene.SceneId,prior}};
        var entries=QuestJournalCatalog.Read(project,journalCatalog,journalGraphs);
        if(entries.Length!=2||entries.Count(e=>e.RequiresAcceptance)!=1||!entries.Any(e=>e.State==stateKey))
            throw new Exception("Cross-scene journal did not resolve both actual quests.");
        var gatedEntry=entries.Single(e=>e.RequiresAcceptance);
        var duplicate=remote with{SceneId=Guid.NewGuid()};
        var duplicateGraphs=new Dictionary<Guid,GraphDocument>(journalGraphs){{duplicate.SceneId,gatedDraft.Document}};
        if(QuestJournalCatalog.Read(project,[..journalCatalog,duplicate],duplicateGraphs).Any(e=>e.State==gatedEntry.State))
            throw new Exception("Journal accepted an ambiguously owned state.");
        var extraWriter=gatedDraft.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.CommandSessionInt&&
            n.Properties["key"].GetString()==gatedSettings.StateKey) with{Id=Guid.NewGuid()};
        var conflicting=new Dictionary<Guid,GraphDocument>(journalGraphs){[journalScene.SceneId]=prior with{Nodes=[..prior.Nodes,extraWriter]}};
        if(QuestJournalCatalog.Read(project,journalCatalog,conflicting).Any(e=>e.State==gatedEntry.State))
            throw new Exception("Journal accepted another graph writing its state.");
        var journalWindow=new QuestJournalWindow(entries,["J"]);
        var journalDialog=journalWindow.ShowDialog<QuestJournalChoice?>(this);
        await Task.Delay(150);journalWindow.UpdateLayout();
        Pick<ComboBox>(journalWindow,"QuestJournalPreviewEntry").SelectedItem=gatedEntry;
        Pick<ComboBox>(journalWindow,"QuestJournalPreviewState").SelectedIndex=1;
        if(!Pick<TextBlock>(journalWindow,"QuestJournalPreview").Text!.Contains(gatedEntry.Goals[0],StringComparison.Ordinal))
            throw new Exception("Journal preview did not display the real objective.");
        // A search filters the visible rows, not their selection or the currently rehearsed state.
        var questSearch=Pick<TextBox>(journalWindow,"QuestJournalSearch");
        var questPreview=Pick<ComboBox>(journalWindow,"QuestJournalPreviewEntry");
        var questPreviewState=Pick<ComboBox>(journalWindow,"QuestJournalPreviewState");
        questSearch.Text="No matching quest";
        await Until(()=>Pick<TextBlock>(journalWindow,"QuestJournalSearchCount").Text?.Contains("0 / ",StringComparison.Ordinal)==true,
            "Quest search did not hide nonmatching rows.");
        if(questPreview.SelectedItem is not QuestJournalEntry stillPreviewing||stillPreviewing.Reference!=gatedEntry.Reference||
            questPreviewState.SelectedIndex!=1||!Pick<Button>(journalWindow,"QuestJournalApply").IsEnabled)
            throw new Exception("Quest search discarded selected quests or rehearsal state.");
        questSearch.Text="";
        await Until(()=>Pick<TextBlock>(journalWindow,"QuestJournalSearchCount").Text?.Contains(entries.Length+" / "+entries.Length,StringComparison.Ordinal)==true,
            "Clearing quest search did not restore all rows.");
        int otherIndex=Array.FindIndex(entries,e=>e.Reference!=gatedEntry.Reference);
        var otherQuest=Pick<CheckBox>(journalWindow,"QuestJournalSelect"+otherIndex);
        otherQuest.IsChecked=false;
        if(questPreview.SelectedItem is not QuestJournalEntry afterToggle||afterToggle.Reference!=gatedEntry.Reference||questPreviewState.SelectedIndex!=1)
            throw new Exception("Changing another quest reset the rehearsed objective.");
        otherQuest.IsChecked=true;
        if(questPreviewState.SelectedIndex!=1)throw new Exception("Restoring a quest reset the preview.");
        CaptureTestWindow(journalWindow,"quest-journal-authoring");
        Press(Pick<Button>(journalWindow,"QuestJournalApply"));
        var journalChoice=await journalDialog??throw new Exception("Journal selection lost.");
        if(journalChoice.Entries.Length!=2||journalChoice.ToggleKey!="J")throw new Exception("Journal selection changed.");
        var journalPlan=QuestJournalAuthoring.Create(journalScene,journalChoice);
        var journalDraft=QuestJournalAuthoring.Prepare(journalPlan,journalCatalog,source);
        QuestJournalAuthoring.RequireActions(journalDraft.Draft.Document,journalPlan);
        var journalHud=SceneHud.Read(journalPlan.Scene);
        var displayed=QuestJournalCatalog.Resolve(journalHud,entries);
        var gatedRow=displayed.Texts.Single(t=>t.QuestReference==gatedEntry.Reference);
        var activeRow=displayed.Texts.Single(t=>t.QuestReference?.StateKey==stateKey);
        if(gatedRow.StateGateKey!=gatedSettings.AcceptedKey||!HudLayout.DisplayText(gatedRow,0,0).Contains(gatedRow.StateGateLabel!)||
            !HudLayout.DisplayText(gatedRow,0,1).Contains(gatedEntry.Goals[0])||
            !HudLayout.DisplayText(gatedRow,gatedEntry.Goals.Length+1,1).Contains(gatedRow.StateLabels!.Last().Text)||
            !HudLayout.DisplayText(gatedRow,99,1).Contains(gatedRow.UnknownStateLabel!))
            throw new Exception("Journal acceptance and objective mapping mismatch.");
        using(var world=EngineRuntimeService.StartScene(directory,journalPlan.Scene.Entities,player,80,"WASD",
            graph:journalDraft.Draft.Compile(),hud:displayed,session:GraphSessionState.FromValues([new(stateKey,2),new(gatedSettings.StateKey,0),new(gatedSettings.AcceptedKey,0)])))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.IsHudVisible(gatedRow.Id)||!world.QueueHudClick(journalPlan.Panel.OpenButton!.Value))throw new Exception("Journal initial visibility.");
            world.Step();
            if(!world.IsHudVisible(gatedRow.Id)||!world.IsHudVisible(activeRow.Id)||world.ReadHudValue(activeRow.Binding!)!=2||
                world.SessionState.Read(gatedSettings.StateKey)!=0||!world.QueueHudClick(journalPlan.Panel.CloseButton!.Value))
                throw new Exception("Journal failed to open read-only from another scene.");
            world.Step();if(world.IsHudVisible(gatedRow.Id)||world.SessionState.Read(stateKey)!=2)throw new Exception("Journal close mutated a quest.");
        }
        var updatedGraphs=new Dictionary<Guid,GraphDocument>(journalGraphs){[plan.Scene.SceneId]=editedDocument};
        var updatedEntries=QuestJournalCatalog.Read(project,[editedScene,remote,journalScene],updatedGraphs);
        var updatedRow=QuestJournalCatalog.Resolve(journalHud,updatedEntries).Texts.Single(t=>t.Id==activeRow.Id);
        if(updatedRow.QuestReference!=activeRow.QuestReference||!updatedRow.Text.Contains("Updated quest")||
            !HudLayout.DisplayText(updatedRow,0).Contains("Talk again"))
            throw new Exception("Journal did not follow edited source without rebuilding its reference.");
        var unavailable=QuestJournalCatalog.Resolve(journalHud,entries.Where(e=>e!=gatedEntry).ToArray()).Texts.Single(t=>t.Id==gatedRow.Id);
        if(unavailable.Binding is not null||unavailable.QuestReference is not null||!unavailable.Text.Contains(gatedEntry.State))
            throw new Exception("Missing journal source still displayed stale quest state.");
        // Reopening, shrinking and expanding an existing journal must retain its controls, private state and kept row.
        var existingJournal=QuestJournalAuthoring.Recognize(journalPlan.Scene,journalDraft.Draft)??throw new Exception("Journal was not editable.");
        var shrink=QuestJournalAuthoring.Edit(journalPlan.Scene,existingJournal,new([entries.Single(e=>e.State==stateKey)],"J"));
        var journalSource=new SceneGraphSource(journalDraft.Draft.Document,GraphJson.Serialize(journalDraft.Draft.Document));
        var resized=QuestJournalAuthoring.PrepareEdit(shrink,journalCatalog,journalSource,existingJournal);
        var shrunk=QuestJournalAuthoring.Recognize(shrink.Scene,resized.Draft)??throw new Exception("Shrunk journal was not editable.");
        if(shrunk.Panel.Entry!=existingJournal.Panel.Entry||shrunk.Panel.State!=existingJournal.Panel.State||
            shrunk.Rows.Single().Id!=activeRow.Id||shrunk.Spare.Single().Id!=gatedRow.Id||
            !shrunk.Spare.Single().HiddenAtStart||shrunk.Spare.Single().QuestReference is not null||
            resized.Draft.Document.Nodes.Any(n=>SceneGraphDraft.ReadId(n,"element_id")==gatedRow.Id)||
            !existingJournal.Panel.Nodes.Except(journalSource.Document.Nodes.Where(n=>SceneGraphDraft.ReadId(n,"element_id")==gatedRow.Id).Select(n=>n.Id)).All(shrunk.Panel.Nodes.Contains))
            throw new Exception("Journal resize discarded retained identities or kept an obsolete graph target.");
        var shrunkDocument=resized.Draft.Document;
        resized.Draft.Undo(false);if(!ReferenceEquals(resized.Draft.Document,resized.Baseline))throw new Exception("Journal draft edit not one Undo.");
        resized.Draft.Undo(true);
        var expand=QuestJournalAuthoring.Edit(shrink.Scene,shrunk,new(entries,"J"));
        var expanded=QuestJournalAuthoring.PrepareEdit(expand,journalCatalog,new(shrunkDocument,GraphJson.Serialize(shrunkDocument)),shrunk);
        var expandedShape=QuestJournalAuthoring.Recognize(expand.Scene,expanded.Draft)??throw new Exception("Expanded journal was not editable.");
        if(expandedShape.Rows.Length!=2||expandedShape.Spare.Length!=0||expandedShape.Rows.Single(r=>r.QuestReference==activeRow.QuestReference).Id!=activeRow.Id||
            !expandedShape.Rows.Any(r=>r.Id==gatedRow.Id)||SceneHud.Read(expand.Scene).Texts.Length!=journalHud.Texts.Length)
            throw new Exception("Expanded journal did not reuse its reserve.");
        // An actual NPC's unique literal result is selectable by its displayed reply, without typing a key or amount.
        // Keep this scenario independent of the on-disk quest fixture and exercise the real wizard and compiled result.
        var giver=Entity("Quest giver",400);
        var withGiver=scene with{Entities=scene.Entities.Append(giver).ToArray()};
        var conversation=new DialoguePlan{Pages=[new(){Speaker="Quest giver",Line="Help the village?",Answers=[
            new(){Text="Accept the request",Next=0,Requirement=new(){Key="Quest.Trust",Operation="ge",Value=2},Actions=[new(){Key=resultKey,Operation="set",Amount=5}]},
            new(){Text="Not now",Next=0}]}]};
        var dialogueScene=ObjectDialogueAuthoring.ZoneScene(withGiver,giver.Id,source.Document,32,32);
        var dialoguePlan=ObjectDialogueAuthoring.Create(dialogueScene,giver.Id,conversation,true);
        var dialogueDraft=ObjectDialogueAuthoring.Prepare(dialoguePlan,[dialoguePlan.Scene],source).Draft;
        var dialogueGraph=dialogueDraft.Document;
        // The existing dialogue authoring board consumes the actual recognized quest catalog, not raw stage numbers.
        var questDialogueShape=ObjectDialogueEdit.Recognize(dialoguePlan.Scene,dialogueGraph,giver.Id)
            ??throw new Exception("Dialogue with existing reply condition was not recognized.");
        DialoguePlan? namedQuestDialogue=null;
        var questDialogueKeys=new[]{resultKey,"Quest.Trust"}.Concat(entries.Select(q=>q.State)).ToArray();
        var questDialogueBoard=new DialogueBoardWindow(p=>namedQuestDialogue=p,questDialogueShape.Initial,project,
            objectInteraction:true,sharedKeys:questDialogueKeys,existing:questDialogueShape,quests:entries);
        var questDialogueTask=questDialogueBoard.ShowDialog<DialoguePlan?>(this);
        await Until(()=>questDialogueBoard.IsVisible,"Dialogue quest condition board did not open.");
        var namedQuestPicker=Pick<ComboBox>(questDialogueBoard,"DialogueReplyRequirementKey0_0");
        var namedQuestComparison=Pick<ComboBox>(questDialogueBoard,"DialogueReplyRequirementOperation0_0");
        var namedQuestAmount=Pick<NumericUpDown>(questDialogueBoard,"DialogueReplyRequirementValue0_0");
        var doneEntry=entries.Single(q=>q.State==stateKey);
        object Preset(string ru,string en)=>namedQuestPicker.Items.Cast<object>().Single(o=>o.ToString() is string label&&
            (label.StartsWith(ru,StringComparison.Ordinal)||label.StartsWith(en,StringComparison.Ordinal))&&
            label.Contains(doneEntry.Title+" · "+doneEntry.SceneName,StringComparison.Ordinal));
        namedQuestPicker.SelectedItem=Preset("Задание не завершено: ","Quest not complete: ");
        if(namedQuestComparison.SelectedIndex!=1||namedQuestAmount.Value!=doneEntry.Goals.Length+1||namedQuestComparison.IsEnabled||namedQuestAmount.IsEnabled)
            throw new Exception("Not-complete quest selection did not bind the exact predicate.");
        namedQuestPicker.SelectedItem=Preset("Задание завершено: ","Quest complete: ");
        if(namedQuestComparison.SelectedIndex!=0||namedQuestAmount.Value!=doneEntry.Goals.Length+1)
            throw new Exception("Completed quest selection did not bind the exact terminal stage.");
        questDialogueBoard.UpdateLayout();await Task.Delay(130);CaptureTestWindow(questDialogueBoard,"dialogue-quest-condition");
        Press(Pick<Button>(questDialogueBoard,"DialogueBoardApply"));
        await questDialogueTask;
        if(namedQuestDialogue is null||namedQuestDialogue.Pages[0].Answers[0].Requirement is not {Operation:"eq"} requirement||
            requirement.Key!=stateKey||requirement.Value!=doneEntry.Goals.Length+1||
            !DialogueQuestChoicesCurrent(namedQuestDialogue,entries,entries)||
            DialogueQuestChoicesCurrent(namedQuestDialogue,entries,entries.Where(q=>q!=doneEntry).ToArray()))
            throw new Exception("Named quest condition lost its identity or accepted a stale quest reference.");
        dialogueDraft.UpdateObjectDialogue(dialoguePlan.Scene,questDialogueShape,namedQuestDialogue);
        if(!dialogueDraft.Document.Nodes.Select(n=>n.Id).SequenceEqual(dialogueGraph.Nodes.Select(n=>n.Id))||
            !dialogueDraft.Document.Connections.Select(e=>e.Id).SequenceEqual(dialogueGraph.Connections.Select(e=>e.Id))||
            ObjectDialogueEdit.Recognize(dialoguePlan.Scene,dialogueDraft.Document,giver.Id)?.Initial.Pages[0].Answers[0].Requirement?.Key!=stateKey)
            throw new Exception("Quest condition edit replaced dialogue identities.");
        dialogueDraft.Undo(false);if(!ReferenceEquals(dialogueDraft.Document,dialogueGraph))throw new Exception("Named quest condition was not one Undo.");
        var dialogueReport=await ProjectService.ReadProjectSharedKeysAsync(project,dialoguePlan.Scene,dialogueGraph,[dialoguePlan.Scene]);
        var directAnswer=ProjectQuestAuthoring.DialogueAnswers(dialoguePlan.Scene,dialogueGraph,dialogueReport).Single();
        if(directAnswer.Owner!=giver.Id||directAnswer.Key!=resultKey||directAnswer.Value!=5||
            ProjectQuestAuthoring.DialogueAnswers(dialoguePlan.Scene,dialogueGraph,dialogueReport with{Truncated=true}).Length!=0)
            throw new Exception("Direct dialogue discovery failed or accepted incomplete references.");
        var additionalWriter=dialogueGraph.Nodes.Single(n=>n.Id==directAnswer.Effect) with{Id=Guid.NewGuid()};
        var ambiguousGraph=dialogueGraph with{Nodes=dialogueGraph.Nodes.Append(additionalWriter).ToArray()};
        if(ProjectQuestAuthoring.DialogueAnswers(dialoguePlan.Scene,ambiguousGraph,dialogueReport).Length!=0)
            throw new Exception("Ambiguous dialogue result was offered as a direct NPC reply.");
        var directWindow=new ProjectQuestWindow(dialoguePlan.Scene,dialogueGraph,dialogueReport,[item,reward,bonus],_=>{});
        var directDialog=directWindow.ShowDialog<ProjectQuestSettings?>(this);
        await Until(()=>directWindow.IsVisible&&directWindow.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="QuestGoalCount"),"Direct quest authoring did not open.");
        Pick<ComboBox>(directWindow,"QuestGoalCount").SelectedItem=1;
        Pick<ComboBox>(directWindow,"QuestReward").SelectedIndex=0;
        Pick<Expander>(directWindow,"QuestAcceptance").IsExpanded=true;
        directWindow.UpdateLayout();await Until(()=>directWindow.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="QuestAcceptanceKey"),"Direct acceptance controls not visible.");
        var directActivation=Pick<ComboBox>(directWindow,"QuestAcceptanceKey");
        directActivation.SelectedItem=directActivation.Items.Cast<object>().Single(o=>o.ToString()==directAnswer.Label);
        var directGoal=Pick<ComboBox>(directWindow,"QuestGoalKey0");
        directGoal.SelectedItem=directGoal.Items.Cast<object>().Single(o=>o.ToString()==directAnswer.Label);
        var directApply=Pick<Button>(directWindow,"QuestCreate");
        await Until(()=>directApply.IsEnabled&&!Pick<TextBox>(directWindow,"QuestAcceptanceValue").IsEnabled&&
            !Pick<TextBox>(directWindow,"QuestGoalAmount0").IsEnabled,"Direct reply values were not selected and locked.");
        directWindow.UpdateLayout();await Task.Delay(130);directWindow.UpdateLayout();CaptureTestWindow(directWindow,"quest-dialogue-answer-authoring");
        Press(directApply);var generatedSettings=await directDialog??throw new Exception("Direct quest form returned no settings.");
        if(generatedSettings.AcceptanceKey!=resultKey||generatedSettings.AcceptanceValue!=5||
            generatedSettings.Goals[0].Key!=resultKey||generatedSettings.Goals[0].Required!=5||!generatedSettings.Goals[0].Exact)
            throw new Exception("Direct choices did not bind the exact shared result.");
        var directPlan=ProjectQuestAuthoring.Create(dialoguePlan.Scene,generatedSettings);
        var directSource=new SceneGraphSource(dialogueGraph,GraphJson.Serialize(dialogueGraph));
        var directGraph=ProjectQuestAuthoring.Prepare(directPlan,[directPlan.Scene],directSource).Draft.Compile();
        var directState=GraphSessionState.FromValues([new(resultKey,0)]);var directLive=directGraph.Instantiate(session:directState);directLive.Start();
        directLive.Enter(giver.Id);_=directLive.ClickUi(dialoguePlan.Prompt!.Value,GraphCompiler.MaxNodes);
        _=directLive.ClickUi(dialoguePlan.Replies[1],GraphCompiler.MaxNodes);
        if(directState.Read(generatedSettings.AcceptedKey)!=0)throw new Exception("Other dialogue reply accepted quest.");
        _=directLive.ClickUi(dialoguePlan.Prompt.Value,GraphCompiler.MaxNodes);_=directLive.ClickUi(dialoguePlan.Replies[0],GraphCompiler.MaxNodes);
        if(directState.Read(resultKey)!=0||directState.Read(generatedSettings.AcceptedKey)!=0)throw new Exception("Blocked dialogue reply granted a quest.");
        if(!directState.TryWrite("Quest.Trust",2))throw new Exception("Fixture trust value failed.");
        _=directLive.ClickUi(dialoguePlan.Replies[0],GraphCompiler.MaxNodes);
        for(int tick=0;tick<4;tick++)foreach(Guid timer in directLive.AdvanceTimerTick())directLive.FireTimer(timer,GraphCompiler.MaxExecutionSteps);
        if(directState.Read(generatedSettings.AcceptedKey)!=1||directState.Read(generatedSettings.StateKey)!=2)
            throw new Exception("Selected real NPC reply did not activate and complete its objective.");
        // A named defeat/destruction objective observes the host's real persistent latch, never a manually writable key.
        var questNpc=SceneNpcHealth2D.Write(new SceneDecorBehaviour("encounter",60,64,ApproachSpeed:90,
            DetectionRadius:150,StopDistance:16).Write(ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(
                new ForgeSceneEntity{Id=Guid.NewGuid(),Enabled=true,Name="Quest NPC"},new ForgeTransform2D(-800,0,0,1,1)),InventoryTestAsset)),new SceneNpcHealth2D(10));
        var questCrate=SceneBreakable2D.Write(ForgeSceneSprite2D.Write(Entity("Quest obstacle",-1000),InventoryTestAsset),new SceneBreakable2D(10));
        var defeatScene=scene with{Entities=[..scene.Entities,questNpc,questCrate]};
        var defeatReport=await ProjectService.ReadProjectSharedKeysAsync(project,defeatScene,source.Document,[defeatScene]);
        var defeatWindow=new ProjectQuestWindow(defeatScene,source.Document,defeatReport,[item,reward,bonus],_=>{});
        var defeatDialog=defeatWindow.ShowDialog<ProjectQuestSettings?>(this);
        await Until(()=>defeatWindow.IsVisible&&defeatWindow.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="QuestGoalCount"),"Defeat quest authoring did not open.");
        Pick<ComboBox>(defeatWindow,"QuestGoalCount").SelectedItem=2;
        Pick<ComboBox>(defeatWindow,"QuestReward").SelectedIndex=0;
        Pick<ComboBox>(defeatWindow,"QuestGoalKind0").SelectedIndex=3;
        Pick<ComboBox>(defeatWindow,"QuestGoalKind1").SelectedIndex=3;
        var npcGoal=Pick<ComboBox>(defeatWindow,"QuestGoalDefeat0");
        var crateGoal=Pick<ComboBox>(defeatWindow,"QuestGoalDefeat1");
        npcGoal.SelectedItem=npcGoal.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Quest NPC",StringComparison.Ordinal));
        crateGoal.SelectedItem=crateGoal.Items.Cast<object>().Single(o=>o.ToString()!.Contains("Quest obstacle",StringComparison.Ordinal));
        Pick<TextBox>(defeatWindow,"QuestGoalTitle0").Text="Defeat NPC";
        Pick<TextBox>(defeatWindow,"QuestGoalTitle1").Text="Clear obstacle";
        var defeatApply=Pick<Button>(defeatWindow,"QuestCreate");await Until(()=>defeatApply.IsEnabled,"Defeat quest not accepted.");
        defeatWindow.UpdateLayout();await Task.Delay(130);CaptureTestWindow(defeatWindow,"quest-simple-no-reward");
        Press(defeatApply);var defeatSettings=await defeatDialog??throw new Exception("Defeat quest form returned no settings.");
        if(defeatSettings.Goals[0].DestructionTarget!=questNpc.Id||defeatSettings.Goals[1].DestructionTarget!=questCrate.Id||
            defeatSettings.Goals.Any(g=>!g.Exact||g.Required!=1)||
            (defeatSettings with{Goals=[defeatSettings.Goals[0],defeatSettings.Goals[0]]}).IsValid||
            defeatSettings.SourcesAvailable(scene,source.Document,report,[item,reward,bonus]))
            throw new Exception("Defeat quest goals allowed duplicates or missing targets.");
        var defeatPlan=ProjectQuestAuthoring.Create(defeatScene,defeatSettings);
        var defeatDraft=ProjectQuestAuthoring.Prepare(defeatPlan,[defeatPlan.Scene],source);
        var defeatEdit=ProjectQuestEdit.Recognize(defeatPlan.Scene,defeatDraft.Draft.Document,ProjectQuestAuthoring.Screen(defeatSettings.StateKey),[item,reward,bonus])
            ??throw new Exception("Defeat quest not editable.");
        var defeatEditValues=defeatEdit.Initial;
        if(defeatEdit.Goals.Any(g=>g.FixedTargetLabel is null||g.Minimum!=1||g.Maximum!=1)||
            defeatEdit.Accepts(defeatEditValues with{GoalAmount=[0,1]}))
            throw new Exception("Defeat quest edit allowed changing immutable predicate.");
        var defeatCompiled=defeatDraft.Draft.Compile();
        GraphSessionState savedDefeat;
        using(var world=EngineRuntimeService.StartScene(directory,defeatPlan.Scene.Entities,player,80,"WASD",
            graph:defeatCompiled,hud:SceneHud.Read(defeatPlan.Scene),session:GraphSessionState.FromValues([]),sceneId:scene.SceneId))
        {
            world.SetPaused(true);
            world.SessionState.TryWrite(SceneBreakable2D.DamageKey(questCrate.Id),10);
            for(int i=0;i<8;i++)world.Step();
            if(world.SessionState.Read(defeatSettings.StateKey)!=0||world.SessionState.Read(SceneBreakable2D.LatchKey(questCrate.Id))!=1)
                throw new Exception("Later defeat objective skipped earlier active goal.");
            savedDefeat=world.SessionState.Clone();
        }
        using(var world=EngineRuntimeService.StartScene(directory,defeatPlan.Scene.Entities,player,80,"WASD",
            graph:defeatCompiled,hud:SceneHud.Read(defeatPlan.Scene),session:savedDefeat,sceneId:scene.SceneId))
        {
            world.SetPaused(true);
            world.SessionState.TryWrite(SceneNpcHealth2D.DamageKey(questNpc.Id),10);
            for(int i=0;i<10;i++)world.Step();
            if(world.SessionState.Read(defeatSettings.StateKey)!=defeatSettings.Done||world.SessionState.Read(SceneNpcHealth2D.LatchKey(questNpc.Id))!=1)
                throw new Exception("Actual defeated NPC did not complete ordered saved destruction objectives.");
        }
        void StartQuest()=>InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==player.Id)).Single(m=>m.Name=="InspectorLogicQuest").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        StartQuest();await Until(()=>OwnedWindows.OfType<ProjectQuestWindow>().Any(w=>w.IsVisible),"Quest authoring did not open.");
        var window=OwnedWindows.OfType<ProjectQuestWindow>().Single(w=>w.IsVisible);
        Pick<ComboBox>(window,"QuestGoalCount").SelectedItem=1;
        if(Pick<ComboBox>(window,"QuestReward").SelectedIndex!=0)
            throw new Exception("A new quest assigned an arbitrary item reward without author selection.");
        if(!Pick<Button>(window,"QuestCreate").IsEnabled||Pick<TextBox>(window,"QuestRewardAmount").IsEnabled)throw new Exception("Single-goal no-reward authoring is unavailable.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"quest-simple-original-no-reward");
        var acceptancePanel=Pick<Expander>(window,"QuestAcceptance");acceptancePanel.IsExpanded=true;
        await Until(()=>{window.UpdateLayout();return window.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="QuestAcceptanceKey"&&c.IsVisible);},"Quest acceptance controls did not expand.");
        var acceptPicker=Pick<ComboBox>(window,"QuestAcceptanceKey");
        acceptPicker.BringIntoView();window.UpdateLayout();
        acceptPicker.SelectedItem=acceptPicker.Items.Cast<object>().Single(o=>o.ToString()!.Contains(currencyKey,StringComparison.Ordinal));
        Pick<TextBox>(window,"QuestAcceptanceValue").Text="1";
        await Until(()=>Pick<Button>(window,"QuestCreate").IsEnabled,"Quest acceptance authoring unavailable.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"quest-acceptance-authoring");
        Press(Pick<Button>(window,"QuestCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Quest cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Quest cancel changed source.");
        StartQuest();await Until(()=>OwnedWindows.OfType<ProjectQuestWindow>().Any(w=>w.IsVisible),"Quest authoring did not re-open.");
        window=OwnedWindows.OfType<ProjectQuestWindow>().Single(w=>w.IsVisible);
        Pick<ComboBox>(window,"QuestGoalCount").SelectedItem=ProjectQuestSettings.MaximumGoals;
        Pick<TextBox>(window,"QuestTitle").Text="Supply run";
        Pick<ComboBox>(window,"QuestHudPosition").SelectedIndex=4;
        void Select(string name,string match){var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));}
        Pick<TextBox>(window,"QuestGoalTitle0").Text="Talk";Select("QuestGoalKey0",resultKey);Pick<ComboBox>(window,"QuestGoalCompare0").SelectedIndex=1;
        Pick<TextBox>(window,"QuestGoalTitle1").Text="Collect";Pick<ComboBox>(window,"QuestGoalKind1").SelectedIndex=1;Select("QuestGoalItem1","Gem");Pick<TextBox>(window,"QuestGoalAmount1").Text="2";
        Pick<TextBox>(window,"QuestGoalTitle2").Text="Reach";Pick<ComboBox>(window,"QuestGoalKind2").SelectedIndex=2;Select("QuestGoalZone2","Quest zone");
        for(int i=3;i<ProjectQuestSettings.MaximumGoals;i++)
        {
            Pick<TextBox>(window,"QuestGoalTitle"+i).Text="Follow-up "+(i-2);
            Select("QuestGoalKey"+i,resultKey);
            Pick<TextBox>(window,"QuestGoalAmount"+i).Text=(i-1).ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        Select("QuestReward","Reward");
        Pick<Expander>(window,"QuestExtraRewards").IsExpanded=true;
        window.UpdateLayout();
        await Until(()=>window.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="QuestExtraReward1"),"More quest rewards not displayed.");
        Select("QuestExtraReward1","Reward");
        await Until(()=>!Pick<Button>(window,"QuestCreate").IsEnabled,"Duplicate reward accepted.");
        if(!Pick<TextBlock>(window,"QuestStatus").Text!.Contains("Reward",StringComparison.Ordinal))
            throw new Exception("Quest validation did not identify the conflicting reward.");
        Select("QuestExtraReward1","Bonus");
        Pick<TextBox>(window,"QuestExtraRewardAmount1").Text="2";
        Select("QuestParameterReward",currencyKey);
        Pick<TextBox>(window,"QuestParameterRewardAmount").Text="5";
        var apply=Pick<Button>(window,"QuestCreate");await Until(()=>apply.IsEnabled,"Quest authoring invalid.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();CaptureTestWindow(window,"quest-chain-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Quest draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Quest was saved before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Quest Save Together failed.");
        if(_selectedEntityId!=player.Id||_currentScene is not {} selectedQuestScene)throw new Exception("Quest save lost the player.");
        byte[] currentQuestScene=File.ReadAllBytes(selectedQuestScene.SceneFilePath);
        var currentQuestSource=await ProjectService.ReadSceneGraphSourceAsync(project,selectedQuestScene)??throw new Exception("Saved quest source missing.");
        Press(InspectorLogicAdd);
        await Until(()=>InspectorLogicAdd.ContextMenu is {IsOpen:true},"Quest context menu did not open.");
        var menu=InspectorLogicAdd.ContextMenu!;var editQuest=menu.Items.OfType<MenuItem>().Single(m=>m.Name=="InspectorQuestEdit");
        if(editQuest.Items.Count!=0||!(editQuest.Header?.ToString()??"").Contains("Supply run",StringComparison.Ordinal)||
            !menu.Items.OfType<MenuItem>().Any(m=>m.Name=="InspectorLogicQuest"))
            throw new Exception("One existing named quest did not expose a direct edit command separate from creation.");
        menu.Close();editQuest.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        await Until(()=>OwnedWindows.OfType<ProjectQuestEditWindow>().Any(w=>w.IsVisible),"Existing quest did not reopen.");
        var existingQuestWindow=OwnedWindows.OfType<ProjectQuestEditWindow>().Single(w=>w.IsVisible);
        if(Pick<TextBox>(existingQuestWindow,"QuestEditTitle").Text!="Supply run")throw new Exception("Direct command selected the wrong quest.");
        existingQuestWindow.UpdateLayout();await Task.Delay(130);CaptureTestWindow(existingQuestWindow,"quest-edit-existing-direct");
        Press(Pick<Button>(existingQuestWindow,"QuestEditCancel"));
        await Until(()=>!existingQuestWindow.IsVisible&&!_confirming,"Quest edit cancel did not finish.");
        if(_selectedEntityId!=player.Id||!currentQuestScene.SequenceEqual(File.ReadAllBytes(_currentScene!.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,_currentScene!))?.Digest!=currentQuestSource.Digest)
            throw new Exception("Direct edit cancellation changed existing quest or object selection.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Quest missing.");
        var hud=SceneHud.Read(reopened);Guid claim=hud.Buttons.Single(b=>b.Text==ProjectQuestAuthoring.L("Получить награду","Claim reward")).Id;
        Guid caption=hud.Texts.Single(t=>t.Text=="Talk").Id;
        Guid progress=hud.Texts.Single(t=>t.Text==ProjectQuestAuthoring.Progress(0,8,"Supply run")).Id;
        if(hud.Texts.Single(t=>t.Id==caption) is not {Anchor:ProjectForge.GameUI.HudAnchor.TopLeft,OffsetY:192})
            throw new Exception("Exact quest HUD placement was lost.");
        string saves=Path.Combine(root.FullName,"QuestChainCheckpointSaves");var store=new ProjectForge.Gameplay.CheckpointSaveStore(saves,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),80,"WASD",
            graph:published.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            string Caption()=>world.Hud.Texts.Single(t=>t.Id==caption).Text;
            if(world.SessionState.Read(stateKey)!=0||Caption()!="Talk"||world.IsHudVisible(claim)||world.QueueHudClick(claim))throw new Exception("Quest not initially active and hidden claim.");
            world.SetMovementKey(3,true);for(int i=0;i<100;i++)world.Step();world.SetMovementKey(3,false);
            if(world.SessionState.Read(stateKey)!=0)throw new Exception("Early zone entry incorrectly credited.");
            world.SetMovementKey(1,true);for(int i=0;i<100;i++)world.Step();world.SetMovementKey(1,false);
            world.SessionState.TryWrite(resultKey,1);for(int i=0;i<4;i++)world.Step();
            if(world.SessionState.Read(stateKey)!=2||Caption()!="Reach"||world.SessionState.Read(itemKey)!=2)throw new Exception("Dialogue and owned item goals did not advance without spending.");
            world.SetMovementKey(3,true);for(int i=0;i<180&&world.SessionState.Read(stateKey)<3;i++)world.Step();world.SetMovementKey(3,false);
            if(world.SessionState.Read(stateKey)!=3||Caption()!="Follow-up 1"||world.IsHudVisible(claim))
                throw new Exception("Expanded quest entered reward early.");
            for(int stage=3;stage<8;stage++)
            {
                world.SessionState.TryWrite(resultKey,stage-1);
                for(int tick=0;tick<5;tick++)world.Step();
                if(world.SessionState.Read(stateKey)!=stage+1||
                    world.Hud.Texts.Single(t=>t.Id==progress).Text!=ProjectQuestAuthoring.Progress(stage+1,8,"Supply run"))
                    throw new Exception("Expanded quest skipped a goal or lost its named progress.");
            }
            if(world.SessionState.Read(stateKey)!=8||world.SessionState.Read(rewardKey)!=2||Caption()!=ProjectQuestAuthoring.Waiting(settings)||!world.IsHudVisible(claim))
                throw new Exception("Quest did not preserve pending reward when full.");
            if(!world.QueueHudClick(claim))throw new Exception("Pending reward button inaccessible.");world.Step();
            if(world.SessionState.Read(stateKey)!=8||world.SessionState.Read(rewardKey)!=2||world.SessionState.Read(bonusKey)!=3)
                throw new Exception("Full reward incorrectly granted.");
            world.SessionState.TryWrite(rewardKey,0);world.Step();
            if(!world.QueueHudClick(claim))throw new Exception("Pending reward button disappeared.");world.Step();
            if(world.SessionState.Read(stateKey)!=8||world.SessionState.Read(rewardKey)!=0||world.SessionState.Read(bonusKey)!=3)
                throw new Exception("A full second reward allowed a partial grant.");
            world.SessionState.TryWrite(bonusKey,0);world.Step();
            if(!world.QueueHudClick(claim))throw new Exception("Pending reward button disappeared.");world.Step();
            if(world.SessionState.Read(stateKey)!=8||world.SessionState.Read(rewardKey)!=0||world.SessionState.Read(bonusKey)!=0||
                world.SessionState.Read(currencyKey)!=int.MaxValue)throw new Exception("Overflowing money allowed a partial grant.");
            world.SessionState.TryWrite(currencyKey,10);world.Step();
            if(!world.QueueHudClick(claim))throw new Exception("Pending reward button disappeared.");world.Step();
            if(world.SessionState.Read(stateKey)!=9||world.SessionState.Read(rewardKey)!=1||world.SessionState.Read(bonusKey)!=2||
                world.SessionState.Read(currencyKey)!=15||Caption()!=ProjectQuestAuthoring.Completed(settings)||world.IsHudVisible(claim)||world.QueueHudClick(claim))
                throw new Exception("Reward was not granted exactly once.");
            world.SetMovementKey(3,true);for(int i=0;i<240&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(3,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Quest checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||reached.SharedState?.Read(stateKey)!=9)throw new Exception("Quest progress omitted from checkpoint.");
            store.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,reached));
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);var reload=await _projectService.LoadMainSceneAsync(fresh);
        var restored=GameCheckpointPersistence.Restore(fresh.ProjectId,[reload],store.Load());
        var asset=await ProjectService.LoadSceneGraphAsync(fresh,restored.Scene)??throw new Exception("Quest graph missing after reload.");
        using var loaded=EngineRuntimeService.StartScene(directory,restored.Scene.Entities,restored.Scene.Entities.Single(e=>e.Id==player.Id),80,"WASD",restored.Checkpoint,
            graph:asset.Compiled,hud:SceneHud.Read(restored.Scene),session:ForgeSessionDefaults.CreateSession(fresh));
        loaded.SetPreviewFocus(true);loaded.SetPaused(true);
        if(loaded.SessionState.Read(stateKey)!=9||loaded.SessionState.Read(rewardKey)!=1||loaded.SessionState.Read(bonusKey)!=2||loaded.SessionState.Read(currencyKey)!=15||loaded.SessionState.Read(itemKey)!=2||loaded.IsHudVisible(claim)||
            loaded.Hud.Texts.Single(t=>t.Id==caption).Text!=ProjectQuestAuthoring.Completed(settings))
            throw new Exception("Restored quest incorrectly repeated reward or lost progress.");
    }
}
