using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>One genuine weighted draw, only after every possible reward fits. The persistent flag,
    /// selected quantity and visibility publish from the same ordinary successful graph dispatch.</summary>
    internal Guid InsertLoot(LootPlan plan)
    {
        _=LootAuthoring.Create(plan.Scene,plan.Owner,plan.Settings);
        string flag=CollectibleScriptSettings.FlagKey(plan.Owner);
        if(!_triggers.Contains(plan.Owner)||!_sceneEntities.Contains(plan.Owner)||
            Document.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.SensorEnter or GraphNodeTypes.SensorExit or GraphNodeTypes.SetVisible)&&
                ReadId(n,"entity_id")==plan.Owner||
                (GraphNodeTypes.IsSession(n.NodeTypeId)||GraphNodeTypes.IsSessionDirect(n.NodeTypeId))&&ReadValue(n,"key")==flag))
            throw LootAuthoring.Unavailable();
        var next=CreateIsolatedDraft();double row=Math.Max(50,Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+320);
        string root="Loot roll "+plan.Owner.ToString("N")[..8],name=root;
        for(int i=2;next.Document.Variables.Any(v=>v.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
        Guid roll=next.AddVariable(name,0);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,bool visible=true,string? operation=null)
        {
            if(row>99500)throw LootAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.Start)next.SetProperties(n,text,id,value,visible:visible,sessionOperation:operation);
            return n;
        }
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Hide(int col)=>Node(GraphNodeTypes.SetVisible,col,id:plan.Owner,visible:false);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        var start=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start)?.Id??Node(GraphNodeTypes.Start,0);
        Guid continuation=next.Document.Connections.FirstOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId??Node(GraphNodeTypes.End,5);
        Guid restored=Shared(GraphNodeTypes.BranchSessionInt,flag,"eq",1,1),restoreHide=Hide(2);
        Chain(start,restored);Link(restored,"true",restoreHide);Link(restored,"false",continuation);Chain(restoreHide,continuation);
        row+=320;
        Guid end=Node(GraphNodeTypes.End,2*plan.Settings.Offers.Length+5);
        Guid full=Node(GraphNodeTypes.Message,2*plan.Settings.Offers.Length+3,LootAuthoring.CapacityMessage);Chain(full,end);
        Guid entry=Node(GraphNodeTypes.TriggerEnter,0,id:plan.Owner);
        Guid unused=Shared(GraphNodeTypes.BranchSessionInt,flag,"eq",0,1);
        Chain(entry,unused);Link(unused,"false",end);
        Guid previous=unused;int col=2;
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
            Guid hide=Hide(4);
            var message=Node(GraphNodeTypes.Message,5,LootAuthoring.L("Найдено: ","Found: ")+offer.Item.Name+" × "+offer.Amount);
            Chain(mark,give,hide,message,end);
            if(branch.HasValue){prior=branch.Value;port="false";}
            row+=280;
        }
        if(plan.Settings.EmptyWeight>0)
        {
            // The final remainder is an explicitly authored empty result, consumed just like a real reward.
            Guid mark=Shared(GraphNodeTypes.CommandSessionInt,flag,"set",1,2);
            Link(prior,port,mark);Chain(mark,Hide(4),Node(GraphNodeTypes.Message,5,LootAuthoring.L("Ничего не найдено.","Nothing found.")),end);
        }
        var owned=WithObjectRuleOwners(next.Document,[new KeyValuePair<Guid,Guid>(entry,plan.Owner)]);
        _=CreateIsolatedDraft(owned).Compile();LootAuthoring.RequireActions(owned,plan);
        Change(owned);return entry;
    }
}
