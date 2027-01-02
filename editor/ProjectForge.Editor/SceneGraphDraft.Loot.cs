using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>One genuine weighted draw, only after every possible reward fits. The persistent flag,
    /// selected quantity and visibility publish from the same ordinary successful graph dispatch.</summary>
    internal Guid InsertLoot(LootPlan plan)
    {
        if(LootAuthoring.Create(plan.Scene,plan.Owner,plan.Settings).AfterDefeat!=plan.AfterDefeat)
            throw LootAuthoring.Unavailable();
        string flag=CollectibleScriptSettings.FlagKey(plan.Owner);
        if(!_sceneEntities.Contains(plan.Owner)||!plan.AfterDefeat&&!_triggers.Contains(plan.Owner)||
            Document.Nodes.Any(n=>!plan.AfterDefeat&&(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit or GraphNodeTypes.SetVisible)&&
                ReadId(n,"entity_id")==plan.Owner)||LootAuthoring.HasFlagReference(Document,plan.Owner))
            throw LootAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320);
        string root="Loot roll "+plan.Owner.ToString("N")[..8],name=root;
        for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid roll=next.AddVariable(name,0);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null,bool repeat=false)
        {
            if(row>99500)throw LootAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.Start)next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation,repeat:repeat);
            return n;
        }
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Hide(int col)=>Node(GraphNodeTypes.SetVisible,col,id:plan.Owner,visible:false);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        // The physical pickup retains its startup restore/hide path. Defeated objects have their own
        // authoritative native visibility and collision state; do not touch it from the loot graph.
        if(!plan.AfterDefeat)
        {
            var start=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start)?.Id??Node(GraphNodeTypes.Start,0);
            Guid continuation=next.Document.Connections.FirstOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId??Node(GraphNodeTypes.End,5);
            Guid restored=Shared(GraphNodeTypes.BranchSessionInt,flag,"eq",1,1),restoreHide=Hide(2);
            Chain(start,restored);Link(restored,"true",restoreHide);Link(restored,"false",continuation);Chain(restoreHide,continuation);
            row+=320;
        }
        Guid end=Node(GraphNodeTypes.End,2*plan.Settings.Offers.Length+6);
        Guid full=plan.AfterDefeat?end:Node(GraphNodeTypes.Message,2*plan.Settings.Offers.Length+3,LootAuthoring.CapacityMessage);
        if(!plan.AfterDefeat)Chain(full,end);
        // Capacity-blocked defeat rewards stay pending: no random draw, flag or message. This
        // also resumes after loading an old defeated-but-unclaimed checkpoint in this scene.
        Guid entry=plan.AfterDefeat?Node(GraphNodeTypes.Timer,0,value:LootAuthoring.DefeatInterval(plan.Owner),repeat:true):Node(GraphNodeTypes.TriggerEnter,0,id:plan.Owner);
        Guid unused=Shared(GraphNodeTypes.BranchSessionInt,flag,"eq",0,1);
        Chain(entry,unused);Link(unused,"false",end);
        Guid previous=unused;int col=2;
        if(plan.AfterDefeat)
        {
            Guid defeated=Shared(GraphNodeTypes.BranchSessionInt,SceneBreakable2D.LatchKey(plan.Owner),"eq",1,col++);
            Link(previous,"true",defeated);Link(defeated,"false",end);previous=defeated;
        }
        foreach(var offer in plan.Settings.Offers)
        {
            var nonnegative=Shared(GraphNodeTypes.BranchSessionInt,offer.Item.QuantityKey,"ge",0,col++);
            Link(previous,"true",nonnegative);Link(nonnegative,"false",full);
            var room=Shared(GraphNodeTypes.BranchSessionInt,offer.Item.QuantityKey,"le",offer.Capacity-offer.Amount,col++);
            Link(nonnegative,"true",room);Link(room,"false",full);previous=room;
        }
        Guid draw=Node(GraphNodeTypes.RandomInt,col++,id:roll,value:plan.Settings.TotalWeight);
        Link(previous,"true",draw);
        row+=320;
        // A single draw is interpreted by cumulative half-open ranges. No second draw on fallback.
        Guid prior=draw;string port="out";int ceiling=0;
        for(int i=0;i<plan.Settings.Offers.Length;i++)
        {
            var offer=plan.Settings.Offers[i];
            Guid? branch=null;
            if(i<plan.Settings.Offers.Length-1||plan.Settings.EmptyWeight>0)
            {
                ceiling+=offer.Weight;
                branch=Node(GraphNodeTypes.BranchIntLt,1,id:roll,value:ceiling);
                Link(prior,port,branch.Value);
            }
            Guid mark=Shared(GraphNodeTypes.CommandSessionInt,flag,"set",1,2);
            Link(branch??prior,branch.HasValue?"true":port,mark);
            Guid give=Shared(GraphNodeTypes.CommandSessionInt,offer.Item.QuantityKey,"add",offer.Amount,3);
            var message=Node(GraphNodeTypes.Message,5,LootAuthoring.L("Найдено: ","Found: ")+offer.Item.Name+" × "+offer.Amount);
            if(plan.AfterDefeat)Chain(mark,give,message,end);
            else Chain(mark,give,Hide(4),message,end);
            if(branch.HasValue){prior=branch.Value;port="false";}
            row+=280;
        }
        if(plan.Settings.EmptyWeight>0)
        {
            // The final remainder is an explicitly authored empty result, consumed just like a real reward.
            Guid mark=Shared(GraphNodeTypes.CommandSessionInt,flag,"set",1,2);
            Link(prior,port,mark);
            Guid notice=Node(GraphNodeTypes.Message,5,LootAuthoring.L("Ничего не найдено.","Nothing found."));
            if(plan.AfterDefeat)Chain(mark,notice,end);else Chain(mark,Hide(4),notice,end);
        }
        if(plan.AfterDefeat)
        {
            var doc=next.Document;next.Change(doc with{Events=doc.Events.Select(e=>e.EntryNodeId==entry?e with{
                Name=LootAuthoring.L("Добыча после поражения / разрушения","Defeat / destruction loot")}:e).ToArray()});
            if(next.NotesEditable)next.SetNodeNote(entry,LootAuthoring.L("Однократная награда после поражения или разрушения. При полной сумке повторная проверка без нового розыгрыша. Состояние сохраняется контрольной точкой.",
                "One-time defeat/destruction reward. Full inventory retries without a draw. Checkpoints retain state."));
        }
        var owned=WithObjectRuleOwners(next.Document,[new KeyValuePair<Guid,Guid>(entry,plan.Owner)]);
        _=CreateIsolatedDraft(owned).Compile();LootAuthoring.RequireActions(owned,plan);
        Change(owned);return entry;
    }
}
