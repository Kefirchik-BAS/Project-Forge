using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Recognize the actual generated three-slot route, preserve identities, and execute edited stock/healing literals.</summary>
    internal static void VerifyInventorySlotsEditCoreForSmoke()
    {
        var scene=InventoryFixture(new ForgeSceneManifest{SceneId=Guid.NewGuid()});
        var old=MessageGraph("Existing logic");var source=new SceneGraphSource(old,GraphJson.Serialize(old));
        var plan=InventorySlotsPlan.Create(SceneHud.Read(scene),InventoryFixtureSettings(true));
        var proposed=SceneHud.Write(scene,plan.Hud);
        var draft=InventorySlotsAuthoring.Prepare(proposed,[proposed],source,plan).Draft;
        var original=draft.Document;var shape=draft.InventorySlotsEdits(proposed).Single();
        if(shape.Slots.Length!=3||shape.Slots[0].Initial!=plan.Settings.Slots[0]||
            shape.Slots[1].Initial!=plan.Settings.Slots[1]||shape.Slots[2].Initial!=plan.Settings.Slots[2]||
            shape.Slots.Select(s=>s.Selector).SequenceEqual(plan.Slots.Select(s=>s.Selector))==false)
            throw new Exception("Fixed inventory recognition lost exact identities.");
        var initial=shape.Slots.Select(s=>new InventorySlotBalance(s.Initial.Cost,s.Initial.Healing)).ToArray();
        if(draft.EditInventorySlots(proposed,shape,initial)||!ReferenceEquals(original,draft.Document))
            throw new Exception("Unchanged inventory introduced an edit.");
        try{draft.EditInventorySlots(proposed,shape,[new(0,40),new(2,0),new(0,0)]);throw new Exception("Zero-cost heal accepted.");}
        catch(InvalidOperationException){}
        try{draft.EditInventorySlots(proposed,shape,[new(1,40),new(2,0),new(1,0)]);throw new Exception("View-only slot accepted consumption.");}
        catch(InvalidOperationException){}
        var values=new[]{new InventorySlotBalance(1,40),new InventorySlotBalance(2,0),new InventorySlotBalance(0,0)};
        if(!draft.EditInventorySlots(proposed,shape,values))throw new Exception("Inventory balance edit did nothing.");
        var edited=draft.Document;var recognized=draft.InventorySlotsEdits(proposed).Single();
        if(!edited.Nodes.Select(n=>n.Id).SequenceEqual(original.Nodes.Select(n=>n.Id))||
            !edited.Connections.SequenceEqual(original.Connections)||!edited.Events.SequenceEqual(original.Events)||
            !edited.Variables.SequenceEqual(original.Variables)||recognized.Slots[0].Initial.Cost!=1||
            recognized.Slots[0].Initial.Healing!=40||recognized.Slots[1].Initial.Cost!=2||
            !recognized.Slots.Select(r=>r.Initial.Key).SequenceEqual(shape.Slots.Select(r=>r.Initial.Key)))
            throw new Exception("Inventory balance edit changed exact IDs, model or routes.");
        var changedIds=edited.Nodes.Zip(original.Nodes).Where(p=>!ReferenceEquals(p.First,p.Second)).Select(p=>p.First.Id).ToHashSet();
        var allowed=shape.Slots.SelectMany(s=>new Guid?[]{s.Description,s.Enough,s.Spend,s.Heal,s.Insufficient,s.Used}).OfType<Guid>().ToHashSet();
        if(changedIds.Count==0||!changedIds.IsSubsetOf(allowed))throw new Exception("Inventory edit changed unrelated nodes.");
        var stock=GraphSessionState.FromValues([new(InventoryTestMedkits,2),new(InventoryTestCoins,1),new("Inventory.Gems",5)]);
        var runtime=draft.Compile().Instantiate(session:stock);runtime.Start(new(100,0,0));
        runtime.KeyChanged("I",true,GraphCompiler.MaxNodes);
        GraphDispatchResult Click(Guid id,int health=100)=>runtime.ClickUi(id,GraphCompiler.MaxNodes,new(health,0,0));
        _=Click(plan.Slots[0].Selector);var healed=Click(plan.Use,40);
        if(stock.Read(InventoryTestMedkits)!=1||healed.Commands.Count(c=>c.Kind==GraphGameCommandKind.ChangeHealth&&c.Value==40)!=1)
            throw new Exception("Edited healing values not executed.");
        _=Click(plan.Slots[1].Selector);_=Click(plan.Use);
        if(stock.Read(InventoryTestCoins)!=1)throw new Exception("Edited cost spent insufficient resource.");
        stock.TryWrite(InventoryTestCoins,2);_=Click(plan.Use);
        _=Click(plan.Slots[2].Selector);_=Click(plan.Use);
        if(stock.Read(InventoryTestCoins)!=0||stock.Read("Inventory.Gems")!=5)throw new Exception("Edited resource or view-only action wrong.");
        try{draft.EditInventorySlots(proposed,shape,values);throw new Exception("Stale inventory edit recognized.");}
        catch(InvalidOperationException){}
        draft.Undo(false);if(!ReferenceEquals(draft.Document,original))throw new Exception("Inventory edit was not one Undo.");
        draft.Undo(true);if(!ReferenceEquals(draft.Document,edited))throw new Exception("Inventory edit redo lost identities.");
        // A hand-edited guard without the corresponding cost is no longer the generated contract.
        draft.SetProperties(recognized.Slots[0].Enough!.Value,InventoryTestMedkits,null,2,sessionOperation:"ge");
        if(draft.InventorySlotsEdits(proposed).Length!=0)throw new Exception("Inconsistent inventory flow was treated as safe generated state.");
    }
}
