using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Eight actual offers with finite stock and gates, no changes to project files.</summary>
    private static void VerifyExpandedShop(ForgeSceneManifest zone,Guid merchant,SceneGraphSource source)
    {
        const string cash="Test.Wallet",level="Test.Level";
        var offers=Enumerable.Range(0,ShopSettings.MaximumOffers).Select(i=>new ShopOffer(
            new ForgeItemDefinition(Guid.NewGuid(),"Item "+i,"Test.Item"+i,InventoryTestAsset,1,6,"none",0,0),
            i+1,2,"Test.Stock"+i,new SharedValueRequirement(level,2))).ToArray();
        foreach(int count in Enumerable.Range(4,ShopSettings.MaximumOffers-3))
        {
            var settings=new ShopSettings(cash,"Wallet",offers.Take(count).ToArray());
            var plan=ShopAuthoring.Create(zone,merchant,settings);
            var hud=SceneHud.Read(plan.Scene);
            var memberIds=plan.PanelElements.ToHashSet();
            foreach(var (w,h) in new[]{(1920d,1080d),(1024d,768d),(768d,1024d)})
            {
                var layout=ProjectForge.GameUI.HudLayout.Arrange(hud,w,h).Where(p=>memberIds.Contains(p.Element.Id)).ToArray();
                if(layout.Length!=4*count+3||layout.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                    throw new Exception("Expanded shop clipping.");
                for(int i=0;i<layout.Length;i++)for(int j=i+1;j<layout.Length;j++)
                    if(Math.Min(layout[i].X+layout[i].Width,layout[j].X+layout[j].Width)-Math.Max(layout[i].X,layout[j].X)>.001&&
                       Math.Min(layout[i].Y+layout[i].Height,layout[j].Y+layout[j].Height)-Math.Max(layout[i].Y,layout[j].Y)>.001)
                        throw new Exception("Expanded shop overlap.");
            }
            var prepared=ShopAuthoring.Prepare(plan,[plan.Scene],source);
            var authored=prepared.Draft.Document;
            if(authored.Nodes.Length>GraphCompiler.MaxGraphNodes||!source.Document.Events.All(e=>authored.Events.Contains(e)))
                throw new Exception("Expanded shop graph capacity.");
            ShopAuthoring.RequireActions(authored,plan);
            var state=new GraphSessionState();
            state.TryWrite(cash,100);state.TryWrite(level,1);
            foreach(var offer in settings.Offers)state.TryWrite(offer.StockKey!,4);
            var runtime=prepared.Draft.Compile().Instantiate(session:state);_=runtime.Start();_=runtime.Enter(merchant);
            GraphDispatchResult Click(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxExecutionSteps);
            if(Click(plan.Prompt).Commands.Count(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.Visible==true&&c.HudElementId is Guid id&&memberIds.Contains(id))!=memberIds.Count)
                throw new Exception("Expanded shop didn't reveal all offers.");
            var last=plan.Offers[^1];_=Click(last.Buy);
            if(state.Read(cash)!=100||state.Read(last.Offer.Item.QuantityKey)!=0)throw new Exception("Expanded shop ignored level gate.");
            state.TryWrite(level,2);_=Click(last.Buy);
            if(state.Read(cash)!=100-last.Offer.Price||state.Read(last.Offer.Item.QuantityKey)!=2||
                state.Read(last.Offer.StockKey!)!=2||state.Read(plan.Offers[0].Offer.Item.QuantityKey)!=0)
                throw new Exception("Expanded shop wrong resource transaction.");
            _=Click(plan.Close);_=Click(last.Buy);
            if(state.Read(last.Offer.Item.QuantityKey)!=2)throw new Exception("Expanded shop accepted a closed purchase.");
            prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Expanded shop Undo.");
        }
    }

    /// <summary>A real four-recipe workshop: exact catalog references, HUD preview, stock/capacity guards and ordinary graph execution.</summary>
    private static (CraftStationPlan Plan,CraftStationAuthoring.Prepared Prepared) VerifyCraftStationCore(ForgeSceneManifest zone,Guid owner,SceneGraphSource source,
        ForgeItemDefinition[] items,ProjectSharedKeyReport report)
    {
        var gate=new SharedValueRequirement("Shop.Wallet",3);
        var settings=new CraftStationSettings(Enumerable.Range(0,4).Select(i=>new CraftStationRecipe(
            [new(items[0],2),new(items[1],1),new(items[6],1)],items[2+i],2,gate)).ToArray());
        if(!settings.SourcesAvailable(report,items)||
            (settings with{Recipes=[settings.Recipes[0] with{Inputs=[new(items[0],1),new(items[0],2)]}]}).IsValid||
            (settings with{Recipes=[settings.Recipes[0] with{Amount=7}]}).IsValid)
            throw new Exception("Workshop accepted duplicate input or excess output.");
        var plan=CraftStationAuthoring.Create(zone,owner,settings);
        var memberIds=plan.PanelElements.ToHashSet();var hud=SceneHud.Read(plan.Scene);
        foreach(var (w,h) in new[]{(1920d,1080d),(1024d,768d),(768d,1024d)})
        {
            var layout=ProjectForge.GameUI.HudLayout.Arrange(hud,w,h).Where(p=>memberIds.Contains(p.Element.Id)).ToArray();
            if(layout.Length!=memberIds.Count||layout.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                throw new Exception("Workshop layout clips.");
            for(int i=0;i<layout.Length;i++)for(int j=i+1;j<layout.Length;j++)
                if(Math.Min(layout[i].X+layout[i].Width,layout[j].X+layout[j].Width)-Math.Max(layout[i].X,layout[j].X)>.001&&
                   Math.Min(layout[i].Y+layout[i].Height,layout[j].Y+layout[j].Height)-Math.Max(layout[i].Y,layout[j].Y)>.001)
                    throw new Exception("Workshop layout overlaps.");
        }
        var prepared=CraftStationAuthoring.Prepare(plan,[plan.Scene],source);
        var authored=prepared.Draft.Document;CraftStationAuthoring.RequireActions(authored,prepared);
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Workshop Undo.");
        bool rejected=false;try{CraftStationAuthoring.RequireActions(prepared.Draft.Document,prepared);}catch(InvalidOperationException){rejected=true;}
        if(!rejected)throw new Exception("Incomplete workshop would save.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Workshop Redo.");
        var state=GraphSessionState.FromValues([new(items[0].QuantityKey,4),new(items[1].QuantityKey,4),new(items[6].QuantityKey,1),new("Shop.Wallet",2)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:state);_=runtime.Start();
        var last=plan.Rows[^1];void Stock(int a,int b,int c,int output)
        {
            if(state.Read(items[0].QuantityKey)!=a||state.Read(items[1].QuantityKey)!=b||
                state.Read(items[6].QuantityKey)!=c||state.Read(last.Recipe.Output.QuantityKey)!=output)
                throw new Exception("Workshop did not preserve an atomic stock transaction.");
        }
        GraphDispatchResult Click(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxExecutionSteps);
        _=Click(plan.Prompt);_=Click(last.Craft);Stock(4,4,1,0);
        _=runtime.Enter(owner);_=Click(last.Craft);Stock(4,4,1,0);
        if(Click(plan.Prompt).Commands.Count(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.Visible==true&&c.HudElementId is Guid id&&memberIds.Contains(id))!=memberIds.Count)
            throw new Exception("Workshop did not reveal its real HUD.");
        _=Click(last.Craft);Stock(4,4,1,0);state.TryWrite("Shop.Wallet",3);
        state.TryWrite(items[6].QuantityKey,0);_=Click(last.Craft);Stock(4,4,0,0);
        state.TryWrite(items[6].QuantityKey,1);state.TryWrite(last.Recipe.Output.QuantityKey,5);_=Click(last.Craft);Stock(4,4,1,5);
        state.TryWrite(last.Recipe.Output.QuantityKey,0);_=Click(last.Craft);Stock(2,3,0,2);
        _=Click(plan.Close);state.TryWrite(items[6].QuantityKey,1);_=Click(last.Craft);Stock(2,3,1,2);
        _=Click(plan.Prompt);_=runtime.Exit(owner);_=Click(last.Craft);Stock(2,3,1,2);
        return (plan,prepared);
    }

    /// <summary>Exercise the exact recognized route without replacing graph or HUD identities.</summary>
    private static CraftStationEditShape VerifyCraftStationEditCore(CraftStationPlan plan,CraftStationAuthoring.Prepared prepared,
        Guid owner,ForgeItemDefinition[] items,ProjectSharedKeyReport report)
    {
        var last=plan.Rows[^1];
        var authored=prepared.Draft.Document;
        var shape=CraftStationEdit.Recognize(plan.Scene,authored,owner,items)??throw new Exception("Canonical workshop not recognized.");
        if(!CraftStationEdit.SourcesAvailable(shape,report,items))throw new Exception("Workshop catalogue sources not accepted.");
        var editedRecipes=shape.Settings.Recipes.ToArray();
        var lastRecipe=editedRecipes[^1];var newInputs=lastRecipe.Inputs.ToArray();newInputs[0]=newInputs[0] with{Amount=1};
        editedRecipes[^1]=lastRecipe with{Inputs=newInputs,Amount=3,Requirement=new("Shop.Wallet",4)};
        var editedSettings=new CraftStationSettings(editedRecipes);
        var edit=CraftStationEdit.Apply(shape,editedSettings,[plan.Scene],items);
        CraftStationEdit.RequireActions(edit.Expected,edit,items);
        if(!edit.Expected.Nodes.Select(n=>n.Id).SequenceEqual(authored.Nodes.Select(n=>n.Id))||
            !edit.Expected.Connections.SequenceEqual(authored.Connections)||!edit.Expected.Events.SequenceEqual(authored.Events)||
            !edit.Expected.Variables.SequenceEqual(authored.Variables)||
            !SceneHud.Elements(edit.Plan.Scene).Select(e=>e.Id).SequenceEqual(SceneHud.Elements(plan.Scene).Select(e=>e.Id))||
            CraftStationEdit.Recognize(edit.Plan.Scene,edit.Expected,owner,items)?.Settings.Recipes[^1].Amount!=3)
            throw new Exception("Workshop editing replaced stable graph/HUD identities or failed to reopen.");
        var changedState=GraphSessionState.FromValues([new(items[0].QuantityKey,4),new(items[1].QuantityKey,4),new(items[6].QuantityKey,1),new("Shop.Wallet",3)]);
        var changedRun=edit.Draft.Compile().Instantiate(session:changedState);_=changedRun.Start();_=changedRun.Enter(owner);
        _=changedRun.ClickUi(plan.Prompt,GraphCompiler.MaxExecutionSteps);_=changedRun.ClickUi(last.Craft,GraphCompiler.MaxExecutionSteps);
        if(changedState.Read(items[0].QuantityKey)!=4||changedState.Read(last.Recipe.Output.QuantityKey)!=0)throw new Exception("Edited gate failed.");
        changedState.TryWrite("Shop.Wallet",4);changedState.TryWrite(last.Recipe.Output.QuantityKey,4);
        _=changedRun.ClickUi(last.Craft,GraphCompiler.MaxExecutionSteps);
        if(changedState.Read(items[0].QuantityKey)!=4||changedState.Read(last.Recipe.Output.QuantityKey)!=4)throw new Exception("Edited capacity failed.");
        changedState.TryWrite(last.Recipe.Output.QuantityKey,0);
        _=changedRun.ClickUi(last.Craft,GraphCompiler.MaxExecutionSteps);
        if(changedState.Read(items[0].QuantityKey)!=3||changedState.Read(items[1].QuantityKey)!=3||
            changedState.Read(items[6].QuantityKey)!=0||changedState.Read(last.Recipe.Output.QuantityKey)!=3)
            throw new Exception("Edited workshop changed atomic material/output amounts.");
        var removed=authored with{Connections=authored.Connections.Where(c=>c.FromNodeId!=shape.Entry).ToArray()};
        if(CraftStationEdit.Recognize(plan.Scene,removed,owner,items) is not null)throw new Exception("Modified workshop route was recognized.");
        edit.Draft.Undo(false);if(!ReferenceEquals(edit.Draft.Document,shape.Source))throw new Exception("Workshop quantities were not a single Undo.");
        return shape;
    }

    private static async Task<ProjectRecipeLibrary.Entry> VerifyRecipeLibraryCoreAsync(ForgeProjectManifest project,CraftStationSettings settings,
        ForgeItemDefinition[] items,ProjectSharedKeyReport report)
    {
        byte[] manifest=File.ReadAllBytes(project.ProjectFilePath);
        var entry=await ProjectRecipeLibrary.SaveNewAsync(project,"Workshop set",settings,report);
        var copy=await ProjectRecipeLibrary.SaveNewAsync(project,"Workshop set",settings,report);
        var listed=await ProjectRecipeLibrary.ReadCatalogAsync(project);
        if(entry.Id==copy.Id||!listed.Entries.Contains(entry)||!listed.Entries.Contains(copy)||listed.Incomplete||listed.Skipped!=0||
            !manifest.SequenceEqual(File.ReadAllBytes(project.ProjectFilePath)))throw new Exception("Recipe snapshots were not independent project assets.");
        var asset=await ProjectRecipeLibrary.ReadSelectedAsync(project,entry);
        if(!CraftStationEdit.SameValues(settings,ProjectRecipeLibrary.Resolve(asset,items,report)))throw new Exception("Recipe set lost bindings or quantities.");
        bool Reject(Action action){try{action();return false;}catch(InvalidDataException){return true;}}
        var lost=settings.Recipes[0].Output;
        if(!Reject(()=>ProjectRecipeLibrary.Resolve(asset,items.Where(i=>i.Id!=lost.Id).Append(lost with{Id=Guid.NewGuid()}).ToArray(),report))||
            !Reject(()=>ProjectRecipeLibrary.Resolve(asset,items.Select(i=>i.Id==lost.Id?i with{QuantityKey="Shop.Other"}:i).ToArray(),report))||
            !Reject(()=>ProjectRecipeLibrary.Resolve(asset,items.Select(i=>i.Id==lost.Id?i with{Capacity=1}:i).ToArray(),report)))
            throw new Exception("Recipe set accepted an unrelated item or changed capacity.");
        var renamed=items.Select(i=>i.Id==lost.Id?i with{Name="Updated item"}:i).ToArray();
        if(ProjectRecipeLibrary.Resolve(asset,renamed,report).Recipes[0].Output.Name!="Updated item")throw new Exception("Recipe set did not use current item metadata.");
        string path=Path.Combine(ProjectRecipeLibrary.Folder(project,false)!,copy.Id.ToString("N")+ProjectRecipeLibrary.Extension);
        byte[] bytes=File.ReadAllBytes(path);await File.AppendAllTextAsync(path," ");bool stale=false;
        try{_=await ProjectRecipeLibrary.ReadSelectedAsync(project,copy);}catch(InvalidDataException){stale=true;}
        if(!stale)throw new Exception("Changed library revision accepted.");await File.WriteAllBytesAsync(path,bytes);
        return entry;
    }

    private async Task VerifyCraftStationAsync(ForgeProjectManifest project,ForgeSceneManifest zone,Guid owner,SceneGraphSource source,
        ForgeItemDefinition[] items,ProjectSharedKeyReport report,string directory)
    {
        var (plan,prepared)=VerifyCraftStationCore(zone,owner,source,items,report);
        var last=plan.Rows[^1];var hud=SceneHud.Read(plan.Scene);
        var libraryEntry=await VerifyRecipeLibraryCoreAsync(project,plan.Settings,items,report);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        var window=new CraftStationWindow("Workshop",items,report,path=>InventorySlotIconReview.ReadAsync(directory,path),
            s=>CraftStationAuthoring.Create(zone,owner,s),s=>_=CraftStationAuthoring.Prepare(CraftStationAuthoring.Create(zone,owner,s),[zone],source),project:project);
        var task=window.ShowDialog<CraftStationWindow.Result?>(this);
        await Until(()=>window.IsVisible,"Workshop wizard missing.");
        var library=Pick<ComboBox>(window,"CraftRecipeLibrary");
        await Until(()=>library.Items.OfType<ProjectRecipeLibrary.Entry>().Any(e=>e.Id==libraryEntry.Id),"Recipe sets not available in workshop.");
        library.SelectedItem=library.Items.OfType<ProjectRecipeLibrary.Entry>().Single(e=>e.Id==libraryEntry.Id);
        Pick<Button>(window,"CraftRecipeLoad").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>Pick<ComboBox>(window,"CraftStationCount").SelectedItem is int n&&n==4&&Pick<TextBox>(window,"CraftStationAmount3").Text=="2","Recipe set did not prefill actual controls.");
        Pick<TextBox>(window,"CraftRecipeName").Text="Saved from form";
        Pick<Button>(window,"CraftRecipeSave").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>library.Items.OfType<ProjectRecipeLibrary.Entry>().Any(e=>e.Name=="Saved from form"),"Recipe set copy not saved from form.");
        Pick<ComboBox>(window,"CraftStationCount").SelectedItem=4;
        void Choose(string name,ForgeItemDefinition item)
        {
            var combo=Pick<ComboBox>(window,name);combo.SelectedItem=combo.Items.OfType<CraftStationWindow.ItemChoice>().Single(c=>c.Item?.Id==item.Id);
        }
        for(int i=0;i<4;i++){Choose("CraftStationOutput"+i,items[2+i]);Choose("CraftStationInput"+i+"_0",items[0]);
            Choose("CraftStationInput"+i+"_1",items[1]);Choose("CraftStationInput"+i+"_2",items[6]);}
        var amount=Pick<TextBox>(window,"CraftStationAmount0");var apply=Pick<Button>(window,"CraftStationCreate");
        amount.Text="7";await Until(()=>!apply.IsEnabled&&Pick<TextBlock>(window,"CraftStationStatus").Text is {} hint&&
            (hint.Contains("Рецепт 1",StringComparison.Ordinal)||hint.Contains("Recipe 1",StringComparison.Ordinal))&&
            (hint.Contains("количество результата",StringComparison.Ordinal)||hint.Contains("output amount",StringComparison.Ordinal)),"Excess quantity accepted or exact recipe diagnostic missing.");amount.Text="2";
        await Until(()=>apply.IsEnabled,"Valid workshop preview missing.");window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();
        var preview=Pick<HudPreviewCanvas>(window,"CraftStationHudPreview");
        if(preview.Children.OfType<Button>().Count(b=>b.IsVisible)!=5||preview.IsHitTestVisible)throw new Exception("Workshop preview is not the actual HUD.");
        CaptureTestWindow(window,"prototype-guided-mechanic-workshop");
        Pick<Button>(window,"CraftStationCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));await Until(()=>task.IsCompleted,"Workshop Cancel did not close.");
        if(await task is not null)throw new Exception("Workshop Cancel published settings.");
        var shape=VerifyCraftStationEditCore(plan,prepared,owner,items,report);
        // Open a persisted ordinary workshop through the real systems dashboard in a separate test scene.
        var editScene=await _projectService.CreateSceneAsync(project,"Workshop edit room");
        var craftPlayer=zone.Entities.Single(e=>e.Id==ScenePlayer.Read(zone).Id) with{Id=Guid.NewGuid()};
        var craftOwner=zone.Entities.Single(e=>e.Id==owner) with{Id=Guid.NewGuid(),Name="Workshop station"};
        editScene=new ScenePlayer(craftPlayer.Id,80).Write(editScene with{Entities=[craftPlayer,craftOwner]});
        var editPlan=CraftStationAuthoring.Create(editScene,craftOwner.Id,shape.Settings);
        var editPrepared=CraftStationAuthoring.Prepare(editPlan,[editPlan.Scene],null);
        await _projectService.SaveSceneAsync(project,editPlan.Scene);
        string editFile=Path.GetFileName(editScene.SceneFilePath);
        editScene=await _projectService.LoadSceneAsync(project,editFile);
        var persisted=await ProjectService.SaveSceneGraphAsync(project,editScene,editPrepared.Draft.Document,null);
        await ShowProjectAsync(project);
        if(!await SwitchSceneAsync(()=>_projectService.LoadSceneAsync(project,editFile),true))throw new Exception("Workshop scene could not open.");
        RefreshHierarchy(craftOwner.Id);var exactBefore=_currentScene!;byte[] originalBytes=File.ReadAllBytes(editScene.SceneFilePath);
        OnGameSystemsClick(this,new RoutedEventArgs());
        await Until(()=>OwnedWindows.OfType<GameSystemsWindow>().Any(w=>w.IsVisible),"Workshop dashboard not opened.");
        var dashboard=OwnedWindows.OfType<GameSystemsWindow>().Single(w=>w.IsVisible);
        var systemRows=Pick<ListBox>(dashboard,"GameSystemsRows");
        systemRows.SelectedItem=systemRows.Items.OfType<ListBoxItem>().Single(i=>i.Tag is GameSystemsWindow.SystemRow {Kind:GameSystemsWindow.SystemKind.CraftStation});
        var target=Pick<ComboBox>(dashboard,"GameSystemsTarget").SelectedItem as GameSystemsWindow.Target;
        if(target is not {Available:true,ExistingWizard:true,Node:null}||target.Entity!=craftOwner.Id)
            throw new Exception("Persisted workshop did not resolve to an editable wizard.");
        Pick<Button>(dashboard,"GameSystemsOpen").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<CraftStationWindow>().Any(w=>w.IsVisible),"Existing workshop window did not open.");
        var editWindow=OwnedWindows.OfType<CraftStationWindow>().Single(w=>w.IsVisible);
        if(Pick<ComboBox>(editWindow,"CraftStationCount").IsEnabled||Pick<ComboBox>(editWindow,"CraftStationOutput3").IsEnabled||
            Pick<ComboBox>(editWindow,"CraftStationInput3_0").IsEnabled||Pick<ComboBox>(editWindow,"CraftStationGate3").IsEnabled||
            Pick<TextBox>(editWindow,"CraftStationAmount3").Text!="2"||Pick<TextBox>(editWindow,"CraftStationMinimum3").Text!="3")
            throw new Exception("Existing workshop identity not locked or values not loaded.");
        Pick<TextBox>(editWindow,"CraftStationUnits3_0").Text="1";Pick<TextBox>(editWindow,"CraftStationAmount3").Text="3";
        Pick<TextBox>(editWindow,"CraftStationMinimum3").Text="4";
        await Until(()=>Pick<Button>(editWindow,"CraftStationCreate").IsEnabled,"Edited workshop preview unavailable.");
        editWindow.UpdateLayout();await Task.Delay(130);CaptureTestWindow(editWindow,"prototype-guided-mechanic-workshop-edit");
        Pick<Button>(editWindow,"CraftStationCreate").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Edited workshop draft did not open.");
        var graphWindow=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!ReferenceEquals(exactBefore,_currentScene)||!originalBytes.SequenceEqual(File.ReadAllBytes(editScene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,editScene))?.Digest!=persisted.Digest)
            throw new Exception("Workshop edit published before explicit save.");
        Pick<Button>(graphWindow,"GraphSaveButton").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        await Until(()=>!graphWindow.IsVisible&&!_confirming,"Workshop edit Save Together failed.");
        var editedScene=await _projectService.LoadSceneAsync(project,editFile);
        var editedSource=await ProjectService.ReadSceneGraphSourceAsync(project,editedScene)??throw new Exception("Saved workshop graph missing.");
        var editedShape=CraftStationEdit.Recognize(editedScene,editedSource.Document,craftOwner.Id,items)??throw new Exception("Saved workshop no longer recognized.");
        if(editedShape.Settings.Recipes[^1].Amount!=3||editedShape.Settings.Recipes[^1].Inputs[0].Amount!=1||
            !persisted.Document.Nodes.Select(n=>n.Id).SequenceEqual(editedSource.Document.Nodes.Select(n=>n.Id))||
            !persisted.Document.Connections.SequenceEqual(editedSource.Document.Connections)||!_history.CanUndo)
            throw new Exception("Saved workshop edit lost exact IDs or local history.");
        // Same engine path used by F5 and standalone: actual zone occupancy and clickable HUD, not the wizard model.
        var session=GraphSessionState.FromValues([new(items[0].QuantityKey,4),new(items[1].QuantityKey,4),new(items[6].QuantityKey,1),new("Shop.Wallet",3)]);
        using(var world=EngineRuntimeService.StartScene(directory,plan.Scene.Entities,plan.Scene.Entities.Single(e=>e.Id==ScenePlayer.Read(plan.Scene).Id),
            80,"WASD",graph:prepared.Draft.Compile(),hud:hud,session:session))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.IsHudVisible(plan.Prompt)||world.QueueHudClick(last.Craft))throw new Exception("Workshop accepts distant interaction.");
            world.SetMovementKey(3,true);for(int i=0;i<180&&!world.IsHudVisible(plan.Prompt);i++)world.Step();world.SetMovementKey(3,false);
            if(!world.QueueHudClick(plan.Prompt))throw new Exception("Workshop native prompt inaccessible.");world.Step();
            if(!world.IsHudVisible(last.Craft)||!world.QueueHudClick(last.Craft))throw new Exception("Workshop native recipe inaccessible.");world.Step();
            if(world.SessionState.Read(items[0].QuantityKey)!=2||world.SessionState.Read(items[1].QuantityKey)!=3||
                world.SessionState.Read(items[6].QuantityKey)!=0||world.SessionState.Read(last.Recipe.Output.QuantityKey)!=2)
                throw new Exception("Workshop native transaction mismatch.");
        }
    }

    private sealed class ShopDistanceReader(Guid owner,Guid player):IGraphTransformReader
    {
        internal double Distance=20;
        public bool TryReadTransform(Guid entity,out GraphTransformSample sample)
        {
            sample=new(entity==player?Distance:0,0,0,1,1);
            return entity==owner||entity==player;
        }
    }

    private static void VerifyDialogueShop(ForgeSceneManifest zone,Guid owner,SceneGraphSource source,ShopSettings baseline)
    {
        const string signal="Shop.Dialogue";
        var talk=new DialoguePlan{Pages=[new(){Speaker="Merchant",Line="Trade?",Answers=[new(){Text="Trade",Next=0,Requirement=new(){Key="Shop.Trust",Operation="ge",Value=2},
            Actions=[new(){Key=signal,Operation="add",Amount=1},new(){Key="Shop.Other",Operation="set",Amount=1}]}]}]};
        var dialogue=ObjectDialogueAuthoring.Create(zone,owner,talk,true);
        Guid talkPrompt=dialogue.Prompt??throw new Exception("Test dialogue has no prompt.");
        var original=ObjectDialogueAuthoring.Prepare(dialogue,[zone],source);
        var graph=original.Draft.Document;var talkSource=new SceneGraphSource(graph,GraphJson.Serialize(graph));
        var settings=baseline with{Offers=[baseline.Offers[0] with{SellPrice=3}],DialogueSignal=new(signal,80)};
        var plan=ShopAuthoring.Create(dialogue.Scene,owner,settings,graph);
        var prepared=ShopAuthoring.Prepare(plan,[plan.Scene],talkSource);var result=prepared.Draft.Document;
        if(plan.Prompt!=Guid.Empty||!graph.Nodes.All(n=>result.Nodes.Contains(n))||
            result.Nodes.Count(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit)!=graph.Nodes.Count(n=>n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit))
            throw new Exception("Dialogue shop replaced original nodes or generated another invitation/zone.");
        ShopAuthoring.RequireActions(result,plan,prepared);
        var shape=ObjectDialogueEdit.Recognize(plan.Scene,result,owner)??throw new Exception("Linked dialogue no longer editable.");
        if(shape.ShopSignalKey!=signal||shape.ProtectedShopEffects?.Length!=1)throw new Exception("Terminal shop signal not protected.");
        var edited=ProjectDialogueLibrary.Copy(shape.Initial);
        edited.Pages[0].Line="Trade with me?";edited.Pages[0].Answers[0].Text="Open store";edited.Pages[0].Answers[0].Actions[1].Amount=2;
        var rejected=ProjectDialogueLibrary.Copy(edited);rejected.Pages[0].Answers[0].Actions[0].Amount=2;
        if(shape.Accepts(rejected))throw new Exception("Linked dialogue accepted a different signal increment.");
        rejected=ProjectDialogueLibrary.Copy(edited);rejected.Pages[0].Answers[0].Requirement!.Value=1;
        if(shape.Accepts(rejected))throw new Exception("Linked dialogue allowed a change to the protected reply requirement.");
        rejected=ProjectDialogueLibrary.Copy(edited);rejected.Pages[0].Answers[0].Next=1;
        if(shape.PreservesShopSignal(rejected))throw new Exception("Linked dialogue allowed a nonterminal signal.");
        rejected=ProjectDialogueLibrary.Copy(edited);rejected.Pages[0].Answers[0].Actions[1].Key=signal;
        if(shape.PreservesShopSignal(rejected))throw new Exception("Linked dialogue allowed a second writer.");
        // Unknown external customization of the original prompt remains incompatible.
        var shopPromptHide=result.Nodes.First(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&
            SceneGraphDraft.ReadId(n,"element_id")==talkPrompt&&!graph.Nodes.Any(old=>old.Id==n.Id)&&
            n.Properties["visible"].ValueKind==System.Text.Json.JsonValueKind.False);
        var customized=result with{Nodes=result.Nodes.Select(n=>n.Id==shopPromptHide.Id?n with{
            Properties=new(n.Properties){["visible"]=System.Text.Json.JsonSerializer.SerializeToElement(true)}}:n).ToArray()};
        if(ObjectDialogueEdit.Recognize(plan.Scene,customized,owner) is not null)
            throw new Exception("Linked dialogue accepted a customized external prompt action.");
        prepared.Draft.UpdateObjectDialogue(plan.Scene,shape,edited);
        var updated=prepared.Draft.Document;
        if(!updated.Nodes.Select(n=>n.Id).SequenceEqual(result.Nodes.Select(n=>n.Id))||
            !updated.Connections.Select(e=>e.Id).SequenceEqual(result.Connections.Select(e=>e.Id))||
            ObjectDialogueEdit.Recognize(plan.Scene,updated,owner)?.Initial.Pages[0].Line!=edited.Pages[0].Line)
            throw new Exception("Linked dialogue edit lost identities or recognition.");
        ShopAuthoring.RequireActions(updated,plan,prepared);
        var shopShape=ShopEdit.Recognize(plan.Scene,updated,owner,[settings.Offers[0].Item])??throw new Exception("Dialogue shop edit unavailable.");
        var editedShop=settings with{Offers=[settings.Offers[0] with{Price=6,Amount=2,SellPrice=4}]};
        var shopEdit=ShopEdit.Apply(shopShape,editedShop,[plan.Scene],[settings.Offers[0].Item]);
        if(!shopEdit.Expected.Nodes.Select(n=>n.Id).SequenceEqual(updated.Nodes.Select(n=>n.Id))||
            !shopEdit.Expected.Connections.SequenceEqual(updated.Connections)||
            ObjectDialogueEdit.Recognize(shopEdit.Plan.Scene,shopEdit.Expected,owner)?.ShopSignalKey!=signal)
            throw new Exception("Dialogue shop edit damaged UUIDs or terminal signal.");
        var state=GraphSessionState.FromValues([new(signal,7),new(settings.CurrencyKey,12),new(settings.Offers[0].StockKey!,2)]);
        var spatial=new ShopDistanceReader(owner,ScenePlayer.Read(zone).Id!.Value);
        var context=new GraphGameSnapshot(100,0,0){TransformReader=spatial};
        var program=shopEdit.Draft.Compile();var runtime=program.Instantiate(session:state);_=runtime.Start(context);
        GraphGameCommand[] Tick()
        {
            var commands=new List<GraphGameCommand>();
            foreach(Guid timer in runtime.AdvanceTimerTick())commands.AddRange(runtime.FireTimer(timer,GraphCompiler.MaxExecutionSteps,context).Commands);
            return commands.ToArray();
        }
        bool Shown(IEnumerable<GraphGameCommand> commands,Guid id,bool visible)=>commands.Any(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.HudElementId==id&&c.Visible==visible);
        GraphDispatchResult Click(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxExecutionSteps,context);
        for(int i=0;i<6;i++)if(Shown(Tick(),plan.Close,true))throw new Exception("Saved dialogue result auto-opened shop.");
        _=runtime.Enter(owner,game:context);_=Click(talkPrompt);_=Click(dialogue.Replies[0]);
        if(Shown(Tick(),plan.Close,true)||state.Read(signal)!=7||state.Read("Shop.Other")!=0)throw new Exception("Denied reply opened the merchant or changed its values.");
        if(!state.TryWrite("Shop.Trust",2))throw new Exception("Fixture trust value failed.");
        _=Click(dialogue.Replies[0]);var opened=Tick();
        if(state.Read(signal)!=8||state.Read("Shop.Other")!=2||!Shown(opened,plan.Close,true)||!Shown(opened,talkPrompt,false))
            throw new Exception("Terminal reply did not open shop or hide dialogue invitation.");
        _=Click(plan.Offers[0].Buy);
        if(state.Read(settings.CurrencyKey)!=6||state.Read(settings.Offers[0].Item.QuantityKey)!=2)throw new Exception("Dialogue shop buy failed.");
        spatial.Distance=200;
        _=Click(plan.Offers[0].Buy);_=Click(plan.Offers[0].Sell!.Value);
        if(state.Read(settings.CurrencyKey)!=6||state.Read(settings.Offers[0].Item.QuantityKey)!=2)throw new Exception("Far dialogue shop accepted a stale click.");
        _=runtime.Exit(owner,game:context);
        var closing=Enumerable.Range(0,6).SelectMany(_=>Tick()).ToArray();
        if(!Shown(closing,plan.Close,false)||Shown(closing,talkPrompt,true))throw new Exception("Leaving did not hide shop or incorrectly restored dialogue prompt.");
        spatial.Distance=20;_=runtime.Enter(owner,game:context);_=Click(talkPrompt);_=Click(dialogue.Replies[0]);
        if(!Shown(Tick(),plan.Close,true)||state.Read(signal)!=9)throw new Exception("Repeated dialogue did not rearm the shop.");
        var closed=Click(plan.Close);
        if(!Shown(closed.Commands,talkPrompt,true)||!Shown(closed.Commands,plan.Close,false))throw new Exception("Manual close did not restore idle dialogue invitation.");
        runtime=program.Instantiate(session:state.Clone());_=runtime.Start(context);
        if(Shown(Tick(),plan.Close,true))throw new Exception("Saved repeated result opened shop on load.");
        shopEdit.Draft.Undo(false);if(!ReferenceEquals(shopEdit.Draft.Document,updated))throw new Exception("Dialogue shop terms were not one Undo.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,result))throw new Exception("Linked dialogue edit was not one Undo.");
        prepared.Draft.Undo(false);if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Dialogue shop was not one Undo.");
    }

    private static void VerifyShopSale(ForgeSceneManifest zone,Guid owner,SceneGraphSource source,ShopSettings baseline)
    {
        var offer=baseline.Offers[0] with {SellPrice=3,Requirement=new SharedValueRequirement("Shop.Level",2)};
        var settings=baseline with{Offers=[offer,baseline.Offers[1] with {SellPrice=2}]};
        if((settings with{Offers=[offer with {SellPrice=offer.Price+1}]}).IsValid)throw new Exception("Shop allowed buy/sell arbitrage.");
        var plan=ShopAuthoring.Create(zone,owner,settings);
        var draft=ShopAuthoring.Prepare(plan,[plan.Scene],source).Draft;
        var state=GraphSessionState.FromValues([new(settings.CurrencyKey,10),new(offer.Item.QuantityKey,2),
            new(offer.StockKey!,4),new("Shop.Level",1),new(settings.Offers[1].Item.QuantityKey,2)]);
        var runtime=draft.Compile().Instantiate(session:state);_=runtime.Start();
        void Click(Guid button)=>runtime.ClickUi(button,GraphCompiler.MaxExecutionSteps);
        Guid sell=plan.Offers[0].Sell!.Value;
        void Verify(int cash,int owned,int stock)
        {
            if(state.Read(settings.CurrencyKey)!=cash||state.Read(offer.Item.QuantityKey)!=owned||
                state.Read(offer.StockKey!)!=stock)throw new Exception("Sale did not preserve the atomic stock-and-wallet contract.");
        }
        Click(sell);Verify(10,2,4);_=runtime.Enter(owner);Click(plan.Prompt);Click(sell);Verify(10,2,4);
        state.TryWrite("Shop.Level",2);Click(sell);Verify(13,1,5);
        state.TryWrite(settings.CurrencyKey,int.MaxValue);Click(sell);Verify(int.MaxValue,1,5);
        state.TryWrite(settings.CurrencyKey,13);state.TryWrite(offer.StockKey!,int.MaxValue);Click(sell);Verify(13,1,int.MaxValue);
        state.TryWrite(offer.StockKey!,5);Click(sell);Verify(16,0,6);Click(sell);Verify(16,0,6);
        Click(plan.Offers[0].Buy);Verify(11,1,5);
        Click(plan.Offers[1].Sell!.Value);
        if(state.Read(settings.Offers[1].Item.QuantityKey)!=0||state.Read(settings.CurrencyKey)!=13)
            throw new Exception("Unlimited sale did not return exact price.");
        _=runtime.Exit(owner);Click(sell);Verify(13,1,5);
        var restoredState=state.Clone();var restored=draft.Compile().Instantiate(session:restoredState);_=restored.Start();
        _=restored.ClickUi(sell,GraphCompiler.MaxExecutionSteps);
        if(!restoredState.Inspect().SequenceEqual(state.Inspect()))throw new Exception("Restored closed shop accepted sale.");
        var definitions=settings.Offers.Select(o=>o.Item).ToArray();
        var shape=ShopEdit.Recognize(plan.Scene,draft.Document,owner,definitions)??throw new Exception("Normal shop edit unavailable.");
        var changed=settings with{Offers=[offer with{Price=6,Amount=2,SellPrice=4,Requirement=new("Shop.Level",3)},settings.Offers[1]]};
        var edit=ShopEdit.Apply(shape,changed,[plan.Scene],definitions);
        if(!shape.Source.Nodes.Select(n=>n.Id).SequenceEqual(edit.Expected.Nodes.Select(n=>n.Id))||
            !shape.Source.Connections.SequenceEqual(edit.Expected.Connections))throw new Exception("Normal shop edit changed graph IDs.");
        var retained=GraphSessionState.FromValues([new(settings.CurrencyKey,10),new(offer.Item.QuantityKey,2),new(offer.StockKey!,4),new("Shop.Level",2)]);
        var current=edit.Draft.Compile().Instantiate(session:retained);_=current.Start();_=current.Enter(owner);_=current.ClickUi(plan.Prompt,GraphCompiler.MaxExecutionSteps);
        void Trade(Guid button)=>current.ClickUi(button,GraphCompiler.MaxExecutionSteps);
        Trade(plan.Offers[0].Buy);if(retained.Read(settings.CurrencyKey)!=10||retained.Read(offer.StockKey!)!=4)throw new Exception("Edited threshold not enforced.");
        retained.TryWrite("Shop.Level",3);Trade(plan.Offers[0].Buy);
        if(retained.Read(settings.CurrencyKey)!=4||retained.Read(offer.Item.QuantityKey)!=4||retained.Read(offer.StockKey!)!=2)
            throw new Exception("Edited buy price/amount/stock incorrect.");
        retained.TryWrite(offer.StockKey!,int.MaxValue-1);Trade(sell);
        if(retained.Read(settings.CurrencyKey)!=4||retained.Read(offer.Item.QuantityKey)!=4)throw new Exception("Edited sale overflow guard weakened.");
        retained.TryWrite(offer.StockKey!,2);Trade(sell);
        if(retained.Read(settings.CurrencyKey)!=8||retained.Read(offer.Item.QuantityKey)!=2||retained.Read(offer.StockKey!)!=4)
            throw new Exception("Edited sale price/amount/stock incorrect.");
        var bad=shape.Source.Nodes.Single(n=>n.Id==shape.Rows[0].Buy.PriceCheck);
        var customized=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>n.Id==bad.Id?n with{
            Properties=new(n.Properties){["value"]=System.Text.Json.JsonSerializer.SerializeToElement(1)}}:n).ToArray()};
        if(ShopEdit.Recognize(plan.Scene,customized,owner,definitions) is not null)throw new Exception("Mismatched wallet guard accepted.");
        edit.Draft.Undo(false);if(!ReferenceEquals(edit.Draft.Document,shape.Source))throw new Exception("Normal shop edit was not one Undo.");

    }
    /// <summary>One actual merchant path from the selected object to a saved graph and exact persistent item keys.</summary>
    private async Task VerifyShopAsync(DirectoryInfo root)
    {
        const string cash="Shop.Wallet",first="Shop.Medkit",second="Shop.Gem",stock="Shop.Stock";
        var project=await _projectService.CreateAsync(root.FullName,"Merchant authoring");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(cash,12),new(first,4),new(second,0),new(stock,2)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var medkit=new ForgeItemDefinition(Guid.NewGuid(),"Medkit",first,InventoryTestAsset,1,6,"heal",1,25);
        var gem=new ForgeItemDefinition(Guid.NewGuid(),"Gem",second,InventoryTestAsset,1,6,"none",0,0);
        var extras=Enumerable.Range(0,6).Select(i=>new ForgeItemDefinition(Guid.NewGuid(),"Offer "+(i+3),"Shop.Extra"+i,InventoryTestAsset,1,6,"none",0,0)).ToArray();
        project=await ProjectService.UpdateItemsAsync(project,[medkit,gem,..extras]);
        var scene=await _projectService.LoadMainSceneAsync(project);
        ForgeSceneEntity Entity(string name,double x)=>SceneBox2D.Write(ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1)),new SceneBox2D(20,20));
        var player=Entity("Player",0);var merchant=Entity("Merchant",150);
        var checkpoint=SceneBox2D.Write(Entity("Checkpoint",-80),new SceneBox2D(24,30,IsTrigger:true,TriggerAction:6));
        scene=new ScenePlayer(player.Id,80).Write(scene with{Entities=[player,merchant,checkpoint]});
        await _projectService.SaveSceneAsync(project,scene);scene=await _projectService.LoadMainSceneAsync(project);
        var prior=MessageGraph("Merchant prior");var saved=await ProjectService.SaveSceneGraphAsync(project,scene,prior,null);
        var source=new SceneGraphSource(saved.Document,saved.Bytes);
        var settings=new ShopSettings(cash,"Wallet",[new(medkit,5,1,stock),new(gem,4,2,null)]);
        var report=await ProjectService.ReadProjectSharedKeysAsync(project,scene,prior,[scene]);
        if(!settings.SourcesAvailable(report,[medkit,gem])||
            (settings with{Offers=[new(medkit,5,1,first)]}).IsValid||
            (settings with{CurrencyKey=first}).IsValid)
            throw new Exception("Shop accepted aliased wallet/item/stock keys.");
        var zone=ObjectDialogueAuthoring.ZoneScene(scene,merchant.Id,prior,32,32);
        var plan=ShopAuthoring.Create(zone,merchant.Id,settings);
        VerifyExpandedShop(zone,merchant.Id,source);
        await VerifyCraftStationAsync(project,zone,merchant.Id,source,[medkit,gem,..extras],report,directory);
        VerifyShopSale(zone,merchant.Id,source,settings);
        VerifyDialogueShop(zone,merchant.Id,source,settings);
        var prepared=ShopAuthoring.Prepare(plan,[scene],source);
        var authored=prepared.Draft.Document;prepared.Draft.Undo(false);
        if(!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Shop draft was not one Undo.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Shop redo changed identities.");
        var state=GraphSessionState.FromValues([new(cash,12),new(first,4),new(second,0),new(stock,2)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:state);_=runtime.Start();
        GraphDispatchResult Click(Guid id)=>runtime.ClickUi(id,GraphCompiler.MaxNodes);
        void Expected(int money,int med,int g,int seller)
        {
            if(state.Read(cash)!=money||state.Read(first)!=med||state.Read(second)!=g||state.Read(stock)!=seller)
                throw new Exception("Shop transaction did not conserve exact resources.");
        }
        _=Click(plan.Offers[0].Buy);Expected(12,4,0,2);
        _=runtime.Enter(merchant.Id);_=Click(plan.Offers[0].Buy);Expected(12,4,0,2);
        _=Click(plan.Prompt);_=Click(plan.Offers[0].Buy);Expected(7,5,0,1);
        _=Click(plan.Offers[0].Buy);Expected(2,6,0,0);
        _=Click(plan.Offers[0].Buy);_=Click(plan.Offers[1].Buy);Expected(2,6,0,0);
        state.TryWrite(cash,10);state.TryWrite(first,4);_=Click(plan.Offers[0].Buy);Expected(10,4,0,0); // Merchant sold out.
        _=Click(plan.Offers[1].Buy);Expected(6,4,2,0);
        state.TryWrite(second,5);_=Click(plan.Offers[1].Buy);Expected(6,4,5,0); // Capacity.
        _=Click(plan.Close);state.TryWrite(second,0);_=Click(plan.Offers[1].Buy);Expected(6,4,0,0);
        _=Click(plan.Prompt);_=runtime.Exit(merchant.Id);_=Click(plan.Offers[1].Buy);Expected(6,4,0,0);
        // Check the actual owner-first command, review and guarded combined scene/graph publication.
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string digest=source.Digest;
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(merchant.Id);
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Press(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        void StartShop()=>InspectorLogicChoices(scene,scene.Entities.Single(e=>e.Id==merchant.Id)).Single(m=>m.Name=="InspectorLogicShop").RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        StartShop();await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Shop authoring did not open.");
        var window=OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible);
        Press(Pick<Button>(window,"ShopCancel"));await Until(()=>!window.IsVisible&&!_confirming,"Shop cancel did not finish.");
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Shop cancel changed scene/graph.");
        StartShop();await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Shop re-open did not finish.");
        window=OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible);
        void Select(string name,string match)
        {
            var box=Pick<ComboBox>(window,name);box.SelectedItem=box.Items.Cast<object>().Single(o=>o.ToString()!.Contains(match,StringComparison.Ordinal));
        }
        Select("ShopCurrency",cash);Pick<ComboBox>(window,"ShopOfferCount").SelectedItem=8;
        Select("ShopItem0","Medkit");Select("ShopItem1","Gem");Select("ShopStock0",stock);
        for(int i=2;i<8;i++){Select("ShopItem"+i,extras[i-2].Name);Pick<TextBox>(window,"ShopPrice"+i).Text=(i+5).ToString(System.Globalization.CultureInfo.InvariantCulture);}
        Pick<TextBox>(window,"ShopPrice0").Text="5";Pick<TextBox>(window,"ShopPrice1").Text="4";Pick<TextBox>(window,"ShopAmount1").Text="2";
        Pick<CheckBox>(window,"ShopSaleEnabled0").IsChecked=true;Pick<TextBox>(window,"ShopSalePrice0").Text="3";
        var apply=Pick<Button>(window,"ShopCreate");await Until(()=>apply.IsEnabled,"Reviewed shop preview unavailable.");
        window.UpdateLayout();await Task.Delay(130);window.UpdateLayout();
        var actualPreview=Pick<HudPreviewCanvas>(window,"ShopHudPreview");
        if(actualPreview.Children.OfType<Button>().Count(b=>b.IsVisible)!=10||actualPreview.IsHitTestVisible)
            throw new Exception("Eight-offer preview did not display the real passive HUD.");
        CaptureTestWindow(window,"merchant-authoring");
        Press(apply);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Shop draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||(await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=digest)
            throw new Exception("Shop published before explicit save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Shop Save Together failed.");
        var reopened=await _projectService.LoadMainSceneAsync(project);var published=await ProjectService.LoadSceneGraphAsync(project,reopened);
        if(published is null||SceneTriggerZone2D.Read(reopened.Entities.Single(e=>e.Id==merchant.Id)) is null||
            SceneHud.Read(reopened).Buttons.Length!=11||!_history.CanUndo)
            throw new Exception("Merchant HUD, zone or graph not saved.");
        var beforeEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Existing shop graph unavailable.");
        var oldHud=SceneHud.Elements(reopened).Select(e=>e.Id).ToArray();byte[] beforeScene=File.ReadAllBytes(reopened.SceneFilePath);
        await ShowProjectAsync(project);scene=_currentScene!;RefreshHierarchy(merchant.Id);
        StartShop();await Until(()=>OwnedWindows.OfType<ShopWindow>().Any(w=>w.IsVisible),"Existing shop edit form not opened.");
        window=OwnedWindows.OfType<ShopWindow>().Single(w=>w.IsVisible);
        if(Pick<ComboBox>(window,"ShopItem0").IsEnabled||Pick<ComboBox>(window,"ShopCurrency").IsEnabled||
            Pick<ComboBox>(window,"ShopOfferCount").IsEnabled||Pick<CheckBox>(window,"ShopSaleEnabled0").IsEnabled)
            throw new Exception("Existing shop identities not locked.");
        Pick<TextBox>(window,"ShopPrice0").Text="6";Pick<TextBox>(window,"ShopAmount0").Text="2";Pick<TextBox>(window,"ShopSalePrice0").Text="7";
        var update=Pick<Button>(window,"ShopCreate");await Until(()=>!update.IsEnabled&&Pick<TextBlock>(window,"ShopStatus").Text is {} hint&&
            (hint.Contains("Предложение 1",StringComparison.Ordinal)||hint.Contains("Offer 1",StringComparison.Ordinal))&&
            (hint.Contains("не выше цены покупки",StringComparison.Ordinal)||hint.Contains("no higher than the buy price",StringComparison.Ordinal)),"Illegal edited sale accepted or exact offer diagnostic missing.");
        Pick<TextBox>(window,"ShopSalePrice0").Text="4";await Until(()=>update.IsEnabled,"Existing shop terms not accepted.");
        window.UpdateLayout();await Task.Delay(130);CaptureTestWindow(window,"merchant-edit");
        Press(update);await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Existing shop edit draft missing.");
        graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        if(!beforeScene.SequenceEqual(File.ReadAllBytes(reopened.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,reopened))?.Digest!=beforeEdit.Digest)
            throw new Exception("Existing shop edit wrote before explicit Save.");
        Press(Pick<Button>(graph,"GraphSaveButton"));await Until(()=>!graph.IsVisible&&!_confirming,"Existing shop edit Save Together failed.");
        reopened=await _projectService.LoadMainSceneAsync(project);published=await ProjectService.LoadSceneGraphAsync(project,reopened)??throw new Exception("Edited shop graph missing.");
        var afterEdit=await ProjectService.ReadSceneGraphSourceAsync(project,reopened)??throw new Exception("Edited shop source missing.");
        if(!oldHud.SequenceEqual(SceneHud.Elements(reopened).Select(e=>e.Id))||
            !beforeEdit.Document.Nodes.Select(n=>n.Id).SequenceEqual(afterEdit.Document.Nodes.Select(n=>n.Id))||
            !beforeEdit.Document.Connections.SequenceEqual(afterEdit.Document.Connections))throw new Exception("Shop edit changed authored IDs.");
        // Actual native HUD, transaction, exit and checkpoint reload use the authored graph, not the wizard model.
        var hud=SceneHud.Read(reopened);
        Guid prompt=hud.Buttons.Single(b=>b.Text.StartsWith(ShopAuthoring.L("Торговля: ","Trade: "),StringComparison.Ordinal)).Id;
        Guid purchase=hud.Buttons.Single(b=>b.Text==ShopAuthoring.L("Купить ","Buy ")+"2 / 6").Id;
        Guid sale=hud.Buttons.Single(b=>b.Text==ShopAuthoring.L("Продать ","Sell ")+"2 / 4").Id;
        string saveDirectory=Path.Combine(root.FullName,"MerchantCheckpointSaves");
        var saveStore=new ProjectForge.Gameplay.CheckpointSaveStore(saveDirectory,project.ProjectId);
        using(var world=EngineRuntimeService.StartScene(directory,reopened.Entities,reopened.Entities.Single(e=>e.Id==player.Id),
            80,"WASD",graph:published.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.IsHudVisible(prompt)||world.QueueHudClick(purchase))throw new Exception("Merchant accepted distant interaction.");
            world.SetMovementKey(3,true);for(int i=0;i<180&&!world.IsHudVisible(prompt);i++)world.Step();world.SetMovementKey(3,false);
            if(!world.QueueHudClick(prompt))throw new Exception("Native merchant prompt inaccessible.");
            world.Step();
            if(hud.Buttons.Count(b=>world.IsHudVisible(b.Id))!=10)throw new Exception("Native eight-offer shop did not reveal every offer.");
            if(!world.IsHudVisible(purchase)||!world.QueueHudClick(purchase))throw new Exception("Native buy button inaccessible.");
            world.Step();
            if(world.SessionState.Read(cash)!=6||world.SessionState.Read(first)!=6||world.SessionState.Read(stock)!=0)
                throw new Exception("Native merchant purchase was not atomic.");
            if(!world.IsHudVisible(sale)||!world.QueueHudClick(sale))throw new Exception("Native sell button inaccessible.");
            world.Step();
            if(world.SessionState.Read(cash)!=10||world.SessionState.Read(first)!=4||world.SessionState.Read(stock)!=2)
                throw new Exception("Native sale was not atomic.");
            world.SetMovementKey(1,true);for(int i=0;i<360&&!world.HasCheckpoint;i++)world.Step();world.SetMovementKey(1,false);
            var reached=world.CaptureCheckpoint()??throw new Exception("Merchant checkpoint unreachable.");
            if(reached.Zone!=checkpoint.Id||world.IsHudVisible(purchase)||world.QueueHudClick(purchase)||
                reached.SharedState is not {} savedState||savedState.Read(cash)!=10||savedState.Read(first)!=4||savedState.Read(stock)!=2)
                throw new Exception("Merchant exit or checkpoint lost purchase.");
            world.SessionState.TryWrite(cash,99);world.SessionState.TryWrite(first,99);world.SessionState.TryWrite(stock,99);
            saveStore.Save(GameCheckpointPersistence.Capture(project.ProjectId,reopened.SceneId,world.CaptureCheckpoint()!));
        }
        var fresh=await _projectService.OpenAsync(project.ProjectFilePath);
        var reloaded=await _projectService.LoadMainSceneAsync(fresh);
        var restore=GameCheckpointPersistence.Restore(fresh.ProjectId,[reloaded],saveStore.Load());
        var graphAsset=await ProjectService.LoadSceneGraphAsync(fresh,restore.Scene)??throw new Exception("Saved merchant missing.");
        var loadedHud=SceneHud.Read(restore.Scene);
        using(var world=EngineRuntimeService.StartScene(directory,restore.Scene.Entities,restore.Scene.Entities.Single(e=>e.Id==player.Id),
            80,"WASD",restore.Checkpoint,graph:graphAsset.Compiled,hud:loadedHud,session:ForgeSessionDefaults.CreateSession(fresh)))
        {
            world.SetPreviewFocus(true);world.SetPaused(true);
            if(world.SessionState.Read(cash)!=10||world.SessionState.Read(first)!=4||world.SessionState.Read(stock)!=2||
                world.ReadHudValue(loadedHud.Texts.Single(t=>t.Binding?.SessionKey==cash).Binding!)!=10||
                world.ReadHudValue(loadedHud.Texts.Single(t=>t.Binding?.SessionKey==stock).Binding!)!=2||
                world.IsHudVisible(purchase)||world.QueueHudClick(purchase)||world.IsHudVisible(sale)||world.QueueHudClick(sale))
                throw new Exception("Reload changed merchant balances, stock or closed state.");
        }
    }
}
