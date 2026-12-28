using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Explicit conversation input from the starter and existing proximity authoring; native F5 and standalone out/near/open.</summary>
    private async Task VerifyDialogueInteractionAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(p=>p,File.ReadAllBytes);
        var initial=new DialogueLabCopy("Проводник","Куда идём?","Сад","Город","Начало сада","Начало города","Сад найден!","Город найден!");
        const string custom="Поговорите с проводником.",near="Нажмите G для беседы.";
        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<320&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        Button Action(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        SceneGraphDraft Draft(ForgeSceneManifest scene,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene),
            dynamicBodies:ProjectService.GraphDynamicBodies(scene),solidBodies:ProjectService.GraphSolidBodies(scene));
        if((initial with{InteractionKey="E"}).IsValid||(initial with{Proximity=true,InteractionKey="W"}).IsValid||
            (initial with{Proximity=true,InteractionKey="1"}).IsValid||(initial with{Proximity=true,InteractionKey="R"}).IsValid)
            throw new Exception("Invalid explicit starter input accepted");
        async Task<DialogueLabCopy?> Choose(bool apply)
        {
            var dialog=new DialogueLabCopyWindow(initial);var task=dialog.ShowDialog<DialogueLabCopy?>(this);
            try
            {
                await Until(()=>dialog.IsVisible,"Dialogue interaction starter modal missing");
                var proximity=Find<CheckBox>(dialog,"DialogueCopyProximity");var key=Find<ComboBox>(dialog,"DialogueCopyInteractionKey");
                if(proximity.IsChecked==true||key.IsEffectivelyVisible)throw new Exception("Explicit dialogue changed default starter mode");
                proximity.IsChecked=true;await Until(()=>key.IsEffectivelyVisible,"Proximity opening mode picker not visible");
                if(key.SelectedIndex!=0||key.Items.Cast<object>().Any(o=>o.ToString() is "W" or "A" or "S" or "D" or "1" or "2" or "R"))
                    throw new Exception("Automatic starter mode or reserved key filter incorrect");
                key.SelectedItem=key.Items.Cast<object>().Single(o=>o.ToString()=="E");
                if(apply){dialog.UpdateLayout();CaptureTestWindow(dialog,"dialogue-interaction-starter");}
                Click(Find<Button>(dialog,apply?"DialogueCopyCreate":"DialogueCopyCancel"));return await task;
            }
            finally{if(dialog.IsVisible)dialog.Close();await task;}
        }
        if(await Choose(false) is not null)throw new Exception("Cancelled interaction starter returned options");
        var chosen=await Choose(true)??throw new Exception("Explicit starter lost options");
        if(chosen!=(initial with{Proximity=true,InteractionKey="E"}))throw new Exception("Starter interaction key not returned exactly");
        var readyProject=await _projectService.CreateFromTemplateAsync(root.FullName,"Диалог клавишей NPC",template,dialogueLab:true,dialogueCopy:chosen);
        var readyScene=await _projectService.LoadMainSceneAsync(readyProject);
        var readySource=await ProjectService.LoadSceneGraphAsync(readyProject,readyScene)??throw new Exception("Explicit starter graph missing");
        var readyShape=Draft(readyScene,readySource.Document).DialogueText()??throw new Exception("Explicit starter not recognized");
        if(readyShape.Topology.InteractionKey!="E"||readyShape.Initial.Near!=DialogueInteractionSettings.DefaultText("E")||ScenePlayer.Read(readyScene).Id is not Guid readyPlayer)
            throw new Exception("Explicit starter missing actual authored key/prompt/player");
        using(var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(readyProject.ProjectFilePath)!,readyScene.Entities,
            readyScene.Entities.Single(e=>e.Id==readyPlayer),ScenePlayer.Read(readyScene).Speed,SceneMovementKeys.Read(readyScene),graph:readySource.Compiled,hud:SceneHud.Read(readyScene)))
        {
            int State()=>world.InspectLogic()!.Variables.Single(v=>v.Id==readyShape.Topology.State).Value;
            world.SetPaused(true);world.SetPreviewFocus(true);
            world.SetGraphKey("E",true);world.Step();if(State()!=-1)throw new Exception("Explicit starter opened outside");
            world.SetMovementKey(3,true);for(int i=0;i<110;i++)world.Step();world.SetMovementKey(3,false);
            if(State()!=-2)throw new Exception("Held key opened on entering or starter never reached nearby");
            world.SetGraphKey("E",false);world.Step();world.SetGraphKey("E",true);world.Step();world.SetGraphKey("E",false);
            if(State()!=0)throw new Exception("Explicit starter did not open on new key press inside");
        }

        // Upgrade a previously automatic proximity dialogue, retaining one independent, authored key event.
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Existing automatic dialogue",template,dialogueLab:true,dialogueCopy:initial with{Proximity=true});
        var scene=await _projectService.LoadMainSceneAsync(project);
        var automatic=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Automatic dialogue missing");
        var fixture=Draft(scene,automatic.Document);var oldShape=fixture.DialogueText()??throw new Exception("Automatic dialogue recognition changed");
        if(oldShape.Topology.InteractionKey is not null||oldShape.Initial.Near is not null)throw new Exception("Automatic mode altered by default");
        var authoredKey=fixture.AddNode(GraphNodeTypes.KeyDown,40,4200);fixture.SetProperties(authoredKey,"F",null,0);
        var authoredMessage=fixture.AddNode(GraphNodeTypes.Message,400,4200);fixture.SetProperties(authoredMessage,"Стороннее событие F",null,0);
        var authoredEnd=fixture.AddNode(GraphNodeTypes.End,760,4200);fixture.Connect(authoredKey,"out",authoredMessage);fixture.Connect(authoredMessage,"out",authoredEnd);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,fixture.Document,automatic.Digest);
        var pristine=Draft(scene,source.Document);var original=pristine.Document;var shape=pristine.DialogueText()??throw new Exception("Independent input hid dialogue interaction tool");
        foreach(var invalid in new[]{new DialogueInteractionSettings("F",custom),new("W",custom),new("1",custom),new("R",custom),new("Enter",custom),new("E","")})
        {
            try{pristine.InsertDialogueInteraction(scene,shape,invalid);throw new Exception("Invalid interaction key or prompt accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(pristine.Document,original)||pristine.CanUndo)throw new Exception("Rejected interaction changed graph");
        }
        var stale=Draft(scene,source.Document);var staleShape=stale.DialogueText()!;
        stale.SetProperties(authoredMessage,"Новая авторская правка",null,0);var retained=stale.Document;
        try{stale.InsertDialogueInteraction(scene,staleShape,new("E",custom));throw new Exception("Stale interaction source accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Stale interaction changed graph");
        byte[] sourceBytes=source.Bytes.ToArray(),sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task<SceneGraphSource> Saved()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Interaction graph disappeared");
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Explicit dialogue graph missing");
            graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);Click(Action(graph,"GraphMoreTools"));
            async Task Configure(string keyValue,string text,bool apply,bool existing=false)
            {
                Click(Find<Button>(graph,"GraphDialogueInteractionButton"));
                await Until(()=>graph.OwnedWindows.OfType<DialogueInteractionWindow>().Any(w=>w.IsVisible),"Dialogue interaction modal missing");
                var modal=graph.OwnedWindows.OfType<DialogueInteractionWindow>().Single(w=>w.IsVisible);
                try
                {
                    var key=Find<ComboBox>(modal,"DialogueInteractionKey");var prompt=Find<TextBox>(modal,"DialogueInteractionPrompt");
                    var insert=Find<Button>(modal,"DialogueInteractionApply");var preview=Find<TextBlock>(modal,"DialogueInteractionPreview");
                    if(key.Items.Cast<object>().Any(o=>o.ToString() is "F" or "W" or "A" or "S" or "D" or "1" or "2" or "R"))
                        throw new Exception("Already authored or reserved input offered");
                    if(existing&&(key.SelectedItem?.ToString()!="E"||prompt.Text!=custom||insert.IsEnabled))
                        throw new Exception("Current interaction not shown as no-op");
                    if(!existing&&(key.SelectedItem?.ToString()!="E"||prompt.Text!=DialogueInteractionSettings.DefaultText("E")))
                        throw new Exception("Default free E or generated hint missing");
                    key.SelectedItem=key.Items.Cast<object>().Single(o=>o.ToString()==keyValue);
                    if(existing&&prompt.Text!=custom)throw new Exception("Key change silently replaced custom prompt");
                    prompt.Text="";await Until(()=>!insert.IsEnabled,"Empty interaction prompt accepted");
                    prompt.Text=text;await Until(()=>insert.IsEnabled,"Valid dialogue key/prompt refused");
                    if(preview.Text is not { } exact||!exact.Contains(keyValue)||!exact.Contains(text))throw new Exception("Interaction preview omitted exact key or prompt");
                    if(apply){modal.UpdateLayout();CaptureTestWindow(modal,"dialogue-interaction-authoring");}
                    Click(Find<Button>(modal,apply?"DialogueInteractionApply":"DialogueInteractionCancel"));
                    await Until(()=>!modal.IsVisible,"Interaction modal did not close");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Configure("E",custom,false);
            var cancelled=await Saved();if(Action(graph,"GraphUndo").IsEnabled||!sourceBytes.SequenceEqual(cancelled.Bytes))throw new Exception("Cancelled dialogue input changed graph");
            await Configure("E",custom,true);
            await Until(()=>Action(graph,"GraphUndo").IsEnabled,"Interaction did not create an undo");
            var unsaved=await Saved();if(!sourceBytes.SequenceEqual(unsaved.Bytes))throw new Exception("Dialogue interaction auto-saved");
            Click(Action(graph,"GraphUndo"));await Until(()=>!Action(graph,"GraphUndo").IsEnabled&&Action(graph,"GraphRedo").IsEnabled,"Interaction insertion not one undo");
            Click(Action(graph,"GraphRedo"));await Until(()=>Action(graph,"GraphUndo").IsEnabled&&!Action(graph,"GraphRedo").IsEnabled,"Interaction redo missing");
            await Configure("G",custom,true,true);
            // Rebinding uses the same five nodes; observe exact status rather than just modal visibility.
            await Until(()=>graph.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.Text==EditorLocalization.Format("DialogueInteractionApplied","G")),"Interaction rebind did not apply");
            async Task CheckCurrent(string expected)
            {
                Click(Find<Button>(graph,"GraphDialogueInteractionButton"));
                await Until(()=>graph.OwnedWindows.OfType<DialogueInteractionWindow>().Any(w=>w.IsVisible),"Rebind verification modal missing");
                var modal=graph.OwnedWindows.OfType<DialogueInteractionWindow>().Single(w=>w.IsVisible);
                try
                {
                    if(Find<ComboBox>(modal,"DialogueInteractionKey").SelectedItem?.ToString()!=expected||
                        Find<TextBox>(modal,"DialogueInteractionPrompt").Text!=custom||Find<Button>(modal,"DialogueInteractionApply").IsEnabled)
                        throw new Exception("Rebind undo/redo did not restore exact settings");
                    Click(Find<Button>(modal,"DialogueInteractionCancel"));await Until(()=>!modal.IsVisible,"Rebind verification modal did not close");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            Click(Action(graph,"GraphUndo"));await Until(()=>Action(graph,"GraphRedo").IsEnabled,"Rebind undo unavailable");await CheckCurrent("E");
            Click(Action(graph,"GraphRedo"));await Until(()=>!Action(graph,"GraphRedo").IsEnabled,"Rebind redo unavailable");await CheckCurrent("G");
            Click(Find<Button>(graph,"GraphDialogueTextButton"));
            await Until(()=>graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Any(w=>w.IsVisible),"Explicit dialogue text editor missing");
            var textEditor=graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Single(w=>w.IsVisible);
            try
            {
                if(Find<TextBox>(textEditor,"DialogueExistingNear").Text!=custom)throw new Exception("Explicit near prompt not in text editor");
                Find<TextBox>(textEditor,"DialogueExistingNear").Text=near;
                await Until(()=>Find<Button>(textEditor,"DialogueExistingApply").IsEnabled,"Near prompt edit invalid");
                Click(Find<Button>(textEditor,"DialogueExistingApply"));await Until(()=>!textEditor.IsVisible,"Near text modal did not close");
                await Until(()=>graph.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L("DialogueExistingApplied")),"Near text edit did not apply");
            }
            finally{if(textEditor.IsVisible)textEditor.Close();}
            Click(Action(graph,"SaveNow"));await Until(()=>!graph.IsVisible,"Interaction graph save did not close");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        project=await _projectService.OpenAsync(project.ProjectFilePath);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await Saved();var explicitDraft=Draft(scene,saved.Document);var gate=explicitDraft.DialogueText()??throw new Exception("Saved explicit dialogue unrecognized");
        if(gate.Topology.Zone!=shape.Topology.Zone||gate.Topology.InteractionKey!="G"||gate.Initial.Near!=near||gate.Initial.Outside!=shape.Initial.Outside||
            !sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||saved.Document.Nodes.Length!=original.Nodes.Length+5)
            throw new Exception("Rebound dialogue or authored scene isolation incorrect");
        foreach(var old in original.Nodes)
            if(System.Text.Json.JsonSerializer.Serialize(saved.Document.Nodes.Single(n=>n.Id==old.Id))!=System.Text.Json.JsonSerializer.Serialize(old))
                throw new Exception("Explicit dialogue mutated original authored node");
        var beforeNoOp=explicitDraft.Document;if(explicitDraft.InsertDialogueInteraction(scene,gate,new("G",near)) is not null||!ReferenceEquals(beforeNoOp,explicitDraft.Document)||explicitDraft.CanUndo)
            throw new Exception("Unchanged interaction created history");

        Guid left=gate.Topology.LeftButton,right=gate.Topology.RightButton,next=gate.Topology.NextButton,restart=gate.Topology.ResetButton;
        Guid caption=SceneGraphDraft.ReadId(saved.Document.Nodes.Single(n=>n.Id==gate.Welcome),"element_id")!.Value;
        string outside=gate.Initial.Outside!;
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Explicit dialogue F5 world missing");var view=_runtimePreview??throw new Exception("Explicit dialogue F5 window missing");
            world.SetPreviewFocus(true);
            Button B(Guid id)=>view.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            int State()=>world.InspectLogic()!.Variables.Single(v=>v.Id==gate.Topology.State).Value;
            void Render()=>view.Render(world.CaptureSnapshot());
            void Step(){world.Step();Render();}
            void Key(string key){world.SetGraphKey(key,true);Step();world.SetGraphKey(key,false);Step();}
            void Press(Guid id){Click(B(id));Step();}
            void Move(int direction,int ticks){world.SetMovementKey(direction,true);for(int i=0;i<ticks;i++)world.Step();world.SetMovementKey(direction,false);Render();}
            void At(string text,int state){if(world.Hud.Texts.Single(t=>t.Id==caption).Text!=text||State()!=state)throw new Exception("Explicit F5 dialogue state/caption mismatch: "+state);}
            void Closed(string text,int state)
            {
                At(text,state);if(new[]{left,right,next,restart}.Any(id=>B(id).IsEnabled))throw new Exception("Closed dialogue HUD control enabled");
                foreach(string key in new[]{"1","2","Enter","R","E"})Key(key);foreach(Guid id in new[]{left,right,next,restart})Press(id);At(text,state);
            }
            Step();Closed(outside,-1);world.SetGraphKey("G",true);Step();At(outside,-1);
            Move(3,110);Closed(near,-2);world.SetGraphKey("G",false);Step();Key("G");At(initial.Welcome,0);
            Press(left);At(initial.LeftLine,1);Key("G");At(initial.LeftLine,1);Key("Enter");At(initial.LeftEnding,3);
            Press(restart);At(initial.Welcome,0);Press(right);At(initial.RightLine,2);
            Move(3,60);Closed(outside,-1);Key("G");At(outside,-1);Move(1,60);Closed(near,-2);
            Key("G");At(initial.Welcome,0);Press(right);Press(next);At(initial.RightEnding,4);
            view.UpdateLayout();CaptureTestWindow(view,"dialogue-interaction-f5-ending");
            Move(1,110);Closed(outside,-1);
        }
        finally{StopRuntime();}

        string runtime=Path.Combine(root.FullName,"ExplicitDialogueRuntime"),parent=Path.Combine(root.FullName,"ExplicitDialogueExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),saves=Path.Combine(root.FullName,"ExplicitDialogueSaves");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=740;game.Height=540;game.Show();
            Button B(Guid id)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsVisible&&x.Text==text);
            Task Text(string text)=>Until(()=>Displays(text),"Standalone explicit dialogue missing: "+text);
            void Down(PhysicalKey key)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=key});
            void Up(PhysicalKey key)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=key});
            async Task Tap(PhysicalKey key){Down(key);await Task.Delay(45);Up(key);await Task.Delay(45);}
            async Task Walk(PhysicalKey key,string target){Down(key);await Text(target);Up(key);await Task.Delay(80);}
            async Task Closed(string text)
            {
                await Text(text);if(new[]{left,right,next,restart}.Any(id=>B(id).IsEnabled))throw new Exception("Standalone closed buttons enabled");
                foreach(Guid id in new[]{left,right,next,restart})Click(B(id));
                foreach(var key in new[]{PhysicalKey.Digit1,PhysicalKey.Digit2,PhysicalKey.Enter,PhysicalKey.R,PhysicalKey.E})await Tap(key);
                await Text(text);
            }
            await Closed(outside);await Tap(PhysicalKey.G);await Text(outside);await Walk(PhysicalKey.D,near);await Closed(near);
            game.UpdateLayout();CaptureTestWindow(game,"dialogue-interaction-standalone-near");
            await Tap(PhysicalKey.G);await Text(initial.Welcome);Click(B(left));await Text(initial.LeftLine);await Tap(PhysicalKey.G);await Text(initial.LeftLine);
            Click(B(next));await Text(initial.LeftEnding);await Walk(PhysicalKey.A,outside);await Closed(outside);
            await Walk(PhysicalKey.D,near);await Closed(near);await Tap(PhysicalKey.G);await Text(initial.Welcome);
            Click(B(right));await Text(initial.RightLine);Click(B(next));await Text(initial.RightEnding);
            await Walk(PhysicalKey.A,outside);await Closed(outside);
        }
        finally{game.Close();}
        var reopened=RuntimePreviewWindow.OpenGame(data,saves);
        try{reopened.Show();await Until(()=>reopened.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==outside),"Explicit dialogue did not restart outside");}
        finally{reopened.Close();}
        var after=await Saved();if(!saved.Bytes.SequenceEqual(after.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            originals.Any(x=>!x.Value.SequenceEqual(File.ReadAllBytes(x.Key))))throw new Exception("Explicit dialogue runtime/export mutated authored sources");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Диалог клавишей копия");
        var copied=await ProjectService.ReadSceneGraphSourceAsync(project,copy)??throw new Exception("Copied explicit graph missing");
        var copiedShape=Draft(copy,copied.Document).DialogueText()??throw new Exception("Copied explicit dialogue unrecognized");
        if(copiedShape.Topology.Zone==gate.Topology.Zone||copiedShape.Topology.InteractionKey!="G"||copiedShape.Initial!=gate.Initial)
            throw new Exception("Copied dialogue lost remapped zone, key or prompts");
    }
}
