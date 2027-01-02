using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>One reviewed inventory transaction. The common action dispatch never trusts preview state or button enablement.</summary>
    internal Guid InsertInventorySlots(ForgeSceneManifest scene,InventorySlotsPlan plan)
    {
        const string invalid="InventorySlotsUnavailable";
        if(!plan.Settings.IsValid||
            !plan.Slots.Select(s=>s.Spec).SequenceEqual(plan.Settings.Slots)||
            !ConsumableRecipeSettings.HasPlayer(scene)||!plan.Elements.All(_hudElements.Contains)||
            !plan.Slots.All(s=>_sceneButtons.Contains(s.Selector))||!_sceneButtons.Contains(plan.Use)||!_sceneButtons.Contains(plan.Close)||!_hudTexts.Contains(plan.Detail))
            throw new InvalidOperationException(EditorLocalization.Get(invalid));
        // Verify the exact planned identities and shared bindings against the prospective current scene.
        var hud=SceneHud.Read(scene);
        if(!hud.Texts.SequenceEqual(plan.Hud.Texts)||!hud.Images.SequenceEqual(plan.Hud.Images)||
            !hud.Meters.SequenceEqual(plan.Hud.Meters)||!hud.Buttons.SequenceEqual(plan.Hud.Buttons)||
            plan.Elements.Distinct().Count()!=plan.Elements.Length||plan.Elements.Length!=3*plan.Slots.Length+3||
            !plan.Elements.ToHashSet().SetEquals(plan.Slots.SelectMany(s=>new[]{s.Icon,s.Count,s.Selector}).Concat([plan.Detail,plan.Use,plan.Close]))||
            plan.Slots.Any(s=>!hud.Images.Any(i=>i.Id==s.Icon&&i.AssetPath==s.Spec.Icon&&i.Screen==plan.Settings.Screen)||
                !hud.Texts.Any(t=>t.Id==s.Count&&t.Binding is {Source:HudValueSource.SessionInt,SessionKey:var key}&&key==s.Spec.Key&&t.Screen==plan.Settings.Screen)||
                !hud.Buttons.Any(b=>b.Id==s.Selector&&b.Screen==plan.Settings.Screen))||
            Document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id") is Guid id&&plan.Elements.Contains(id)||
                n.NodeTypeId==GraphNodeTypes.SetHudText&&ReadId(n,"element_id")==plan.Detail))
            throw new InvalidOperationException(EditorLocalization.Get(invalid));
        var next=CreateIsolatedDraft();
        // Reuse the established closed-at-start, free-key and inside close-button authoring contract.
        Guid panel=next.InsertHudPanel(scene,new(plan.Elements,plan.Settings.ToggleKey,null,plan.Close,false));
        double y=Math.Max(50,next.Document.Nodes.Max(n=>n.Position.Y)+360);
        if(y+plan.Slots.Length*600+700>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        Guid selected=Local("InventorySlotSelected",-1);
        Guid health=plan.Slots.Any(s=>s.Spec.Action==InventorySlotAction.Heal)?Local("GraphConsumableHealthSnapshot",0):Guid.Empty;
        Guid done=Node(GraphNodeTypes.End,2600,y);
        for(int i=0;i<plan.Slots.Length;i++)
        {
            var slot=plan.Slots[i];double row=y+220*i;
            Guid source=Node(GraphNodeTypes.UiClick,40,row,"",slot.Selector);
            Guid choose=Node(GraphNodeTypes.SetInt,320,row,"",selected,i);
            Chain(source,choose,Detail(slot.Spec.Description,600,row),done);
        }
        double useY=y+plan.Slots.Length*220+140;
        Guid action=Node(GraphNodeTypes.UiClick,40,useY,"",plan.Use);
        Guid prior=action;string port="out";
        for(int i=0;i<plan.Slots.Length;i++)
        {
            var spec=plan.Slots[i].Spec;double row=useY+i*420;
            Guid match=Node(GraphNodeTypes.BranchIntEq,320,row,"",selected,i);
            next.Connect(prior,port,match);prior=match;port="false";
            if(spec.Action==InventorySlotAction.None)
            {
                next.Connect(match,"true",Notice(spec.Description,600,row));continue;
            }
            Guid enough=Shared(GraphNodeTypes.BranchSessionInt,spec.Key,"ge",spec.Cost,1160,row);
            next.Connect(enough,"false",Notice(EditorLocalization.Format("InventorySlotInsufficient",spec.Name,spec.Cost),1440,row+180));
            if(spec.Action==InventorySlotAction.Heal)
            {
                Guid read=Node(GraphNodeTypes.ReadGameInt,600,row,"health",health);
                Guid living=Node(GraphNodeTypes.BranchIntGt,880,row,"",health,0);
                Guid injured=Node(GraphNodeTypes.BranchIntLt,880,row+150,"",health,100);
                next.Connect(match,"true",read);Chain(read,living);next.Connect(living,"true",injured);next.Connect(injured,"true",enough);
                next.Connect(living,"false",Notice(EditorLocalization.Get("GraphConsumableNotLiving"),1440,row+300));
                next.Connect(injured,"false",Notice(EditorLocalization.Get("GraphConsumableFullHealth"),1720,row+300));
            }
            else next.Connect(match,"true",enough);
            Guid spend=Shared(GraphNodeTypes.CommandSessionInt,spec.Key,"subtract",spec.Cost,spec.Action==InventorySlotAction.GrantShared?2000:1720,row);
            if(spec.Action==InventorySlotAction.GrantShared)
            {
                string key=spec.EffectKey!;
                Guid nonnegative=Shared(GraphNodeTypes.BranchSessionInt,key,"ge",0,1440,row);
                Guid room=Shared(GraphNodeTypes.BranchSessionInt,key,"le",int.MaxValue-spec.EffectAmount,1720,row+130);
                Guid blocked=Notice(InventorySlotEffectText.Blocked(key),2000,row+300);
                next.Connect(enough,"true",nonnegative);next.Connect(nonnegative,"true",room);
                next.Connect(nonnegative,"false",blocked);next.Connect(room,"false",blocked);next.Connect(room,"true",spend);
            }
            else next.Connect(enough,"true",spend);
            Guid success=Notice(EditorLocalization.Format("InventorySlotUsed",spec.Name,spec.Cost),spec.Action==InventorySlotAction.GrantShared?2560:2300,row);
            if(spec.Action==InventorySlotAction.Heal)Chain(spend,Node(GraphNodeTypes.ChangeHealth,2000,row,"",null,spec.Healing),success);
            else if(spec.Action==InventorySlotAction.GrantShared)
                Chain(spend,Shared(GraphNodeTypes.CommandSessionInt,spec.EffectKey!,"add",spec.EffectAmount,2280,row),success);
            else Chain(spend,success);
        }
        next.Connect(prior,port,Notice(EditorLocalization.Get("InventorySlotChoose"),600,useY+plan.Slots.Length*420));
        _=next.Compile();Change(next.Document);return panel;

        Guid Local(string label,int value)
        {
            string root=EditorLocalization.Get(label),name=root;
            for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=root+" "+i;
            return next.AddVariable(name,value);
        }
        Guid Node(string type,double x,double row,string text="",Guid? id=null,int value=0)
        {Guid n=next.AddNode(type,x,row);next.SetProperties(n,text,id,value);return n;}
        Guid Detail(string text,double x,double row)=>Node(GraphNodeTypes.SetHudText,x,row,text,plan.Detail);
        Guid Notice(string text,double x,double row){Guid n=Detail(text,x,row);Chain(n,done);return n;}
        Guid Shared(string type,string key,string operation,int value,double x,double row)
        {Guid n=next.AddNode(type,x,row);next.SetProperties(n,key,null,value,sessionOperation:operation);return n;}
        void Chain(params Guid[] ids){for(int i=1;i<ids.Length;i++)next.Connect(ids[i-1],"out",ids[i]);}
    }
}
