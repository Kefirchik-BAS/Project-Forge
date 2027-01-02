using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>One scene-owned equipment speed slot. A shared selection persists; local UI state deliberately does not.
    /// The selection observer is read-only, while item observers may clear selection on loss without a reactive cycle.</summary>
    internal Guid InsertGear(GearPlan plan)
    {
        var settings=plan.Settings;
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(plan.Scene)||GearSettings.ConflictingGraph(Document,settings.SlotKey)||
            !plan.Options.Select(o=>o.Option).SequenceEqual(settings.Options)||
            plan.Elements.Distinct().Count()!=plan.Elements.Length||!plan.Elements.All(_hudElements.Contains)||
            !plan.Buttons.All(_sceneButtons.Contains)||!_hudTexts.Contains(plan.Status)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid b&&plan.Buttons.Contains(b)))
            throw GearAuthoring.Unavailable();
        var hud=SceneHud.Read(plan.Scene);
        if(!plan.Elements.All(id=>SceneHud.Elements(plan.Scene).Any(e=>e.Id==id&&e.Screen==GearAuthoring.Screen&&e.HiddenAtStart))||
            !hud.Texts.Any(t=>t.Id==plan.Status&&t.Binding is null)||
            plan.Options.Any(o=>!hud.Texts.Any(t=>t.Id==o.Count&&t.Binding is {Source:HudValueSource.SessionInt,SessionKey:var key}&&key==o.Option.Item.QuantityKey)||
                !hud.Images.Any(i=>i.Id==o.Icon&&i.AssetPath==o.Option.Item.Icon)))
            throw GearAuthoring.Unavailable();
        var next=CreateIsolatedDraft();
        // Existing panel mechanism owns visibility/open state and checks the free toggle and close source.
        _=next.InsertHudPanel(plan.Scene,new(plan.Elements,settings.ToggleKey,null,plan.Close,false));
        double row=Math.Max(50,next.Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
        Guid Node(string type,int col,string text="",Guid? id=null,int value=0,string? operation=null)
        {
            if(row>99500)throw GearAuthoring.Unavailable();
            Guid n=next.AddNode(type,40+col*290,row,type==GraphNodeTypes.CallFunction?id:null);
            if(type!=GraphNodeTypes.End&&type!=GraphNodeTypes.CallFunction&&type!=GraphNodeTypes.Start)
                next.SetProperties(n,text,id,value,sessionOperation:operation);
            return n;
        }
        Guid Shared(string type,string key,string op,int amount,int col)=>Node(type,col,key,value:amount,operation:op);
        Guid Branch(string key,string op,int amount,int col)=>Shared(GraphNodeTypes.BranchSessionInt,key,op,amount,col);
        Guid Select(int value,int col)=>Shared(GraphNodeTypes.CommandSessionInt,settings.SlotKey,"set",value,col);
        Guid Call(Guid fn,int col)=>Node(GraphNodeTypes.CallFunction,col,id:fn);
        Guid Speed(int percent,int col)=>Node(GraphNodeTypes.PlayerSpeed,col,value:percent);
        Guid Caption(string value,int col)=>Node(GraphNodeTypes.SetHudText,col,value,plan.Status);
        void Link(Guid from,string port,Guid to)=>next.Connect(from,port,to);
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)Link(ids[i-1],"out",ids[i]);}
        (Guid Entry,Guid Function,Guid Return) Function(string label)
        {
            string root=label,name=root;
            for(int i=2;next.LocalFunctions().Any(f=>f.Name.Equals(name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            Guid entry=next.AddFunction(name,40,row,3000);
            var fn=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
            Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
            return(entry,fn,result);
        }
        // Read-only effect function, callable from Start, equipment buttons and a general slot watch.
        var apply=Function(GearAuthoring.L("Применить экипировку","Apply equipment"));
        Guid fallback=Speed(100,5);Chain(fallback,Caption(GearAuthoring.None,6),apply.Return);row+=260;
        Guid prior=apply.Entry;string port="out";
        foreach(var option in settings.Options)
        {
            Guid match=Branch(settings.SlotKey,"eq",option.Value,1);
            Link(prior,port,match);prior=match;port="false";
            Guid owned=Branch(option.Item.QuantityKey,"ge",1,2);Link(match,"true",owned);Link(owned,"false",fallback);
            Guid speed=Speed(option.SpeedPercent,4);
            if(option.Requirement is {} requirement)
            {
                Guid required=Branch(requirement.Key,"ge",requirement.Minimum,3);
                Link(owned,"true",required);Link(required,"false",fallback);Link(required,"true",speed);
            }
            else Link(owned,"true",speed);
            Chain(speed,Caption(GearAuthoring.Caption(option),4),apply.Return);row+=260;
        }
        Link(prior,port,fallback);
        // Normalization is separate from the selection-key observer: it may write slot from Start/item events,
        // never from a watch of that very slot. Unknown or invalid saved selections are cleared.
        var normalize=Function(GearAuthoring.L("Проверить экипировку","Validate equipment"));
        Guid run=Call(apply.Function,5);Chain(run,normalize.Return);
        Guid clear=Select(0,4);Chain(clear,run);
        Guid none=Branch(settings.SlotKey,"eq",0,1);Chain(normalize.Entry,none);Link(none,"true",run);
        prior=none;port="false";row+=260;
        foreach(var option in settings.Options)
        {
            Guid match=Branch(settings.SlotKey,"eq",option.Value,1);Link(prior,port,match);prior=match;port="false";
            Guid owned=Branch(option.Item.QuantityKey,"ge",1,2);Link(match,"true",owned);Link(owned,"false",clear);
            if(option.Requirement is {} requirement)
            {
                Guid required=Branch(requirement.Key,"ge",requirement.Minimum,3);
                Link(owned,"true",required);Link(required,"false",clear);Link(required,"true",run);
            }
            else Link(owned,"true",run);
            row+=260;
        }
        Link(prior,port,clear);
        // Existing Start path (including panel's initial hide) is kept intact.
        Guid start=next.Document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.Start).Id;
        Guid continuation=next.Document.Connections.Single(e=>e.FromNodeId==start&&e.FromPortId=="out").ToNodeId;
        Guid init=Call(normalize.Function,1);Chain(start,init,continuation);row+=260;
        Guid end=Node(GraphNodeTypes.End,9);row+=260;
        void Observe(string key,Guid function)
        {
            Guid watch=Node(GraphNodeTypes.SessionIntChanged,0,key,operation:"0");
            Chain(watch,Call(function,1),end);row+=260;
        }
        Observe(settings.SlotKey,apply.Function);
        foreach(var key in settings.Options.Select(o=>o.Item.QuantityKey).Concat(settings.Options.Select(o=>o.Requirement?.Key).OfType<string>()).Distinct(StringComparer.Ordinal))
            Observe(key,normalize.Function);
        foreach(var identity in plan.Options)
        {
            Guid click=Node(GraphNodeTypes.UiClick,0,id:identity.Equip);
            Guid owned=Branch(identity.Option.Item.QuantityKey,"ge",1,1);Chain(click,owned);
            Guid choose=Select(identity.Option.Value,3);
            if(identity.Option.Requirement is {} requirement)
            {
                Guid required=Branch(requirement.Key,"ge",requirement.Minimum,2);
                Guid denied=Node(GraphNodeTypes.Message,4,requirement.Denied);
                Link(owned,"true",required);Link(required,"false",denied);Chain(denied,end);Link(required,"true",choose);
            }
            else Link(owned,"true",choose);
            Chain(choose,Call(apply.Function,4),end);
            // Reject unowned items without changing the existing selection, speed or authoritative caption.
            Guid message=Node(GraphNodeTypes.Message,3,GearAuthoring.L("Нет этого предмета.","You do not own this item."));
            Link(owned,"false",message);Chain(message,end);row+=260;
        }
        Guid unequip=Node(GraphNodeTypes.UiClick,0,id:plan.Unequip);
        Chain(unequip,Select(0,1),Call(apply.Function,2),end);
        _=next.Compile();GearAuthoring.RequireActions(next.Document,plan);
        Change(next.Document);return apply.Entry;
    }
}
