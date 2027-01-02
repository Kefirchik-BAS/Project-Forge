using System.Globalization;
using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Editable numeric values of a verified fixed item slot. Its identity, resource key and action kind remain fixed.</summary>
internal sealed record InventorySlotBalance(int Cost,int Healing,int EffectAmount=0);
internal sealed record InventorySlotEditRow(InventorySlotSpec Initial,Guid Icon,Guid Count,Guid Selector,
    Guid Description,Guid? Enough,Guid? Spend,Guid? Heal,Guid? Insufficient,Guid? Used,Guid? EffectLimit=null,Guid? EffectGrant=null);
internal sealed record InventorySlotsEdit(GraphDocument Source,Guid Entry,string Screen,int Language,InventorySlotEditRow[] Slots,HashSet<Guid> Nodes)
{
    internal bool Accepts(InventorySlotBalance[] values)=>values is not null&&values.Length==Slots.Length&&values.All(v=>v is not null)&&values.Select((value,i)=>
        (Slots[i].Initial with{Cost=value.Cost,Healing=value.Healing,EffectAmount=value.EffectAmount}).IsValid).All(valid=>valid);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _inventoryEditSource;
    private ForgeSceneManifest? _inventoryEditScene;
    private InventorySlotsEdit[] _inventoryEdits=[];

