using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private const string InventoryTestAsset="Assets/Sprites/crystal.png",InventoryTestMedkits="Inventory.Medkits",InventoryTestCoins="Inventory.Coins";
    private static ForgeSceneManifest InventoryFixture(ForgeSceneManifest scene)
    {
        ForgeSceneEntity Object(string name,double x)=>ForgeSceneTransform2D.Write(new ForgeSceneEntity{Id=Guid.NewGuid(),Name=name},new ForgeTransform2D(x,0,0,1,1));
        var player=SceneBox2D.Write(Object("Actor",0),new SceneBox2D(4,4));
        var damage=SceneBox2D.Write(Object("Damage",100),new SceneBox2D(8,20,IsTrigger:true,TriggerAction:4,TriggerAmount:60));
        var hud=new HudDocument{Version=1,Texts=[new HudText{Id=Guid.NewGuid(),Text="Previous HUD",Anchor=HudAnchor.TopLeft,OffsetX=6,OffsetY=6,Width=200,Height=30,FontSize=16,Color="#FFFFFF"}]};
        return SceneHud.Write(new ScenePlayer(player.Id,60).Write(scene with{Entities=[player,damage]}),hud);
    }
    private static InventorySlotsSettings InventoryFixtureSettings(bool third=false)=>new("Items","I",third?
        [new("Medkit",InventoryTestMedkits,InventoryTestAsset,InventorySlotAction.Heal,2,25),new("Coin",InventoryTestCoins,InventoryTestAsset,InventorySlotAction.Consume,1,0),new("Gem","Inventory.Gems",InventoryTestAsset,InventorySlotAction.None,0,0)]:
        [new("Medkit",InventoryTestMedkits,InventoryTestAsset,InventorySlotAction.Heal,2,25),new("Coin",InventoryTestCoins,InventoryTestAsset,InventorySlotAction.Consume,1,0)]);

    /// <summary>Portable exact graph compiler and authored layout checks, independent of a native window/solver.</summary>
    internal static void VerifyInventorySlotsCoreForSmoke()
    {
        var scene=InventoryFixture(new ForgeSceneManifest{SceneId=Guid.NewGuid()});
        var original=MessageGraph("Existing logic");var source=new SceneGraphSource(original,GraphJson.Serialize(original));
        var baseHud=SceneHud.Read(scene);var plan=InventorySlotsPlan.Create(baseHud,InventoryFixtureSettings(true));
        var proposed=SceneHud.Write(scene,plan.Hud);
        var prepared=InventorySlotsAuthoring.Prepare(proposed,[proposed],source,plan);
        var authored=prepared.Draft.Document;
        if(!original.Events.All(e=>authored.Events.Contains(e))||!baseHud.Texts.All(t=>plan.Hud.Texts.Contains(t))||
            plan.Elements.Length!=12||plan.Elements.Distinct().Count()!=12||!prepared.Baseline.Nodes.SequenceEqual(original.Nodes))
            throw new Exception("Inventory replaced prior authored elements, events or IDs.");
        InventorySlotsAuthoring.RequireActions(authored,plan);
        prepared.Draft.Undo(false);bool rejected=false;
        try{InventorySlotsAuthoring.RequireActions(prepared.Draft.Document,plan);}catch(InvalidOperationException){rejected=true;}
        if(!rejected||!ReferenceEquals(prepared.Draft.Document,prepared.Baseline))throw new Exception("Inventory Undo or save guard failed.");
        prepared.Draft.Undo(true);if(!ReferenceEquals(prepared.Draft.Document,authored))throw new Exception("Inventory redo lost UUIDs.");
        foreach(var (w,h) in new[]{(1920d,1080d),(1280d,720d),(1024d,768d),(768d,1024d)})
        {
            var placements=HudLayout.Arrange(plan.Hud,w,h).Where(p=>plan.Elements.Contains(p.Element.Id)).ToArray();
            if(placements.Length!=12||placements.Any(p=>p.X<0||p.Y<0||p.X+p.Width>w+.001||p.Y+p.Height>h+.001))
                throw new Exception("Inventory viewport clipping.");
            for(int i=0;i<placements.Length;i++)for(int j=i+1;j<placements.Length;j++)
            {
                var a=placements[i];var b=placements[j];
                if(Math.Min(a.X+a.Width,b.X+b.Width)-Math.Max(a.X,b.X)>.001&&Math.Min(a.Y+a.Height,b.Y+b.Height)-Math.Max(a.Y,b.Y)>.001)
                    throw new Exception("Inventory authored elements overlap.");
            }
        }
        var session=GraphSessionState.FromValues([new(InventoryTestMedkits,2),new(InventoryTestCoins,1),new("Inventory.Gems",5)]);
        var runtime=prepared.Draft.Compile().Instantiate(session:session);
        var start=runtime.Start(new(100,0,0));
        bool Visibility(GraphDispatchResult result,bool shown)=>result.Commands.Count(c=>c.Kind==GraphGameCommandKind.SetHudVisible&&c.Visible==shown&&c.HudElementId is Guid id&&plan.Elements.Contains(id))==12;
        if(start.Message!="Existing logic"||!Visibility(start,false)||!Visibility(runtime.KeyChanged("I",true,GraphCompiler.MaxNodes),true))throw new Exception("Inventory start or toggle lost previous logic.");
        GraphDispatchResult Click(Guid id,int health=100)=>runtime.ClickUi(id,GraphCompiler.MaxNodes,new(health,0,0));
        _=Click(plan.Use);_=Click(plan.Slots[0].Selector);var full=Click(plan.Use);
        if(session.Read(InventoryTestMedkits)!=2||full.Commands.Any(c=>c.Kind==GraphGameCommandKind.ChangeHealth))throw new Exception("Inventory consumed with full health or no choice.");
        var healed=Click(plan.Use,40);
        if(session.Read(InventoryTestMedkits)!=0||healed.Commands.Count(c=>c.Kind==GraphGameCommandKind.ChangeHealth&&c.Value==25)!=1)throw new Exception("Inventory exact heal/cost wrong.");
        _=Click(plan.Slots[1].Selector);_=Click(plan.Use);_=Click(plan.Use);
        _=Click(plan.Slots[2].Selector);_=Click(plan.Use);
        if(session.Read(InventoryTestCoins)!=0||session.Read("Inventory.Gems")!=5||!Visibility(Click(plan.Close),false))throw new Exception("Inventory resource/view-only/close failed.");
    }

    /// <summary>Open the real authoring wizard, verify explicit scene+graph save, then use the authored slots in the actual native world.</summary>
    private async Task VerifyInventorySlotsAsync(DirectoryInfo root)
    {
        VerifyInventorySlotsCoreForSmoke();
        var project=await _projectService.CreateAsync(root.FullName,"Item slots inventory");
        project=await ProjectService.UpdateSessionDefaultsAsync(project,[new(InventoryTestMedkits,2),new(InventoryTestCoins,1)]);
        string directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        Directory.CreateDirectory(Path.Combine(directory,"Assets/Sprites"));
        File.Copy(Path.GetFullPath("samples/2D-Demo/Assets/Sprites/crystal.png"),Path.Combine(directory,InventoryTestAsset));
        var scene=InventoryFixture(await _projectService.LoadMainSceneAsync(project));
        await _projectService.SaveSceneAsync(project,scene);
        var source=await ProjectService.SaveSceneGraphAsync(project,scene,MessageGraph("Existing logic"),null);
        await ShowProjectAsync(project);scene=_currentScene!;
        byte[] sceneBytes=File.ReadAllBytes(scene.SceneFilePath);string originalDigest=source.Digest;
        static T Pick<T>(Control parent,string name)where T:Control=>parent.GetVisualDescendants().OfType<T>().Single(x=>x.Name==name);
        static void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        static async Task Until(Func<bool> ready,string error){for(int i=0;i<240&&!ready();i++)await Task.Delay(25);if(!ready())throw new Exception(error);}
        async Task<InventorySlotsWindow> Open()
        {
            await Until(CanOpenInventorySlots,"Inventory command unavailable.");
            OnInventorySlotsClick(this,new RoutedEventArgs());
            await Until(()=>OwnedWindows.OfType<InventorySlotsWindow>().Any(w=>w.IsVisible),"Inventory modal missing.");
            return OwnedWindows.OfType<InventorySlotsWindow>().Single(w=>w.IsVisible);
        }
        var modal=await Open();Click(Pick<Button>(modal,"InventorySlotsCancel"));
        await Until(()=>!modal.IsVisible&&!_confirming,"Inventory cancellation did not finish.");
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=originalDigest||_history.CanUndo)
            throw new Exception("Canceled inventory wizard modified scene or graph.");
        modal=await Open();
        Pick<ComboBox>(modal,"InventorySlotsToggle").SelectedItem="I";
        for(int i=0;i<2;i++)
        {
            var key=Pick<ComboBox>(modal,"InventorySlotKey"+i);
            key.SelectedItem=key.Items.Cast<object>().Single(o=>o.ToString()!.StartsWith(i==0?InventoryTestMedkits:InventoryTestCoins,StringComparison.Ordinal));
            Pick<ComboBox>(modal,"InventorySlotIcon"+i).SelectedIndex=0;
        }
        Pick<TextBox>(modal,"InventorySlotName0").Text="Medkit";Pick<TextBox>(modal,"InventorySlotName1").Text="Coin";
        Pick<ComboBox>(modal,"InventorySlotEffect0").SelectedIndex=2;Pick<TextBox>(modal,"InventorySlotCost0").Text="2";Pick<TextBox>(modal,"InventorySlotHealing0").Text="25";
        Pick<ComboBox>(modal,"InventorySlotEffect1").SelectedIndex=1;
        var apply=Pick<Button>(modal,"InventorySlotsApply");await Until(()=>apply.IsEnabled,"Reviewed inventory preview unavailable.");
        await Task.Delay(100);CaptureTestWindow(modal,"inventory-item-slots");Click(apply);
        await Until(()=>OwnedWindows.OfType<GraphEditorWindow>().Any(w=>w.IsVisible),"Inventory graph draft missing.");
        var graph=OwnedWindows.OfType<GraphEditorWindow>().Single(w=>w.IsVisible);
        var generated=graph.ObjectScriptDocumentForSmoke;
        if(!ReferenceEquals(scene,_currentScene)||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath))||
            (await ProjectService.ReadSceneGraphSourceAsync(project,scene))?.Digest!=originalDigest)
            throw new Exception("Inventory draft silently saved scene or graph.");
        Click(Pick<Button>(graph,"GraphUndoButton"));
        var save=Pick<Button>(graph,"GraphSaveButton");Click(save);
        await Until(()=>Pick<TextBlock>(graph,"GraphStudioStatus").Text?.Contains(EditorLocalization.Get("InventorySlotsActionsMissing"),StringComparison.Ordinal)==true,"Inventory save guard did not reject undone actions.");
        if(!graph.IsVisible||!sceneBytes.SequenceEqual(File.ReadAllBytes(scene.SceneFilePath)))throw new Exception("Inventory blocked save changed scene.");
        var redo=graph.GetVisualDescendants().OfType<Button>().Single(b=>b.Content?.ToString()==EditorLocalization.Get("GraphRedo"));Click(redo);
        if(!GraphJson.Serialize(generated).SequenceEqual(GraphJson.Serialize(graph.ObjectScriptDocumentForSmoke)))throw new Exception("Inventory redo changed authored graph.");
        Click(save);await Until(()=>!graph.IsVisible&&!_confirming,"Inventory Save Together did not finish.");
        var saved=await _projectService.LoadMainSceneAsync(project);var graphAsset=await ProjectService.LoadSceneGraphAsync(project,saved)??throw new Exception("Saved inventory graph missing.");
        if(!GraphJson.Serialize(generated).SequenceEqual(graphAsset.Bytes)||!_history.CanUndo||!ReferenceEquals(_currentScene,_savedScene))throw new Exception("Inventory did not preserve graph or scene history.");
        var hud=SceneHud.Read(saved);var screen=hud.Texts.Single(t=>t.Binding?.SessionKey==InventoryTestMedkits).Screen;
        Guid[] items=SceneHud.Elements(saved).Where(e=>e.Screen==screen).Select(e=>e.Id).ToArray();
        Guid selectMedkit=hud.Buttons.Single(b=>b.Screen==screen&&b.Text=="Medkit").Id,selectCoin=hud.Buttons.Single(b=>b.Screen==screen&&b.Text=="Coin").Id;
        Guid use=hud.Buttons.Single(b=>b.Screen==screen&&b.Text==EditorLocalization.Get("InventorySlotUse")).Id,close=hud.Buttons.Single(b=>b.Screen==screen&&b.Text==EditorLocalization.Get("InventorySlotClose")).Id;
        var player=saved.Entities.Single(e=>e.Id==ScenePlayer.Read(saved).Id);
        using(var world=EngineRuntimeService.StartScene(directory,saved.Entities,player,60,"WASD",graph:graphAsset.Compiled,hud:hud,session:ForgeSessionDefaults.CreateSession(project)))
        {
            world.SetPaused(true);world.SetPreviewFocus(true);
            void Tap(Guid id){if(!world.QueueHudClick(id))throw new Exception("Visible inventory button rejected.");world.Step();}
            if(items.Length!=9||items.Any(world.IsHudVisible)||world.QueueHudClick(use))throw new Exception("Closed inventory accepted use.");
            if(!world.SetGraphKey("I",true))throw new Exception("Inventory toggle missing.");world.Step();world.SetGraphKey("I",false);world.Step();
            if(items.Any(id=>!world.IsHudVisible(id)))throw new Exception("Inventory did not open.");
            Tap(use);Tap(selectMedkit);Tap(use);
            if(world.SessionState.Read(InventoryTestMedkits)!=2||world.PlayerHealth!=100)throw new Exception("Full health or no selection consumed stock.");
            world.SetMovementKey(3,true);for(int i=0;i<120;i++)world.Step();world.SetMovementKey(3,false);
            if(world.PlayerHealth!=40)throw new Exception("Inventory fixture damage missing.");
            Tap(use);if(world.PlayerHealth!=65||world.SessionState.Read(InventoryTestMedkits)!=0)throw new Exception("Healing slot did not commit exact cost/effect.");
            Tap(selectCoin);Tap(use);Tap(use);if(world.SessionState.Read(InventoryTestCoins)!=0||world.PlayerHealth!=65)throw new Exception("Resource slot wrong.");
            if(!world.QueueHudClick(close)||!world.QueueHudClick(use))throw new Exception("Queue close/use rejected.");world.Step();
            if(items.Any(world.IsHudVisible)||world.QueueHudClick(use)||world.SessionState.Read(InventoryTestCoins)!=0)throw new Exception("Closed inventory failed to gate following clicks.");
        }
    }
}
