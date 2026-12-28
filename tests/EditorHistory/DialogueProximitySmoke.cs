using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Opt-in proximity in a new starter and an existing authored graph; real F5, copied graph and standalone UI.</summary>
    private async Task VerifyDialogueProximityAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(p=>p,File.ReadAllBytes);
        var initial=new DialogueLabCopy("Проводник","Куда идём?","Лес","Порт","Тропа в лесу","Огни порта","Лес найден!","Порт найден!");
        const string outside="Подойдите к зоне разговора.";
        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<320&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        Button Action(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        SceneGraphDraft Draft(ForgeSceneManifest scene,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            sceneButtons:ProjectService.GraphButtons(scene),hudElements:ProjectService.GraphHudElements(scene),hudTexts:ProjectService.GraphHudTexts(scene),
            dynamicBodies:ProjectService.GraphDynamicBodies(scene),solidBodies:ProjectService.GraphSolidBodies(scene));
        // Default stays global; cancellation never returns a creation draft. The opt-in is accessible in the real copy modal.
        async Task<DialogueLabCopy?> Choose(bool apply)
        {
            var dialog=new DialogueLabCopyWindow(initial);var task=dialog.ShowDialog<DialogueLabCopy?>(this);
            try
            {
                await Until(()=>dialog.IsVisible,"Dialogue starter options did not open");
                var check=Find<CheckBox>(dialog,"DialogueCopyProximity");if(check.IsChecked==true)throw new Exception("Dialogue proximity enabled by default");
                check.IsChecked=true;
                if(apply)CaptureTestWindow(dialog,"dialogue-proximity-starter");
                Click(Find<Button>(dialog,apply?"DialogueCopyCreate":"DialogueCopyCancel"));return await task;
            }
            finally{if(dialog.IsVisible)dialog.Close();await task;}
        }
        if(await Choose(false) is not null)throw new Exception("Cancelled proximity starter returned options");
        var chosen=await Choose(true)??throw new Exception("Proximity starter options missing");
        if(chosen!=(initial with{Proximity=true}))throw new Exception("Proximity starter lost authored fields");
        var readyProject=await _projectService.CreateFromTemplateAsync(root.FullName,"Диалог рядом с NPC",template,dialogueLab:true,dialogueCopy:chosen);
        var readyScene=await _projectService.LoadMainSceneAsync(readyProject);
        var readySource=await ProjectService.ReadSceneGraphSourceAsync(readyProject,readyScene)??throw new Exception("Proximity starter graph missing");
        var readyShape=Draft(readyScene,readySource.Document).DialogueText()??throw new Exception("Proximity starter not compatible with text editor");
        if(readyShape.Topology.Zone is not Guid readyZone||ScenePlayer.Read(readyScene).Id is not Guid readyPlayer||
            readyShape.Initial.Welcome!=initial.Welcome||readyShape.Initial.Outside!=DialogueProximitySettings.DefaultText||
            readyScene.Entities.Count(e=>SceneBox2D.Read(e) is {IsTrigger:true})!=1)
            throw new Exception("Proximity starter missing actual zone/player or text");
        using(var world=EngineRuntimeService.StartScene(Path.GetDirectoryName(readyProject.ProjectFilePath)!,readyScene.Entities,
            readyScene.Entities.Single(e=>e.Id==readyPlayer),ScenePlayer.Read(readyScene).Speed,SceneMovementKeys.Read(readyScene),
            graph:(await ProjectService.LoadSceneGraphAsync(readyProject,readyScene))!.Compiled,hud:SceneHud.Read(readyScene)))
        {
            if(world.InspectLogic()?.Variables.Single(v=>v.Id==readyShape.Topology.State).Value!=-1)throw new Exception("Proximity starter did not start outside");
            world.SetPaused(true);world.SetPreviewFocus(true);world.SetMovementKey(3,true);
            for(int i=0;i<110;i++)world.Step();world.SetMovementKey(3,false);
            if(world.InspectLogic()?.Variables.Single(v=>v.Id==readyShape.Topology.State).Value!=0||
                world.InspectLogic()?.EntityId!=readyZone)throw new Exception("Proximity starter movement never opened dialogue");
        }

        // Independently author the same option on an existing global dialogue. Several eligible/invalid zones are deliberately present.
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Existing dialogue zone",template,dialogueLab:true,dialogueCopy:initial);
        var scene=await _projectService.LoadMainSceneAsync(project);
        var global=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Global starter graph missing");
        if(Draft(scene,global.Document).DialogueText()?.Topology.Zone is not null||ScenePlayer.Read(scene).Id.HasValue)
            throw new Exception("Global default dialogue changed");
        if(DialogueProximitySettings.Zones(scene,global.Document).Length!=0)throw new Exception("Missing controlled actor accepted");
        ForgeSceneEntity Object(string name,double x,SceneBox2D shape,bool enabled=true)=>SceneBox2D.Write(
            ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(x,55,0,1,1)),shape);
        var player=ForgeSceneSprite2D.Write(Object("Игрок",-330,new(30,34)),"Assets/Sprites/robot-01.png");var zone=Object("Разговор",0,new(230,150,IsTrigger:true));
        var sameName=Object("Разговор",2000,new(140,90,IsTrigger:true));
        var blocked=Object("Маска",3000,new(80,80,CollidesWith:0,IsTrigger:true));
        var disabled=Object("Выключен",4000,new(80,80,IsTrigger:true),false);
        var action=Object("Лечение",5000,new(80,80,IsTrigger:true,TriggerAction:5));
        var used=Object("Авторская зона",6000,new(80,80,IsTrigger:true));
        scene=new ScenePlayer(player.Id,180).Write(scene with{Entities=[..scene.Entities,player,zone,sameName,blocked,disabled,action,used]});
        await _projectService.SaveSceneAsync(project,scene);
        var fixture=Draft(scene,global.Document);var oldEntry=fixture.AddNode(GraphNodeTypes.TriggerEnter,40,3000);
        fixture.SetProperties(oldEntry,"",used.Id,0);var oldEnd=fixture.AddNode(GraphNodeTypes.End,400,3000);fixture.Connect(oldEntry,"out",oldEnd);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,fixture.Document,global.Digest);
        var pristine=Draft(scene,source.Document);var original=pristine.Document;var shape=pristine.DialogueText()??throw new Exception("Independent author event hid global dialogue tool");
        if(!DialogueProximitySettings.Zones(scene,original).Select(e=>e.Id).ToHashSet().SetEquals([zone.Id,sameName.Id]))
            throw new Exception("Proximity eligible zone filters or duplicate names");
        foreach(var invalid in new[]{new DialogueProximitySettings(used.Id,outside),new(blocked.Id,outside),new(disabled.Id,outside),new(action.Id,outside),new(zone.Id,"")})
        {
            try{pristine.InsertDialogueProximity(scene,shape,invalid);throw new Exception("Invalid proximity accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(pristine.Document,original)||pristine.CanUndo)throw new Exception("Rejected proximity mutated graph");
        }
        // A valid independent function can bind a result to the state UUID without a variable_id node field.
        var writer=Draft(scene,source.Document);
        var functionEntry=writer.AddFunction("Independent result",40,3600,400);
        Guid function=writer.LocalFunctions().Single(f=>f.EntryNodeId==functionEntry).Id;
        Guid output=writer.AddFunctionParameter(function,true,"Result",0);
        Guid call=writer.AddNode(GraphNodeTypes.CallFunction,400,3900,function);
        writer.SetFunctionCall(call,function,new Dictionary<Guid,System.Text.Json.JsonElement>(),new Dictionary<Guid,Guid>{{output,shape.Topology.State}});
        Guid keyEntry=writer.AddNode(GraphNodeTypes.KeyDown,40,3900);writer.SetProperties(keyEntry,"T",null,0);
        Guid keyEnd=writer.AddNode(GraphNodeTypes.End,760,3900);writer.Connect(keyEntry,"out",call);writer.Connect(call,"out",keyEnd);
        _=writer.Compile();
        if(writer.DialogueText() is not null)throw new Exception("A function result can overwrite the proximity state");
        byte[] sourceBytes=source.Bytes.ToArray(),sceneBytes=File.ReadAllBytes(scene.SceneFilePath);
        async Task<SceneGraphSource> Saved()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Dialogue source disappeared");
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        try
        {
            await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Proximity graph window missing");
            graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
            Click(Action(graph,"GraphMoreTools"));
            async Task Configure(bool apply)
            {
                Click(Find<Button>(graph,"GraphDialogueProximityButton"));
                await Until(()=>graph.OwnedWindows.OfType<DialogueProximityWindow>().Any(w=>w.IsVisible),"Proximity selector missing");
                var modal=graph.OwnedWindows.OfType<DialogueProximityWindow>().Single(w=>w.IsVisible);
                try
                {
                    var choices=Find<ComboBox>(modal,"DialogueProximityZone");var prompt=Find<TextBox>(modal,"DialogueProximityPrompt");var add=Find<Button>(modal,"DialogueProximityApply");
                    if(choices.Items.Count!=2||choices.SelectedIndex!=-1||add.IsEnabled)throw new Exception("Proximity exact zone selection not explicit");
                    choices.SelectedItem=choices.Items.Cast<object>().Single(o=>o.ToString()!.Contains(zone.Id.ToString("D")));
                    prompt.Text="";await Until(()=>!add.IsEnabled,"Empty outside caption accepted");
                    prompt.Text=outside;await Until(()=>add.IsEnabled,"Valid proximity draft refused");
                    if(Find<TextBlock>(modal,"DialogueProximityPreview").Text is not { } preview||!preview.Contains(zone.Id.ToString("D"))||!preview.Contains(outside))
                        throw new Exception("Proximity preview did not name exact zone and caption");
                    if(apply){modal.UpdateLayout();CaptureTestWindow(modal,"dialogue-proximity-authoring");}
                    Click(Find<Button>(modal,apply?"DialogueProximityApply":"DialogueProximityCancel"));
                    await Until(()=>!modal.IsVisible,"Proximity modal did not close");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Configure(false);
            var cancelled=await Saved();
            if(Action(graph,"GraphUndo").IsEnabled||!sourceBytes.SequenceEqual(cancelled.Bytes))throw new Exception("Cancel changed graph");
            await Configure(true);
            await Until(()=>Action(graph,"GraphUndo").IsEnabled&&!Find<Button>(graph,"GraphDialogueProximityButton").IsVisible,"Proximity graph draft unavailable or duplicate conversion enabled");
            var afterApply=await Saved();
            if(!sourceBytes.SequenceEqual(afterApply.Bytes))throw new Exception("Proximity Apply auto-saved graph");
            Click(Action(graph,"GraphUndo"));await Until(()=>!Action(graph,"GraphUndo").IsEnabled&&Find<Button>(graph,"GraphDialogueProximityButton").IsVisible,"Proximity not one undo");
            Click(Action(graph,"GraphRedo"));await Until(()=>Action(graph,"GraphUndo").IsEnabled&&!Find<Button>(graph,"GraphDialogueProximityButton").IsVisible,"Proximity cannot redo");
            // New gated topology still uses the normal synchronized dialogue text editor, including the authored outside prompt.
            Click(Find<Button>(graph,"GraphDialogueTextButton"));
            await Until(()=>graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Any(w=>w.IsVisible),"Gated dialogue text editor unavailable");
            var editor=graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Single(w=>w.IsVisible);
            try
            {
                if(Find<TextBox>(editor,"DialogueExistingOutside").Text!=outside||Find<TextBox>(editor,"DialogueExistingWelcome").Text!=initial.Welcome)
                    throw new Exception("Gated dialogue current text not recognized");
                Find<TextBox>(editor,"DialogueExistingRightEnding").Text="Новый порт найден!";
                await Until(()=>Find<Button>(editor,"DialogueExistingApply").IsEnabled,"Editing gated dialogue text unavailable");
                Click(Find<Button>(editor,"DialogueExistingApply"));await Until(()=>!editor.IsVisible,"Gated text editor did not close");
                // Closing the modal precedes the asynchronous graph continuation: require the actual apply status.
                await Until(()=>graph.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.Text==L("DialogueExistingApplied")),"Gated text change did not apply");
            }
            finally{if(editor.IsVisible)editor.Close();}
            Click(Action(graph,"SaveNow"));await Until(()=>!graph.IsVisible,"Proximity graph save did not close");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        project=await _projectService.OpenAsync(project.ProjectFilePath);scene=await _projectService.LoadMainSceneAsync(project);
        var saved=await Saved();var gated=Draft(scene,saved.Document);var gate=gated.DialogueText()??throw new Exception("Reopened proximity topology not recognized");
        var edited=initial with{RightEnding="Новый порт найден!"};
        if(gate.Topology.Zone!=zone.Id||gate.Initial.Outside!=outside||gate.Initial.RightEnding!=edited.RightEnding||
            gate.Initial.Welcome!=initial.Welcome||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))
            throw new Exception("Saved/reopened proximity or synchronized text edit incorrect");
        // Original nodes/variables/events retain exact IDs/properties; only intended entry/reset wires change and one text node is edited.
        foreach(var old in original.Nodes.Where(n=>n.Id!=shape.Right.Ending))
        {
            var retained=saved.Document.Nodes.Single(n=>n.Id==old.Id);
            if(System.Text.Json.JsonSerializer.Serialize(retained)!=System.Text.Json.JsonSerializer.Serialize(old))
                throw new Exception("Proximity changed an original authored node");
        }
        if(!original.Variables.Select(v=>v.Id).SequenceEqual(saved.Document.Variables.Select(v=>v.Id))||
            !original.Events.All(e=>System.Text.Json.JsonSerializer.Serialize(saved.Document.Events.Single(ev=>ev.Id==e.Id))==System.Text.Json.JsonSerializer.Serialize(e))||
            !saved.Document.Connections.Any(e=>e.FromNodeId==oldEntry&&e.ToNodeId==oldEnd))
            throw new Exception("Proximity changed unrelated variable/event/handler");
        try{gated.InsertDialogueProximity(scene,gate,new(sameName.Id,outside));throw new Exception("Repeated proximity conversion accepted");}catch(InvalidOperationException){}

        Guid left=gate.Topology.LeftButton,right=gate.Topology.RightButton,next=gate.Topology.NextButton,restart=gate.Topology.ResetButton;
        Guid caption=SceneGraphDraft.ReadId(saved.Document.Nodes.Single(n=>n.Id==gate.Welcome),"element_id")!.Value;
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Proximity F5 missing");var view=_runtimePreview??throw new Exception("Proximity F5 window missing");
            world.SetPreviewFocus(true);
            Button B(Guid id)=>view.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            int State()=>world.InspectLogic()!.Variables.Single(v=>v.Id==gate.Topology.State).Value;
            void Render()=>view.Render(world.CaptureSnapshot());
            void Step(){world.Step();Render();}
            void Key(string key){world.SetGraphKey(key,true);Step();world.SetGraphKey(key,false);Step();}
            void Press(Guid id){Click(B(id));Step();}
            void Move(int direction,int ticks){world.SetMovementKey(direction,true);for(int i=0;i<ticks;i++)world.Step();world.SetMovementKey(direction,false);Render();}
            void At(string text,int state){if(world.Hud.Texts.Single(t=>t.Id==caption).Text!=text||State()!=state)throw new Exception("Proximity F5 state/caption mismatch: "+state);}
            void Outside(){At(outside,-1);if(new[]{left,right,next,restart}.Any(id=>B(id).IsEnabled))throw new Exception("Outside dialogue HUD button enabled");foreach(string key in new[]{"1","2","Enter","R"})Key(key);foreach(Guid id in new[]{left,right,next,restart})Press(id);At(outside,-1);}
            Step();Outside();Move(3,110);At(initial.Welcome,0);
            Press(left);At(initial.LeftLine,1);Key("Enter");At(initial.LeftEnding,3);
            Press(restart);At(initial.Welcome,0);Key("2");At(initial.RightLine,2);
            Move(3,60);Outside();Move(1,60);At(initial.Welcome,0);Press(right);At(initial.RightLine,2);Press(next);At(edited.RightEnding,4);
            view.UpdateLayout();CaptureTestWindow(view,"dialogue-proximity-f5-ending");
            Move(1,110);Outside();
        }
        finally{StopRuntime();}

        string runtime=Path.Combine(root.FullName,"ProximityRuntime"),parent=Path.Combine(root.FullName,"ProximityExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        string data=Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),saves=Path.Combine(root.FullName,"ProximityGameSaves");
        var game=RuntimePreviewWindow.OpenGame(data,saves);
        try
        {
            game.Width=740;game.Height=540;game.Show();
            Button B(Guid id)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            bool Displays(string text)=>game.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsVisible&&x.Text==text);
            Task Text(string text)=>Until(()=>Displays(text),"Standalone proximity text missing: "+text);
            void Down(PhysicalKey key)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyDownEvent,PhysicalKey=key});
            void Up(PhysicalKey key)=>game.RaiseEvent(new KeyEventArgs{RoutedEvent=KeyUpEvent,PhysicalKey=key});
            async Task Walk(PhysicalKey key,string target){Down(key);await Text(target);Up(key);await Task.Delay(80);}
            async Task Outside()
            {
                await Text(outside);if(new[]{left,right,next,restart}.Any(id=>B(id).IsEnabled))throw new Exception("Standalone outside controls enabled");
                foreach(Guid id in new[]{left,right,next,restart})Click(B(id));
                foreach(var key in new[]{PhysicalKey.Digit1,PhysicalKey.Digit2,PhysicalKey.Enter,PhysicalKey.R})
                {Down(key);await Task.Delay(35);Up(key);await Task.Delay(35);}
                await Task.Delay(80);
                if(!Displays(outside))throw new Exception("Standalone clicked outside dialogue");
            }
            await Outside();await Walk(PhysicalKey.D,initial.Welcome);Click(B(left));await Text(initial.LeftLine);Click(B(next));await Text(initial.LeftEnding);
            await Walk(PhysicalKey.A,outside);await Outside();await Walk(PhysicalKey.D,initial.Welcome);
            Click(B(right));await Text(initial.RightLine);Click(B(restart));await Text(initial.Welcome);Click(B(right));await Text(initial.RightLine);Click(B(next));await Text(edited.RightEnding);
            game.UpdateLayout();CaptureTestWindow(game,"dialogue-proximity-standalone-ending");
            await Walk(PhysicalKey.A,outside);await Outside();
        }
        finally{game.Close();}
        // Reopening exported Data starts a fresh conversation, not a persisted branch-local state.
        var reopened=RuntimePreviewWindow.OpenGame(data,saves);
        try{reopened.Show();await Until(()=>reopened.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==outside),"Standalone reopen restored a cancelled branch");}
        finally{reopened.Close();}
        var after=await Saved();if(!saved.Bytes.SequenceEqual(after.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            originals.Any(x=>!x.Value.SequenceEqual(File.ReadAllBytes(x.Key))))throw new Exception("Proximity runtime/export mutated authored sources");
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Диалог рядом копия");
        var copied=await ProjectService.ReadSceneGraphSourceAsync(project,copy)??throw new Exception("Copied proximity graph missing");
        var copiedShape=Draft(copy,copied.Document).DialogueText()??throw new Exception("Copied proximity text editor missing");
        if(copiedShape.Topology.Zone==zone.Id||copiedShape.Topology.Zone is not Guid copiedZone||
            copy.Entities.Single(e=>e.Id==copiedZone).Name!=zone.Name||copiedShape.Initial!=gate.Initial)
            throw new Exception("Proximity duplicate lost UUID mapping or captions");
    }
}
