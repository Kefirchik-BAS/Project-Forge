using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Edit an existing custom two-branch dialogue through the real graph window and play its saved runtime copy.</summary>
    private async Task VerifyExistingDialogueTextAsync(DirectoryInfo root)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string template=Path.GetFullPath("samples/2D-Demo");
        var originals=Directory.EnumerateFiles(template,"*",SearchOption.AllDirectories).ToDictionary(path=>path,File.ReadAllBytes);
        var initial=new DialogueLabCopy("Мира", "Куда пойдём?\nВыбери дорогу.", "Лес", "Город", "Лесная тропа", "Улица города", "Лесной финал", "Городской финал");
        var project=await _projectService.CreateFromTemplateAsync(root.FullName,"Existing dialogue editor",template,dialogueLab:true,dialogueCopy:initial);
        var scene=await _projectService.LoadMainSceneAsync(project);var hud=SceneHud.Read(scene);
        var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Existing dialogue graph missing");
        SceneGraphDraft Draft(ForgeSceneManifest level,GraphDocument doc)=>new(doc,ProjectService.GraphTriggers(level),sceneEntities:ProjectService.GraphEntities(level),
            sceneButtons:ProjectService.GraphButtons(level),hudElements:ProjectService.GraphHudElements(level),hudTexts:ProjectService.GraphHudTexts(level));
        var fixture=Draft(scene,source.Document);var shape=fixture.DialogueText()??throw new Exception("Custom dialogue structure not recognized");
        var expectedInitial=new DialogueGraphText(initial.Welcome,initial.LeftChoice,initial.RightChoice,initial.LeftLine,initial.RightLine,initial.LeftEnding,initial.RightEnding);
        if(shape.Initial!=expectedInitial||fixture.ApplyDialogueText(shape,shape.Initial)||fixture.CanUndo)throw new Exception("Dialogue current text/no-op is incorrect");
        // A hand-edited alternate/selected caption of the unchanged choice must remain untouched.
        const string customRightSelected="Город выбран вручную",customRightOther="Город: другой маршрут";
        Guid rightId=SceneGraphDraft.ReadId(fixture.Document.Nodes.Single(n=>n.Id==shape.Right.Reset),"button_id")!.Value;
        fixture.SetProperties(shape.Right.Selected,customRightSelected,rightId,0);
        fixture.SetProperties(shape.Right.Other,customRightOther,rightId,0);
        if(fixture.NotesEditable)fixture.SetNodeNote(shape.Left.Line,"Авторская заметка не изменяется");
        var fixtureGraph=await ProjectService.SaveSceneGraphAsync(project,scene,fixture.Document,source.Digest);
        source=await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Dialogue custom fixture graph missing");
        var draft=Draft(scene,source.Document);shape=draft.DialogueText()??throw new Exception("Manually customized dialogue is not recognized");
        var edited=new DialogueGraphText("Новая глава.\nВыбери тропу.","Пещера","Город","Камни светятся в темноте.","В городе ждёт капитан.","Пещера исследована!","Капитан рассказал тайну.");
        var editedBoth=edited with{RightChoice="Озеро"};
        var changes=shape.Changes(edited);
        if(changes.Length!=8||changes.Any(c=>c.NodeId==shape.Right.Reset||c.NodeId==shape.Right.Selected||c.NodeId==shape.Right.Other)||
            shape.Changes(editedBoth).Length!=11||shape.Preview(shape.Right.Selected,edited)!=customRightSelected||shape.Preview(shape.Right.Other,edited)!=customRightOther)
            throw new Exception("Dialogue synchronized changes touched an unchanged custom choice");
        // A stale captured shape cannot overwrite intervening graph edits.
        var stale=Draft(scene,source.Document);var staleShape=stale.DialogueText()!;
        stale.SetProperties(staleShape.Welcome,"Свежая правка",SceneGraphDraft.ReadId(stale.Document.Nodes.Single(n=>n.Id==staleShape.Welcome),"element_id"),0);
        var retained=stale.Document;
        try{stale.ApplyDialogueText(staleShape,edited);throw new Exception("Stale dialogue shape accepted");}catch(InvalidOperationException){}
        if(!ReferenceEquals(retained,stale.Document))throw new Exception("Stale dialogue apply mutated the graph");
        // Altering a condition or inserting a competing writer makes this convenience editor unavailable, not destructive.
        var conflicting=Draft(scene,source.Document);var branch=conflicting.Document.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&SceneGraphDraft.ReadValue(n,"value")=="0");
        conflicting.SetProperties(branch.Id,"",SceneGraphDraft.ReadId(branch,"variable_id"),1);
        var brokenShape=conflicting.Document;
        if(conflicting.DialogueText() is not null||!ReferenceEquals(brokenShape,conflicting.Document))throw new Exception("Changed dialogue condition recognized or modified");
        var competing=Draft(scene,source.Document);var competingText=competing.AddNode(GraphNodeTypes.SetHudText,400,3200);
        Guid caption=SceneGraphDraft.ReadId(source.Document.Nodes.Single(n=>n.Id==shape.Welcome),"element_id")!.Value;
        competing.SetProperties(competingText,"Независимый автор",caption,0);
        if(competing.DialogueText() is not null)throw new Exception("Competing dialogue caption writer accepted");
        var externalEntry=Draft(scene,source.Document);var externalKey=externalEntry.AddNode(GraphNodeTypes.KeyDown,400,3200);
        externalEntry.SetProperties(externalKey,"F",null,0);
        externalEntry.Connect(externalKey,"out",shape.Left.Line);
        if(externalEntry.DialogueText() is not null)throw new Exception("Unrelated event jumping into the dialogue chain accepted");
        // The layout and graph text may be renamed/translated independently; identity and links determine the editor.
        var translated=Draft(scene,source.Document);EditorLocalization.Apply("en");
        try{if(translated.DialogueText()?.Initial!=expectedInitial)throw new Exception("Dialogue recognition depended on locale");}
        finally{EditorLocalization.Apply("ru");}
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);byte[] graphBefore=source.Bytes.ToArray();
        Guid leftId=SceneGraphDraft.ReadId(source.Document.Nodes.Single(n=>n.Id==shape.Left.Reset),"button_id")!.Value;
        Guid ButtonId(string key)=>hud.Buttons.Single(b=>b.Text==initial.Resolve(key)).Id;
        Guid nextId=ButtonId("DialogueLabNext"),resetId=ButtonId("DialogueLabRestart");
        await ShowProjectAsync(project);
        var opening=ShowSceneGraphAsync();GraphEditorWindow? graph=null;
        static T Find<T>(Window window,string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(c=>c.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<200&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        Button Action(Window window,string key)=>window.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==L(key));
        async Task<SceneGraphSource> SavedSource()=>await ProjectService.ReadSceneGraphSourceAsync(project,scene)??throw new Exception("Dialogue source disappeared");
        try
        {
            await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Existing graph editor not opened");
            graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
            var launch=Find<Button>(graph,"GraphDialogueTextButton");if(!launch.IsEffectivelyVisible)throw new Exception("Existing dialogue tool missing from graph toolbar");
            Click(Action(graph,"GraphMoreTools"));
            async Task<DialogueExistingTextWindow> Open()
            {
                Click(Find<Button>(graph,"GraphDialogueTextButton"));
                await Until(()=>graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Any(w=>w.IsVisible),"Existing dialogue text window did not open");
                return graph.OwnedWindows.OfType<DialogueExistingTextWindow>().Single(w=>w.IsVisible);
            }
            void Set(DialogueExistingTextWindow dialog,DialogueGraphText value)
            {
                Find<TextBox>(dialog,"DialogueExistingWelcome").Text=value.Welcome;
                Find<TextBox>(dialog,"DialogueExistingLeftChoice").Text=value.LeftChoice;Find<TextBox>(dialog,"DialogueExistingRightChoice").Text=value.RightChoice;
                Find<TextBox>(dialog,"DialogueExistingLeftLine").Text=value.LeftLine;Find<TextBox>(dialog,"DialogueExistingRightLine").Text=value.RightLine;
                Find<TextBox>(dialog,"DialogueExistingLeftEnding").Text=value.LeftEnding;Find<TextBox>(dialog,"DialogueExistingRightEnding").Text=value.RightEnding;
            }
            var modal=await Open();
            try
            {
                var apply=Find<Button>(modal,"DialogueExistingApply");var preview=Find<TextBlock>(modal,"DialogueExistingPreview");
                if(apply.IsEnabled||!preview.Text!.Contains(customRightSelected)||!preview.Text.Contains(initial.Welcome))throw new Exception("Existing dialogue initial preview missing custom text");
                Set(modal,editedBoth with{RightChoice=edited.LeftChoice.ToUpperInvariant()});
                await Until(()=>!apply.IsEnabled,"Duplicate choice accepted in existing dialogue editor");
                Set(modal,editedBoth);await Until(()=>apply.IsEnabled,"Valid two-choice dialogue draft rejected");
                if(!preview.Text!.Contains("✓ "+editedBoth.RightChoice)||!Find<TextBlock>(modal,"DialogueExistingChanges").Text!.Contains(customRightSelected))throw new Exception("Dialogue preview omitted synchronized old/new choice labels");
                Click(Find<Button>(modal,"DialogueExistingCancel"));await Until(()=>!modal.IsVisible,"Dialogue cancel did not close");
            }
            finally{if(modal.IsVisible)modal.Close();}
            var afterCancel=await SavedSource();
            if(Action(graph,"GraphUndo").IsEnabled||!graphBefore.SequenceEqual(afterCancel.Bytes))throw new Exception("Dialogue cancel changed graph or disk");
            modal=await Open();
            try
            {
                Set(modal,edited);var apply=Find<Button>(modal,"DialogueExistingApply");await Until(()=>apply.IsEnabled,"Existing dialogue valid text not accepted");
                string preview=Find<TextBlock>(modal,"DialogueExistingPreview").Text??"";
                if(!preview.Contains(edited.Welcome)||!preview.Contains("✓ "+edited.LeftChoice)||!preview.Contains(customRightSelected)||!preview.Contains(customRightOther)||!preview.Contains(edited.RightEnding))
                    throw new Exception("Existing dialogue preview did not preserve unchanged custom variants");
                modal.Width=900;modal.Height=690;modal.UpdateLayout();await Task.Delay(80);CaptureTestWindow(modal,"dialogue-existing-text-preview");
                Click(apply);await Until(()=>!modal.IsVisible,"Dialogue apply did not return to graph");
            }
            finally{if(modal.IsVisible)modal.Close();}
            // Modal visibility changes before ShowDialog continuations resume; wait for the real graph draft transition.
            await Until(()=>Action(graph,"GraphUndo").IsEnabled,"Dialogue apply did not create an undoable graph draft");
            var afterApply=await SavedSource();
            if(!graphBefore.SequenceEqual(afterApply.Bytes))throw new Exception("Dialogue apply wrote the graph before Save");
            Click(Action(graph,"GraphUndo"));await Until(()=>!Action(graph,"GraphUndo").IsEnabled&&Action(graph,"GraphRedo").IsEnabled,"Dialogue multi-text update not one undo");
            modal=await Open();
            try{if(Find<TextBox>(modal,"DialogueExistingWelcome").Text!=initial.Welcome||Find<Button>(modal,"DialogueExistingApply").IsEnabled)throw new Exception("Dialogue undo did not recover original draft");Click(Find<Button>(modal,"DialogueExistingCancel"));await Until(()=>!modal.IsVisible,"Undo-preview cancel not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(graph,"GraphRedo"));await Until(()=>Action(graph,"GraphUndo").IsEnabled&&!Action(graph,"GraphRedo").IsEnabled,"Dialogue redo did not restore the draft");
            modal=await Open();
            try{if(Find<TextBox>(modal,"DialogueExistingWelcome").Text!=edited.Welcome||Find<TextBox>(modal,"DialogueExistingLeftChoice").Text!=edited.LeftChoice)throw new Exception("Dialogue redo text incorrect");Click(Find<Button>(modal,"DialogueExistingCancel"));await Until(()=>!modal.IsVisible,"Redo-preview cancel not closed");}
            finally{if(modal.IsVisible)modal.Close();}
            Click(Action(graph,"SaveNow"));await Until(()=>!graph.IsVisible,"Existing dialogue graph save did not close");await opening;
        }
        finally{if(graph?.IsVisible==true)graph.Close(false);await opening;}
        var saved=await SavedSource();var savedShape=Draft(scene,saved.Document).DialogueText()??throw new Exception("Saved dialogue graph no longer recognized");
        if(savedShape.Initial!=edited||savedShape.Initial.RightChoice!=initial.RightChoice||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Dialogue save did not retain authored scene and edited values");
        // Reverse exactly the eight intended text fields and compare the entire serialized graph, including metadata/notes/UUIDs/links.
        var patch=changes.ToDictionary(change=>change.NodeId);
        foreach(var change in changes)if(SceneGraphDraft.ReadValue(saved.Document.Nodes.Single(n=>n.Id==change.NodeId),"text")!=change.After)throw new Exception("Saved dialogue caption was not exact");
        var reversed=saved.Document with{Nodes=saved.Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){["text"]=JsonSerializer.SerializeToElement(change.Before)}}:n).ToArray()};
        if(!graphBefore.SequenceEqual(GraphJson.Serialize(reversed)))throw new Exception("Dialogue text editing changed non-text graph data");

        // The actual preview renders the synchronized choice variants and both new lines/endings, resetting correctly.
        try
        {
            OnRunClick(this,new RoutedEventArgs());OnPauseRuntimeClick(this,new RoutedEventArgs());
            var world=_runtimeService??throw new Exception("Existing dialogue F5 missing");var view=_runtimePreview??throw new Exception("Existing dialogue preview missing");
            await Task.Delay(80);world.SetPreviewFocus(true);
            Button B(Guid id)=>view.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            void Step()=>OnStepRuntimeClick(this,new RoutedEventArgs());
            void Press(Guid id){Click(B(id));Step();}
            void Key(string key){world.SetGraphKey(key,true);Step();world.SetGraphKey(key,false);Step();}
            void Check(string line){if(world.Hud.Texts.Single(t=>t.Id==caption).Text!=line)throw new Exception("Existing dialogue F5 text mismatch");}
            Step();Check(edited.Welcome);if(B(leftId).Content?.ToString()!=edited.LeftChoice+" (1)"||B(rightId).Content?.ToString()!=initial.Resolve("DialogueLabChooseBeacon"))throw new Exception("Existing dialogue F5 initial choices incorrect");
            Press(leftId);Check(edited.LeftLine);if(B(leftId).Content?.ToString()!="✓ "+edited.LeftChoice||B(rightId).Content?.ToString()!=customRightOther||B(rightId).IsEnabled)throw new Exception("Existing dialogue F5 selected/other caption wrong");
            Key("Enter");Check(edited.LeftEnding);Key("R");Check(edited.Welcome);
            Key("2");Check(edited.RightLine);if(B(rightId).Content?.ToString()!=customRightSelected||B(leftId).Content?.ToString()!=edited.LeftChoice||B(leftId).IsEnabled)throw new Exception("Existing dialogue F5 other route changed untouched caption");
            Press(nextId);Check(edited.RightEnding);Press(resetId);Check(edited.Welcome);
            if(B(leftId).Content?.ToString()!=edited.LeftChoice+" (1)")throw new Exception("Existing dialogue F5 restart lost edited choice");
        }
        finally{StopRuntime();}
        string runtime=Path.Combine(root.FullName,"ExistingDialogueRuntime"),parent=Path.Combine(root.FullName,"ExistingDialogueExport");
        Directory.CreateDirectory(Path.Combine(runtime,"Engine"));Directory.CreateDirectory(Path.Combine(runtime,"Editor"));Directory.CreateDirectory(parent);
        File.WriteAllText(Path.Combine(runtime,"Project Forge.exe"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/forge_abi.dll"),"fixture");File.WriteAllText(Path.Combine(runtime,"Engine/runtime-files.txt"),"");
        string exe=await ProjectService.ExportGameAsync(runtime,parent,project,scene);
        var game=RuntimePreviewWindow.OpenGame(Path.Combine(Path.GetDirectoryName(exe)!,"Data","Project.forgeproj"),Path.Combine(root.FullName,"ExistingDialogueSaves"));
        try
        {
            game.Width=740;game.Height=540;game.Show();
            Button B(Guid id)=>game.GetVisualDescendants().OfType<Button>().Single(b=>b.Tag is Guid tag&&tag==id);
            async Task Text(string value)=>await Until(()=>game.GetVisualDescendants().OfType<TextBlock>().Any(t=>t.IsVisible&&t.Text==value),"Exported dialogue text missing: "+value);
            await Text(edited.Welcome);Click(B(leftId));await Text(edited.LeftLine);
            if(B(leftId).Content?.ToString()!="✓ "+edited.LeftChoice||B(rightId).Content?.ToString()!=customRightOther)throw new Exception("Exported dialogue left variant incorrect");
            Click(B(nextId));await Text(edited.LeftEnding);Click(B(resetId));await Text(edited.Welcome);
            Click(B(rightId));await Text(edited.RightLine);Click(B(nextId));await Text(edited.RightEnding);
            if(B(rightId).Content?.ToString()!=customRightSelected)throw new Exception("Exported dialogue changed untouched selected caption");
            game.UpdateLayout();CaptureTestWindow(game,"dialogue-existing-exported-ending");
            Click(B(resetId));await Text(edited.Welcome);if(B(leftId).Content?.ToString()!=edited.LeftChoice+" (1)")throw new Exception("Exported dialogue restart caption wrong");
        }
        finally{game.Close();}
        var afterPlay=await SavedSource();
        if(!saved.Bytes.SequenceEqual(afterPlay.Bytes)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            originals.Any(pair=>!pair.Value.SequenceEqual(File.ReadAllBytes(pair.Key))))throw new Exception("Dialogue editing/runtime/export changed unrelated source");
        // A copied dialogue still qualifies by remapped graph/HUD identities, without text-based recognition.
        var duplicate=await _projectService.DuplicateSceneAsync(project,Path.GetFileName(scene.SceneFilePath),"Копия диалога");
        var duplicated=await ProjectService.ReadSceneGraphSourceAsync(project,duplicate)??throw new Exception("Copied dialogue graph missing");
        if(Draft(duplicate,duplicated.Document).DialogueText()?.Initial!=edited)throw new Exception("Copied dialogue lost its reusable text editor");
    }
}
