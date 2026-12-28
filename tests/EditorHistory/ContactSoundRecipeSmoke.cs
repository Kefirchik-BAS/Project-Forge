using System.Buffers.Binary;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author explicit contact sound through the real template modal; verify exact source, solver edges and silent voice.</summary>
    private async Task VerifyContactSoundRecipeAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        var project=await _projectService.CreateAsync(root.FullName,"Звук контакта");
        const string clip="Assets/Audio/floor.wav",actorClip="Assets/Audio/rider.wav";
        var wood=new ForgeMaterial{Id=Guid.NewGuid(),Name="Дерево",Sound=new(clip,65)};
        var stone=new ForgeMaterial{Id=Guid.NewGuid(),Name="Камень",Sound=new(actorClip,35)};
        project=project with{Materials=[wood,stone]};await _projectService.SaveAsync(project);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        var folder=ProjectAudioAssets.AudioDirectory(directory,true)!;
        // A 4,800-frame zero-PCM test fixture; no audible output or external content.
        byte[] wave=new byte[44+9600];
        "RIFF"u8.CopyTo(wave);BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(4),(uint)wave.Length-8);
        "WAVEfmt "u8.CopyTo(wave.AsSpan(8));BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(16),16);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(20),1);BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(22),1);
        BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(24),48000);BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(28),96000);
        BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(32),2);BinaryPrimitives.WriteUInt16LittleEndian(wave.AsSpan(34),16);
        "data"u8.CopyTo(wave.AsSpan(36));BinaryPrimitives.WriteUInt32LittleEndian(wave.AsSpan(40),9600);
        File.WriteAllBytes(Path.Combine(folder,"floor.wav"),wave);File.WriteAllBytes(Path.Combine(folder,"rider.wav"),wave);
        ForgeSceneEntity Object(string name,double x,double y,SceneBox2D shape,ForgeMaterial? material=null,bool enabled=true)
        {
            var entity=SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name,Enabled=enabled},new ForgeTransform2D(x,y,0,1,1)),shape);
            return material is null?entity:SceneMaterials.Assign(entity,material);
        }
        var actor=Object("Тело",0,0,new(20,20,Dynamic:true,FixedRotation:true,Platformer:true,JumpSpeed:7.5),stone);
        var floor=Object("Пол",0,100,new(300,20,Layer:2),wood);
        var sameName=Object("Пол",2000,100,new(100,20),wood);
        var otherDynamic=Object("Тело",4000,0,new(20,20,Dynamic:true,Gravity:0),wood);
        var plain=Object("Без материала",5000,100,new(80,20));
        var plainDynamic=Object("Без материала",6000,0,new(20,20,Dynamic:true,Gravity:0));
        var sensor=Object("Датчик",0,80,new(100,4,IsTrigger:true),wood);
        var blocked=Object("Запрещённая маска",0,300,new(80,20,CollidesWith:0),wood);
        var disabled=Object("Выключен",0,400,new(80,20),wood,false);
        var scene=new ScenePlayer(actor.Id,100).Write((await _projectService.LoadMainSceneAsync(project)) with
            {Entities=[actor,floor,sameName,otherDynamic,plain,plainDynamic,sensor,blocked,disabled]});
        await _projectService.SaveSceneAsync(project,scene);
        SceneGraphDraft Draft(GraphDocument document)=>new(document,ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            dynamicBodies:ProjectService.GraphDynamicBodies(scene),solidBodies:ProjectService.GraphSolidBodies(scene));
        var fixture=SceneGraphDraft.Create("Контактный звук",ProjectService.GraphTriggers(scene),sceneEntities:ProjectService.GraphEntities(scene),
            dynamicBodies:ProjectService.GraphDynamicBodies(scene),solidBodies:ProjectService.GraphSolidBodies(scene));
        // Preserve an independently authored contact-enter flow; reversing its UUID pair must not create another handler.
        var existing=fixture.AddNode(GraphNodeTypes.ContactEnter,40,400);
        fixture.SetProperties(existing,"",actor.Id,0,otherEntity:otherDynamic.Id);
        var message=fixture.AddNode(GraphNodeTypes.Message,400,400);fixture.SetProperties(message,"Существующий обработчик",null,0);
        var end=fixture.AddNode(GraphNodeTypes.End,760,400);fixture.Connect(existing,"out",message);fixture.Connect(message,"out",end);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,fixture.Document,null);
        byte[] graphBefore=source.Bytes.ToArray(),sceneBefore=File.ReadAllBytes(scene.SceneFilePath),projectBefore=File.ReadAllBytes(project.ProjectFilePath);
        var settings=new ContactSoundRecipeSettings(actor.Id,floor.Id,floor.Id);
        var pristine=Draft(source.Document);var original=pristine.Document;
        foreach(var invalid in new[]{settings with{OtherBody=actor.Id},settings with{OtherBody=sensor.Id,SoundTarget=sensor.Id},
            settings with{OtherBody=blocked.Id,SoundTarget=blocked.Id},settings with{OtherBody=disabled.Id,SoundTarget=actor.Id},
            settings with{SoundTarget=sameName.Id},settings with{DynamicBody=floor.Id,OtherBody=actor.Id},
            settings with{OtherBody=otherDynamic.Id,SoundTarget=otherDynamic.Id},new ContactSoundRecipeSettings(otherDynamic.Id,actor.Id,actor.Id),
            new ContactSoundRecipeSettings(plainDynamic.Id,plain.Id,plain.Id)})
        {
            try{pristine.InsertContactSoundRecipe(scene,project.Materials,invalid);throw new Exception("Invalid contact-sound accepted");}catch(InvalidOperationException){}
            if(!ReferenceEquals(pristine.Document,original)||pristine.CanUndo)throw new Exception("Rejected contact sound changed the draft");
        }
        var noMaterial=Draft(source.Document);
        try{noMaterial.InsertContactSoundRecipe(scene,[],settings);throw new Exception("Unconfigured material accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(noMaterial.Document,source.Document))throw new Exception("Missing material mutated graph");
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        Button Action(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        async Task<SceneGraphSource> Saved()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Contact source disappeared");
        try
        {
            await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Contact graph window missing");
            graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
            Click(Action(graph,"GraphMoreTools"));
            async Task Configure(bool apply)
            {
                Click(Action(graph,"GraphRecipes"));
                await Until(()=>graph.OwnedWindows.Any(w=>w.IsVisible&&w.Title==L("GraphRecipes")),"Contact template modal missing");
                var modal=graph.OwnedWindows.Single(w=>w.IsVisible&&w.Title==L("GraphRecipes"));
                try
                {
                    var picker=Find<ComboBox>(modal,"GraphRecipeChoice");
                    picker.SelectedItem=picker.Items.Cast<object>().Single(o=>o.ToString()==L("GraphRecipeContactSound"));
                    var first=Find<ComboBox>(modal,"GraphContactSoundFirst");var second=Find<ComboBox>(modal,"GraphContactSoundSecond");
                    var target=Find<ComboBox>(modal,"GraphContactSoundTarget");var insert=Find<Button>(modal,"GraphRecipeInsert");
                    var preview=Find<TextBlock>(modal,"GraphContactSoundPreview");var error=Find<TextBlock>(modal,"GraphRecipeError");
                    void Pick(ComboBox box,Guid id)=>box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(id.ToString("D")));
                    if(first.Items.Count!=3||insert.IsEnabled)throw new Exception("Wrong dynamic contact selectors");
                    Pick(first,actor.Id);await Until(()=>second.Items.Count==5,"Compatible solid list not populated");
                    var secondIds=second.Items.Cast<ContactSoundRecipeSettings.Body>().Select(b=>b.Id).ToHashSet();
                    if(!secondIds.SetEquals([floor.Id,sameName.Id,otherDynamic.Id,plain.Id,plainDynamic.Id]))throw new Exception("Contact pair includes disabled, sensor, self, masked or omits valid duplicate name");
                    Pick(second,otherDynamic.Id);Pick(target,otherDynamic.Id);
                    await Until(()=>!insert.IsEnabled&&error.Text==L("GraphContactSoundUsed"),"Existing contact handler could be overwritten");
                    Pick(second,floor.Id);await Until(()=>target.Items.Count==2&&target.SelectedIndex==-1,"Material endpoint selection not explicit");
                    Pick(target,floor.Id);await Until(()=>insert.IsEnabled,"Valid contact sound unavailable");
                    if(preview.Text is not { } text||!text.Contains(actor.Id.ToString("D"))||!text.Contains(floor.Id.ToString("D"))||
                        !text.Contains(clip)||!text.Contains(wood.Name)||!text.Contains("65%")||text.Contains(actorClip))
                        throw new Exception("Contact sound preview not exact");
                    modal.Width=560;modal.Height=620;modal.UpdateLayout();await Task.Delay(60);
                    if(apply)CaptureTestWindow(modal,"contact-material-sound-recipe");
                    Click(Find<Button>(modal,apply?"GraphRecipeInsert":"GraphRecipeCancel"));
                    await Until(()=>!modal.IsVisible,"Contact recipe modal did not close");
                }
                finally{if(modal.IsVisible)modal.Close();}
            }
            await Configure(false);
            if(Action(graph,"GraphUndo").IsEnabled)throw new Exception("Cancelled contact recipe changed graph history");
            var cancelled=await Saved();if(!graphBefore.SequenceEqual(cancelled.Bytes))throw new Exception("Cancelled contact recipe saved source");
            await Configure(true);
            await Until(()=>Action(graph,"GraphUndo").IsEnabled,"Contact recipe did not create an undo");
            var afterApply=await Saved();if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Contact recipe auto-saved source");
            Click(Action(graph,"GraphUndo"));await Until(()=>!Action(graph,"GraphUndo").IsEnabled&&Action(graph,"GraphRedo").IsEnabled,"Contact recipe not one undo");
            Click(Action(graph,"GraphRedo"));await Until(()=>Action(graph,"GraphUndo").IsEnabled&&!Action(graph,"GraphRedo").IsEnabled,"Contact recipe redo missing");
            Click(Action(graph,"SaveNow"));await Until(()=>!graph.IsVisible,"Contact graph save did not close");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var current=await ProjectService.LoadSceneGraphAsync(project,scene)??throw new Exception("Saved contact graph not executable");
        var added=current.Document.Nodes.Where(n=>source.Document.Nodes.All(old=>old.Id!=n.Id)).ToArray();
        if(added.Length!=3||current.Document.Connections.Length!=source.Document.Connections.Length+2||
            added.Count(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter)!=1||added.Count(n=>n.NodeTypeId==GraphNodeTypes.PlayMaterialAudio)!=1)
            throw new Exception("Contact recipe did not append exactly three nodes and two links");
        var entry=added.Single(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter);var voice=added.Single(n=>n.NodeTypeId==GraphNodeTypes.PlayMaterialAudio);
        var ids=added.Select(n=>n.Id).ToHashSet();
        var reversed=current.Document with{Nodes=current.Document.Nodes.Where(n=>!ids.Contains(n.Id)).ToArray(),
            Connections=current.Document.Connections.Where(e=>!ids.Contains(e.FromNodeId)&&!ids.Contains(e.ToNodeId)).ToArray(),
            Events=current.Document.Events.Where(e=>!ids.Contains(e.EntryNodeId)).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed))||!sceneBefore.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            !projectBefore.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))
            throw new Exception("Contact recipe altered unrelated graph, scene or material library");
        if(SceneGraphDraft.ReadId(entry,"entity_id")!=actor.Id||SceneGraphDraft.ReadId(entry,"other_entity_id")!=floor.Id||
            SceneGraphDraft.ReadId(voice,"entity_id")!=floor.Id||!current.Compiled.MaterialAudioTargets.SequenceEqual([floor.Id]))
            throw new Exception("Contact recipe saved wrong endpoint identities");
        var graphInstance=current.Compiled.Instantiate();_=graphInstance.Start();
        var pair=GraphContactPair.Create(actor.Id,floor.Id);var command=graphInstance.ContactChanged(pair,true,100).Commands.Single();
        if(command.Kind!=GraphGameCommandKind.PlayMaterialAudio||command.EntityId!=floor.Id||command.AudioAsset is not null||command.LoopAudio||
            graphInstance.ContactChanged(pair,false,100).Commands.Length!=0||graphInstance.ContactChanged(GraphContactPair.Create(actor.Id,sameName.Id),true,100).Commands.Length!=0)
            throw new Exception("Contact recipe fired wrong sound, on exit or on unrelated endpoint");
        var voices=SceneMaterials.AudioVoices(scene.Entities,project.Materials,current.Compiled);
        if(voices.Count!=1||voices[floor.Id]!=new SceneMaterialVoice(clip,65))throw new Exception("Contact sound material resolution incorrect");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_AUDIO")=="1")
        {
            using var audio=SceneAudioPlayback.Open(directory,current.Compiled,silent:true,materialVoices:voices)??throw new Exception("Contact recipe silent backend unavailable");
            if(audio.Inspect(clip) is not {Playing:false}||audio.Inspect(actorClip) is not null)throw new Exception("Contact sound auto-played or loaded wrong voice");
            audio.Apply(command);audio.AdvanceSilent(1024);
            if(audio.Inspect(clip) is not {Playing:true,Frame:>0})throw new Exception("Contact voice did not advance");
            audio.AdvanceSilent(10240);
            if(audio.Inspect(clip) is not {Playing:false,Ended:true})throw new Exception("Contact voice was not a one-shot");
            audio.Apply(graphInstance.ContactChanged(pair,true,100).Commands.Single());
            if(audio.Inspect(clip) is not {Playing:true,Frame:0})throw new Exception("New contact did not restart sound");
        }
        // Copy both contact endpoint UUIDs, including material sound target. Shared material identity stays intact.
        var copy=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Контактная копия");
        var copied=await ProjectService.LoadSceneGraphAsync(project,copy)??throw new Exception("Contact sound copy graph missing");
        var copiedVoice=copied.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.PlayMaterialAudio);
        Guid copiedTarget=SceneGraphDraft.ReadId(copiedVoice,"entity_id")!.Value;
        var copiedEntry=copied.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.ContactEnter&&SceneGraphDraft.ReadId(n,"other_entity_id")==copiedTarget);
        Guid copiedFirst=SceneGraphDraft.ReadId(copiedEntry,"entity_id")!.Value;
        if(copiedTarget==floor.Id||copiedFirst==actor.Id||SceneMaterials.Read(copy.Entities.Single(e=>e.Id==copiedTarget))!=wood.Id||
            !copied.Compiled.ContactPairs.Contains(GraphContactPair.Create(copiedFirst,copiedTarget)))
            throw new Exception("Contact recipe scene copy lost exact UUID remapping");
        if(Environment.GetEnvironmentVariable("FORGE_TEST_BOX2D")!="1")return;
        // The configured recipe itself runs through actual native F5; revision counts prove no re-dispatch while resting.
        await ShowProjectAsync(project);
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Contact sound F5 world missing");
            world.SetPreviewFocus(true);
            long start=world.LogicRevision;
            // Initial render may have executed one tick; the player starts well above the floor.
            for(int i=0;i<180;i++)world.Step();
            if(world.LogicRevision!=start+1||world.InspectLogic() is not {EventType:"GraphContactEnter",Error:null} entered||
                entered.EntityId!=pair.First||entered.OtherEntityId!=pair.Second||!entered.Trace.Any(n=>n.Id==voice.Id))
                throw new Exception("Contact voice F5 enter/repeated resting event");
            for(int i=0;i<90;i++)world.Step();
            if(world.LogicRevision!=start+1)throw new Exception("Persistent contact replayed material sound");
            world.SetJumpKey(true);world.Step();world.SetJumpKey(false);
            for(int i=0;i<8;i++)world.Step();
            if(world.LogicRevision!=start+1)throw new Exception("Contact exit replayed material sound");
            for(int i=0;i<180;i++)world.Step();
            if(world.LogicRevision!=start+2||world.InspectLogic()?.EventType!="GraphContactEnter")throw new Exception("No new material sound on genuine re-entry");
        }
        finally{OnStopClick(this,new RoutedEventArgs());}
    }
}
