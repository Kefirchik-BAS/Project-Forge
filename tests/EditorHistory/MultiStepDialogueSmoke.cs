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
        var player=Entity("Игрок",0,new(20,20));var zone=Entity("Зона разговора",100,new(70,80,IsTrigger:true));
        var caption=new HudText{Id=Guid.NewGuid(),Text="Диалог",Anchor=HudAnchor.BottomLeft,OffsetX=16,OffsetY=80,
            Width=500,Height=60,FontSize=18,Color="#FFFFFF",HiddenAtStart=true};
        var a=new HudButton{Id=Guid.NewGuid(),Text="Ответ 1",Anchor=HudAnchor.BottomLeft,OffsetX=16,OffsetY=24,
            Width=230,Height=44,FontSize=18,Color="#FFFFFF",Background="#405A78",HiddenAtStart=true};
        var b=a with{Id=Guid.NewGuid(),Text="Ответ 2",OffsetX=260};
        var busy=a with{Id=Guid.NewGuid(),Text="Открытая кнопка",OffsetX=510,HiddenAtStart=false};
        scene=new ScenePlayer(player.Id,180).Write(scene with{Entities=[player,zone]});
        scene=SceneHud.Write(scene,HudDocument.Empty with{Texts=[caption],Buttons=[a,b,busy]});
        await _projectService.SaveSceneAsync(project,scene);
        scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await ProjectService.SaveSceneGraphAsync(project,scene,MessageGraph("Existing scene"),null);
        var before=saved.Bytes.ToArray();var sceneBefore=File.ReadAllBytes(scene.SceneFilePath);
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
        using var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(project.ProjectFilePath)!,scene.Entities,
            scene.Entities.Single(e=>e.Id==player.Id),180,SceneMovementKeys.Read(scene),graph:compiled,hud:SceneHud.Read(scene));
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
}