    /// <summary>Recognize only complete generated item selectors and the common Use flow, with the original panel identity.</summary>
    internal InventorySlotsEdit[] InventorySlotsEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_inventoryEditSource,Document)&&ReferenceEquals(_inventoryEditScene,scene))return _inventoryEdits;
        _inventoryEditSource=Document;_inventoryEditScene=scene;
        _inventoryEdits=HudPanelEdits(scene).Select(p=>RecognizeInventorySlots(scene,p)).OfType<InventorySlotsEdit>().ToArray();
        return _inventoryEdits;
    }

    private InventorySlotsEdit? RecognizeInventorySlots(ForgeSceneManifest scene,HudPanelEdit panel)
    {
        var document=Document;
        try
        {
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            var nodes=document.Nodes.ToDictionary(n=>n.Id);
            var edges=new HashSet<GraphConnection>();var owned=new HashSet<Guid>();
            GraphNode Own(GraphNode n){Require(owned.Add(n.Id)&&!panel.Nodes.Contains(n.Id));return n;}
            GraphNode Kind(GraphNode n,string type)=>n.NodeTypeId==type?n:throw new InvalidDataException();
            void Exact(GraphNode n,params string[] fields)=>Require(n.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(fields));
            Guid Id(GraphNode n,string field)=>ReadId(n,field)??throw new InvalidDataException();
            string Literal(GraphNode n,string field)=>n.Properties.TryGetValue(field,out var v)&&v.ValueKind==JsonValueKind.String?v.GetString()!:throw new InvalidDataException();
            int Num(GraphNode n,string field)=>n.Properties.TryGetValue(field,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int value)?value:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var links=document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(links is not [var link]||link.ToPortId!="in"||!nodes.TryGetValue(link.ToNodeId,out var n))throw new InvalidDataException();
                edges.Add(link);return n;
            }
            GraphNode Next(GraphNode from,string type,string port="out")=>Own(Kind(Out(from,port),type));
            GraphNode Input(Guid button)
            {
                var n=Own(document.Nodes.Single(node=>node.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(node,"button_id")==button));
                Exact(n,"button_id");
                var registered=document.Events.Where(e=>e.EntryNodeId==n.Id).Take(2).ToArray();
                Require(registered is [var ev]&&ev.EventTypeId==n.NodeTypeId);
                return n;
            }
            void Local(GraphNode n,Guid id,int value)
            {Exact(n,"variable_id","value");Require(Id(n,"variable_id")==id&&Num(n,"value")==value);}
            void InitialLocal(Guid id,int value)
            {
                var variable=document.Variables.Single(v=>v.Id==id);
                Require(variable.DataType=="Int32"&&variable.Exposed!=true&&variable.DefaultValue is JsonElement def&&
                    def.ValueKind==JsonValueKind.Number&&def.TryGetInt32(out int initial)&&initial==value);
            }
            void Shared(GraphNode n,string key,string operation,int value)
            {Exact(n,"key","operation","value");Require(Literal(n,"key")==key&&Literal(n,"operation")==operation&&Num(n,"value")==value);}

            Require(ConsumableRecipeSettings.HasPlayer(scene)&&panel.Initial.ToggleKey is not null&&panel.Initial.OpenButton is null&&
                panel.Initial.CloseButton is Guid close&&panel.Initial.Elements[^1]==close&&
                panel.Initial.Elements.Length is >=9 and <=3*InventorySlotsSettings.MaximumSlots+3&&panel.Initial.Elements.Length%3==0);
            var members=panel.Initial.Elements;int count=(members.Length-3)/3;
            var hud=SceneHud.Read(scene);
            var detail=hud.Texts.Single(t=>t.Id==members[^3]&&t.Binding is null);
            var use=hud.Buttons.Single(b=>b.Id==members[^2]);
            var closeButton=hud.Buttons.Single(b=>b.Id==members[^1]);
            string screen=detail.Screen??throw new InvalidDataException();
            Require(screen.Length>0&&use.Screen==screen&&closeButton.Screen==screen);
            Guid? done=null,selected=null,health=null;
            void End(GraphNode from)
            {
                var end=Kind(Out(from),GraphNodeTypes.End);Exact(end);
                if(done is null){Own(end);done=end.Id;}else Require(end.Id==done);
            }
            GraphNode Text(GraphNode n)
            {Kind(n,GraphNodeTypes.SetHudText);Exact(n,"element_id","text");Require(Id(n,"element_id")==detail.Id&&GraphNodeTypes.ValidHudText(Literal(n,"text")));return n;}
            GraphNode Notice(GraphNode from,string port)
            {var n=Text(Own(Out(from,port)));End(n);return n;}
            var rows=new List<(HudImage Icon,HudText Count,HudButton Selector,GraphNode Description,string Name,string Key)>();
            for(int i=0;i<count;i++)
            {
                var image=hud.Images.Single(t=>t.Id==members[3*i]);
                var quantity=hud.Texts.Single(t=>t.Id==members[3*i+1]);
                var selector=hud.Buttons.Single(t=>t.Id==members[3*i+2]);
                Require(image.Screen==screen&&quantity.Screen==screen&&selector.Screen==screen&&
                    image.Text==selector.Text&&quantity.Text==selector.Text+" × "&&
                    quantity.Binding is {Source:HudValueSource.SessionInt,SessionKey:var key}&&CollectibleScriptSettings.IsCounterKey(key));
                string stock=quantity.Binding!.SessionKey!;
                var source=Input(selector.Id);
                var set=Next(source,GraphNodeTypes.SetInt);Guid variable=Id(set,"variable_id");
                if(selected is null){selected=variable;InitialLocal(variable,-1);}else Require(selected==variable);
                Local(set,variable,i);
                var description=Notice(set,"out");
                rows.Add((image,quantity,selector,description,selector.Text,stock));
            }
            Require(rows.Select(r=>r.Key).Distinct(StringComparer.Ordinal).Count()==count);
            if(selected is not Guid selectedId)throw new InvalidDataException();
            var action=Input(use.Id);
            var branch=Next(action,GraphNodeTypes.BranchIntEq);
            var recognizedRows=new List<(InventorySlotEditRow Row,GraphNode? Insufficient,GraphNode? Used,GraphNode? None,GraphNode? NotLiving,GraphNode? FullHealth,GraphNode? EffectBlocked)>();
            for(int i=0;i<count;i++)
            {
                var row=rows[i];Local(branch,selectedId,i);
                var positive=Own(Out(branch,"true"));
                InventorySlotAction kind;
                int cost=0,healing=0,effectAmount=0;string? effectKey=null;
                GraphNode? enough=null,spend=null,heal=null,insufficient=null,used=null,none=null,notLiving=null,fullHealth=null,limit=null,grant=null,blocked=null;
                if(positive.NodeTypeId==GraphNodeTypes.SetHudText)
                {kind=InventorySlotAction.None;none=Text(positive);End(none);}
                else
                {
                    if(positive.NodeTypeId==GraphNodeTypes.ReadGameInt)
                    {
                        kind=InventorySlotAction.Heal;
                        Exact(positive,"variable_id","source");Require(Literal(positive,"source")=="health");
                        Guid local=Id(positive,"variable_id");Require(local!=selectedId);
                        if(health is null){health=local;InitialLocal(local,0);}else Require(health==local);
                        var living=Next(positive,GraphNodeTypes.BranchIntGt);Local(living,local,0);
                        var injured=Next(living,GraphNodeTypes.BranchIntLt,"true");Local(injured,local,100);
                        notLiving=Notice(living,"false");fullHealth=Notice(injured,"false");
                        enough=Next(injured,GraphNodeTypes.BranchSessionInt,"true");
                    }
                    else {kind=InventorySlotAction.Consume;enough=Kind(positive,GraphNodeTypes.BranchSessionInt);}
                    cost=Num(enough,"value");Shared(enough,row.Key,"ge",cost);
                    insufficient=Notice(enough,"false");
                    var afterCheck=Own(Out(enough,"true"));
                    if(kind==InventorySlotAction.Consume&&afterCheck.NodeTypeId==GraphNodeTypes.BranchSessionInt)
                    {
                        kind=InventorySlotAction.GrantShared;
                        effectKey=Literal(afterCheck,"key");Shared(afterCheck,effectKey,"ge",0);
                        limit=Next(afterCheck,GraphNodeTypes.BranchSessionInt,"true");
                        blocked=Notice(afterCheck,"false");
                        Require(Out(limit,"false").Id==blocked.Id);
                        spend=Next(limit,GraphNodeTypes.CommandSessionInt,"true");
                        grant=Next(spend,GraphNodeTypes.CommandSessionInt);
                        effectAmount=Num(grant,"value");
                        Require(effectAmount is >=1 and <=1_000_000);
                        Shared(grant,effectKey,"add",effectAmount);
                        Shared(limit,effectKey,"le",int.MaxValue-effectAmount);
                    }
                    else spend=Kind(afterCheck,GraphNodeTypes.CommandSessionInt);
                    Shared(spend,row.Key,"subtract",cost);
                    if(kind==InventorySlotAction.Heal)
                    {
                        heal=Next(spend,GraphNodeTypes.ChangeHealth);Exact(heal,"value");healing=Num(heal,"value");
                        used=Notice(heal,"out");
                    }
                    else used=Notice(grant??spend,"out");
                }
                var spec=new InventorySlotSpec(row.Name,row.Key,row.Icon.AssetPath,kind,cost,healing,effectKey,effectAmount);
                Require(spec.IsValid&&(effectKey is null||!rows.Any(r=>r.Key==effectKey)));
                recognizedRows.Add((new(spec,row.Icon.Id,row.Count.Id,row.Selector.Id,row.Description.Id,
                    enough?.Id,spend?.Id,heal?.Id,insufficient?.Id,used?.Id,limit?.Id,grant?.Id),insufficient,used,none,notLiving,fullHealth,blocked));
                if(i+1<count)branch=Next(branch,GraphNodeTypes.BranchIntEq,"false");
            }
            var choose=Notice(branch,"false");
            var eventIds=rows.Select(r=>document.Nodes.Single(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&ReadId(n,"button_id")==r.Selector.Id).Id)
                .Append(action.Id).ToHashSet();
            // The common End and exactly matched effect rejection path are intentionally shared. Other roles must be distinct and disconnected from outside flow.
            int expected=3+4*count+recognizedRows.Sum(r=>r.Row.Initial.Action switch
                {InventorySlotAction.None=>1,InventorySlotAction.Consume=>4,InventorySlotAction.GrantShared=>8,_=>10});
            Require(owned.Count==expected&&!document.Connections.Any(e=>(owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId))&&!edges.Contains(e))&&
                document.Events.Count(e=>owned.Contains(e.EntryNodeId))==eventIds.Count&&
                document.Events.Where(e=>owned.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToHashSet().SetEquals(eventIds)&&
                !document.Nodes.Any(n=>!owned.Contains(n.Id)&&(UsesVariable(n,selectedId)||health is Guid local&&UsesVariable(n,local)))&&
                !SceneHud.Elements(scene).Any(t=>t.Binding is {Source:HudValueSource.GraphInt,VariableId:var id}&&(id==selectedId||id==health))&&
                !document.Nodes.Any(n=>!owned.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.SetHudText&&ReadId(n,"element_id")==detail.Id)&&
                !document.Nodes.Any(n=>!owned.Contains(n.Id)&&n.NodeTypeId is (GraphNodeTypes.SetHudButtonEnabled or GraphNodeTypes.SetHudButtonText)&&
                    ReadId(n,"button_id") is Guid button&&(button==use.Id||button==closeButton.Id||rows.Any(r=>r.Selector.Id==button)))&&
                TryReadObjectRuleOwners(document,out var owners)&&!owners.Keys.Any(owned.Contains));
            for(int language=0;language<2;language++)
            {
                if(Literal(choose,"text")!=InvVariant("InventorySlotChoose",language))continue;
                bool same=true;
                for(int i=0;i<count;i++)
                {
                    var r=recognizedRows[i];var spec=r.Row.Initial;string description=InventoryDescription(spec,language);
                    same&=Literal(rows[i].Description,"text")==description;
                    if(r.None is not null)same&=Literal(r.None,"text")==description;
                    if(r.Insufficient is not null)same&=Literal(r.Insufficient,"text")==InvVariant("InventorySlotInsufficient",language,spec.Name,spec.Cost);
                    if(r.Used is not null)same&=Literal(r.Used,"text")==InvVariant("InventorySlotUsed",language,spec.Name,spec.Cost);
                    if(r.NotLiving is not null)same&=Literal(r.NotLiving,"text")==InvVariant("GraphConsumableNotLiving",language);
                    if(r.FullHealth is not null)same&=Literal(r.FullHealth,"text")==InvVariant("GraphConsumableFullHealth",language);
                    if(r.EffectBlocked is not null)same&=Literal(r.EffectBlocked,"text")==InventorySlotEffectText.Blocked(spec.EffectKey!,language);
                }
                if(same)
                {
                    owned.UnionWith(panel.Nodes);
                    return new(document,panel.Entry,screen,language,recognizedRows.Select(r=>r.Row).ToArray(),owned);
                }
            }
            return null;
        }
        catch(Exception error)when(error is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {return null;}
    }

    /// <summary>Change only exact generated costs, healing and their corresponding authored-language descriptions.</summary>
    internal bool EditInventorySlots(ForgeSceneManifest scene,InventorySlotsEdit edit,InventorySlotBalance[] values)
    {
        if(!ReferenceEquals(edit.Source,Document)||HudPanelEdits(scene).SingleOrDefault(p=>p.Entry==edit.Entry) is not {} panel||
            RecognizeInventorySlots(scene,panel) is not {} current||!current.Accepts(values))
            throw new InvalidOperationException(EditorLocalization.Get("InventorySlotsEditUnavailable"));
        var patches=new Dictionary<Guid,(string Field,JsonElement Value)>();
        void Set<T>(Guid id,string field,T value)
        {
            var json=JsonSerializer.SerializeToElement(value);
            if(!JsonElement.DeepEquals(Document.Nodes.Single(n=>n.Id==id).Properties[field],json))patches.Add(id,(field,json));
        }
        for(int i=0;i<current.Slots.Length;i++)
        {
            var slot=current.Slots[i];var spec=slot.Initial with{Cost=values[i].Cost,Healing=values[i].Healing,EffectAmount=values[i].EffectAmount};
            Set(slot.Description,"text",InventoryDescription(spec,current.Language));
            if(slot.Enough is Guid enough&&slot.Spend is Guid spend&&slot.Insufficient is Guid insufficient&&slot.Used is Guid used)
            {
                Set(enough,"value",spec.Cost);Set(spend,"value",spec.Cost);
                Set(insufficient,"text",InvVariant("InventorySlotInsufficient",current.Language,spec.Name,spec.Cost));
                Set(used,"text",InvVariant("InventorySlotUsed",current.Language,spec.Name,spec.Cost));
            }
            if(slot.Heal is Guid heal)Set(heal,"value",spec.Healing);
            if(slot.EffectLimit is Guid limit&&slot.EffectGrant is Guid grant)
            {Set(limit,"value",int.MaxValue-spec.EffectAmount);Set(grant,"value",spec.EffectAmount);}
        }
        if(patches.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patches.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Field]=change.Value}}:n).ToArray()};
        _=CreateIsolatedDraft(candidate).Compile();Change(candidate);return true;
    }

    private static string InvVariant(string key,int language,params object[] args)=>
        string.Format(CultureInfo.InvariantCulture,EditorLocalization.DialogVariants(key)[language],args);
    private static string InventoryDescription(InventorySlotSpec spec,int language)=>spec.Action switch
    {
        InventorySlotAction.None=>InvVariant("InventorySlotDetailNone",language,spec.Name),
        InventorySlotAction.Consume=>InvVariant("InventorySlotDetailConsume",language,spec.Name,spec.Cost),
        InventorySlotAction.Heal=>InvVariant("InventorySlotDetailHeal",language,spec.Name,spec.Cost,spec.Healing),
        InventorySlotAction.GrantShared=>InventorySlotEffectText.Description(spec,language),
        _=>""
    };
}
