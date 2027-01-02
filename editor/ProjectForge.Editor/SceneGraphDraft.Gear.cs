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
        if(!settings.IsValid||!ConsumableRecipeSettings.HasPlayer(plan.Scene)||GearSettings.ConflictingGraph(Document,settings.SlotKey)||settings.AccessoryKey is {} accessoryKey&&GearSettings.ConflictingGraph(Document,accessoryKey)||
            !plan.Options.Select(o=>o.Option).SequenceEqual(settings.Options)||plan.Accessory?.Option!=settings.Accessory||
            (settings.Accessory is null?(plan.AccessoryStatus.HasValue||plan.AccessoryUnequip.HasValue):
                !plan.AccessoryStatus.HasValue||!plan.AccessoryUnequip.HasValue||!_hudTexts.Contains(plan.AccessoryStatus.Value))||
            plan.Elements.Distinct().Count()!=plan.Elements.Length||!plan.Elements.All(_hudElements.Contains)||
            !plan.Buttons.All(_sceneButtons.Contains)||!_hudTexts.Contains(plan.Status)||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid b&&plan.Buttons.Contains(b)))
            throw GearAuthoring.Unavailable();
        var hud=SceneHud.Read(plan.Scene);
        if(!plan.Elements.All(id=>SceneHud.Elements(plan.Scene).Any(e=>e.Id==id&&e.Screen==GearAuthoring.Screen&&e.HiddenAtStart))||
            !hud.Texts.Any(t=>t.Id==plan.Status&&t.Binding is null)||
            plan.AccessoryStatus is Guid accessoryStatus&&!hud.Texts.Any(t=>t.Id==accessoryStatus&&t.Binding is null)||
            plan.Options.Concat(plan.Accessory is {} accessory?[accessory]:Array.Empty<GearOptionIdentity>()).Any(o=>!hud.Texts.Any(t=>t.Id==o.Count&&t.Binding is {Source:HudValueSource.SessionInt,SessionKey:var key}&&key==o.Option.Item.QuantityKey)||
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
        Guid SelectAccessory(int value,int col)=>Shared(GraphNodeTypes.CommandSessionInt,settings.AccessoryKey!,"set",value,col);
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
        Guid Effect(int percent,string caption)
        {
            if(settings.Accessory is not {} extra||plan.AccessoryStatus is not Guid extraStatus)
            {
                Guid speed=Speed(percent,5);Chain(speed,Caption(caption,6),apply.Return);return speed;
            }
            // Only literal speed commands; exactly one effective modifier per execution.
            Guid main=Caption(caption,5),selected=Branch(settings.AccessoryKey!,"eq",extra.Value,6);
            Guid own=Branch(extra.Item.QuantityKey,"ge",1,7);Chain(main,selected);Link(selected,"true",own);
            Guid bare=Speed(percent,9),combined=Speed(percent+extra.SpeedPercent-100,10);
            Guid empty=Node(GraphNodeTypes.SetHudText,11,GearAuthoring.L("Аксессуар: пусто","Accessory: empty"),extraStatus);
            Guid equipped=Node(GraphNodeTypes.SetHudText,11,GearAuthoring.L("Аксессуар: ","Accessory: ")+extra.Item.Name+" · "+extra.SpeedPercent+"%",extraStatus);
            Link(selected,"false",bare);Link(own,"false",bare);
            if(extra.Requirement is {} req)
            {
                Guid valid=Branch(req.Key,"ge",req.Minimum,8);Link(own,"true",valid);Link(valid,"false",bare);Link(valid,"true",combined);
            }
            else Link(own,"true",combined);
            Chain(bare,empty,apply.Return);Chain(combined,equipped,apply.Return);return main;
        }
        Guid fallback=Effect(100,settings.Accessory is null?GearAuthoring.None:GearAuthoring.L("Основной слот: пусто","Main slot: empty"));row+=260;
        Guid prior=apply.Entry;string port="out";
        foreach(var option in settings.Options)
        {
            Guid match=Branch(settings.SlotKey,"eq",option.Value,1);
            Link(prior,port,match);prior=match;port="false";
            Guid owned=Branch(option.Item.QuantityKey,"ge",1,2);Link(match,"true",owned);Link(owned,"false",fallback);
            Guid speed=Effect(option.SpeedPercent,GearAuthoring.Caption(option));
            if(option.Requirement is {} requirement)
            {
                Guid required=Branch(requirement.Key,"ge",requirement.Minimum,3);
                Link(owned,"true",required);Link(required,"false",fallback);Link(required,"true",speed);
            }
            else Link(owned,"true",speed);
            row+=260;
        }
        Link(prior,port,fallback);
        // Normalization is separate from the selection-key observer: it may write slot from Start/item events,
        // never from a watch of that very slot. Unknown or invalid saved selections are cleared.
        var normalize=Function(GearAuthoring.L("Проверить экипировку","Validate equipment"));
        Guid run=Call(apply.Function,5);Chain(run,normalize.Return);
        Guid nextCheck=run;
        if(settings.Accessory is {} normalizeAccessory)
        {
            Guid accessoryNone=Branch(settings.AccessoryKey!,"eq",0,5),match=Branch(settings.AccessoryKey!,"eq",normalizeAccessory.Value,6);
            Guid owned=Branch(normalizeAccessory.Item.QuantityKey,"ge",1,7),clearExtra=SelectAccessory(0,9);
            Link(accessoryNone,"true",run);Link(accessoryNone,"false",match);Link(match,"true",owned);Link(match,"false",clearExtra);
            Link(owned,"false",clearExtra);
            if(normalizeAccessory.Requirement is {} req)
            {
                Guid valid=Branch(req.Key,"ge",req.Minimum,8);Link(owned,"true",valid);Link(valid,"false",clearExtra);Link(valid,"true",run);
            }
            else Link(owned,"true",run);
            Chain(clearExtra,run);nextCheck=accessoryNone;
        }
        Guid clear=Select(0,4);Chain(clear,nextCheck);
        Guid none=Branch(settings.SlotKey,"eq",0,1);Chain(normalize.Entry,none);Link(none,"true",nextCheck);
        prior=none;port="false";row+=260;
        foreach(var option in settings.Options)
        {
            Guid match=Branch(settings.SlotKey,"eq",option.Value,1);Link(prior,port,match);prior=match;port="false";
            Guid owned=Branch(option.Item.QuantityKey,"ge",1,2);Link(match,"true",owned);Link(owned,"false",clear);
            if(option.Requirement is {} requirement)
            {
                Guid required=Branch(requirement.Key,"ge",requirement.Minimum,3);
                Link(owned,"true",required);Link(required,"false",clear);Link(required,"true",nextCheck);
            }
            else Link(owned,"true",nextCheck);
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
        if(settings.AccessoryKey is {} accessoryWatch)Observe(accessoryWatch,apply.Function);
        foreach(var key in settings.AllOptions.Select(o=>o.Item.QuantityKey).Concat(settings.AllOptions.Select(o=>o.Requirement?.Key).OfType<string>()).Distinct(StringComparer.Ordinal))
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
        if(plan.Accessory is {} extraIdentity&&plan.AccessoryUnequip is Guid accessoryUnequip)
        {
            row+=260;var chosenAccessory=extraIdentity.Option;
            Guid click=Node(GraphNodeTypes.UiClick,0,id:extraIdentity.Equip),owned=Branch(chosenAccessory.Item.QuantityKey,"ge",1,1);
            Chain(click,owned);Guid choose=SelectAccessory(chosenAccessory.Value,3);
            Guid denied=Node(GraphNodeTypes.Message,4,GearAuthoring.L("Нет этого предмета.","You do not own this item."));
            Link(owned,"false",denied);Chain(denied,end);
            if(chosenAccessory.Requirement is {} accessoryRequirement)
            {
                Guid valid=Branch(accessoryRequirement.Key,"ge",accessoryRequirement.Minimum,2),failure=Node(GraphNodeTypes.Message,4,accessoryRequirement.Denied);
                Link(owned,"true",valid);Link(valid,"true",choose);Link(valid,"false",failure);Chain(failure,end);
            }
            else Link(owned,"true",choose);
            Chain(choose,Call(apply.Function,4),end);row+=260;
            Guid remove=Node(GraphNodeTypes.UiClick,0,id:accessoryUnequip);
            Chain(remove,SelectAccessory(0,1),Call(apply.Function,2),end);
        }
        _=next.Compile();GearAuthoring.RequireActions(next.Document,plan);
        Change(next.Document);return apply.Entry;
    }
}
