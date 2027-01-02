using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Verify actual variable reference colors, exact filters and unchanged graph bytes in the real Studio window.</summary>
    private async Task VerifyStudioVariableFocusAsync(DirectoryInfo root)
    {
        var project=await _projectService.CreateAsync(root.FullName,"Studio variable focus");
        var scene=await _projectService.LoadMainSceneAsync(project);
        // Save, reopen and run the actual shared branch with distinct call values and independent session state.
        {
            var spend=GraphEventCatalog.Build(MessageGraph("Source"),"Trade","subtract","Inventory.Count");
            await GraphEventCatalog.SaveAsync(project,spend);
            var saved=(await GraphEventCatalog.ReadAsync(project)).Rows.Single().Package!;
            var wallet=new GraphSessionState();
            wallet.TryWrite("Inventory.Count",5);
            foreach(int price in new[]{-1,8,3})
            {
                var graph=saved.CreateIsolatedDocument(new Dictionary<Guid,int>{{saved.Root.Inputs.Single().Id,price}});
                GraphCompiler.Compile(graph).Instantiate(session:wallet).Start();
                if(wallet.Read("Inventory.Count")!=(price==3?2:5))throw new Exception("Invalid user event branch result");
            }
        }
        // Exercise the same conversation compiler used by the board, including session gating and one-step undo.
        var talk=new SceneGraphDraft(MessageGraph("Conversation"),[]);
        var originalTalk=GraphJson.Serialize(talk.Document);
        var plan=new DialoguePlan{Condition="Quest.Enabled",Comparison="ge"};
        plan.Pages[0].Line="Привет";
        plan.Pages[0].Answers[0].Next=2;
        plan.Pages[0].Answers[0].Requirement=new(){Key="Trust",Operation="gt",Value=0};
        plan.Pages[0].Answers[0].Actions.Add(new(){Key="Coins",Operation="add",Amount=3});
        plan.Pages[0].Answers.Add(new(){Text="Нет"});
        plan.Pages.Add(new(){Line="Спасибо"});
        var loadedTalk=System.Text.Json.JsonSerializer.Deserialize<DialoguePlan>(System.Text.Json.JsonSerializer.Serialize(plan))!;
        var board=new DialogueBoardWindow(_=>{},loadedTalk);
        var boardTask=board.ShowDialog<DialoguePlan?>(this);
        try
        {
            await Task.Delay(130);board.UpdateLayout();
            if(!board.GetVisualDescendants().OfType<Avalonia.Controls.Shapes.Polyline>().Any()||
               !board.GetVisualDescendants().OfType<TextBox>().Any(b=>b.Text=="Привет"))
                throw new Exception("Dialogue cards or response connections missing.");
            CaptureTestWindow(board,"studio-graph-dialogue-board");
            static T PreviewControl<T>(Window w,string name) where T:Control=>w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            static void PreviewClick(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var destination=PreviewControl<ComboBox>(board,"DialogueReplyDestination0_0");
            var destinationLine=PreviewControl<TextBox>(board,"DialogueLine1");
            if(destination.SelectedIndex!=2||destination.SelectedItem?.ToString()?.Contains("Спасибо")!=true)
                throw new Exception("Dialogue destination lacks actual authored text.");
            // The chosen destination occupies its own readable row, not the old narrow combo beside the reply.
            var targetLabel=destination.GetVisualDescendants().OfType<TextBlock>().FirstOrDefault(t=>t.Text?.Contains("Спасибо")==true);
            if(destination.Bounds.Width<220||targetLabel is null||targetLabel.Bounds.Width<1||
                !targetLabel.IsEffectivelyVisible)
                throw new Exception("Dialogue destination text is clipped by the reply layout.");
            destinationLine.Text="Новая реплика";
            if(destination.SelectedIndex!=2||destination.SelectedItem?.ToString()?.Contains("Новая реплика")!=true||
                !ReferenceEquals(destination,PreviewControl<ComboBox>(board,"DialogueReplyDestination0_0")))
                throw new Exception("Editing the destination text lost selection or rebuilt the board.");
            destinationLine.Text="Спасибо";
            PreviewClick(PreviewControl<Button>(board,"DialogueBoardPreviewOpen"));await Task.Delay(130);
            var preview=board.OwnedWindows.Single(w=>w.Name=="DialogueBoardPreview");
            try
            {
                if(PreviewControl<Button>(preview,"DialoguePreviewStart").IsEnabled)throw new Exception("Dry run bypassed the start gate.");
                PreviewControl<ComboBox>(preview,"DialoguePreviewKey").SelectedItem="Quest.Enabled";
                PreviewControl<NumericUpDown>(preview,"DialoguePreviewValue").Value=2;
                PreviewClick(PreviewControl<Button>(preview,"DialoguePreviewSetValue"));await Task.Delay(50);
                PreviewClick(PreviewControl<Button>(preview,"DialoguePreviewStart"));await Task.Delay(50);
                string outcome=PreviewControl<TextBlock>(preview,"DialoguePreviewOutcome0").Text??"";
                if(!outcome.Contains("Спасибо")||!outcome.Contains("Coins")||!outcome.Contains("3"))
                    throw new Exception("Dialogue rehearsal conceals real destination or prescribed effect.");
                PreviewClick(PreviewControl<Button>(preview,"DialoguePreviewReply0"));await Task.Delay(50);
                if(PreviewControl<TextBlock>(preview,"DialoguePreviewStatus").Text?.Contains("Trust > 0")!=true)throw new Exception("Dry run failed to report denied reply.");
                CaptureTestWindow(preview,"studio-dialogue-gate-preview");
                PreviewControl<ComboBox>(preview,"DialoguePreviewKey").SelectedItem="Trust";
                PreviewControl<NumericUpDown>(preview,"DialoguePreviewValue").Value=1;
                PreviewClick(PreviewControl<Button>(preview,"DialoguePreviewSetValue"));await Task.Delay(50);
                PreviewClick(PreviewControl<Button>(preview,"DialoguePreviewReply0"));await Task.Delay(50);
                if(!preview.GetVisualDescendants().OfType<TextBlock>().Any(b=>b.Text=="Спасибо"))throw new Exception("Dry run did not follow allowed branch.");
            }
            finally{preview.Close();await Task.Delay(50);}
        }
        finally{board.Close();await boardTask;}
        var screenHost=new HudEditorWindow(ProjectForge.GameUI.HudDocument.Empty);
        var screenTask=screenHost.ShowDialog<ProjectForge.GameUI.HudDocument?>(this);
        try
        {
            await Task.Delay(100);
            static T ScreenControl<T>(Window w,string name) where T:Control =>
                w.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
            ScreenControl<Button>(screenHost,"HudScreensButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            var manager=screenHost.OwnedWindows.Single(w=>w.Name=="HudScreenManager");
            ScreenControl<ComboBox>(manager,"HudScreenTemplate").SelectedIndex=1;
            ScreenControl<TextBox>(manager,"HudScreenKey").Text="UI.Open";
            CaptureTestWindow(manager,"studio-graph-hud-screens");
            ScreenControl<Button>(manager,"HudScreenEdit").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(150);
            var menuEditor=manager.OwnedWindows.OfType<HudEditorWindow>().Single();
            if(ScreenControl<ListBox>(menuEditor,"HudElementList").ItemCount!=3)
                throw new Exception("Main menu did not open with three independent items.");
            var focus=ScreenControl<ComboBox>(menuEditor,"HudFocusPolicy");
            var group=ScreenControl<TextBox>(menuEditor,"HudFocusScreen");
            if(!group.IsReadOnly||string.IsNullOrWhiteSpace(group.Text)||focus.SelectedIndex!=0)
                throw new Exception("Isolated screen group or default HUD policy is wrong.");
            focus.SelectedIndex=1;focus.BringIntoView();await Task.Delay(100);menuEditor.UpdateLayout();
            CaptureTestWindow(menuEditor,"studio-graph-hud-menu");
            void SaveHud(Window w)=>w.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,EditorLocalization.Get("SaveNow")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            SaveHud(menuEditor);await Task.Delay(150);
            if(manager.IsVisible||menuEditor.IsVisible)throw new Exception("Modal screen did not return to parent draft.");
            ScreenControl<Button>(screenHost,"HudScreensButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            manager=screenHost.OwnedWindows.Single(w=>w.Name=="HudScreenManager"&&w.IsVisible);
            var batch=ScreenControl<ComboBox>(manager,"HudScreenFocusPolicy");
            if(batch.SelectedIndex!=-1)throw new Exception("Mixed modal screen unexpectedly has one policy.");
            batch.SelectedIndex=1;
            ScreenControl<Button>(manager,"HudScreenFocusApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(manager.IsVisible||!ScreenControl<Button>(screenHost,"HudGroupLayoutUndo").IsEnabled)
                throw new Exception("Batch focus did not preserve an exact reversible draft.");
            SaveHud(screenHost);
            var savedHud=await screenTask;
            if(savedHud is not {Buttons.Length:3}||savedHud.Buttons.Any(b=>b.FocusPolicy!=ProjectForge.GameUI.HudFocusPolicy.ModalPanelMember||
                string.IsNullOrWhiteSpace(b.Screen)||b.ShowKey!="UI.Open"))
                throw new Exception("Batch focus lost group, visibility condition or element identity.");
        }
        finally{if(screenHost.IsVisible)screenHost.Close();await screenTask;}
        talk.InsertDialogue(loadedTalk);
        var session=new GraphSessionState();
        var runtime=talk.Compile().Instantiate(session:session);
        runtime.Start();
        if(runtime.KeyChanged("E",true,256).Message?.Contains("Привет")==true||
           !session.TryWrite("Quest.Enabled",2)||runtime.KeyChanged("E",true,256).Message?.Contains("Привет")!=true||
           runtime.KeyChanged("1",true,256).Message?.Contains("Requires: Trust > 0")!=true||session.Read("Coins")!=0||!session.TryWrite("Trust",1)||
           runtime.KeyChanged("1",true,256).Message?.Contains("Спасибо")!=true||session.Read("Coins")!=3)
            throw new Exception("Dialogue activation, branch or consequence failed.");
        runtime.KeyChanged("1",true,256);runtime.KeyChanged("1",true,256);
        if(session.Read("Coins")!=3)throw new Exception("Inactive reply repeated an action.");
        talk.Undo(false);
        if(!originalTalk.SequenceEqual(GraphJson.Serialize(talk.Document)))throw new Exception("Dialogue undo lost the original graph.");
        var draft=new SceneGraphDraft(MessageGraph("Variable focus"),[]);
        var start=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        var message=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Message).Id;
        var end=draft.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.End).Id;
        var score=draft.AddVariable("Очки",4);
        var bonus=draft.AddVariable("Бонус",2);
        Guid set=draft.AddNode(GraphNodeTypes.SetInt,290,30),add=draft.AddNode(GraphNodeTypes.AddInt,550,30);
        Guid read=draft.AddNode(GraphNodeTypes.MessageInt,810,30);
        draft.SetProperties(set,"",score,5);
        draft.SetProperties(add,"",score,0,operandVariable:bonus);
        draft.SetProperties(read,"",score,0);
        draft.Move(start,30,30);draft.Move(message,1070,30);draft.Move(end,1330,30);
        draft.Connect(start,"out",set);draft.Connect(set,"out",add);draft.Connect(add,"out",read);draft.Connect(read,"out",message);
        (Guid Function,Guid Entry,Guid Parameter,Guid Body) AddLocal(string name,double y)
        {
            Guid entry=draft.AddFunction(name,30,y,550);
            var definition=draft.LocalFunctions().Single(f=>f.EntryNodeId==entry);
            Guid fn=definition.Id;
            Guid parameter=draft.AddFunctionParameter(fn,false,"Очки",3);
            Guid result=draft.Document.Connections.Single(e=>e.FromNodeId==definition.EntryNodeId).ToNodeId;
            Guid body=draft.AddNode(GraphNodeTypes.MessageInt,290,y);
            draft.Connect(definition.EntryNodeId,"out",body);draft.Connect(body,"out",result);
            draft.SetProperties(body,"",parameter,0);
            return (fn,definition.EntryNodeId,parameter,body);
        }
        var local=AddLocal("Расчёт",300);
        var otherLocal=AddLocal("Другая функция",570);
        Guid externalValue=draft.AddVariable("Внешний запас",9);
        Guid blockedEntry=draft.AddFunction("Непереносимое событие",30,850,550);
        Guid blockedExit=draft.Document.Connections.Single(e=>e.FromNodeId==blockedEntry).ToNodeId;
        Guid blockedNode=draft.AddNode(GraphNodeTypes.MessageInt,290,850);
        draft.Connect(blockedEntry,"out",blockedNode);draft.Connect(blockedNode,"out",blockedExit);
        draft.SetProperties(blockedNode,"",externalValue,0);
        _=draft.Compile();
        var rows=StudioVariableUsage.Read(draft.Document,score);
        var bonusRows=StudioVariableUsage.Read(draft.Document,bonus);
        if(rows.Count!=3||rows[set]!=StudioVariableAccess.Write||rows[add]!=StudioVariableAccess.Update||
            rows[read]!=StudioVariableAccess.Read||bonusRows.Count!=1||bonusRows[add]!=StudioVariableAccess.Read)
            throw new Exception("Variable usage index lost target or operand access.");
        byte[] before=GraphJson.Serialize(draft.Document);
        // Exercise both data targets independently from the window's clean undo stack.
        var links=new SceneGraphDraft(draft.Document,[]);
        var input=links.VariableDropSlots(set,bonus).Single(s=>s.Field=="operand_variable_id");
        if(GraphEditorWindow.IntegerDropField(5,90)!=input.Field||GraphEditorWindow.IntegerDropField(45,90)!=null||
            GraphEditorWindow.IntegerDropField(85,90)!="variable_id"||
            !links.BindVariableDrop(links.Document,set,bonus,input)||links.Find(set)!.Properties.ContainsKey("value")||
            SceneGraphDraft.ReadId(links.Find(set)!,"variable_id")!=score)
            throw new Exception("Direct Int32 input changed the destination or left conflicting properties.");
        var linked=GraphJson.Serialize(links.Document);
        var reopened=new SceneGraphDraft(GraphJson.Parse(linked),[]);
        if(SceneGraphDraft.ReadId(reopened.Find(set)!,"operand_variable_id")!=bonus||
            reopened.VariableDropSlots(set,local.Parameter).Length!=0)
            throw new Exception("Variable reference did not round-trip or function-local scope leaked.");
        _=reopened.Compile();
        links.ReplaceIntegerOperand(links.Find(set)!,-12);
        if(links.Find(set)!.Properties.ContainsKey("operand_variable_id")||links.Find(set)!.Properties["value"].GetInt32()!=-12)
            throw new Exception("Replacing a link with a literal failed.");
        links.Undo(false);
        if(!linked.SequenceEqual(GraphJson.Serialize(links.Document)))throw new Exception("Undo lost Int32 binding.");
        links.Undo(false);
        if(!before.SequenceEqual(GraphJson.Serialize(links.Document)))throw new Exception("Undo lost the initial graph.");

        var window=new GraphEditorWindow(project,scene,new SceneGraphSource(draft.Document,before),initialNode:start);
        var opened=window.ShowDialog<bool>(this);
        T Find<T>(string name) where T:Control=>window.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Border Card(Guid id)=>Find<ScrollViewer>("GraphCanvasScroll").GetVisualDescendants().OfType<Border>().Single(c=>Equals(c.Tag,id));
        bool HasColor(Guid id,string hex)=>Card(id).Background is ISolidColorBrush brush&&brush.Color==Color.Parse(hex);
        try
        {
            await Task.Delay(100);
            Click(Find<Button>("UserEventCatalog"));
            for(int wait=0;wait<100&&!window.OwnedWindows.Any(w=>w.Name=="EventShelfWindow");wait++)await Task.Delay(30);
            var shelf=window.OwnedWindows.Single(w=>w.Name=="EventShelfWindow");
            await Task.Delay(100);
            var searchEvent=shelf.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="EventSearch");
            searchEvent.Text="Trade";
            await Task.Delay(100);
            var savedEvents=shelf.GetVisualDescendants().OfType<ListBox>().Single(x=>x.Name=="EventCatalogList");
            if(savedEvents.ItemCount!=1)throw new Exception("Saved event search did not isolate the project script");
            CaptureTestWindow(shelf,"studio-graph-user-events");
            async Task<Window> ReviewEvent(string name)
            {
                searchEvent.Text=name;
                for(int wait=0;wait<100&&(savedEvents.SelectedItem is not GraphEventCatalog.Entry row||row.Name!=name||
                    !shelf.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="EventShelfReview"));wait++)await Task.Delay(20);
                shelf.UpdateLayout();
                if(savedEvents.SelectedItem is not GraphEventCatalog.Entry selected||selected.Name!=name)
                    throw new Exception("Event search did not select the exact declaration: "+name);
                Click(shelf.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EventShelfReview"));
                for(int wait=0;wait<100&&!shelf.OwnedWindows.Any(w=>w.Name=="EventPublicationReview"&&w.IsVisible);wait++)await Task.Delay(20);
                var reviewWindow=shelf.OwnedWindows.Single(w=>w.Name=="EventPublicationReview"&&w.IsVisible);
                await Task.Delay(100);reviewWindow.UpdateLayout();return reviewWindow;
            }
            var readyReview=await ReviewEvent("Расчёт");
            if(!readyReview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EventReviewSave").IsEnabled)
                throw new Exception("Portable event unexpectedly blocked.");
            Click(readyReview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EventReviewCancel"));
            await Task.Delay(60);
            var blockedReview=await ReviewEvent("Непереносимое событие");
            await Task.Delay(100);blockedReview.UpdateLayout();CaptureTestWindow(blockedReview,"studio-graph-event-portability");
            if(blockedReview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EventReviewSave").IsEnabled||
                !blockedReview.GetVisualDescendants().OfType<TextBlock>().Any(t=>(t.Text??"").Contains(externalValue.ToString("D"))))
                throw new Exception("External dependency not explained with exact referenced UUID: "+string.Join(" | ",blockedReview.GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text)));
            Click(blockedReview.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="EventReviewNode"&&Equals(b.Tag,blockedNode)));
            for(int wait=0;wait<100&&shelf.IsVisible;wait++)await Task.Delay(20);
            if(shelf.IsVisible||window.StructureSelectedNodeForSmoke!=blockedNode||!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Event dependency navigation changed authoring state or failed to focus the exact node.");
            // The named scene event is distinct from a saved function, and its UUID survives renaming.
            async Task<Guid> NewNamedSignal()
            {
                Click(Find<Button>("UserEventCatalog"));
                for(int wait=0;wait<100&&!window.OwnedWindows.Any(w=>w.Name=="EventShelfWindow"&&w.IsVisible);wait++)await Task.Delay(20);
                var signals=window.OwnedWindows.Single(w=>w.Name=="EventShelfWindow"&&w.IsVisible);
                signals.GetVisualDescendants().OfType<TextBox>().Single(x=>x.Name=="EventSearch").Text=EditorLocalization.Get("GraphUserEventNew");
                for(int wait=0;wait<100&&!signals.GetVisualDescendants().OfType<Button>().Any(b=>b.Name=="GraphUserEventShelfApply");wait++)await Task.Delay(20);
                Click(signals.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="GraphUserEventShelfApply"));
                for(int wait=0;wait<100&&(signals.IsVisible||!window.GetVisualDescendants().OfType<TextBox>().Any(t=>t.Name=="GraphUserEventName"));wait++)await Task.Delay(20);
                window.UpdateLayout();
                return window.ObjectScriptDocumentForSmoke.Events.Last(e=>e.EventTypeId==GraphNodeTypes.UserEvent).EntryNodeId;
            }
            Guid firstSignal=await NewNamedSignal();
            Find<TextBox>("GraphUserEventName").Text="Квест завершён";
            Click(Find<Button>("GraphUserEventApply"));
            Guid secondSignal=await NewNamedSignal();
            Find<TextBox>("GraphUserEventName").Text="Торговля открыта";
            Click(Find<Button>("GraphUserEventApply"));
            Click(Find<Button>("GraphUserEventMakeEmitter"));
            var namedEmitter=window.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.EmitUserEvent);
            if(SceneGraphDraft.ReadId(namedEmitter,"event_id")!=secondSignal)throw new Exception("Named emitter lost chosen receiver");
            var namedTarget=Find<ComboBox>("GraphUserEventTarget");
            namedTarget.SelectedIndex=namedTarget.Items.Cast<object>().Select((x,i)=>(x,i)).Single(x=>x.x.ToString()=="Квест завершён").i;
            Click(Find<Button>("GraphUserEventApply"));
            var namedCurrent=window.ObjectScriptDocumentForSmoke;
            if(SceneGraphDraft.ReadId(namedCurrent.Nodes.Single(n=>n.Id==namedEmitter.Id),"event_id")!=firstSignal||
                new SceneGraphDraft(namedCurrent,[]).CanRemove(firstSignal))throw new Exception("Named signal retarget/delete guard");
            await Task.Delay(150);window.UpdateLayout();CaptureTestWindow(window,"studio-named-event");
            for(int i=0;i<6;i++)Click(Find<Button>("GraphUndoButton"));
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))throw new Exception("Named event undo lost original graph");
            await FindNode(start); // Restore the original rule before existing caption and variable-focus checks.
            await Task.Delay(80);
            string setSummary="Очки ← 5";
            string addSummary="Очки ← Очки + Бонус";
            string Caption(Guid id)=>Card(id).GetVisualDescendants().OfType<TextBlock>().Single(t=>t.Name=="GraphIntegerBindingCaption").Text??"";
            var phrase=Find<WrapPanel>("StudioGraphRulePhrase");
            bool RuleShows(Guid id,string summary)=>phrase.Children.OfType<Button>().Any(b=>Equals(b.Tag,id)&&b.Content is TextBlock text&&text.Text?.Contains(summary,StringComparison.Ordinal)==true);
            var addNode=draft.Find(add)!;
            var comparison=addNode with {NodeTypeId=GraphNodeTypes.BranchIntGe};
            var bad=new Dictionary<string,System.Text.Json.JsonElement>(addNode.Properties);
            var missing=Guid.NewGuid();bad["operand_variable_id"]=System.Text.Json.JsonSerializer.SerializeToElement(missing);
            var missingCaption=window.IntegerBindingSummary(addNode with {Properties=bad});
            bad["operand_variable_id"]=System.Text.Json.JsonSerializer.SerializeToElement("bad-id");
            var invalidCaption=window.IntegerBindingSummary(addNode with {Properties=bad});
            bad["value"]=System.Text.Json.JsonSerializer.SerializeToElement(5);
            var conflictCaption=window.IntegerBindingSummary(addNode with {Properties=bad});
            if(Caption(set)!=setSummary||Caption(add)!=addSummary||!RuleShows(set,setSummary)||!RuleShows(add,addSummary)||
                window.IntegerBindingSummary(comparison)!="Очки ≥ Бонус"||
                !missingCaption.Contains(EditorLocalization.Get("GraphMissing"))||!missingCaption.Contains(missing.ToString("N")[..8])||
                !invalidCaption.Contains(EditorLocalization.Get("GraphIntInvalidReference"))||
                !conflictCaption.Contains(EditorLocalization.Get("GraphIntConflictingSources"))||
                !before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>("GraphUndoButton").IsEnabled)
                throw new Exception("Int32 source/destination captions diverged or modified graph on open.");
            CaptureTestWindow(window,"studio-graph-integer-bindings");
            Click(Find<ToggleButton>("GraphSidebarDataTab"));
            var picker=Find<ComboBox>("GraphVariableSource");
            picker.SelectedItem=picker.Items.Cast<object>().Single(x=>x.ToString()!.StartsWith("Очки =",StringComparison.Ordinal));
            Click(Find<Button>("GraphDataFocusPin"));
            var info=Find<TextBlock>("GraphDataFocusInfo");
            var filter=Find<ComboBox>("GraphDataFocusFilter");
            if(info.Text?.Contains("Очки · Int32",StringComparison.Ordinal)!=true||
                !HasColor(set,StudioVariableUsage.Color(StudioVariableAccess.Write))||
                !HasColor(add,StudioVariableUsage.Color(StudioVariableAccess.Update))||
                !HasColor(read,StudioVariableUsage.Color(StudioVariableAccess.Read))||Card(message).Opacity!=.39)
                throw new Exception("Actual variable focus colors or unrelated card dimming missing.");
            filter.SelectedIndex=2;
            if(Card(read).Opacity!=.39||Card(set).Opacity!=1||Card(add).Opacity!=1||
                info.Text?.Contains(EditorLocalization.Format("GraphDataFocusCount",2,3),StringComparison.Ordinal)!=true)
                throw new Exception("Write filter did not keep exact writer and updater.");
            filter.SelectedIndex=3;
            Click(Find<Button>("GraphDataFocusNext"));
            if((Card(add).BorderBrush as ISolidColorBrush)?.Color!=Colors.Gold||Card(set).Opacity!=.39)
                throw new Exception("Exact read/write navigation did not select the updater.");
            filter.SelectedIndex=0;
            Click(Find<Button>("GraphDataFocusFit"));
            await Task.Delay(120);
            CaptureTestWindow(window,"studio-graph-variable-focus");
            picker.SelectedItem=picker.Items.Cast<object>().Single(x=>x.ToString()!.StartsWith("Бонус =",StringComparison.Ordinal));
            if(info.Text?.Contains("Очки · Int32",StringComparison.Ordinal)!=true)
                throw new Exception("Changing the picker unexpectedly replaced the pinned UUID.");
            Click(Find<Button>("GraphDataFocusPin"));
            if(!HasColor(add,StudioVariableUsage.Color(StudioVariableAccess.Read))||Card(set).Opacity!=.39||
                info.Text?.Contains("Бонус · Int32",StringComparison.Ordinal)!=true)
                throw new Exception("Operand reference pin used wrong UUID or direction.");
            Click(Find<Button>("GraphDataFocusClear"));
            if(info.IsEffectivelyVisible||draft.Document.Nodes.Any(node=>Card(node.Id).Opacity!=1||!HasColor(node.Id,"#232A35"))||
                !before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>("GraphUndoButton").IsEnabled)
                throw new Exception("Variable focus modified authored graph/undo or failed to restore normal visuals.");
            // Use the ordinary search, definition inspector and body-reference link in the same actual window.
            async Task FindNode(Guid id)
            {
                Click(Find<ToggleButton>("GraphSidebarNavigationTab"));
                await Task.Delay(50);
                Find<TextBox>("FindGraphNodeText").Text=id.ToString("D");
                await Task.Delay(80);
                Click(window.GetVisualDescendants().OfType<Button>().Single(b=>Equals(b.Content,EditorLocalization.Get("GraphFindGo"))));
                Click(Find<ToggleButton>("GraphSidebarPropertiesTab"));await Task.Delay(80);
            }
            await FindNode(local.Entry);
            Click(Find<Button>("GraphParameterFocusInput0"));
            if(info.Text?.Contains("Расчёт · "+EditorLocalization.Get("GraphFunctionInput"),StringComparison.Ordinal)!=true||
                !HasColor(local.Body,StudioVariableUsage.Color(StudioVariableAccess.Read))||
                Card(otherLocal.Body).Opacity!=.39||Card(read).Opacity!=.39)
                throw new Exception("Private parameter focus mixed function scopes or the equally named global variable.");
            Click(Find<Button>("GraphDataFocusFit"));await Task.Delay(120);
            CaptureTestWindow(window,"studio-graph-private-variable-focus");
            Click(Find<Button>("GraphDataFocusClear"));
            await FindNode(otherLocal.Body);
            var scopedLink=window.GetVisualDescendants().OfType<Button>().Single(b=>b.Name=="StudioVariableLink"&&Equals(b.Tag,otherLocal.Parameter));
            Click(scopedLink);
            if(info.Text?.Contains("Другая функция",StringComparison.Ordinal)!=true||
                !HasColor(otherLocal.Body,StudioVariableUsage.Color(StudioVariableAccess.Read))||Card(local.Body).Opacity!=.39)
                throw new Exception("Private body reference link selected another declaration.");
            Click(Find<Button>("GraphDataFocusClear"));
            if(!before.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke))||Find<Button>("GraphUndoButton").IsEnabled)
                throw new Exception("Private parameter navigation created an authored edit.");
        }
        finally{window.Close();await opened;}
    }

    /// <summary>Exercise the combined graph/rule view on actual branch connections, shared nodes and a disconnected node.</summary>
    private async Task VerifyStudioGraphRuleStripAsync(DirectoryInfo root)
    {
        if(Environment.GetEnvironmentVariable("FORGE_STUDIO_GRAPH")=="false")
        {
            if(Environment.GetEnvironmentVariable("FORGE_STUDIO_HUD")=="true")await VerifyHudStudioLayoutAsync(root);
            return;
        }
        await VerifyStudioVariableFocusAsync(root);
        await VerifyMultiStepDialogueAsync(root);
        static T Find<T>(Control parent, string name) where T : Control =>
            parent.GetVisualDescendants().OfType<T>().SingleOrDefault(x => x.Name == name) ??
                throw new Exception($"Missing visual control {name} ({typeof(T).Name}).");
        var project = await _projectService.CreateAsync(root.FullName, "Studio graph rule");
        var scene = await _projectService.LoadMainSceneAsync(project);
        const string doorAsset = "Assets/Sprites/studio-door.png";
        string doorPath = Path.Combine(Path.GetDirectoryName(project.ProjectFilePath)!,doorAsset);
        Directory.CreateDirectory(Path.GetDirectoryName(doorPath)!);
        File.WriteAllBytes(doorPath,Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAIAAAACCAYAAABytg0kAAAAFUlEQVR4nGP8////fwYGBgYmBigAAD34BADaOyqcAAAAAElFTkSuQmCC"));
        var door = ForgeSceneSprite2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Дверь 01", Enabled=true }, ForgeTransform2D.Default),doorAsset);
        var crate = ForgeSceneTransform2D.Write(new ForgeSceneEntity { Id=Guid.NewGuid(), Name="Ящик 02", Enabled=true }, ForgeTransform2D.Default);
        scene = scene with { Entities = [door,crate] };
        var draft = new SceneGraphDraft(MessageGraph("Открыть дверь"), [], sceneEntities:[door.Id,crate.Id]);
        var start = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Start).Id;
        var yes = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.Message).Id;
        var end = draft.Document.Nodes.Single(n => n.NodeTypeId == GraphNodeTypes.End).Id;
        var counter = draft.AddVariable("Ключи", 1);
        var branch = draft.AddNode(GraphNodeTypes.BranchIntGe, 300, 30);
        draft.SetProperties(branch, "", counter, 1);
        draft.Connect(start, "out", branch);
        draft.Connect(branch, "true", yes);
        draft.Connect(branch, "false", end);
        var timer = draft.AddNode(GraphNodeTypes.Timer, 30, 230);
        draft.SetProperties(timer, "", null, 2, repeat: true);
        draft.SetNodeNote(timer,"Доступ по таймеру");
        draft.Connect(timer, "out", branch);
        // Rule preparation compiles the entire graph. Snapshot before adding deliberately
        // disconnected nodes used only by the navigation checks.
        var catalogGraph = SceneGraphDraft.WithObjectRuleOwners(draft.Document,[new KeyValuePair<Guid,Guid>(timer,door.Id)]);
        var loose = draft.AddNode(GraphNodeTypes.Message, 3100, 2500);
        draft.SetProperties(loose, "Несвязанный узел", null, 0);
        var linkedDoor = draft.AddNode(GraphNodeTypes.SetVisible,3550,2500);
        draft.SetProperties(linkedDoor,"",door.Id,0,visible:true);
        draft.Move(start, 30, 30);
        draft.Move(yes, 570, 30);
        draft.Move(end, 860, 180);
        var ownedGraph=SceneGraphDraft.WithObjectRuleOwners(draft.Document,[new KeyValuePair<Guid,Guid>(timer,door.Id)]);
        var contextIndex=new GraphObjectContextIndex(ownedGraph);
        var sharedContext=contextIndex.Describe(yes);
        if(!sharedContext.HasUnownedEventPath||sharedContext.Links is not [var sharedDoor]||
            sharedDoor.Entity!=door.Id||sharedDoor.Roles!=GraphObjectLinkRole.ConnectedEventOwner||
            contextIndex.Describe(linkedDoor).Links is not [var directDoor]||directDoor.Entity!=door.Id||
            directDoor.Roles!=GraphObjectLinkRole.Primary)
            throw new Exception("Object context did not distinguish exact path owner, unowned event and disconnected direct target.");
        var parameterDraft=new SceneGraphDraft(ownedGraph,[],sceneEntities:[door.Id,crate.Id]);
        var parameter=parameterDraft.SaveObjectParameter(crate.Id,crate.Name,"Вес",2);
        parameterDraft.SetProperties(branch,"",parameter,1);
        var parameterLinks=new GraphObjectContextIndex(parameterDraft.Document).Describe(branch).Links;
        if(!parameterLinks.Any(link=>link.Entity==crate.Id&&link.Roles==GraphObjectLinkRole.ParameterOwner)||
            !parameterLinks.Any(link=>link.Entity==door.Id&&link.Roles==GraphObjectLinkRole.ConnectedEventOwner))
            throw new Exception("Exact parameter owner lost its distinct object-reference role.");
        var original = GraphJson.Serialize(ownedGraph);
        var graph = new SceneGraphSource(ownedGraph, original);
        var window = new GraphEditorWindow(project, scene, graph, initialNode: start);
        var opened = window.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            await window.VerifyObjectScriptRequirementsForSmoke(door,(w,name)=>CaptureTestWindow(w,name));
            var graphHelp=Find<ToggleButton>(window,"GraphStudioHelpToggle");
            var graphStatus=Find<TextBlock>(window,"GraphStudioStatus");
            if(graphHelp.IsChecked==true||graphStatus.Text!=EditorLocalization.Get("GraphStudioHintShort")||
                ToolTip.GetTip(graphHelp)?.ToString()!=EditorLocalization.Get("GraphHelp"))
                throw new Exception("Studio graph did not keep its ordinary status compact.");
            graphHelp.IsChecked=true;graphHelp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(graphStatus.Text!=EditorLocalization.Get("GraphHelp")||graphHelp.IsChecked!=true)
                throw new Exception("Contextual graph navigation help did not open.");
            graphHelp.IsChecked=false;graphHelp.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(graphStatus.Text!=EditorLocalization.Get("GraphStudioHintShort")||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Contextual graph help changed authored data.");
            var rootPicker = Find<ComboBox>(window, "StudioGraphRuleRoot");
            var phrase = Find<WrapPanel>(window, "StudioGraphRulePhrase");
            var edit = Find<Button>(window, "StudioGraphRuleEdit");
            var fit = Find<Button>(window, "StudioGraphRuleFit");
            var ownerButton = Find<Button>(window,"StudioGraphRuleOwner");
            var canvas = Find<ScrollViewer>(window, "GraphCanvasScroll");
            if(canvas.Content is not LayoutTransformControl { Child:Canvas graphPaper } ||
                graphPaper.Background is not DrawingBrush { TileMode:TileMode.Tile, Drawing:DrawingGroup gridDrawing } gridBrush ||
                gridDrawing.Children.Count!=3||gridBrush.DestinationRect!=new RelativeRect(0,0,32,32,RelativeUnit.Absolute))
                throw new Exception("The Studio graph should use one repeated drawing for its grid, not extra hit-testable controls.");
            var breadcrumb=Find<TextBlock>(window,"GraphStudioBreadcrumb");
            var zoomBar=Find<StackPanel>(window,"GraphStudioZoomBar");
            var zoomValue=Find<TextBlock>(window,"GraphZoomValue");
            var zoomReset=Find<Button>(window,"GraphZoomResetButton");
            if(breadcrumb.Text!=project.Name+" / "+scene.Name||ToolTip.GetTip(breadcrumb)?.ToString()!=breadcrumb.Text||
                !zoomBar.IsEffectivelyVisible||!zoomBar.GetVisualDescendants().Contains(zoomReset)||
                !zoomReset.GetVisualDescendants().Contains(zoomValue)||ToolTip.GetTip(zoomReset)?.ToString()!=EditorLocalization.Get("GraphZoomResetHint"))
                throw new Exception("Studio graph lacks the exact breadcrumb or always-accessible zoom controls.");
            zoomReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<Button>(window,"GraphZoomOutButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(zoomValue.Text!="80%")throw new Exception("Studio direct zoom did not update its actual reset readout.");
            zoomReset.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(zoomValue.Text!="100%"||!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Studio zoom reset did not restore scale without editing the graph.");
            var historyUndo=Find<Button>(window,"GraphUndoButton");
            var settings=Find<Button>(window,"StudioConfigure");
            if(historyUndo.ContentTemplate is null||settings.ContentTemplate is null||
                ToolTip.GetTip(historyUndo) is not string||ToolTip.GetTip(settings) is not string)
                throw new Exception("Compact graph controls lost their localized names and icon templates.");
            Button[] Steps() => phrase.Children.OfType<Button>().ToArray();
            string Short(Guid id) => id.ToString("N")[..8];
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Border Card(Guid id) => canvas.GetVisualDescendants().OfType<Border>().Single(c => Equals(c.Tag, id));
            var studioDefault=new GraphWorkspacePreferences().Style(GraphNodeTypes.Start);
            var activeStyle=GraphWorkspacePreferences.Load().Style(GraphNodeTypes.Start,start);
            if(studioDefault.Width!=230||studioDefault.Height!=142||Card(start).Width!=activeStyle.Width||
                Card(start).Height<activeStyle.Height)
                throw new Exception("Studio compact default card size or authored appearance was not respected.");
            bool HasRole(Guid id,string glyph,string color)
            {
                if(Card(id).Child is not Canvas content||content.Children.FirstOrDefault() is not Border header||
                    header.Background is not Avalonia.Media.ISolidColorBrush brush||header.Child is not Grid title||
                    title.Children.Count is <2 or >3||title.Children[0] is not TextBlock icon||title.Children[1] is not TextBlock label)return false;
                return brush.Color==Avalonia.Media.Color.Parse(color)&&icon.Text==glyph.TrimEnd()&&!string.IsNullOrWhiteSpace(label.Text);
            }
            if(!HasRole(start,"⚡ ","#592D72")||!HasRole(branch,"◇ ","#1D4773")||
                !HasRole(yes,"▶ ","#67461D")||!HasRole(end,"■ ","#343D49"))
                throw new Exception("Studio graph node role colors or glyphs were not rendered by the actual cards.");
            bool InView(Guid id)
            {
                var card = Card(id);
                return card.TranslatePoint(new Point(0,0), canvas) is Point top &&
                    card.TranslatePoint(new Point(card.Bounds.Width,card.Bounds.Height), canvas) is Point bottom &&
                    top.X >= -2 && top.Y >= -2 && bottom.X <= canvas.Viewport.Width + 2 && bottom.Y <= canvas.Viewport.Height + 2;
            }
            async Task FitChecked(params Guid[] ids)
            {
                for(int i=0;i<100;i++)
                {
                    if(ids.All(InView)&&!InView(loose))return;
                    await Task.Delay(20);
                }
                throw new Exception("Fit rule did not show all actual linked cards while excluding the distant disconnected card.");
            }
            if (ownerButton.IsEffectivelyVisible || !canvas.IsEffectivelyVisible || !phrase.IsEffectivelyVisible || !edit.IsEnabled || !fit.IsEnabled ||
                rootPicker.Items.Count != 2 || rootPicker.SelectedItem!.ToString()!.Contains(Short(start)) ||
                ToolTip.GetTip(rootPicker)?.ToString()?.Contains(start.ToString("D"),StringComparison.Ordinal)!=true ||
                !Steps().Select(button => button.Tag).SequenceEqual(new object[] { start, branch, yes, end, end }) ||
                !Steps().Any(button => button.Content is TextBlock text && text.Text!.StartsWith(EditorLocalization.Get("RuleElse"))))
                throw new Exception("Combined rule phrase lost the authored event or branches.");
            rootPicker.SelectedItem = rootPicker.Items.Cast<object>().Single(item => item.ToString()!.Contains(door.Name,StringComparison.Ordinal));
            await Task.Delay(50);
            var ownerImage = Find<Image>(window,"StudioGraphRuleOwnerImage");
            var header = Find<Grid>(window,"StudioGraphRuleHeader");
            var phraseScroll=Find<ScrollViewer>(window,"StudioGraphRulePhraseScroll");
            var inspectorCard=Find<Grid>(window,"GraphInspectorObjectCard");
            var inspectorImage=Find<Image>(inspectorCard,"GraphInspectorObjectImage");
            window.UpdateLayout();
            if(!header.GetVisualDescendants().Contains(ownerButton)||!header.GetVisualDescendants().Contains(rootPicker)||
                phraseScroll.HorizontalScrollBarVisibility!=ScrollBarVisibility.Auto||phraseScroll.VerticalScrollBarVisibility!=ScrollBarVisibility.Disabled||
                Steps().Max(button=>button.Bounds.Y)-Steps().Min(button=>button.Bounds.Y)>2||
                Steps().Any(button=>button.Content is not TextBlock {TextWrapping:TextWrapping.Wrap,MaxLines:2}||button.Bounds.Height<40)||
                !fit.IsEffectivelyVisible||fit.Bounds.Width>36||
                !Equals(inspectorCard.Tag,door.Id)||!Equals(inspectorImage.Tag,door.Id)||inspectorImage.Source is null||
                inspectorImage.Bounds.Width>56||inspectorImage.Bounds.Height>56||
                ToolTip.GetTip(inspectorCard)?.ToString()?.Contains(door.Id.ToString("D"),StringComparison.Ordinal)!=true||
                !inspectorCard.GetVisualDescendants().OfType<TextBlock>().Any(label=>label.Text==door.Name))
                throw new Exception("Studio rule header, one-line overview or exact compact object preview was not realized.");

            if (!Equals(Steps()[0].Tag, timer) || !Equals(ownerButton.Tag,door.Id) ||
                !ownerButton.IsEffectivelyVisible || !ownerImage.IsEffectivelyVisible || ownerImage.Source is null ||
                !rootPicker.SelectedItem!.ToString()!.Contains("Доступ по таймеру",StringComparison.Ordinal)||
                rootPicker.SelectedItem!.ToString()!.Contains(Short(timer))||rootPicker.SelectedItem!.ToString()!.Contains(Short(door.Id))||
                ToolTip.GetTip(ownerButton)?.ToString()?.Contains(door.Id.ToString("D"),StringComparison.Ordinal)!=true||
                ToolTip.GetTip(rootPicker)?.ToString()?.Contains(timer.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("Changing the rule did not show the exact authored event, object and asset.");
            var selectedNode=Find<Grid>(window,"GraphStudioSelectedNode");
            var selectedRole=Find<TextBlock>(selectedNode,"GraphStudioSelectedRole");
            if(!Equals(selectedNode.Tag,timer)||!Equals(selectedRole.Tag,timer)||
                selectedRole.Text!="⚡ "+EditorLocalization.Get("StudioGraphCardEvent")||
                ToolTip.GetTip(selectedNode)?.ToString()?.Contains(timer.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("Studio inspector role lost the exact selected event.");
            var noteSection=Find<Expander>(window,"GraphNodeNoteExpander");
            var repeatOption=window.GetVisualDescendants().OfType<CheckBox>().Single(box=>Equals(box.Content,EditorLocalization.Get("GraphTimerRepeat")));
            if(noteSection.GetVisualParent() is not StackPanel inspector||repeatOption.GetVisualParent()!=inspector||
                inspector.Children.IndexOf(repeatOption)>=inspector.Children.IndexOf(noteSection))
                throw new Exception("Primary timer parameters are hidden behind supporting note tools.");
            await FitChecked(timer, branch, yes, end);
            var yesStep=Steps().Single(button => Equals(button.Tag, yes));
            bool PhraseCardVisible(Button card)=>card.Bounds.X+1>=phraseScroll.Offset.X&&
                card.Bounds.Right<=phraseScroll.Offset.X+phraseScroll.Viewport.Width+1;
            var previousPhrase=Find<Button>(window,"StudioGraphRulePrevious");
            var nextPhrase=Find<Button>(window,"StudioGraphRuleNext");
            var elseStep=Steps().Last(button=>button.Content is TextBlock item&&item.Text!.StartsWith(EditorLocalization.Get("RuleElse")));
            for(int i=0;i<100&&(!nextPhrase.IsEnabled||!Steps().Take(3).All(PhraseCardVisible));i++)await Task.Delay(20);
            if(!nextPhrase.IsEffectivelyVisible||!nextPhrase.IsEnabled||previousPhrase.IsEnabled||
                !Steps().Take(3).All(PhraseCardVisible))
                throw new Exception("Studio phrase did not expose the first three rule roles and visible forward navigation.");
            for(int i=0;i<12&&!PhraseCardVisible(elseStep);i++)
            {
                if(!nextPhrase.IsEnabled)break;
                double beforeOffset=phraseScroll.Offset.X;
                Click(nextPhrase);
                for(int wait=0;wait<100&&phraseScroll.Offset.X<=beforeOffset;wait++)await Task.Delay(20);
                await Task.Delay(40);
                if(phraseScroll.Offset.X<=beforeOffset)throw new Exception("Forward phrase navigation did not advance.");
            }
            if(!PhraseCardVisible(elseStep)||!previousPhrase.IsEnabled||
                !Equals(Find<Grid>(window,"GraphStudioSelectedNode").Tag,timer)||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Overview arrows did not reveal the Else branch independently of selection or graph draft.");
            CaptureTestWindow(window,"studio-graph-rule-else-navigation");
            for(int i=0;i<12&&previousPhrase.IsEnabled;i++){Click(previousPhrase);await Task.Delay(50);}
            if(phraseScroll.Offset.X>1||!PhraseCardVisible(Steps()[0])||previousPhrase.IsEnabled)
                throw new Exception("Backward phrase navigation did not return to first authored event.");
            Click(yesStep);
            for(int i=0;i<100&&!PhraseCardVisible(yesStep);i++)await Task.Delay(20);
            if(!PhraseCardVisible(yesStep))throw new Exception("Selected action card was clipped by retained phrase scrolling.");
            if(yesStep.BorderBrush is not Avalonia.Media.ISolidColorBrush selectedBrush||
                selectedBrush.Color!=Avalonia.Media.Color.Parse("#FFC678")||
                yesStep.Content is not TextBlock selectedLabel||selectedLabel.FontWeight!=Avalonia.Media.FontWeight.SemiBold||
                ToolTip.GetTip(yesStep)?.ToString()?.Contains(yes.ToString("D"),StringComparison.Ordinal)!=true)
                throw new Exception("Selected rule step lost its exact link or visible selection.");
            var actionRole=Find<TextBlock>(window,"GraphStudioSelectedRole");
            if(!Equals(actionRole.Tag,yes)||actionRole.Text!="▶ "+EditorLocalization.Get("StudioGraphCardAction"))
                throw new Exception("Studio inspector role did not follow the exact action.");
            var linkedRole=Find<TextBlock>(window,"GraphInspectorObjectRole");
            var linkedCard=Find<Grid>(window,"GraphInspectorObjectCard");
            if(!Equals(linkedRole.Tag,door.Id)||linkedRole.Text!=EditorLocalization.Get("GraphInspectorLinkConnectedEventOwner")||
                !Equals(linkedCard.Tag,door.Id)||Find<Image>(linkedCard,"GraphInspectorObjectImage").Source is null||
                !Find<TextBlock>(window,"GraphInspectorSharedUnowned").IsEffectivelyVisible||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Selected shared action did not explain exact owner and unowned event paths without edits.");
            await Task.Delay(60);CaptureTestWindow(window,"studio-graph-linked-context");
            if (ToolTip.GetTip(rootPicker)?.ToString()?.Contains(timer.ToString("D"),StringComparison.Ordinal)!=true || !Equals(Steps()[0].Tag, timer))
                throw new Exception("Shared downstream node switched away from the explicitly chosen event.");
            Click(edit);
            await Task.Delay(50);
            if (canvas.IsEffectivelyVisible || phrase.IsEffectivelyVisible || zoomBar.IsEffectivelyVisible ||
                !Find<ComboBox>(window, "GraphRuleRoot").SelectedItem!.ToString()!.Contains(Short(timer)))
                throw new Exception("Rule edit did not open the same authored event.");
            // The two visible outcomes navigate exact branch occurrences, even when both paths
            // meet the same End node. Following the false path must not select the earlier true-path End.
            var outcomeRows=Find<ListBox>(window,"GraphRuleRows");
            var branchRow=outcomeRows.Items.OfType<ListBoxItem>().Single(row=>
                row.Tag is GraphRuleProjection.Step step&&step.Node==branch);
            outcomeRows.SelectedItem=branchRow;
            outcomeRows.ScrollIntoView(outcomeRows.SelectedIndex);
            await Task.Delay(80);
            window.UpdateLayout();
            Button Outcome(Guid id)=>branchRow.GetVisualDescendants().OfType<Button>().Single(button=>
                button.Name=="RuleOutcomeLink"&&Equals(button.Tag,id));
            var yesOutcome=Outcome(yes);
            var noOutcome=Outcome(end);
            if(yesOutcome.Content is not TextBlock yesCaption||!yesCaption.Text!.Contains("Открыть дверь")||
                noOutcome.Content is not TextBlock noCaption||!noCaption.Text!.StartsWith(ProjectItems.L("Нет","No"))||
                !yesCaption.Text!.StartsWith(ProjectItems.L("Да","Yes")))
                throw new Exception("Condition outcomes lost the actual action or branch labels.");
            CaptureTestWindow(window,"studio-graph-rule-outcomes");
            Click(yesOutcome);
            if(outcomeRows.SelectedItem is not ListBoxItem { Tag:GraphRuleProjection.Step truePath }||
                truePath.Node!=yes||truePath.Parent!=branch||truePath.Port!="true")
                throw new Exception("True outcome did not navigate to the exact authored branch.");
            // Select the condition again so its links are visible before following the other output.
            outcomeRows.SelectedItem=branchRow;
            outcomeRows.ScrollIntoView(outcomeRows.SelectedIndex);
            await Task.Delay(80);
            Click(Outcome(end));
            if(outcomeRows.SelectedItem is not ListBoxItem { Tag:GraphRuleProjection.Step falsePath }||
                falsePath.Node!=end||falsePath.Parent!=branch||falsePath.Port!="false"||
                falsePath.Kind!=GraphRuleProjection.StepKind.Reference||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("False outcome switched to a different occurrence or modified the authored graph.");
            outcomeRows.SelectedItem=outcomeRows.Items.OfType<ListBoxItem>().Single(row=>
                row.Tag is GraphRuleProjection.Step step&&step.Node==timer);
            Find<ToggleButton>(window, "GraphStudioGraphToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (!canvas.IsEffectivelyVisible || !phrase.IsEffectivelyVisible || !zoomBar.IsEffectivelyVisible || !Equals(Steps()[0].Tag, timer))
                throw new Exception("Returning to graph lost the combined rule.");
            Click(fit);
            await FitChecked(timer, branch, yes, end);
            for(int i=0;i<100&&(!PhraseCardVisible(Steps()[0])||phraseScroll.Offset.X>1);i++)await Task.Delay(20);
            if(!PhraseCardVisible(Steps()[0])||phraseScroll.Offset.X>1)
                throw new Exception("Returning from Rules clipped the first authored event in the phrase.");
            CaptureTestWindow(window, "studio-graph-rule");
            var frameSelection=Find<Button>(window,"GraphFrameSelectionButton");
            if(!frameSelection.IsEffectivelyVisible||!frameSelection.IsEnabled||!zoomBar.Children.Contains(frameSelection))
                throw new Exception("Studio selected-node zoom is not directly available.");
            Click(frameSelection);
            await Task.Delay(80);
            if(zoomValue.Text!="100%"||!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Studio selected-node frame did not restore readable zoom or changed graph.");
            CaptureTestWindow(window,"studio-graph-selection-zoom");
            Click(fit);
            await FitChecked(timer, branch, yes, end);
            Find<ToggleButton>(window, "GraphSidebarNavigationTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            Find<TextBox>(window, "FindGraphNodeText").Text = loose.ToString("D");
            await Task.Delay(80);
            window.GetVisualDescendants().OfType<Button>().Single(button => Equals(button.Content, EditorLocalization.Get("GraphFindGo")))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(50);
            if (ownerButton.IsEffectivelyVisible || ownerImage.Source is not null || edit.IsEnabled || fit.IsEnabled || rootPicker.SelectedItem is not null || Steps().Length != 0 ||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Disconnected graph node was assigned a false rule or navigation changed authored logic.");
            // The same declaration tree can live beside the graph or in the inspector's Navigation tab.
            window.Width = 1100;
            var dockToggle = Find<ToggleButton>(window, "GraphStructureDockToggle");
            for (int i=0; i<100 && !dockToggle.IsEnabled; i++) await Task.Delay(20);
            if (!dockToggle.IsEnabled) throw new Exception("Structure dock is not reachable at desktop width.");
            for(int i=0;i<100&&dockToggle.IsChecked!=true;i++)await Task.Delay(20);
            if(dockToggle.IsChecked!=true)throw new Exception("Studio did not default to the structure beside the graph where room is available.");
            for (int i=0; i<100 && !Find<Grid>(window,"GraphStructureDock").IsEffectivelyVisible; i++) await Task.Delay(20);
            var dock = Find<Grid>(window, "GraphStructureDock");
            // Visibility of the host changes synchronously, but the relocated Expander's
            // content presenter is arranged on a later layout pass. Wait for the real tree,
            // not just the host flag, before interacting with it or taking a screenshot.
            bool TreeReady() => dock.GetVisualDescendants().OfType<TreeView>()
                .Any(t=>t.Name=="GraphStructureTree"&&t.IsEffectivelyVisible&&t.Bounds.Width>20&&t.Bounds.Height>20&&
                    t.GetVisualAncestors().Contains(dock));
            for(int i=0;i<100&&!TreeReady();i++) await Task.Delay(20);
            if(!TreeReady())throw new Exception("Structure tree did not realize after reparent: "+
                string.Join(", ",dock.GetVisualDescendants().OfType<Control>().Select(c=>$"{c.GetType().Name}/{c.Name}/{c.IsEffectivelyVisible}/{c.Bounds}").Take(30)));
            var go=Find<Button>(window,"GraphStructureGo");
            bool EntireGoVisible()=>go.IsEffectivelyVisible && go.Bounds.Height>16 &&
                go.TranslatePoint(new Point(go.Bounds.Width,go.Bounds.Height),dock) is Point bottom &&
                bottom.X<=dock.Bounds.Width+1&&bottom.Y<=dock.Bounds.Height+1;
            for(int i=0;i<100&&!EntireGoVisible();i++)await Task.Delay(20);
            if(!EntireGoVisible())throw new Exception("Structure Go button was clipped by the fixed tree height.");
            var tree = Find<TreeView>(window, "GraphStructureTree");
            var filter = Find<TextBox>(window,"GraphStructureFilter");
            if (!dock.IsEffectivelyVisible || !tree.IsEffectivelyVisible || !tree.GetVisualAncestors().Contains(dock) ||
                !canvas.IsEffectivelyVisible || !Find<ToggleButton>(window,"GraphSidebarPropertiesTab").IsEffectivelyVisible)
                throw new Exception("Structure dock did not show the actual declaration tree next to the graph and inspector.");
            var rightTab=Find<ToggleButton>(window,"GraphSidebarDataTab");
            bool EntireInspectorVisible()=>rightTab.TranslatePoint(new Point(rightTab.Bounds.Width,rightTab.Bounds.Height),window) is Point edge &&
                edge.X<=Math.Min(window.ClientSize.Width,window.Bounds.Width)+1 && edge.Y<=window.ClientSize.Height+1;
            for(int i=0;i<100&&!EntireInspectorVisible();i++)await Task.Delay(20);
            if(!EntireInspectorVisible())throw new Exception("Opening structure clipped the right scope's tabs beyond the client window.");
            var events = tree.Items.OfType<TreeViewItem>().Single(x=>x.Name=="GraphStructureEvents");
            if (!events.IsExpanded || events.Items.Count != 2) throw new Exception("Dock did not show the authored events.");
            filter.Text="Ключи";
            await Task.Delay(50);
            var variables=tree.Items.OfType<TreeViewItem>().Single(x=>x.Name=="GraphStructureVariables");
            tree.SelectedItem=variables.Items.OfType<TreeViewItem>().Single();
            Click(Find<Button>(window,"GraphStructureGo"));
            await Task.Delay(50);
            if (!Equals(tree.SelectedItem, variables.Items.OfType<TreeViewItem>().Single()) ||
                Find<ToggleButton>(window,"GraphSidebarDataTab").IsChecked!=true)
                throw new Exception("Dock variable navigation did not open the actual data inspector.");
            // The focus mode expands the same canvas and restores the exact editor controls, not a second graph or inspector.
            var focus=Find<ToggleButton>(window,"GraphStudioFocusToggle");
            double regularCanvasWidth=canvas.Bounds.Width;
            var savedSelection=GraphJson.Serialize(window.ObjectScriptDocumentForSmoke);
            focus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&(dock.IsEffectivelyVisible||rightTab.IsEffectivelyVisible||canvas.Bounds.Width<regularCanvasWidth+100);i++)await Task.Delay(20);
            if(focus.IsChecked!=true||dockToggle.IsEnabled||dock.IsEffectivelyVisible||rightTab.IsEffectivelyVisible||
                canvas.Bounds.Width<regularCanvasWidth+100||!savedSelection.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Graph focus mode did not expand the same unmodified graph workspace.");
            CaptureTestWindow(window,"studio-graph-focus");
            focus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&(!TreeReady()||!rightTab.IsEffectivelyVisible||Math.Abs(canvas.Bounds.Width-regularCanvasWidth)>3);i++)await Task.Delay(20);
            if(focus.IsChecked==true||dockToggle.IsChecked!=true||!TreeReady()||!rightTab.IsEffectivelyVisible||Math.Abs(canvas.Bounds.Width-regularCanvasWidth)>3||
                filter.Text!="Ключи"||rightTab.IsChecked!=true||!savedSelection.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Graph focus mode did not restore the structure filter, inspector tab or draft.");
            window.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.F11});
            for(int i=0;i<100&&rightTab.IsEffectivelyVisible;i++)await Task.Delay(20);
            if(focus.IsChecked!=true||rightTab.IsEffectivelyVisible)throw new Exception("F11 did not enter graph focus.");
            window.RaiseEvent(new KeyEventArgs {RoutedEvent=InputElement.KeyDownEvent,Key=Key.F,KeyModifiers=KeyModifiers.Control});
            var searchTab=Find<ToggleButton>(window,"GraphSidebarNavigationTab");
            for(int i=0;i<100&&(!searchTab.IsEffectivelyVisible||searchTab.IsChecked!=true);i++)await Task.Delay(20);
            if(focus.IsChecked==true||!searchTab.IsEffectivelyVisible||searchTab.IsChecked!=true||
                !savedSelection.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Ctrl+F did not restore the navigation sidebar from focus mode.");
            filter.Text="";
            await Task.Delay(50);
            var eventRow=tree.Items.OfType<TreeViewItem>().Single(x=>x.Name=="GraphStructureEvents")
                .Items.OfType<TreeViewItem>().Single(x=>ToolTip.GetTip(x)?.ToString()?.Contains(timer.ToString("D"),StringComparison.Ordinal)==true);
            if(eventRow.Header is not TextBlock eventTitle||!eventTitle.Text!.Contains("Доступ по таймеру",StringComparison.Ordinal)||eventTitle.Text.Contains(Short(timer),StringComparison.Ordinal)||
                ScrollViewer.GetHorizontalScrollBarVisibility(tree)!=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled)
                throw new Exception("Unique structure captions should stay readable without a horizontal UUID scroll.");
            tree.SelectedItem=eventRow;
            Click(Find<Button>(window,"GraphStructureGo"));
            Find<ToggleButton>(window,"GraphSidebarPropertiesTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click(fit);
            await FitChecked(timer, branch, yes, end);
            CaptureTestWindow(window,"studio-graph-structure");
            dockToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<ToggleButton>(window,"GraphSidebarNavigationTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if (dock.IsEffectivelyVisible || !ReferenceEquals(tree,Find<TreeView>(window,"GraphStructureTree")) ||
                !tree.GetVisualAncestors().Contains(Find<Grid>(window,"GraphStructureHome")) ||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Returning structure to Navigation lost the tree or changed authored logic.");
            if(!Equals(ownerButton.Tag,door.Id)||!ownerButton.IsEffectivelyVisible)throw new Exception("Returning from the dock lost the exact rule owner.");
            Click(ownerButton);
            Window? objects = null;
            for(int i=0;i<100&&objects is null;i++)
            {
                objects=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                if(objects is null) await Task.Delay(20);
            }
            if(objects is null) throw new Exception("Object script workspace did not open.");
            try
            {
                await Task.Delay(100);
                var actualObjects=Find<ListBox>(objects,"ObjectScriptsObjects");
                var selectedTitle=Find<TextBlock>(objects,"ObjectScriptsSelectedTitle");
                var quick=Find<Grid>(objects,"ObjectScriptsQuickActions");
                var ready=Find<Button>(objects,"ObjectScriptReadyAttach");
                var mechanic=Find<Button>(objects,"MechanicRecipesButton");
                var recipe=Find<Button>(objects,"RuleRecipesButton");
                var custom=Find<Button>(objects,"ObjectScriptsNewRule");
                var details=Find<ScrollViewer>(objects,"ObjectScriptsDetailsScroll");
                bool AllQuickVisible()=>new[]{ready,mechanic,recipe,custom}.All(b=>
                    b.IsEffectivelyVisible && b.GetVisualAncestors().Contains(quick) &&
                    b.TranslatePoint(new Point(0,0),objects) is Point top &&
                    b.TranslatePoint(new Point(b.Bounds.Width,b.Bounds.Height),objects) is Point bottom &&
                    top.X>=0&&top.Y>=0&&bottom.X<=objects.ClientSize.Width+1&&bottom.Y<=objects.ClientSize.Height+1);
                if(selectedTitle.Text!=door.Name||!AllQuickVisible()||!ready.IsEnabled||!custom.IsEnabled)
                    throw new Exception("Object quick actions were not visible with the exact selected object.");
                var objectGrip=Find<GridSplitter>(objects,"StudioObjectNavigatorDivider");
                var objectCard=Find<Grid>(objects,"StudioObjectNavigatorOwner");
                var doorRow=actualObjects.GetVisualDescendants().OfType<Grid>()
                    .SingleOrDefault(row=>row.Name=="StudioObjectNavigatorRow"&&Equals(row.Tag,door.Id));
                if(!objectGrip.IsEffectivelyVisible||!Equals(objectCard.Tag,door.Id)||
                    ToolTip.GetTip(objectCard)?.ToString()?.Contains(door.Id.ToString("D"),StringComparison.Ordinal)!=true||
                    !objectCard.GetVisualDescendants().OfType<Image>().Any(image=>Equals(image.Tag,door.Id)&&image.Source is not null)||
                    doorRow is null||Find<TextBlock>(doorRow,"StudioObjectNavigatorName").Text!=door.Name||
                    ToolTip.GetTip(doorRow)?.ToString()?.Contains(door.Id.ToString("D"),StringComparison.Ordinal)!=true)
                    throw new Exception("Object navigator lost the actual owner preview or the readable exact object row.");
                var referenceKind=Find<ComboBox>(objects,"ObjectScriptsReferenceKind");
                var referenceRows=Find<ListBox>(objects,"ObjectScriptsReferences");
                var previewTitle=Find<TextBlock>(objects,"ObjectScriptsReferenceTitle");
                var rulePreview=Find<TextBlock>(objects,"ObjectScriptsReferencePreview");
                bool References(params Guid[] ids)=>referenceRows.Items.Count==ids.Length&&ids.All(id=>
                    referenceRows.Items.Cast<object>().Any(row=>row.ToString()!.Contains(Short(id))));
                if(!References(timer,linkedDoor)||referenceKind.SelectedIndex!=0)
                    throw new Exception("Object reference list lost the exact attached rule or the independent linked node.");
                referenceKind.SelectedIndex=1;
                await Task.Delay(50);
                if(!References(timer)||previewTitle.Text!=EditorLocalization.Get("ObjectScriptsAttachedReference")||
                    !rulePreview.Text!.Contains(EditorLocalization.Get("RuleElse"))||
                    !rulePreview.Text.Contains(ProjectItems.L("Да","Yes")+" →")||
                    !rulePreview.Text.Contains(ProjectItems.L("Нет","No")+" →")||
                    !Equals(Find<Button>(objects,"ObjectScriptsOpenGraph").Content,EditorLocalization.Get("RuleLookupOpen")))
                    throw new Exception("Attached rule group did not show the actual authored owner and both branches.");
                CaptureTestWindow(objects,"studio-object-attached");
                referenceKind.SelectedIndex=2;
                await Task.Delay(50);
                if(!References(linkedDoor)||previewTitle.Text!=EditorLocalization.Get("ObjectScriptsLinkedNode")||
                    !Find<Button>(objects,"ObjectScriptsOpenGraph").IsEnabled)
                    throw new Exception("Independent linked node was incorrectly classified as an attached rule.");
                referenceKind.SelectedIndex=0;
                actualObjects.SelectedIndex=1;
                await Task.Delay(50);
                if(selectedTitle.Text!=crate.Name||!AllQuickVisible()||
                    !Equals(Find<Grid>(objects,"StudioObjectNavigatorOwner").Tag,crate.Id))
                    throw new Exception("Quick actions and owner preview lost the selected object.");
                CaptureTestWindow(objects,"studio-object-mechanics");
                objects.Width=630;objects.Height=440;
                await Task.Delay(100);
                if(!AllQuickVisible()) throw new Exception("Primary object script actions left the small window.");
                Click(custom);
                var titleField=Find<TextBox>(objects,"RuleTitle");
                bool FormInView()=>details.Offset.Y>0&&titleField.TranslatePoint(new Point(0,0),details) is Point fieldTop&&
                    fieldTop.Y>=-1&&fieldTop.Y+titleField.Bounds.Height<=details.Viewport.Height+1;
                for(int i=0;i<100&&!FormInView();i++) await Task.Delay(20);
                if(!FormInView()) throw new Exception("Custom rule quick action did not navigate to the editable form.");
                Find<TextBox>(objects,"ObjectScriptsSearch").Text="не существующий объект";
                await Task.Delay(50);
                if(ready.IsEnabled||mechanic.IsEnabled||recipe.IsEnabled||custom.IsEnabled)
                    throw new Exception("Object quick actions targeted a hidden or missing object.");
            }
            finally { objects.Close(); }
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Object workspace navigation changed the authored graph.");

            // Open the existing event from its selected object without guessing a node in the raw graph.
            Click(ownerButton);
            Window? ruleObjects=null;
            for(int i=0;i<100&&ruleObjects is null;i++)
            {
                ruleObjects=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                if(ruleObjects is null)await Task.Delay(20);
            }
            if(ruleObjects is null)throw new Exception("Object rule workspace did not reopen.");
            try
            {
                var references=Find<ListBox>(ruleObjects,"ObjectScriptsReferences");
                references.SelectedItem=references.Items.Cast<object>().Single(row=>row.ToString()!.Contains(Short(timer)));
                Click(Find<Button>(ruleObjects,"ObjectScriptsOpenGraph"));
                for(int i=0;i<100&&ruleObjects.IsVisible;i++)await Task.Delay(20);
                await Task.Delay(80);
                if(!Find<ListBox>(window,"GraphRuleRows").IsEffectivelyVisible||
                    Find<ComboBox>(window,"GraphRuleOwnerFilter").SelectedItem?.ToString()?.Contains(door.Id.ToString("D"))!=true||
                    Find<ComboBox>(window,"GraphRuleRoot").SelectedItem?.ToString()?.Contains(Short(timer))!=true||
                    !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                    throw new Exception("Object choice did not reveal the exact owner and existing event in Rules.");
                // Global lookup must cross the selected object's filter instead of silently ignoring another rule.
                Click(Find<Button>(window,"OpenRuleLookup"));
                Window? crossRule=null;
                for(int i=0;i<100&&crossRule is null;i++)
                {
                    crossRule=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="RuleLookup");
                    if(crossRule is null)await Task.Delay(20);
                }
                if(crossRule is null)throw new Exception("Global lookup did not open.");
                try
                {
                    Find<TextBox>(crossRule,"RuleLookupText").Text=start.ToString("D");
                    var hits=Find<ListBox>(crossRule,"RuleLookupResults");
                    // Avalonia dispatches TextChanged after the current event; wait for the real filtered results.
                    for(int i=0;i<100&&(hits.ItemCount!=1||hits.SelectedIndex!=0);i++)await Task.Delay(20);
                    if(hits.ItemCount!=1||hits.SelectedIndex!=0)
                        throw new Exception("Exact global event was hidden by the current object's scope.");
                    Click(Find<Button>(crossRule,"OpenFoundRule"));
                    await Task.Delay(80);
                    if(Find<ComboBox>(window,"GraphRuleRoot").SelectedItem?.ToString()?.Contains(Short(start))!=true||
                        !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                        throw new Exception("Global lookup failed to reveal the exact event outside the current owner filter.");
                }
                finally{if(crossRule.IsVisible)crossRule.Close();}
                Click(Find<ToggleButton>(window,"GraphStudioGraphToggle"));
                await Task.Delay(50);
                rootPicker.SelectedItem=rootPicker.Items.Cast<object>().Single(item=>item.ToString()!.Contains(door.Name,StringComparison.Ordinal));
                await Task.Delay(50);
            }
            finally{if(ruleObjects.IsVisible)ruleObjects.Close();}

            // The common function catalog preserves the exact package identity while browsing and cancelling.
            bool functionWasFavorite=false;
            Click(Find<Button>(window,"GraphFunctionLibrary"));
            Window? functionCatalog=null;
            for(int i=0;i<100&&functionCatalog is null;i++)
            {
                functionCatalog=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphFunctionLibraryDialog");
                if(functionCatalog is null)await Task.Delay(20);
            }
            if(functionCatalog is null)throw new Exception("Studio function catalog did not open.");
            try
            {
                await Task.Delay(80);
                var functionSearch=Find<TextBox>(functionCatalog,"GraphFunctionLibrarySearch");
                var functionList=Find<ListBox>(functionCatalog,"GraphFunctionLibraryPicker");
                var functionTitle=Find<TextBlock>(functionCatalog,"StudioFunctionTitle");
                var functionInfo=Find<TextBlock>(functionCatalog,"GraphFunctionLibraryInfo");
                var functionImport=Find<Button>(functionCatalog,"GraphFunctionLibraryImportCall");
                if(functionList.ItemCount<60||!Find<GridSplitter>(functionCatalog,"StudioFunctionDivider").IsEffectivelyVisible||
                    !functionImport.Classes.Contains("primary")||!functionImport.IsEnabled)
                    throw new Exception("Studio function catalog lost the ready library, divider or direct insertion.");
                int readyFunctionCount=functionList.ItemCount;
                functionSearch.Text="не существующая функция";
                await Task.Delay(50);
                if(functionList.ItemCount!=0||functionImport.IsEnabled)throw new Exception("Empty function search retained a stale insertion.");
                functionSearch.Text=EditorLocalization.Get("GraphRecipeWrap");
                await Task.Delay(80);
                if(functionList.ItemCount<1||!functionImport.IsEnabled||!functionTitle.Text!.Contains(EditorLocalization.Get("GraphRecipeWrap"))||
                    !functionInfo.Text!.Contains(EditorLocalization.Get("GraphFunctionLibraryInputs"))||
                    Find<TextBlock>(functionCatalog,"GraphFunctionLibraryCount").Text!=EditorLocalization.Format("StudioFunctionCatalogCount",functionList.ItemCount,readyFunctionCount)||
                    !Find<StackPanel>(functionCatalog,"GraphFunctionLibraryFlow").IsEffectivelyVisible)
                    throw new Exception("Studio function catalog did not show the selected ready package and exact preview.");
                var inputsFilter=Find<ComboBox>(functionCatalog,"GraphFunctionLibraryInputFilter");
                var resultFilter=Find<ComboBox>(functionCatalog,"GraphFunctionLibraryResultFilter");
                var fitsFilter=Find<CheckBox>(functionCatalog,"GraphFunctionLibraryFitsOnly");
                var independentFilter=Find<CheckBox>(functionCatalog,"GraphFunctionLibraryIndependentOnly");
                async Task UntilFunction(Func<bool> done,string error)
                {
                    for(int i=0;i<200;i++){if(done())return;await Task.Delay(20);}
                    throw new Exception(error);
                }
                functionSearch.Text="GraphRecipeWrap";
                await UntilFunction(()=>functionList.ItemCount==1&&functionImport.IsEnabled&&
                    functionTitle.Text?.Contains(EditorLocalization.Get("GraphRecipeWrap"))==true,
                    "Stable ready-function identifier did not select the wrap package.");
                inputsFilter.SelectedIndex=1;
                await UntilFunction(()=>functionList.ItemCount==0&&!functionImport.IsEnabled,"No-input filter retained a function with two inputs.");
                inputsFilter.SelectedIndex=3;resultFilter.SelectedIndex=1;
                await UntilFunction(()=>functionList.ItemCount==0&&!functionImport.IsEnabled,"No-result filter retained a function with one output.");
                resultFilter.SelectedIndex=2;fitsFilter.IsChecked=true;independentFilter.IsChecked=true;
                var ready=GraphFunctionRecipeCatalog.CreateSnapshot(GraphFunctionRecipeCatalog.Group.Basic);
                var wrap=new SceneGraphDraft(ready.Document,[]).LocalFunctions().Single(f=>f.Name==EditorLocalization.Get("GraphRecipeWrap"));
                var captured=GraphFunctionPackage.Capture(ready.Document,wrap.Id);
                var existing=window.ObjectScriptDocumentForSmoke;
                string expectedQuota=EditorLocalization.Format("GraphFunctionLibraryQuota",
                    existing.Functions.Length,captured.Functions.Length,GraphFunction.MaxFunctions,
                    existing.Nodes.Length,captured.Nodes.Length,GraphCompiler.MaxGraphNodes,
                    existing.Connections.Length,captured.Connections.Length,GraphCompiler.MaxGraphConnections);
                await UntilFunction(()=>functionList.ItemCount==1&&functionImport.IsEnabled&&
                    Find<TextBlock>(functionCatalog,"GraphFunctionLibraryQuota").Text?.Contains(expectedQuota)==true&&
                    Find<TextBlock>(functionCatalog,"GraphFunctionLibraryQuota").IsEffectivelyVisible&&
                    functionList.GetVisualDescendants().OfType<TextBlock>().Any(x=>x.IsEffectivelyVisible&&x.Bounds.Width>0&&
                        x.Text?.Contains(EditorLocalization.Format("GraphFunctionLibraryRowSignature",2,1))==true),
                    "Exact signature, dependencies and import quota did not match the ready wrap package.");
                await Task.Delay(150);CaptureTestWindow(functionCatalog,"studio-functions-signature-quota");
                inputsFilter.SelectedIndex=0;resultFilter.SelectedIndex=0;fitsFilter.IsChecked=false;independentFilter.IsChecked=false;
                await UntilFunction(()=>functionList.ItemCount>0&&functionImport.IsEnabled,"Resetting signature filters did not restore the ready package.");
                var functionFavorite=Find<Button>(functionCatalog,"GraphFunctionLibraryFavorite");
                var onlyFavorites=Find<CheckBox>(functionCatalog,"GraphFunctionLibraryFavoritesOnly");
                var librarySource=Find<ComboBox>(functionCatalog,"GraphFunctionLibrarySource");
                functionWasFavorite=Equals(functionFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove"));
                if(!functionFavorite.IsEnabled||!onlyFavorites.IsEffectivelyVisible)throw new Exception("Ready function favorite controls are unavailable.");
                if(!functionWasFavorite)Click(functionFavorite);
                onlyFavorites.IsChecked=true;
                var allReadySource=librarySource.SelectedItem;
                string firstRow=functionList.SelectedItem?.ToString()??"";
                if(!firstRow.StartsWith("★ ",StringComparison.Ordinal)||
                    !Equals(functionFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove")))
                    throw new Exception("Ready function could not be favorited.");
                // Each source creates new function UUIDs. The same stable recipe key must survive the change.
                librarySource.SelectedItem=librarySource.Items.Cast<object>().Single(item=>
                    item.ToString()==EditorLocalization.Get("GraphFunctionLibraryBuiltIn"));
                functionSearch.Text="GraphRecipeWrap";
                await Task.Delay(60);
                if(functionList.ItemCount!=1||functionList.SelectedItem?.ToString()?.StartsWith("★ ",StringComparison.Ordinal)!=true||
                    !functionTitle.Text!.Contains(EditorLocalization.Get("GraphRecipeWrap")))
                    throw new Exception("Favorite did not follow the exact built-in recipe across fresh source UUIDs.");
                librarySource.SelectedItem=librarySource.Items.Cast<object>().Single(item=>
                    item.ToString()==EditorLocalization.Get("GraphFunctionLibraryCurrent"));
                if(functionFavorite.IsVisible||onlyFavorites.IsVisible)
                    throw new Exception("Local authored functions were incorrectly offered ready-catalog favorites.");
                librarySource.SelectedItem=allReadySource;
                functionSearch.Text=EditorLocalization.Get("GraphRecipeWrap");onlyFavorites.IsChecked=false;
                await Task.Delay(80);
                if(!functionImport.IsEnabled||!Equals(functionFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove")))
                    throw new Exception("Returning to all ready functions lost the favorite or package.");
                CaptureTestWindow(functionCatalog,"studio-functions-catalog");
                Click(Find<Button>(functionCatalog,"GraphFunctionLibraryTest"));
                Window? tester=null;
                for(int i=0;i<100&&tester is null;i++)
                {
                    tester=functionCatalog.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphFunctionTestDialog");
                    if(tester is null)await Task.Delay(20);
                }
                if(tester is null)throw new Exception("Isolated function preview did not open.");
                try
                {
                    await Task.Delay(60);
                    var first=Find<TextBox>(tester,"GraphFunctionTestInput0");
                    var second=Find<TextBox>(tester,"GraphFunctionTestInput1");
                    var firstDefault=first.Text;var secondDefault=second.Text;
                    var run=Find<Button>(tester,"GraphFunctionTestRun");
                    var report=Find<TextBlock>(tester,"GraphFunctionTestReport");
                    first.Text="-1";second.Text="4";Click(run);
                    if(!run.Classes.Contains("primary")||
                        !Find<GridSplitter>(tester,"StudioFunctionTestDivider").IsEffectivelyVisible||
                        !report.Text!.Contains(EditorLocalization.Get("GraphRecipeResult")+" = 3"))
                        throw new Exception("Isolated Studio function preview did not show the actual result.");
                    await Task.Delay(50);
                    CaptureTestWindow(tester,"studio-function-test");
                    Click(Find<Button>(tester,"StudioFunctionTestDefaults"));
                    if(first.Text!=firstDefault||second.Text!=secondDefault||report.Text!=EditorLocalization.Get("GraphFunctionTestReady"))
                        throw new Exception("Restoring function preview defaults changed values or retained a stale result.");
                }
                finally{tester.Close();}

            }
            finally{functionCatalog.Close();}
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Browsing the function catalog changed the authored scene graph.");

            // The same favorite is directly available on a connected rule route, not just in the separate library.
            Click(edit);await Task.Delay(50);
            var activeRuleRows=Find<ListBox>(window,"GraphRuleRows");
            activeRuleRows.SelectedItem=activeRuleRows.Items.OfType<ListBoxItem>().Single(item=>
                item.Tag is GraphRuleProjection.Step step&&step.Node==timer);
            await Task.Delay(50);Click(Find<Button>(window,"GraphRuleInsertAfter"));
            Window? readyPalette=null;
            for(int i=0;i<100&&readyPalette is null;i++)
            {
                readyPalette=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphQuickAddWindow");
                if(readyPalette is null)await Task.Delay(20);
            }
            if(readyPalette is null)throw new Exception("Connected favorite function palette did not open.");
            try
            {
                await Task.Delay(60);
                var readyCategory=Find<ComboBox>(readyPalette,"GraphQuickAddCategory");
                readyCategory.SelectedItem=readyCategory.Items.Cast<object>().Single(item=>item.ToString()==EditorLocalization.Get("GraphFavorites"));
                Find<TextBox>(readyPalette,"GraphQuickAddSearch").Text="GraphRecipeWrap";
                var readyResults=Find<ListBox>(readyPalette,"GraphQuickAddResults");
                var readyFavorite=Find<Button>(readyPalette,"StudioQuickAddFavorite");
                await Task.Delay(80);
                if(readyResults.ItemCount!=1||!Find<Button>(readyPalette,"GraphQuickAddConfirm").IsEnabled||
                    !Equals(readyFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove")))
                    throw new Exception("Connected palette did not share ready recipe favorites.");
                CaptureTestWindow(readyPalette,"studio-functions-favorite-connected");
                if(!functionWasFavorite)
                {
                    Click(readyFavorite);
                    if(readyResults.ItemCount!=0||Find<Button>(readyPalette,"GraphQuickAddConfirm").IsEnabled)
                        throw new Exception("Removing the favorite retained a stale connected insertion.");
                }
            }
            finally{readyPalette.Close();}
            Find<ToggleButton>(window,"GraphStudioGraphToggle").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Favoriting a ready function changed the graph.");

            // Creation is on the same declaration surface: only the selected declaration type is offered.
            if (dockToggle.IsChecked!=true) dockToggle.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&!TreeReady();i++) await Task.Delay(20);
            if(!TreeReady())throw new Exception("Structure creation panel is not arranged.");
            var create=Find<Button>(window,"GraphStructureCreate");
            async Task ChooseCreation(string item)
            {
                Click(create);
                var menu=create.ContextMenu??throw new Exception("Missing declaration creation menu.");
                for(int i=0;i<100&&!menu.IsOpen;i++) await Task.Delay(20);
                if(!menu.IsOpen)throw new Exception("Declaration creation menu did not open.");
                var selected=menu.Items.OfType<MenuItem>().Single(m=>m.Name==item);
                selected.RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                if(menu.IsOpen)menu.Close();
            }
            async Task<Window> EventPicker()
            {
                await ChooseCreation("GraphStructureNewEvent");
                for(int i=0;i<100;i++)
                {
                    if(window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphQuickAddWindow") is {} picker &&
                       picker.GetVisualDescendants().OfType<ListBox>().Any(x=>x.Name=="GraphQuickAddResults"))return picker;
                    await Task.Delay(20);
                }
                throw new Exception("Structure event picker did not open.");
            }
            var eventPicker=await EventPicker();
            var eventCategory=Find<ComboBox>(eventPicker,"GraphQuickAddCategory");
            var eventSearch=Find<TextBox>(eventPicker,"GraphQuickAddSearch");
            var eventList=Find<ListBox>(eventPicker,"GraphQuickAddResults");
            if(eventCategory.IsEnabled||eventCategory.Items.Count!=1||eventList.ItemCount<2)
                throw new Exception("Independent event creation did not restrict the palette to events.");
            eventSearch.Text=GraphNodeTypes.Message;
            if(eventList.ItemCount!=0)throw new Exception("Event picker offered a non-event action.");
            eventSearch.Text="при нажатии клавиши";
            if(Find<TextBlock>(eventPicker,"StudioQuickAddTitle").Text!=GraphEditorWindow.NodeLabel(GraphNodeTypes.KeyDown))
                throw new Exception("Search by trigger intent did not select the key press event.");
            eventSearch.Text=GraphNodeTypes.Timer;
            if(eventList.ItemCount!=1)throw new Exception("Event picker did not find the exact timer type.");
            bool TimerRowVisible()=>eventList.GetVisualDescendants().OfType<Grid>()
                .Any(row=>row.Name=="StudioQuickAddRow"&&Equals(row.Tag,GraphNodeTypes.Timer)&&row.IsEffectivelyVisible&&row.Bounds.Height>16);
            bool TimerDetailsVisible()=>Find<TextBlock>(eventPicker,"StudioQuickAddRole").Bounds.Height>=18&&
                Find<TextBlock>(eventPicker,"GraphQuickAddDetails").Bounds.Height>=65;
            for(int i=0;i<100&&(!TimerRowVisible()||!TimerDetailsVisible());i++)await Task.Delay(20);
            if(!TimerRowVisible()||!TimerDetailsVisible()||!Find<GridSplitter>(eventPicker,"StudioQuickAddDivider").IsEffectivelyVisible||
                Find<TextBlock>(eventPicker,"StudioQuickAddTitle").Text!=GraphEditorWindow.NodeLabel(GraphNodeTypes.Timer)||
                Find<TextBlock>(eventPicker,"StudioQuickAddRole").Text!="⚡ "+EditorLocalization.Get("StudioGraphCardEvent")||
                !Find<Button>(eventPicker,"GraphQuickAddConfirm").Classes.Contains("primary"))
                throw new Exception("Studio event palette did not show the actual timer, role or primary action.");
            await Task.Delay(80); // Capture the settled selected role and complete compiler-port description.
            var favorite=Find<Button>(eventPicker,"StudioQuickAddFavorite");
            var favoriteBefore=favorite.Content;
            if(!favorite.IsEnabled)throw new Exception("Timer type could not be favorited from the event palette.");
            Click(favorite);
            if(Equals(favorite.Content,favoriteBefore)||!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Quick palette favorite did not toggle or changed authored logic.");
            for(int i=0;i<100&&!TimerRowVisible();i++)await Task.Delay(20);
            if(!TimerRowVisible())throw new Exception("Favorite toggle did not restore the realized result row.");
            await Task.Delay(50);CaptureTestWindow(eventPicker,"studio-structure-event-favorite");
            Click(favorite);
            if(!Equals(favorite.Content,favoriteBefore))throw new Exception("Quick palette favorite could not be restored.");
            CaptureTestWindow(eventPicker,"studio-structure-event");
            Click(Find<Button>(eventPicker,"GraphQuickAddCancel"));
            await Task.Delay(100);
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Cancelling independent event creation changed authored logic.");
            eventPicker=await EventPicker();
            Find<TextBox>(eventPicker,"GraphQuickAddSearch").Text=GraphNodeTypes.Timer;
            eventPicker.UpdateLayout();
            var ticksBox=Find<TextBox>(eventPicker,"GraphStepNumber");
            ticksBox.Text="0";
            if(Find<Button>(eventPicker,"GraphQuickAddConfirm").IsEnabled)
                throw new Exception("Invalid timer interval was accepted.");
            ticksBox.Text="120";
            Find<CheckBox>(eventPicker,"GraphStepFlag").IsChecked=false;
            Click(Find<Button>(eventPicker,"GraphQuickAddConfirm"));
            await Task.Delay(100);
            var withEvent=window.ObjectScriptDocumentForSmoke;
            var configuredTimer=withEvent.Nodes.Single(n=>!ownedGraph.Nodes.Any(old=>old.Id==n.Id));
            if(configuredTimer.Properties["interval_ticks"].GetInt32()!=120||configuredTimer.Properties["repeat"].GetBoolean())
                throw new Exception("Timer settings were lost during creation.");
            if(withEvent.Events.Length!=ownedGraph.Events.Length+1||
                withEvent.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.Timer)!=ownedGraph.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.Timer)+1||
                withEvent.Connections.Length!=ownedGraph.Connections.Length)
                throw new Exception("Independent event creation changed existing routes or did not add the timer.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Event creation did not undo as one transaction.");
            // The same creation path exposes a global shared-value event and its exact key/condition.
            eventPicker=await EventPicker();
            Find<TextBox>(eventPicker,"GraphQuickAddSearch").Text=GraphNodeTypes.SessionIntChanged;
            if(Find<ListBox>(eventPicker,"GraphQuickAddResults").ItemCount!=1)
                throw new Exception("Shared-value event missing from the event palette.");
            Click(Find<Button>(eventPicker,"GraphQuickAddConfirm"));
            for(int i=0;i<100&&!window.GetVisualDescendants().OfType<ComboBox>().Any(c=>c.Name=="GraphSessionWatchDirection");i++)await Task.Delay(20);
            var withWatch=window.ObjectScriptDocumentForSmoke;
            var watch=withWatch.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.SessionIntChanged);
            if(withWatch.Events.Length!=ownedGraph.Events.Length+1||SceneGraphDraft.ObjectRuleOwners(withWatch).ContainsKey(watch.Id))
                throw new Exception("Global watch acquired a rule owner or replaced another event.");
            var watchKey=Find<TextBox>(window,"GraphSessionKeyInput");
            var direction=Find<ComboBox>(window,"GraphSessionWatchDirection");
            var threshold=Find<TextBox>(window,"GraphSessionWatchThreshold");
            if(threshold.IsVisible||direction.Items.Count!=5)throw new Exception("Unexpected initial shared watch fields.");
            watchKey.Text="Space";direction.SelectedIndex=3;threshold.Text="7";
            for(int i=0;i<100&&!threshold.IsVisible;i++)await Task.Delay(20);
            if(!threshold.IsVisible)throw new Exception("Crossing threshold is hidden.");
            Click(Find<Button>(window,"GraphApplyProperties"));
            var configured=window.ObjectScriptDocumentForSmoke;
            var authoredWatch=configured.Nodes.Single(n=>n.Id==watch.Id);
            if(SceneGraphDraft.ReadValue(authoredWatch,"key")!="Space"||authoredWatch.Properties["change_direction"].GetInt32()!=3||
                authoredWatch.Properties["watch_threshold"].GetInt32()!=7)
                throw new Exception("Shared event did not retain authored key and threshold.");
            var usage=SceneSessionKeyCatalog.Collect(configured,SceneHud.Read(scene),scene.Entities).Single(k=>k.Key=="Space");
            if(usage.GraphReads!=1||usage.GraphWrites!=0)throw new Exception("Shared watch is not counted as a read.");
            await Task.Delay(80);CaptureTestWindow(window,"studio-graph-session-watch");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!GraphJson.Serialize(withWatch).SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Shared event settings did not undo once.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Shared event creation did not undo once.");
            await ChooseCreation("GraphStructureNewFunction");
            await Task.Delay(80);
            var withFunction=window.ObjectScriptDocumentForSmoke;
            if(withFunction.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.FunctionEntry)!=ownedGraph.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.FunctionEntry)+1||
               withFunction.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction)!=ownedGraph.Nodes.Count(n=>n.NodeTypeId==GraphNodeTypes.ReturnFunction)+1)
                throw new Exception("Structure function creation did not add the common complete skeleton.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Function skeleton did not undo as one transaction.");
            await ChooseCreation("GraphStructureNewVariable");
            await Task.Delay(100);
            var variableName=Find<TextBox>(window,"GraphVariableNameField");
            var variableInitial=Find<TextBox>(window,"GraphVariableInitialField");
            if(Find<ToggleButton>(window,"GraphSidebarDataTab").IsChecked!=true ||
                !variableName.IsEffectivelyVisible || !string.IsNullOrEmpty(variableName.Text) || variableInitial.Text!="0" ||
                !original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("New variable did not open a clean form without mutating the graph.");
            variableName.Text="Новая переменная";variableInitial.Text="7";
            Click(Find<Button>(window,"GraphAddVariableButton"));
            var withVariable=window.ObjectScriptDocumentForSmoke;
            if(withVariable.Variables.Length!=ownedGraph.Variables.Length+1||
                !withVariable.Variables.Any(v=>v.Name=="Новая переменная"&&v.DefaultValue?.ToString()=="7"))
                throw new Exception("Common variable editor did not add the requested variable.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Variable creation did not undo as one transaction.");

            // Exercise the keyboard alternative to dropping a variable and the same atomic edit used by drag.
            var variableSource=Find<ComboBox>(window,"GraphVariableSource");
            variableSource.SelectedIndex=0;
            Click(Find<Button>(window,"GraphVariableOperation"));
            await Task.Delay(120);
            var operationWindow=window.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GraphVariableOperationWindow");
            var operationType=Find<ComboBox>(operationWindow,"VariableOperationType");
            var operationValue=Find<TextBox>(operationWindow,"VariableOperationValue");
            var operationApply=Find<Button>(operationWindow,"VariableOperationApply");
            operationType.SelectedItem=GraphEditorWindow.NodeLabel(GraphNodeTypes.DivideInt);
            operationValue.Text="0";
            if(operationApply.IsEnabled)throw new Exception("Variable operation accepted a literal zero divisor.");
            operationType.SelectedItem=GraphEditorWindow.NodeLabel(GraphNodeTypes.AddInt);
            operationValue.Text="17";
            if(!operationApply.IsEnabled)throw new Exception("A valid addition was unavailable.");
            Click(operationApply);
            await Task.Delay(120);
            var operationGraph=window.ObjectScriptDocumentForSmoke;
            var createdOperation=operationGraph.Nodes.Single(n=>!ownedGraph.Nodes.Any(old=>old.Id==n.Id));
            if(createdOperation.NodeTypeId!=GraphNodeTypes.AddInt||SceneGraphDraft.ReadId(createdOperation,"variable_id")!=counter||
                !SceneGraphDraft.TryReadInlineLiteral(createdOperation,out int deltaValue)||deltaValue!=17)
                throw new Exception("Variable operation lost the selected UUID or literal.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Variable operation did not undo in one step.");
            var isolatedOperation=new SceneGraphDraft(ownedGraph,[],sceneEntities:[door.Id,crate.Id]);
            var insertedOperation=isolatedOperation.AddVariableOperation(counter,GraphNodeTypes.SetInt,0,counter,
                new GraphPosition{X=120,Y=440},(start,"out"));
            if(SceneGraphDraft.ReadId(isolatedOperation.Find(insertedOperation)!,"operand_variable_id")!=counter||
                !isolatedOperation.Document.Connections.Any(e=>e.FromNodeId==insertedOperation&&e.ToNodeId==branch))
                throw new Exception("Variable insertion lost operand or downstream connection.");

            // The card menu uses the same slot review as dropping a variable onto the existing node.
            Window? bindingWindow=null;
            async Task<Window> OpenVariableBinding()
            {
                Card(branch).ContextMenu!.Items.OfType<MenuItem>().Single(item=>item.Name=="GraphVariableBindCard")
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                for(int i=0;i<180;i++)
                {
                    bindingWindow=window.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphVariableBindingWindow");
                    if(bindingWindow is not null)return bindingWindow;await Task.Delay(20);
                }
                throw new Exception("Variable binding review did not open.");
            }
            try
            {
                var review=await OpenVariableBinding();
                Find<ComboBox>(review,"GraphVariableBindingVariable").SelectedItem=Find<ComboBox>(review,"GraphVariableBindingVariable").Items.Cast<object>()
                    .Single(item=>item.ToString()!.EndsWith("["+counter.ToString("N")[..8]+"]",StringComparison.Ordinal));
                var slots=Find<ListBox>(review,"GraphVariableBindingSlots");
                slots.SelectedItem=slots.Items.OfType<SceneGraphDraft.VariableDropSlot>().Single(slot=>slot.Field=="operand_variable_id");
                Click(Find<Button>(review,"GraphVariableBindingCancel"));
                for(int i=0;i<180&&review.IsVisible;i++)await Task.Delay(20);
                if(review.IsVisible||!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                    throw new Exception("Cancelled variable binding mutated the draft.");
                await Task.Delay(50); // Allow the cancelled modal continuation to release its pending guard.
                review=await OpenVariableBinding();
                Find<ComboBox>(review,"GraphVariableBindingVariable").SelectedItem=Find<ComboBox>(review,"GraphVariableBindingVariable").Items.Cast<object>()
                    .Single(item=>item.ToString()!.EndsWith("["+counter.ToString("N")[..8]+"]",StringComparison.Ordinal));
                slots=Find<ListBox>(review,"GraphVariableBindingSlots");
                slots.SelectedItem=slots.Items.OfType<SceneGraphDraft.VariableDropSlot>().Single(slot=>slot.Field=="operand_variable_id");
                var confirmBinding=Find<Button>(review,"GraphVariableBindingApply");
                if(!confirmBinding.IsEnabled)throw new Exception("Operand slot was not available.");
                var beforeBinding=window.ObjectScriptDocumentForSmoke;
                Click(confirmBinding);
                for(int i=0;i<180&&ReferenceEquals(beforeBinding,window.ObjectScriptDocumentForSmoke);i++)await Task.Delay(20);
                var afterBinding=window.ObjectScriptDocumentForSmoke;
                var updatedBranch=afterBinding.Nodes.Single(n=>n.Id==branch);
                if(review.IsVisible||SceneGraphDraft.ReadId(updatedBranch,"operand_variable_id")!=counter||
                    SceneGraphDraft.ReadId(updatedBranch,"variable_id")!=counter||updatedBranch.Properties.ContainsKey("value")||
                    !ReferenceEquals(beforeBinding.Connections,afterBinding.Connections)||
                    beforeBinding.Nodes.Length!=afterBinding.Nodes.Length||
                    beforeBinding.Nodes.Where(n=>n.Id!=branch).Any(n=>!ReferenceEquals(n,afterBinding.Nodes.Single(v=>v.Id==n.Id))))
                    throw new Exception("Variable binding changed node identity, unrelated data or execution flow.");
                Click(Find<Button>(window,"GraphUndoButton"));
                if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                    throw new Exception("Variable binding was not a single undo.");
            }
            finally{if(bindingWindow?.IsVisible==true)bindingWindow.Close();}
            // Existing function mappings remain independent when changing only one reviewed input.
            var dropRecipes=GraphFunctionRecipeCatalog.CreateSnapshot(GraphFunctionRecipeCatalog.Group.Basic);
            var dropDraft=new SceneGraphDraft(dropRecipes.Document,[]);
            var dropFunction=dropDraft.LocalFunctions().Single(f=>dropRecipes.Keys[f.Id]=="GraphRecipeWrap");
            Guid dropVariable=dropDraft.AddVariable("Drop variable",3),dropResult=dropDraft.AddVariable("Drop result",0);
            Guid dropCall=dropDraft.AddNode(GraphNodeTypes.CallFunction,3000,3000,dropFunction.Id);
            dropDraft.SetFunctionCall(dropCall,dropFunction.Id,new Dictionary<Guid,System.Text.Json.JsonElement>{
                {dropFunction.Inputs[0].Id,System.Text.Json.JsonSerializer.SerializeToElement(4)},
                {dropFunction.Inputs[1].Id,System.Text.Json.JsonSerializer.SerializeToElement(11)}},
                new Dictionary<Guid,Guid>{{dropFunction.Outputs[0].Id,dropResult}});
            var dropBefore=dropDraft.Document;
            var dropSlot=dropDraft.VariableDropSlots(dropCall,dropVariable).Single(slot=>slot.Parameter==dropFunction.Inputs[0].Id);
            if(!dropDraft.BindVariableDrop(dropBefore,dropCall,dropVariable,dropSlot)||
                SceneGraphDraft.ReadCallBinding(dropDraft.Find(dropCall)!,"inputs",dropFunction.Inputs[0].Id).GetGuid()!=dropVariable||
                SceneGraphDraft.ReadCallBinding(dropDraft.Find(dropCall)!,"inputs",dropFunction.Inputs[1].Id).GetInt32()!=11||
                SceneGraphDraft.ReadCallBinding(dropDraft.Find(dropCall)!,"outputs",dropFunction.Outputs[0].Id).GetGuid()!=dropResult)
                throw new Exception("Variable binding rewrote another function mapping.");
            // Exercise the real card menu, staged changes, saturation, cancellation and history.
            async Task<TextBox> TimerField()
            {
                var menu=Card(timer).ContextMenu!;
                menu.Items.OfType<MenuItem>().Single(item=>Equals(item.Header,EditorLocalization.Get("GraphSessionLiteralEdit")))
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                // The card menu posts its editor creation to the dispatcher. Wait for the actual
                // control instead of assuming it appears within one fixed wall-clock delay.
                for(int i=0;i<200;i++)
                {
                    var field=Card(timer).GetVisualDescendants().OfType<TextBox>().SingleOrDefault(x=>x.Name=="InlineNodeLiteral");
                    if(field is { IsEffectivelyVisible:true })return field;
                    await Task.Delay(25);
                }
                throw new Exception("Timer inline editor did not appear after the card menu action.");
            }
            static void PressNumber(TextBox field,Key key,KeyModifiers modifiers=KeyModifiers.None)=>
                field.RaiseEvent(new KeyEventArgs{RoutedEvent=InputElement.KeyDownEvent,Key=key,KeyModifiers=modifiers});
            Click(Find<Button>(Card(timer),"GraphEditNumber"));
            var directField=Find<TextBox>(Card(timer),"InlineNodeLiteral");
            directField.Text="17";
            PressNumber(directField,Key.Escape);
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Cancelling the visible number editor changed the graph.");
            var ticksField=await TimerField();
            ticksField.Text="2147483647";
            PressNumber(ticksField,Key.Up);
            if(ticksField.Text!="2147483647")throw new Exception("Inline step overflowed Int32.");
            PressNumber(ticksField,Key.Escape);
            ticksField=await TimerField();
            Click(Find<Button>(Card(timer),"InlineNodeLiteralPlus"));
            PressNumber(ticksField,Key.Up,KeyModifiers.Control);
            PressNumber(ticksField,Key.Down,KeyModifiers.Shift);
            if(ticksField.Text!="93"||!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception($"Inline timer expected 93, got {ticksField.Text}. Graph changes before Enter are forbidden.");
            PressNumber(ticksField,Key.Enter);
            if(!SceneGraphDraft.TryReadInlineLiteral(window.ObjectScriptDocumentForSmoke.Nodes.Single(x=>x.Id==timer),out int stagedTicks)||stagedTicks!=93)
                throw new Exception("Inline timer commit failed.");
            Click(Find<Button>(window,"GraphUndoButton"));
            if(!original.SequenceEqual(GraphJson.Serialize(window.ObjectScriptDocumentForSmoke)))
                throw new Exception("Inline timer edit was not one undo step.");


        }
        finally { window.Close(false); await opened; }

        // Use an independent draft so the keyboard interaction cannot change the rule navigation fixture.
        var fieldsDraft=new SceneGraphDraft(ownedGraph,[],sceneEntities:[door.Id,crate.Id]);
        var keyEvent=fieldsDraft.AddNode(GraphNodeTypes.KeyDown,30,440);
        fieldsDraft.Connect(keyEvent,"out",branch);
        var beforeFields=GraphJson.Serialize(fieldsDraft.Document);
        var fieldsWindow=new GraphEditorWindow(project,scene,new SceneGraphSource(fieldsDraft.Document,beforeFields),initialNode:branch);
        var fieldsOpen=fieldsWindow.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(150);
            var view=Find<ScrollViewer>(fieldsWindow,"GraphCanvasScroll");
            Border FieldCard(Guid id)=>view.GetVisualDescendants().OfType<Border>().Single(c=>Equals(c.Tag,id));
            void TapField(Guid id,string name)=>Find<Button>(FieldCard(id),name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            GraphNode CurrentField(Guid id)=>fieldsWindow.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.Id==id);
            Find<Button>(fieldsWindow,"GraphZoomResetButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var outcomeLabels=FieldCard(branch).GetVisualDescendants().OfType<TextBlock>().Select(t=>t.Text).ToArray();
            if(!outcomeLabels.Contains(EditorLocalization.Get("GraphTrue")+"\n"+EditorLocalization.Get("GraphMessage"))||
               !outcomeLabels.Contains(EditorLocalization.Get("GraphFalse")+"\n"+EditorLocalization.Get("GraphEnd")))
                throw new Exception("Card outcomes did not follow the exact true and false connections.");
            var sample=Find<TextBox>(fieldsWindow,"GraphTrialLeft");
            var outcome=Find<TextBlock>(fieldsWindow,"GraphTrialOutcome");
            var threshold=Find<TextBox>(fieldsWindow,"GraphIntegerLiteral");
            var proposed=Find<TextBlock>(fieldsWindow,"GraphIntegerBindingPreview");
            var sourcePicker=Find<ComboBox>(fieldsWindow,"GraphIntegerRight");
            async Task ExpectOutcome(string expected)
            {
                for(int wait=0;wait<50;wait++)
                {
                    if(outcome.Text?.Contains(EditorLocalization.Get(expected),StringComparison.Ordinal)==true)return;
                    await Task.Delay(20);
                }
                throw new Exception("Unexpected comparison result "+outcome.Text+" for "+expected);
            }
            sample.Text="0";
            await ExpectOutcome("GraphFalse");
            sample.Text="1";
            await ExpectOutcome("GraphTrue");
            threshold.Text="2";
            await ExpectOutcome("GraphFalse");
            if(proposed.Text!="Ключи ≥ 2")throw new Exception("Pending threshold is not shown on the inspector.");
            sourcePicker.SelectedIndex=1;
            await ExpectOutcome("GraphTrue");
            if(threshold.IsVisible||Find<TextBox>(fieldsWindow,"GraphTrialRight").IsVisible)
                throw new Exception("Repeated comparison source still asks for redundant input.");
            sourcePicker.SelectedIndex=0;
            threshold.Text="1";
            sample.Text="bad";
            await ExpectOutcome("GraphIntInvalid");
            sample.Text="1";
            await ExpectOutcome("GraphTrue");
            if(!beforeFields.SequenceEqual(GraphJson.Serialize(fieldsWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Trying a comparison must not change the document.");
            fieldsWindow.UpdateLayout();CaptureTestWindow(fieldsWindow,"studio-graph-card-outcomes");
            TapField(yes,"GraphEditMessage");
            Find<TextBox>(FieldCard(yes),"GraphCardMessage").Text="Отмена";
            TapField(yes,"GraphCardCancel");
            if(!beforeFields.SequenceEqual(GraphJson.Serialize(fieldsWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Cancelled message changed the draft.");
            TapField(yes,"GraphEditMessage");
            Find<TextBox>(FieldCard(yes),"GraphCardMessage").Text="Дверь открыта";
            TapField(yes,"GraphCardApply");
            if(SceneGraphDraft.ReadValue(CurrentField(yes),"text")!="Дверь открыта")
                throw new Exception("Inline message did not commit.");
            TapField(keyEvent,"GraphEditKey");
            var keyField=Find<ComboBox>(FieldCard(keyEvent),"GraphCardKey");
            var previousKey=SceneGraphDraft.ReadValue(CurrentField(keyEvent),"key");
            keyField.SelectedIndex=keyField.SelectedIndex==0?1:0;
            TapField(keyEvent,"GraphCardApply");
            if(SceneGraphDraft.ReadValue(CurrentField(keyEvent),"key")==previousKey)
                throw new Exception("Inline key did not commit.");
            for(int i=0;i<2;i++)Find<Button>(fieldsWindow,"GraphUndoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!beforeFields.SequenceEqual(GraphJson.Serialize(fieldsWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Inline edits must undo independently.");
        }
        finally {fieldsWindow.Close(false);await fieldsOpen;}

        await CheckReadyRulesAsync();

        // Exercise the same owner workspace on a complete, compilable graph.
        async Task CheckReadyRulesAsync()
        {
            static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            var baseline = GraphJson.Serialize(catalogGraph);
            var editor = new GraphEditorWindow(project,scene,new SceneGraphSource(catalogGraph,baseline),initialNode:timer);
            var shown = editor.ShowDialog<bool>(this);
            try
            {
                await Task.Delay(150);
                Click(Find<Button>(editor,"StudioGraphRuleOwner"));
                Window? workspace=null;
                for(int i=0;i<100&&workspace is null;i++)
                {
                    await Task.Delay(20);
                    workspace=editor.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="ObjectScriptsWindow");
                }
                var objects=workspace??throw new Exception("Rule workspace unavailable.");
                Find<ListBox>(objects,"ObjectScriptsObjects").SelectedIndex=1;
                var recipe=Find<Button>(objects,"RuleRecipesButton");
                // The actual rule catalog combines typed requirements, stable recipe IDs and persistent favorites.
                var allRuleRecipes=GraphRuleRecipeCatalog.All();
                void RuleBinding(string id,GraphRuleRecipeCatalog.BindingCategory kind,bool expected=true)
                {
                    if(GraphRuleRecipeCatalog.Matches(allRuleRecipes.Single(r=>r.Id==id),kind)!=expected)
                        throw new Exception("Incorrect rule binding classification: "+id+" / "+kind);
                }
                RuleBinding("DelayedHide",GraphRuleRecipeCatalog.BindingCategory.None);
                RuleBinding("Animation",GraphRuleRecipeCatalog.BindingCategory.None); // animation control has no clip/event slot
                RuleBinding("Animation",GraphRuleRecipeCatalog.BindingCategory.Animation,false);
                RuleBinding("Spend",GraphRuleRecipeCatalog.BindingCategory.Parameter);
                RuleBinding("Spend",GraphRuleRecipeCatalog.BindingCategory.Key);
                RuleBinding("FinishNext",GraphRuleRecipeCatalog.BindingCategory.Animation);
                RuleBinding("ContactTint",GraphRuleRecipeCatalog.BindingCategory.OtherObject);
                RuleBinding("KeyClip",GraphRuleRecipeCatalog.BindingCategory.Key);
                RuleBinding("KeyClip",GraphRuleRecipeCatalog.BindingCategory.Animation);
                Window? rulesCatalog=null;
                async Task UntilRule(Func<bool> done,string error)
                {
                    for(int i=0;i<180;i++){if(done())return;await Task.Delay(20);}
                    throw new Exception(error);
                }
                async Task<Window> OpenRules()
                {
                    Click(recipe);
                    await UntilRule(()=>(rulesCatalog=objects.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="RuleRecipesWindow")) is not null,
                        "Rule recipe catalog did not reopen.");
                    return rulesCatalog!;
                }
                bool restoreRuleFavorite=false;
                try
                {
                    var ruleWindow=await OpenRules();
                    var ruleSearch=Find<TextBox>(ruleWindow,"RuleRecipeSearch");
                    var ruleRows=Find<ListBox>(ruleWindow,"RuleRecipeList");
                    var ruleHeading=Find<TextBlock>(ruleWindow,"StudioRecipeTitle");
                    var ruleBindingFilter=Find<ComboBox>(ruleWindow,"RuleRecipeBindingFilter");
                    var ruleFavorite=Find<Button>(ruleWindow,"RuleRecipeFavorite");
                    var ruleFavoriteOnly=Find<CheckBox>(ruleWindow,"RuleRecipeFavoritesOnly");
                    var ruleFill=Find<Button>(ruleWindow,"RuleRecipeFill");
                    var ruleSave=Find<Button>(ruleWindow,"RuleRecipeLibrarySave");
                    ruleSearch.Text="RuleRecipeRecharge";
                    bool SelectedRecharge()=>ruleRows.Items.Count==1&&ruleRows.SelectedItem is GraphRuleRecipeCatalog.Recipe {Id:"Recharge"}&&
                        Equals(ruleHeading.Tag,"Recharge");
                    await UntilRule(SelectedRecharge,"Recharge not selected by stable ID.");
                    // Existing parameters precede the explicit creation option.
                    var ruleParameter=Find<ComboBox>(ruleWindow,"RuleRecipeParameter");
                    ruleParameter.SelectedItem=ruleParameter.Items.Cast<object>().Single(item=>
                        item.ToString()==EditorLocalization.Get("RuleRecipeNewParameter"));
                    bool ExactRecharge()=>SelectedRecharge()&&ruleFill.IsEnabled&&ruleSave.IsEffectivelyVisible;
                    await UntilRule(()=>SelectedRecharge()&&ruleSave.IsEffectivelyVisible,"Creation fields unavailable for Recharge.");
                    var parameterName=Find<TextBox>(ruleWindow,"RuleRecipeNewName");
                    var parameterInitial=Find<TextBox>(ruleWindow,"RuleRecipeNewInitial");
                    var libraryName=Find<TextBox>(ruleWindow,"RuleRecipeLibraryName");
                    parameterName.Text="Studio recipe parameter";parameterInitial.Text="7";libraryName.Text="Studio recipe template";
                    try { await UntilRule(()=>ruleSave.IsEnabled&&ExactRecharge(),"Valid user-edited recipe was not ready."); }
                    catch(Exception error)
                    {
                        throw new Exception(string.Join(" | ",ruleWindow.GetVisualDescendants().OfType<TextBlock>()
                            .Where(t=>t.IsEffectivelyVisible).Select(t=>t.Text).TakeLast(24)),error);
                    }
                    restoreRuleFavorite=!Equals(ruleFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove"));
                    if(restoreRuleFavorite)Click(ruleFavorite);
                    ruleFavoriteOnly.IsChecked=true;ruleBindingFilter.SelectedIndex=(int)GraphRuleRecipeCatalog.BindingCategory.Parameter;
                    await UntilRule(()=>ExactRecharge()&&Equals(ruleFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove"))&&ruleSave.IsEnabled,
                        "Favorite and parameter requirement did not retain the exact recipe.");
                    if(parameterName.Text!="Studio recipe parameter"||parameterInitial.Text!="7"||libraryName.Text!="Studio recipe template")
                        throw new Exception("Changing filters or favoriting discarded configured recipe fields.");
                    await Task.Delay(150);CaptureTestWindow(ruleWindow,"studio-graph-ready-rule-favorites");
                    var filesBefore=(await ProjectObjectScriptLibrary.ReadCatalogAsync(project)).Entries.Select(row=>row.File).ToArray();
                    // Raw filter change and immediate clicks must not fill or publish a stale selected recipe.
                    ruleBindingFilter.SelectedIndex=(int)GraphRuleRecipeCatalog.BindingCategory.None;
                    Click(ruleFill);Click(ruleSave);
                    await UntilRule(()=>ruleWindow.IsVisible&&ruleRows.Items.Count==0&&!ruleFill.IsEnabled&&!ruleSave.IsEnabled,
                        "Excluding binding filter retained an applicable recipe.");
                    ruleWindow.Close();
                    await UntilRule(()=>!ruleWindow.IsVisible,"Rule recipe filter review did not cancel.");
                    var filesAfter=(await ProjectObjectScriptLibrary.ReadCatalogAsync(project)).Entries.Select(row=>row.File).ToArray();
                    if(!filesBefore.SequenceEqual(filesAfter))throw new Exception("Stale rule Save published an object script.");
                    await UntilRule(()=>recipe.IsEnabled,"Rule catalog command did not become available after cancel.");
                    ruleWindow=await OpenRules();
                    var reopenedSearch=Find<TextBox>(ruleWindow,"RuleRecipeSearch");
                    var reopenedList=Find<ListBox>(ruleWindow,"RuleRecipeList");
                    var reopenedFavorite=Find<Button>(ruleWindow,"RuleRecipeFavorite");
                    reopenedSearch.Text="RuleRecipeRecharge";
                    Find<CheckBox>(ruleWindow,"RuleRecipeFavoritesOnly").IsChecked=true;
                    await UntilRule(()=>reopenedList.Items.Count==1&&reopenedList.SelectedItem is GraphRuleRecipeCatalog.Recipe {Id:"Recharge"}&&
                        Equals(reopenedFavorite.Content,EditorLocalization.Get("StudioQuickFavoriteRemove")),
                        "Rule bookmark did not follow the exact stable ID on reopening.");
                    if(restoreRuleFavorite)
                    {
                        Click(reopenedFavorite);
                        await UntilRule(()=>reopenedList.Items.Count==0&&!Find<Button>(ruleWindow,"RuleRecipeFill").IsEnabled,
                            "Removing the only favorite left an applicable recipe.");
                        restoreRuleFavorite=false;
                    }
                    ruleWindow.Close();
                    await UntilRule(()=>!ruleWindow.IsVisible,"Rule recipe favorite review did not cancel.");
                }
                finally{if(rulesCatalog?.IsVisible==true)rulesCatalog.Close();}
                if(!baseline.SequenceEqual(GraphJson.Serialize(editor.ObjectScriptDocumentForSmoke)))
                    throw new Exception("Ready rule catalog filtering or favorites changed authored logic.");
            }
            finally
            {
                foreach(var child in editor.OwnedWindows.ToArray())child.Close();
                editor.Close(false);
                await shown;
            }
        }
        // Search and visual selection use the same eligible object field; no graph edit until Apply.
        var visualDraft=new SceneGraphDraft(ownedGraph,[],sceneEntities:[door.Id,crate.Id]);
        var tintNode=visualDraft.AddNode(GraphNodeTypes.SetTint,3500,2800);
        visualDraft.SetProperties(tintNode,"",door.Id,0x112233);
        var visualOriginal=GraphJson.Serialize(visualDraft.Document);
        var targetWindow=new GraphEditorWindow(project,scene,new SceneGraphSource(visualDraft.Document,visualOriginal),initialNode:linkedDoor);
        var targetOpen=targetWindow.ShowDialog<bool>(this);
        try
        {
            await Task.Delay(100);
            // Real object source and keyboard equivalent of drag use the same typed field review.
            Find<ToggleButton>(targetWindow,"GraphSidebarDataTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Find<Expander>(targetWindow,"GraphObjectSourcePanel").IsExpanded=true;
            await Task.Delay(80);
            var sourceQuery=Find<TextBox>(targetWindow,"GraphObjectSourceSearch");
            sourceQuery.Text=door.Id.ToString("D");await Task.Delay(40);
            var sourceCard=Find<Grid>(targetWindow,"GraphObjectSourceCard");
            if(!Equals(sourceCard.Tag,door.Id)||!sourceCard.GetVisualDescendants().OfType<Image>().Any(image=>image.Source is not null))
                throw new Exception("Object binding source did not preserve the exact sprite and UUID.");
            sourceQuery.Text=crate.Id.ToString("D");await Task.Delay(40);
            async Task<Window> OpenObjectBinding()
            {
                Find<Button>(targetWindow,"GraphObjectSourceBind").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100;i++)
                {
                    if(targetWindow.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphObjectBindingWindow") is { } dialog)
                    {await Task.Delay(40);return dialog;}
                    await Task.Delay(20);
                }
                throw new Exception("Object binding from the actual source did not open.");
            }
            var objectReview=await OpenObjectBinding();
            if(!Equals(Find<Grid>(objectReview,"GraphObjectBindingCard").Tag,crate.Id)||
                Find<ListBox>(objectReview,"GraphObjectBindingSlots").Items.OfType<SceneGraphDraft.ObjectTargetSlot>().Single().Field!="entity_id")
                throw new Exception("Reviewed object identity or typed target field was incorrect.");
            Find<Button>(objectReview,"GraphObjectBindingCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Canceled object binding changed the draft.");
            objectReview=await OpenObjectBinding();
            var beforeObject=targetWindow.ObjectScriptDocumentForSmoke;
            Find<Button>(objectReview,"GraphObjectBindingApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            for(int i=0;i<100&&ReferenceEquals(beforeObject,targetWindow.ObjectScriptDocumentForSmoke);i++)await Task.Delay(20);
            var afterObject=targetWindow.ObjectScriptDocumentForSmoke;
            var oldObject=beforeObject.Nodes.Single(v=>v.Id==linkedDoor);var newObject=afterObject.Nodes.Single(v=>v.Id==linkedDoor);
            if(SceneGraphDraft.ReadId(newObject,"entity_id")!=crate.Id||!ReferenceEquals(beforeObject.Connections,afterObject.Connections)||
                beforeObject.Nodes.Where(v=>v.Id!=linkedDoor).Any(v=>!ReferenceEquals(v,afterObject.Nodes.Single(x=>x.Id==v.Id)))||
                !oldObject.Properties.Where(p=>p.Key!="entity_id").SequenceEqual(newObject.Properties.Where(p=>p.Key!="entity_id")))
                throw new Exception("Object binding changed unrelated properties, nodes or flow.");
            var malformed=new Dictionary<string,System.Text.Json.JsonElement>(newObject.Properties);
            var missing=Guid.NewGuid();malformed["entity_id"]=System.Text.Json.JsonSerializer.SerializeToElement(missing);
            if(!targetWindow.ObjectTargetCaption(newObject with{Properties=malformed},"entity_id").Contains(missing.ToString("N")[..8])||
                visualDraft.ObjectTargetSlots(linkedDoor,missing).Length!=0)
                throw new Exception("Missing object UUID was not diagnosed or was accepted.");
            CaptureTestWindow(targetWindow,"studio-graph-object-binding");
            Find<Button>(targetWindow,"GraphUndoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Object binding did not undo as one edit.");
            Find<ToggleButton>(targetWindow,"GraphSidebarPropertiesTab").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            async Task<Window> OpenTargetPicker()
            {
                Find<Button>(targetWindow,"GraphTargetSearchPrimary").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                for(int i=0;i<100;i++)
                {
                    if(targetWindow.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphTargetPickerWindow") is { } picker)
                    {await Task.Delay(60);return picker;}
                    await Task.Delay(20);
                }
                throw new Exception("Search for a typed 2D reference did not open.");
            }
            var picker=await OpenTargetPicker();
            var query=Find<TextBox>(picker,"GraphTargetPickerSearch");
            var list=Find<ListBox>(picker,"GraphTargetPickerList");
            var choose=Find<Button>(picker,"GraphTargetPickerChoose");
            query.Text="does-not-exist";
            if(list.ItemCount!=0||choose.IsEnabled)throw new Exception("Stale visual object choice remained after an empty search.");
            query.Text="studio-door.png";await Task.Delay(70);
            var card=Find<StackPanel>(picker,"GraphTargetPickerCard");
            if(list.ItemCount!=1||!choose.IsEnabled||!Equals(card.Tag,door.Id)||
                !card.GetVisualDescendants().OfType<Image>().Any(image=>image.Source is not null&&Equals(image.Tag,door.Id)))
                throw new Exception("Object search by sprite path did not retain the exact sprite and UUID.");
            CaptureTestWindow(picker,"studio-graph-target-search");
            query.Text=crate.Id.ToString("D");await Task.Delay(40);
            if(list.ItemCount!=1||!Equals(Find<StackPanel>(picker,"GraphTargetPickerCard").Tag,crate.Id))
                throw new Exception("Object search by exact UUID did not show the requested object.");
            Find<Button>(picker,"GraphTargetPickerCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke))||
                Find<StackPanel>(targetWindow,"GraphTargetDraftPrimary").IsVisible)
                throw new Exception("Cancelling object selection modified the graph or field.");
            picker=await OpenTargetPicker();
            Find<TextBox>(picker,"GraphTargetPickerSearch").Text=crate.Name;
            Find<Button>(picker,"GraphTargetPickerChoose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(80);
            var preview=Find<StackPanel>(targetWindow,"GraphTargetDraftPrimary");
            if(!preview.IsEffectivelyVisible||!Equals(Find<Grid>(preview,"GraphTargetDraftCardPrimary").Tag,crate.Id)||
                !visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Unapplied target preview did not match the requested object or mutated the graph.");
            preview.BringIntoView();await Task.Delay(60);CaptureTestWindow(targetWindow,"studio-graph-target-draft");
            Find<Button>(targetWindow,"GraphApplyProperties").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(60);
            if(SceneGraphDraft.ReadId(targetWindow.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.Id==linkedDoor),"entity_id")!=crate.Id)
                throw new Exception("Apply did not use the exact searched object.");
            Find<Button>(targetWindow,"GraphUndoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Target change did not undo as one transaction.");

            void CardCommand(Guid id,string name)
            {
                var nodeCard=Find<ScrollViewer>(targetWindow,"GraphCanvasScroll").GetVisualDescendants()
                    .OfType<Border>().Single(c=>Equals(c.Tag,id));
                nodeCard.ContextMenu!.Items.OfType<MenuItem>().Single(m=>m.Name==name)
                    .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
            }
            void UndoCard()
            {
                Find<Button>(targetWindow,"GraphUndoButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                    throw new Exception("Card action did not undo in one step.");
            }
            GraphNode ReadCard(Guid id)=>targetWindow.ObjectScriptDocumentForSmoke.Nodes.Single(n=>n.Id==id);
            CardCommand(linkedDoor,"CardToggleFlag");
            if(ReadCard(linkedDoor).Properties["visible"].GetBoolean()==visualDraft.Find(linkedDoor)!.Properties["visible"].GetBoolean()||
                SceneGraphDraft.ReadId(ReadCard(linkedDoor),"entity_id")!=door.Id)
                throw new Exception("Visibility did not invert or changed the target.");
            UndoCard();
            CardCommand(timer,"CardToggleFlag");
            if(ReadCard(timer).Properties["repeat"].GetBoolean()||ReadCard(timer).Properties["interval_ticks"].GetInt32()!=2)
                throw new Exception("Repeat toggle lost timer interval.");
            UndoCard();
            CardCommand(tintNode,"CardChooseColor");
            await Task.Delay(120);
            var rgbWindow=targetWindow.OwnedWindows.Single(w=>w.IsVisible);
            Find<TextBox>(rgbWindow,"PaletteHex").Text="42CB8B";
            Find<Button>(rgbWindow,"PaletteApply").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(ReadCard(tintNode).Properties["rgb"].GetInt32()!=0x42CB8B)throw new Exception("Card palette did not commit.");
            UndoCard();
            CardCommand(tintNode,"CardChooseTarget");
            await Task.Delay(120);
            var cardPicker=targetWindow.OwnedWindows.Single(w=>w.IsVisible&&w.Name=="GraphTargetPickerWindow");
            Find<TextBox>(cardPicker,"GraphTargetPickerSearch").Text=crate.Id.ToString("D");
            Find<Button>(cardPicker,"GraphTargetPickerChoose").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(SceneGraphDraft.ReadId(ReadCard(tintNode),"entity_id")!=crate.Id||ReadCard(tintNode).Properties["rgb"].GetInt32()!=0x112233)
                throw new Exception("Card target picker changed the original tint.");
            UndoCard();
            // Open a port directly, without arming another output or invoking the rule view.
            async Task<Window> OpenPort(Guid id,string role,string query,string? directPort=null)
            {
                var nodeCard=Find<ScrollViewer>(targetWindow,"GraphCanvasScroll").GetVisualDescendants()
                    .OfType<Border>().Single(c=>Equals(c.Tag,id));
                var commands=nodeCard.GetVisualDescendants().OfType<Button>()
                    .Where(c=>c.ContextMenu is not null).SelectMany(c=>c.ContextMenu!.Items.OfType<MenuItem>()).ToArray();
                if(id==start&&commands.Any(m=>m.Name=="GraphPortAddCondition"))
                    throw new Exception("A connected output offered a destructive branch insertion.");
                if(directPort is null)
                    commands.Single(m=>m.Name=="GraphPortAdd"+role).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
                else
                {
                    targetWindow.UpdateLayout();
                    var plus=nodeCard.GetVisualDescendants().OfType<Button>()
                        .Single(b=>b.Name=="GraphContinueOutput"&&Equals(b.Tag,directPort));
                    if(!plus.IsVisible||plus.Bounds.Width<20||plus.Bounds.Height<20)
                        throw new Exception("Output has no usable continuation button.");
                    plus.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                }
                for(int attempt=0;attempt<100;attempt++)
                {
                    if(targetWindow.OwnedWindows.FirstOrDefault(w=>w.IsVisible&&w.Name=="GraphQuickAddWindow") is { } palette)
                    {
                        await Task.Delay(60);
                        var connection=Find<CheckBox>(palette,"GraphQuickAddConnect");
                        if(connection.IsEnabled||connection.IsChecked!=true)throw new Exception("Port context was not locked.");
                        Find<TextBox>(palette,"GraphQuickAddSearch").Text=query;
                        await Task.Delay(60);
                        if(!Find<Button>(palette,"GraphQuickAddConfirm").IsEnabled)
                            throw new Exception("No compatible result for "+query);
                        return palette;
                    }
                    await Task.Delay(20);
                }
                throw new Exception("Port palette did not open.");
            }
            var freePort=await OpenPort(loose,"Condition",GraphNodeTypes.BranchIntGe);
            Find<TextBox>(freePort,"GraphStepNumber").Text="42";
            Find<Button>(freePort,"GraphQuickAddCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(100);
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Cancelled port search changed the graph.");
            // Check the scene target on a free output, including an empty filter and a change of action.
            var visualPicker=await OpenPort(loose,"","изменить цвет объекта","out");
            var targetQuery=Find<TextBox>(visualPicker,"GraphStepTargetSearch");
            var applyVisual=Find<Button>(visualPicker,"GraphQuickAddConfirm");
            targetQuery.Text="нет такого объекта";
            if(applyVisual.IsEnabled||Find<ComboBox>(visualPicker,"GraphStepTarget").ItemCount!=0)
                throw new Exception("An empty object filter retained a stale target.");
            targetQuery.Text=crate.Id.ToString("D");
            var visualSearch=Find<TextBox>(visualPicker,"GraphQuickAddSearch");
            visualSearch.Text="изменить прозрачность";
            visualPicker.UpdateLayout();
            if(Find<TextBox>(visualPicker,"GraphStepTargetSearch").Text!=crate.Id.ToString("D"))
                throw new Exception("Switching the operation lost the object selection.");
            var opacity=Find<TextBox>(visualPicker,"GraphStepVisualValue");
            opacity.Text="101";
            if(applyVisual.IsEnabled)throw new Exception("Opacity outside 0-100 was accepted.");
            opacity.Text="45";
            visualSearch.Text="выпустить частицы";
            if(applyVisual.IsEnabled)throw new Exception("An ordinary sprite was offered as a particle emitter.");
            visualSearch.Text="изменить цвет объекта";
            visualPicker.UpdateLayout();
            Find<TextBox>(visualPicker,"GraphStepTargetSearch").Text="studio-door.png";
            var rgbStep=Find<TextBox>(visualPicker,"GraphStepVisualValue");
            rgbStep.Text="GGGGGG";
            if(applyVisual.IsEnabled)throw new Exception("Invalid tint enabled confirmation.");
            rgbStep.Text="F08432";
            await Task.Delay(100);
            if(!applyVisual.IsEnabled||!Find<Button>(visualPicker,"GraphStepVisualValuePalette").IsVisible||
                !visualPicker.GetVisualDescendants().OfType<Image>().Any(image=>image.Source is not null)||
                !visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Target review missed its sprite, palette or changed the graph.");
            CaptureTestWindow(visualPicker,"studio-graph-visual-step");
            applyVisual.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            var visualResult=targetWindow.ObjectScriptDocumentForSmoke;
            var visualStep=visualResult.Nodes.Single(n=>!visualDraft.Document.Nodes.Any(old=>old.Id==n.Id));
            if(visualStep.NodeTypeId!=GraphNodeTypes.SetTint||SceneGraphDraft.ReadId(visualStep,"entity_id")!=door.Id||
                visualStep.Properties["rgb"].GetInt32()!=0xF08432||
                !visualResult.Connections.Any(e=>e.FromNodeId==loose&&e.ToNodeId==visualStep.Id))
                throw new Exception("Visual step lost the target, color or incoming link.");
            UndoCard();
            var appendPicker=await OpenPort(loose,"","больше","out");
            void ExpectIntent(Window host,string term,string type)
            {
                Find<TextBox>(host,"GraphQuickAddSearch").Text=term;
                if(Find<TextBlock>(host,"StudioQuickAddTitle").Text!=GraphEditorWindow.NodeLabel(type)||
                    !Find<Button>(host,"GraphQuickAddConfirm").IsEnabled)
                    throw new Exception("Wrong first match for "+term);
            }
            ExpectIntent(appendPicker,"меньше",GraphNodeTypes.BranchIntLt);
            ExpectIntent(appendPicker,"не меньше",GraphNodeTypes.BranchIntGe);
            ExpectIntent(appendPicker,"<=",GraphNodeTypes.BranchIntLe);
            ExpectIntent(appendPicker,"at least",GraphNodeTypes.BranchIntGe);
            ExpectIntent(appendPicker,"прибавить к счетчику",GraphNodeTypes.AddInt);
            ExpectIntent(appendPicker,"больше или равно",GraphNodeTypes.BranchIntGe);
            appendPicker.UpdateLayout();
            Find<TextBox>(appendPicker,"GraphStepNumber").Text="7";
            Find<Button>(appendPicker,"GraphQuickAddConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            var appendedDoc=targetWindow.ObjectScriptDocumentForSmoke;
            var appendedId=appendedDoc.Connections.Single(e=>e.FromNodeId==loose&&e.FromPortId=="out").ToNodeId;
            var insertedComparison=appendedDoc.Nodes.Single(n=>n.Id==appendedId);
            if(insertedComparison.NodeTypeId!=GraphNodeTypes.BranchIntGe||insertedComparison.Properties["value"].GetInt32()!=7||
                SceneGraphDraft.ReadId(insertedComparison,"variable_id")!=counter)
                throw new Exception("Free output did not append the requested condition.");
            UndoCard();
            var negativePicker=await OpenPort(branch,"","нанести урон","false");
            ExpectIntent(negativePicker,"нанести урон",GraphNodeTypes.ChangeHealth);
            var negativeSearch=Find<TextBox>(negativePicker,"GraphQuickAddSearch");
            negativeSearch.Text="больше или равно";
            if(Find<Button>(negativePicker,"GraphQuickAddConfirm").IsEnabled||
                !Find<Button>(negativePicker,"GraphQuickClearSearch").IsVisible||
                !string.IsNullOrEmpty(Find<TextBlock>(negativePicker,"GraphQuickRoute").Text))
                throw new Exception("Incompatible condition left a stale continuation.");
            Find<Button>(negativePicker,"GraphQuickClearSearch").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            if(!string.IsNullOrEmpty(negativeSearch.Text)||Find<CheckBox>(negativePicker,"GraphQuickAddConnect").IsEnabled)
                throw new Exception("Reset lost the locked output.");
            ExpectIntent(negativePicker,"показать число",GraphNodeTypes.MessageInt);
            ExpectIntent(negativePicker,"показать сообщение",GraphNodeTypes.Message);
            negativePicker.UpdateLayout();
            Find<TextBox>(negativePicker,"GraphStepText").Text=" ";
            if(Find<Button>(negativePicker,"GraphQuickAddConfirm").IsEnabled)
                throw new Exception("A blank message was accepted.");
            Find<TextBox>(negativePicker,"GraphStepText").Text="Нужен ключ";
            ExpectIntent(negativePicker,"нанести урон",GraphNodeTypes.ChangeHealth);
            ExpectIntent(negativePicker,"показать сообщение",GraphNodeTypes.Message);
            var proposedPath=Find<TextBlock>(negativePicker,"GraphQuickRoute").Text??"";
            if(!proposedPath.Contains(EditorLocalization.Get("GraphFalse"))||
                !proposedPath.Contains(GraphEditorWindow.NodeLabel(GraphNodeTypes.End))||
                !proposedPath.Contains(GraphEditorWindow.NodeLabel(GraphNodeTypes.Message))||
                !visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Proposed insertion did not show the actual route or edited the draft.");
            await Task.Delay(100);
            CaptureTestWindow(negativePicker,"studio-graph-search-intent");
            Find<Button>(negativePicker,"GraphQuickAddConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            var routedDoc=targetWindow.ObjectScriptDocumentForSmoke;
            var negativeId=routedDoc.Connections.Single(e=>e.FromNodeId==branch&&e.FromPortId=="false").ToNodeId;
            if(SceneGraphDraft.ReadValue(routedDoc.Nodes.Single(n=>n.Id==negativeId),"text")!="Нужен ключ")
                throw new Exception("Message was lost on result change or insertion.");
            if(!routedDoc.Connections.Any(e=>e.FromNodeId==negativeId&&e.ToNodeId==end)||
                !routedDoc.Connections.Any(e=>e.FromNodeId==branch&&e.FromPortId=="true"&&e.ToNodeId==yes))
                throw new Exception("Continuation changed the sibling output or lost the original destination.");
            UndoCard();
            if(!visualOriginal.SequenceEqual(GraphJson.Serialize(targetWindow.ObjectScriptDocumentForSmoke)))
                throw new Exception("Direct continuation did not undo atomically.");
            var linkedPort=await OpenPort(start,"Action",GraphNodeTypes.Message);
            Find<Button>(linkedPort,"GraphQuickAddConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await Task.Delay(120);
            var insertedGraph=targetWindow.ObjectScriptDocumentForSmoke;
            var insertedNode=insertedGraph.Nodes.Single(n=>!visualDraft.Document.Nodes.Any(old=>old.Id==n.Id));
            if(insertedNode.NodeTypeId!=GraphNodeTypes.Message||
                !insertedGraph.Connections.Any(e=>e.FromNodeId==start&&e.ToNodeId==insertedNode.Id)||
                !insertedGraph.Connections.Any(e=>e.FromNodeId==insertedNode.Id&&e.ToNodeId==branch))
                throw new Exception("Insertion failed to preserve the original continuation.");
            UndoCard();
        }
        finally
        {
            foreach(var picker in targetWindow.OwnedWindows.ToArray())picker.Close();
            targetWindow.Close(false);await targetOpen;
        }

        // Reuse the existing interface smoke: these read-only previews require no resource import or extra CI job.
        async Task Catalog(Window catalog,string prefix,string searchName,string listName,string applyName,string query,string screenshot,Func<Window,Task>? verify=null)
        {
            var show=catalog.ShowDialog<object?>(this);
            try
            {
                await Task.Delay(60);
                var search=Find<TextBox>(catalog,searchName);
                var list=Find<ListBox>(catalog,listName);
                var apply=Find<Button>(catalog,applyName);
                search.Text="несуществующий ресурс 012345";
                await Task.Delay(60);
                if(list.ItemCount!=0||apply.IsEnabled)throw new Exception("Stale ready asset selection: "+prefix);
                search.Text=query;
                bool Ready()=>list.ItemCount>0&&apply.IsEnabled&&
                    Find<GridSplitter>(catalog,prefix+"Divider").Bounds.Height>40&&
                    Find<ScrollViewer>(catalog,prefix+"DetailsScroll").Bounds.Height>40;
                for(int i=0;i<100&&!Ready();i++)await Task.Delay(20);
                if(!Ready()||!apply.Classes.Contains("primary"))throw new Exception("Studio asset catalog layout missing: "+prefix);
                await Task.Delay(80);CaptureTestWindow(catalog,screenshot);
                if(verify is not null)await verify(catalog);
            }
            finally{catalog.Close();await show;}
        }
        await Catalog(new PrototypeSpriteGalleryWindow(),"StudioReadySprite","PrototypeGallerySearch","PrototypeGalleryList",
            "PrototypeGalleryPlace","coin","studio-ready-sprite");
        async Task AwaitMedia(Func<bool> done,string error)
        {
            for(int i=0;i<200;i++){if(done())return;await Task.Delay(20);}
            throw new Exception(error);
        }
        static void MediaClick(Button button)=>button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Catalog(new BuiltInSoundWindow(),"StudioReadySound","ReadySoundSearch","ReadySoundList",
            "ReadySoundImport",BuiltInSoundCatalog.Entries.First().Id,"studio-ready-sound",async catalog=>
        {
            var list=Find<ListBox>(catalog,"ReadySoundList");var query=Find<TextBox>(catalog,"ReadySoundSearch");
            var duration=Find<ComboBox>(catalog,"ReadySoundDurationFilter");var sort=Find<ComboBox>(catalog,"ReadySoundSort");
            var favorite=Find<Button>(catalog,"ReadySoundFavorite");var only=Find<CheckBox>(catalog,"ReadySoundFavoritesOnly");
            var store=ReadyMediaBookmarks.Sound;bool prior=store.Contains("Rain");if(prior)store.Toggle("Rain");
            query.Text="";sort.SelectedIndex=2;
            string shortest=EditorLocalization.Get(BuiltInSoundCatalog.NameKey(BuiltInSoundCatalog.Entries.OrderBy(e=>e.Milliseconds).First()));
            await AwaitMedia(()=>list.Items.Count==BuiltInSoundCatalog.Entries.Count&&list.Items.Cast<object>().First().ToString()==shortest,
                "Sound duration sorting did not use authored milliseconds.");
            duration.SelectedIndex=3;query.Text="Click";
            await AwaitMedia(()=>list.Items.Count==0&&!Find<Button>(catalog,"ReadySoundImport").IsEnabled,
                "Short sound passed the long-duration filter.");
            query.Text="Rain";string title=EditorLocalization.Get("ReadySoundRain");
            await AwaitMedia(()=>list.Items.Count==1&&Find<TextBlock>(catalog,"StudioReadySoundTitle").Text==title,
                "Duration filtering did not return the exact weather effect.");
            MediaClick(favorite);only.IsChecked=true;
            await AwaitMedia(()=>store.Contains("Rain")&&list.GetVisualDescendants().OfType<TextBlock>().Any(x=>
                x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Text=="★ "+title),"Sound favorite row was not rendered.");
            CaptureTestWindow(catalog,"studio-graph-ready-sound-favorites");
            MediaClick(favorite);
            await AwaitMedia(()=>!store.Contains("Rain")&&list.Items.Count==0&&!Find<Button>(catalog,"ReadySoundImport").IsEnabled,
                "Removed sound remained in the favorite shelf.");
            if(prior)store.Toggle("Rain");
        });
        await Catalog(new ReadyAnimationClipWindow(64,[],"Дверь 01"),"StudioReadyAnimation","ReadyAnimationSearch","ReadyAnimationList",
            "ReadyAnimationApply",ReadyAnimationCatalog.Entries.First().Id,"studio-ready-animation",async catalog=>
        {
            var list=Find<ListBox>(catalog,"ReadyAnimationList");var query=Find<TextBox>(catalog,"ReadyAnimationSearch");
            var mode=Find<ComboBox>(catalog,"ReadyAnimationModeFilter");var sort=Find<ComboBox>(catalog,"ReadyAnimationSort");
            var favorite=Find<Button>(catalog,"ReadyAnimationFavorite");var only=Find<CheckBox>(catalog,"ReadyAnimationFavoritesOnly");
            var store=ReadyMediaBookmarks.Animation;bool prior=store.Contains("CoinSpin");if(prior)store.Toggle("CoinSpin");
            var name=Find<TextBox>(catalog,"ReadyAnimationName");var fps=Find<TextBox>(catalog,"ReadyAnimationFps");
            query.Text="CoinSpin";mode.SelectedIndex=1;sort.SelectedIndex=3;
            await AwaitMedia(()=>list.Items.Count==1&&Find<Image>(catalog,"ReadyAnimationPreview").Source is not null,
                "Looping coin animation selection failed.");
            name.Text="Coin preview 05";fps.Text="15";
            MediaClick(Find<Button>(catalog,"ReadyAnimationFrameStep5"));
            string frame=EditorLocalization.Format("ReadyAnimationFrame",5,ReadyAnimationCatalog.Frames);
            await Task.Delay(200);
            if(Find<TextBlock>(catalog,"ReadyAnimationFrame").Text!=frame||
                !Find<Button>(catalog,"ReadyAnimationFrameStep5").Classes.Contains("primary")||
                (Find<Button>(catalog,"ReadyAnimationPausePreview").Content as string)!=EditorLocalization.Get("ReadyAnimationPreviewResume"))
                throw new Exception("Animation frame inspection did not pause on the exact authored image.");
            MediaClick(favorite);only.IsChecked=true;
            string title=EditorLocalization.Get("ReadyAnimationCoinSpin");
            await AwaitMedia(()=>store.Contains("CoinSpin")&&list.GetVisualDescendants().OfType<TextBlock>().Any(x=>
                x.IsEffectivelyVisible&&x.Bounds.Width>0&&x.Text=="★ "+title),"Animation favorite row was not rendered.");
            if(name.Text!="Coin preview 05"||fps.Text!="15"||Find<TextBlock>(catalog,"ReadyAnimationFrame").Text!=frame||
                !Find<Button>(catalog,"ReadyAnimationApply").IsEnabled)
                throw new Exception("Bookmark or sort changed configured animation or inspected frame.");
            Find<Button>(catalog,"ReadyAnimationFrameStep5").BringIntoView();await Task.Delay(120);
            CaptureTestWindow(catalog,"studio-graph-ready-animation-favorites-frame");
            MediaClick(favorite);
            await AwaitMedia(()=>!store.Contains("CoinSpin")&&list.Items.Count==0&&!Find<Button>(catalog,"ReadyAnimationApply").IsEnabled&&
                Find<Image>(catalog,"ReadyAnimationPreview").Source is null,"Removed animation remained confirmable or kept its preview.");
            if(prior)store.Toggle("CoinSpin");
        });
        await Catalog(new ReadyHudArtWindow(),"StudioHudArt","ReadyHudArtSearch","ReadyHudArtList",
            "ReadyHudArtAdd",ReadyHudArtCatalog.Entries().First().Id,"studio-ready-hud-art");
        if(Environment.GetEnvironmentVariable("FORGE_STUDIO_HUD")=="true")await VerifyHudStudioLayoutAsync(root);
    }
}
