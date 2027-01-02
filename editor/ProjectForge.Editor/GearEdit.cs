using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact generated gear and its independent panel. Only speeds may change in this editor.</summary>
internal sealed record GearEditShape(GraphDocument Source,GearPlan Plan,GraphDocument Template,
    IReadOnlyDictionary<Guid,Guid> Nodes,Guid Entry)
{
    internal GearSettings Settings=>Plan.Settings;
    internal bool Accepts(GearSettings settings)=>settings.IsValid&&settings.SlotKey==Settings.SlotKey&&settings.ToggleKey==Settings.ToggleKey&&
        settings.AccessoryKey==Settings.AccessoryKey&&settings.Options.Length==Settings.Options.Length&&
        settings.AllOptions.Select(o=>o with{SpeedPercent=100}).SequenceEqual(Settings.AllOptions.Select(o=>o with{SpeedPercent=100}));
}
internal sealed record GearEditResult(ForgeSceneManifest Scene,SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);

internal static class GearEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Экипировка изменена вручную либо связана с другой логикой. Этот мастер не переписывает неизвестную структуру.",
        "Equipment has manual changes or external logic. This editor does not replace an unknown structure."));
    private static void Require(bool valid){if(!valid)throw Unavailable();}
    private static int Num(GraphNode node,string field)=>node.Properties.TryGetValue(field,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int n)?n:throw Unavailable();
    private static Guid Id(GraphNode node,string field)=>SceneGraphDraft.ReadId(node,field)??throw Unavailable();
    private static GraphNode One(IEnumerable<GraphNode> nodes)=>nodes.Take(2).ToArray() is [var n]?n:throw Unavailable();
    private static GraphNode Out(GraphDocument doc,GraphNode node,string port="out")
    {
        var links=doc.Connections.Where(e=>e.FromNodeId==node.Id&&e.FromPortId==port).Take(2).ToArray();
        Require(links.Length==1&&links[0].ToPortId=="in");
        return doc.Nodes.Single(n=>n.Id==links[0].ToNodeId);
    }
    private static GraphFunction[] Functions(GraphDocument doc)=>doc.Functions.Select(item=>
        GraphFunction.TryRead(item,out var f)&&f is not null?f:throw Unavailable()).ToArray();

    internal static SceneGraphDraft Draft(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,GraphDocument document)
    {
        var c=ProjectService.GraphColliderTargets(scene);var a=ProjectService.GraphAnimationTargets(scene);
        return new SceneGraphDraft(document,c.Triggers,ProjectService.GraphSceneTargets(scene,catalog),ProjectService.GraphEntities(scene),
            ProjectService.GraphButtons(scene),ProjectService.GraphHudElements(scene),a.Animations,a.Clips,c.Dynamic,c.Solid,c.Angular,
            ProjectService.GraphTransformTargets(scene),ProjectService.GraphLights(scene),ProjectService.GraphEmitters(scene),
            ProjectService.GraphObjects3D(scene),ProjectService.GraphDynamicBodies3D(scene),ProjectService.GraphPhysicalBodies3D(scene),
            ProjectService.GraphPositionTargets3D(scene),a.Markers,ProjectService.GraphHudTexts(scene),ProjectService.GraphBehaviourKinds(scene),nativeSensors:c.NativeSensors);
    }

    /// <summary>Build a detached reference using the real production generator, retaining all original HUD UUIDs.
    /// No source mutations and no unrelated graph-local HUD bindings are admitted to the reference.</summary>
    private static GearAuthoring.Prepared Template(GearPlan plan)
    {
        var hud=SceneHud.Read(plan.Scene);var ids=plan.Elements.ToHashSet();
        var scene=SceneHud.Write(plan.Scene,hud with{
            Texts=hud.Texts.Where(e=>ids.Contains(e.Id)).ToArray(),Images=hud.Images.Where(e=>ids.Contains(e.Id)).ToArray(),
            Buttons=hud.Buttons.Where(e=>ids.Contains(e.Id)).ToArray(),Meters=hud.Meters.Where(e=>ids.Contains(e.Id)).ToArray()});
        return GearAuthoring.Prepare(plan with{Scene=scene},[scene],null);
    }

    private static int ButtonSpeed(string text,bool accessory,bool requirement)
    {
        // Captions are an input hint only; the complete generated runtime graph below must prove the same numbers.
        foreach(int speed in Enumerable.Range(80,71))
        {
            string ru=(accessory?"Надеть аксессуар · ":"Надеть · ")+speed+"%"+(!accessory&&requirement?" · условие":"");
            string en=(accessory?"Equip accessory · ":"Equip · ")+speed+"%"+(!accessory&&requirement?" · gate":"");
            if(text==ru||text==en)return speed;
        }
        throw Unavailable();
    }

    internal static GearEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? source,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(source is null||!SceneHud.Elements(scene).Any(e=>e.Screen==GearAuthoring.Screen))return null;
        try
        {
            var draft=Draft(scene,[scene],source);
            var hud=SceneHud.Read(scene);var members=SceneHud.Elements(scene).Where(e=>e.Screen==GearAuthoring.Screen).Select(e=>e.Id).ToHashSet();
            var panel=draft.HudPanelEdits(scene).SingleOrDefault(p=>p.Initial.Elements.ToHashSet().SetEquals(members))??throw Unavailable();
            Require(!panel.Initial.InitiallyVisible&&panel.Initial.OpenButton is null&&panel.Initial.CloseButton.HasValue&&panel.Initial.ToggleKey is not null);
            var elements=panel.Initial.Elements;int index=0;
            var options=new List<GearOptionIdentity>();string? slot=null;
            (GearOptionIdentity Identity,string Key) Parse(bool accessory)
            {
                Require(index+2<elements.Length);Guid icon=elements[index++],count=elements[index++],equip=elements[index++];
                var image=hud.Images.Single(i=>i.Id==icon);var text=hud.Texts.Single(t=>t.Id==count);
                var binding=text.Binding??throw Unavailable();Require(binding.Source==HudValueSource.SessionInt);
                var item=items.Single(i=>i.QuantityKey==binding.SessionKey&&i.Icon==image.AssetPath&&i.Name==image.Text);
                var click=One(source.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==equip));
                var owned=Out(source,click);
                Require(owned.NodeTypeId==GraphNodeTypes.BranchSessionInt&&SceneGraphDraft.ReadValue(owned,"key")==item.QuantityKey&&
                    SceneGraphDraft.ReadValue(owned,"operation")=="ge"&&Num(owned,"value")==1);
                var choose=Out(source,owned,"true");SharedValueRequirement? requirement=null;
                if(choose.NodeTypeId==GraphNodeTypes.BranchSessionInt)
                {
                    Require(SceneGraphDraft.ReadValue(choose,"operation")=="ge");
                    requirement=new(SceneGraphDraft.ReadValue(choose,"key"),Num(choose,"value"));choose=Out(source,choose,"true");
                }
                Require(choose.NodeTypeId==GraphNodeTypes.CommandSessionInt&&SceneGraphDraft.ReadValue(choose,"operation")=="set"&&
                    Num(choose,"value")==GearOption.StableValue(item.Id));
                var speed=ButtonSpeed(hud.Buttons.Single(b=>b.Id==equip).Text,accessory,requirement is not null);
                return(new(new(item,GearOption.StableValue(item.Id),speed,requirement),icon,count,equip),SceneGraphDraft.ReadValue(choose,"key"));
            }
            while(index<elements.Length&&hud.Images.Any(i=>i.Id==elements[index]))
            {
                var parsed=Parse(false);slot??=parsed.Key;Require(parsed.Key==slot);options.Add(parsed.Identity);
            }
            Require(options.Count is >=1 and <=3&&slot is not null&&index+2<elements.Length);
            Guid status=elements[index++],remove=elements[index++],close=elements[index++];
            Require(hud.Texts.Any(t=>t.Id==status&&t.Binding is null)&&hud.Buttons.Any(b=>b.Id==remove)&&close==panel.Initial.CloseButton);
            GearOptionIdentity? extra=null;string? extraKey=null;Guid? extraRemove=null,extraStatus=null;
            if(index<elements.Length)
            {
                var parsed=Parse(true);extra=parsed.Identity;extraKey=parsed.Key;
                Require(index+2==elements.Length);extraRemove=elements[index++];extraStatus=elements[index++];
                Require(hud.Buttons.Any(b=>b.Id==extraRemove)&&hud.Texts.Any(t=>t.Id==extraStatus&&t.Binding is null));
            }
            var settings=new GearSettings(slot!,panel.Initial.ToggleKey!,options.Select(o=>o.Option).ToArray(),extraKey,extra?.Option);
            Require(settings.IsValid&&index==elements.Length);
            var plan=new GearPlan(scene,settings,status,remove,close,options.ToArray(),extra,extraStatus,extraRemove);
            Require(plan.Elements.SequenceEqual(elements));

            var reference=Template(plan);var template=reference.Draft.Document;
            var referencePanel=reference.Draft.HudPanelEdits(plan.Scene).SingleOrDefault(p=>p.Initial.Elements.SequenceEqual(elements))??throw Unavailable();
            var baseline=reference.Baseline.Nodes.Select(n=>n.Id).ToHashSet();
            var expected=template.Nodes.Where(n=>!baseline.Contains(n.Id)&&!referencePanel.Nodes.Contains(n.Id)).Select(n=>n.Id).ToHashSet();
            var compare=new Matcher(template,source,expected);
            var actualOwners=SceneGraphDraft.ObjectRuleOwners(source);
            GraphNode Root(GraphNode n)=>One(source.Nodes.Where(a=>a.NodeTypeId==n.NodeTypeId&&
                SceneGraphDraft.ReadId(a,"button_id")==SceneGraphDraft.ReadId(n,"button_id")&&!actualOwners.ContainsKey(a.Id)));
            foreach(var e in template.Events.Where(e=>expected.Contains(e.EntryNodeId)&&e.EventTypeId==GraphNodeTypes.UiClick))
            {
                var root=template.Nodes.Single(n=>n.Id==e.EntryNodeId);compare.Match(root,Root(root));
            }
            // The normalize call is ahead of the panel's own Start call; unrelated later systems may prepend linear calls.
            var expectedStart=Out(template,One(template.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start)));
            Require(expected.Contains(expectedStart.Id)&&expectedStart.NodeTypeId==GraphNodeTypes.CallFunction);
            var actualStart=StartChain(source);
            var actualApply=compare.Functions.Values.Single();
            var actualFns=Functions(source).ToDictionary(f=>f.Id);
            bool CallsApply(Guid function)
            {
                if(!actualFns.TryGetValue(function,out var f))return false;
                var seen=new HashSet<Guid>();var pending=new Stack<Guid>();pending.Push(f.EntryNodeId);
                while(pending.TryPop(out Guid id)&&seen.Count<=GraphCompiler.MaxGraphNodes)
                {
                    if(!seen.Add(id))continue;
                    var n=source.Nodes.Single(v=>v.Id==id);
                    if(n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==actualApply)return true;
                    foreach(var edge in source.Connections.Where(e=>e.FromNodeId==id))pending.Push(edge.ToNodeId);
                }
                return false;
            }
            var start=One(actualStart.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id") is Guid fn&&CallsApply(fn)));
            var panelStart=One(actualStart.Where(n=>panel.Nodes.Contains(n.Id)&&n.NodeTypeId==GraphNodeTypes.CallFunction));
            Require(Array.IndexOf(actualStart,start)<Array.IndexOf(actualStart,panelStart));
            compare.Match(expectedStart,start,skipOutgoing:true);
            foreach(var e in template.Events.Where(e=>expected.Contains(e.EntryNodeId)&&e.EventTypeId==GraphNodeTypes.SessionIntChanged))
            {
                var root=template.Nodes.Single(n=>n.Id==e.EntryNodeId);Guid function=Id(Out(template,root),"function_id");
                var watch=One(source.Nodes.Where(n=>n.NodeTypeId==root.NodeTypeId&&SceneGraphDraft.ReadValue(n,"key")==SceneGraphDraft.ReadValue(root,"key")&&
                    !actualOwners.ContainsKey(n.Id)&&source.Connections.Any(edge=>edge.FromNodeId==n.Id&&edge.FromPortId=="out"&&
                        source.Nodes.Any(call=>call.Id==edge.ToNodeId&&call.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(call,"function_id")==compare.Functions[function]))));
                compare.Match(root,watch);
            }
            Require(compare.Nodes.Keys.ToHashSet().SetEquals(expected));
            var ownedIds=compare.Nodes.Values.ToHashSet();
            foreach(var edge in source.Connections.Where(e=>e.FromNodeId==start.Id||e.ToNodeId==start.Id))compare.Edges.Add(edge.Id);
            Require(source.Connections.Where(e=>ownedIds.Contains(e.FromNodeId)||ownedIds.Contains(e.ToNodeId)).All(e=>compare.Edges.Contains(e.Id))&&
                source.Events.Where(e=>ownedIds.Contains(e.EntryNodeId)).All(e=>template.Events.Any(t=>compare.Nodes.GetValueOrDefault(t.EntryNodeId)==e.EntryNodeId&&t.EventTypeId==e.EventTypeId)));
            var gearKeys=new[]{settings.SlotKey,settings.AccessoryKey}.OfType<string>().ToHashSet(StringComparer.Ordinal);
            var functions=compare.Functions.Values.ToHashSet();bool ExternalRef(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&(members.Contains(id)||functions.Contains(id)),
                JsonValueKind.Array=>value.EnumerateArray().Any(ExternalRef),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>ExternalRef(p.Value)),_=>false
            };
            Require(source.Nodes.Where(n=>!ownedIds.Contains(n.Id)&&!panel.Nodes.Contains(n.Id)).All(n=>
                n.NodeTypeId!=GraphNodeTypes.PlayerSpeed&&
                !((n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&gearKeys.Contains(SceneGraphDraft.ReadValue(n,"key")))&&
                !n.Properties.Any(p=>ExternalRef(p.Value))));
            return new(source,plan,template,compare.Nodes,compare.Nodes[reference.Entry]);
        }
        catch(Exception e)when(e is InvalidOperationException or InvalidDataException or ArgumentException or KeyNotFoundException or IndexOutOfRangeException or OverflowException or FormatException or JsonException or GraphDiagnosticException)
        {return null;}
    }

    private static GraphNode[] StartChain(GraphDocument doc)
    {
        var start=One(doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start));var result=new List<GraphNode>{start};var seen=new HashSet<Guid>{start.Id};
        while(true)
        {
            var edges=doc.Connections.Where(e=>e.FromNodeId==result[^1].Id).Take(2).ToArray();
            if(edges.Length!=1||edges[0].FromPortId!="out"||edges[0].ToPortId!="in")break;
            var next=doc.Nodes.Single(n=>n.Id==edges[0].ToNodeId);
            if(!seen.Add(next.Id)||doc.Connections.Count(e=>e.ToNodeId==next.Id)!=1)break;
            result.Add(next);
        }
        return result.ToArray();
    }

    /// <summary>Compare graph topology, exact typed literals and function identities, not visual layout.
    /// Only known equivalent localized generated captions are normalized.</summary>
    private sealed class Matcher(GraphDocument expected,GraphDocument actual,HashSet<Guid> expectedIds)
    {
        internal Dictionary<Guid,Guid> Nodes{get;}=new();
        internal Dictionary<Guid,Guid> Functions{get;}=new();
        internal HashSet<Guid> Edges{get;}=[];
        private readonly Dictionary<Guid,Guid> _reverse=new();
        private readonly Dictionary<Guid,Guid> _reverseFunctions=new();
        internal void Match(GraphNode e,GraphNode a,bool skipOutgoing=false)
        {
            Require(expectedIds.Contains(e.Id));
            if(Nodes.TryGetValue(e.Id,out Guid old)){Require(old==a.Id);return;}
            Require(!_reverse.ContainsKey(a.Id)&&e.NodeTypeId==a.NodeTypeId&&e.NodeVersion==a.NodeVersion&&
                e.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(a.Properties.Keys));
            Nodes.Add(e.Id,a.Id);_reverse.Add(a.Id,e.Id);
            foreach(var (key,value) in e.Properties)
            {
                var current=a.Properties[key];
                if(key=="function_id"&&e.NodeTypeId==GraphNodeTypes.CallFunction)
                {
                    Guid wanted=value.GetGuid(),found=current.GetGuid();
                    if(Functions.TryGetValue(wanted,out Guid existing)){Require(existing==found);continue;}
                    Require(!_reverseFunctions.ContainsKey(found));Functions.Add(wanted,found);_reverseFunctions.Add(found,wanted);
                    var ef=GearEdit.Functions(expected).Single(f=>f.Id==wanted);var af=GearEdit.Functions(actual).Single(f=>f.Id==found);
                    Require(ef.Inputs.Length==0&&ef.Outputs.Length==0&&af.Inputs.Length==0&&af.Outputs.Length==0);
                    Match(expected.Nodes.Single(n=>n.Id==ef.EntryNodeId),actual.Nodes.Single(n=>n.Id==af.EntryNodeId));
                }
                else if(key=="text"&&e.NodeTypeId is GraphNodeTypes.Message or GraphNodeTypes.SetHudText)
                    Require(value.ValueKind==JsonValueKind.String&&current.ValueKind==JsonValueKind.String&&Normalize(value.GetString()!)==Normalize(current.GetString()!));
                else Require(value.GetRawText()==current.GetRawText());
            }
            if(skipOutgoing)return;
            var outgoing=expected.Connections.Where(c=>c.FromNodeId==e.Id).ToArray();
            var target=actual.Connections.Where(c=>c.FromNodeId==a.Id).ToArray();
            Require(outgoing.Length==target.Length);
            foreach(var edge in outgoing)
            {
                var link=target.Single(c=>c.FromPortId==edge.FromPortId&&c.ToPortId==edge.ToPortId);
                Edges.Add(link.Id);Match(expected.Nodes.Single(n=>n.Id==edge.ToNodeId),actual.Nodes.Single(n=>n.Id==link.ToNodeId));
            }
        }
        private static string Normalize(string caption)
        {
            (string Ru,string En,string Token)[] prefixes=[
                ("Не экипировано · скорость 100%","Unequipped · speed 100%","@none"),
                ("Основной слот: пусто","Main slot: empty","@main-empty"),
                ("Аксессуар: пусто","Accessory: empty","@extra-empty"),
                ("Экипировано: ","Equipped: ","@main:"),
                ("Аксессуар: ","Accessory: ","@extra:"),
                ("Нет этого предмета.","You do not own this item.","@unowned"),
                ("Требование не выполнено: ","Requirement not met: ","@gate:")];
            foreach(var (ru,en,token) in prefixes)
            {
                if(caption.StartsWith(ru,StringComparison.Ordinal))return token+caption[ru.Length..];
                if(caption.StartsWith(en,StringComparison.Ordinal))return token+caption[en.Length..];
            }
            return "@raw:"+caption;
        }
    }

    internal static bool SourcesAvailable(GearEditShape shape,ProjectSharedKeyReport report,IReadOnlyList<ForgeItemDefinition> items)
    {
        if(report.Incomplete||shape.Settings.AllOptions.Any(o=>!items.Contains(o.Item)||o.Requirement is {} req&&!req.Known(report)))return false;
        foreach(string key in new[]{shape.Settings.SlotKey,shape.Settings.AccessoryKey}.OfType<string>())
        {
            int writes=shape.Source.Nodes.Count(n=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&SceneGraphDraft.ReadValue(n,"key")==key);
            var row=report.Rows.SingleOrDefault(r=>r.Key==key);
            if(row is null||row.ItemName is not null||row.References.Sum(r=>r.Usage.BehaviourWrites)!=0||
                row.References.Sum(r=>r.Usage.GraphWrites)!=writes||row.References.Any(r=>r.SceneId!=shape.Plan.Scene.SceneId&&r.Usage.GraphWrites!=0))return false;
        }
        return true;
    }

    internal static GearEditResult Apply(GearEditShape shape,GearSettings settings,ForgeSceneManifest[] catalog,IReadOnlyList<ForgeItemDefinition> items)
    {
        Require(shape.Accepts(settings));
        var verified=Recognize(shape.Plan.Scene,shape.Source,items)??throw Unavailable();
        Require(verified.Accepts(settings)&&verified.Entry==shape.Entry);
        shape=verified;
        var draft=Draft(shape.Plan.Scene,catalog,shape.Source);
        var updatedPlan=shape.Plan with{Settings=settings,Options=shape.Plan.Options.Select((o,i)=>o with{Option=settings.Options[i]}).ToArray(),
            Accessory=shape.Plan.Accessory is {} accessory?accessory with{Option=settings.Accessory!}:null};
        var fresh=Template(updatedPlan).Draft.Document;
        Require(shape.Template.Nodes.Length==fresh.Nodes.Length);
        // Both references are generated from the same exact identities and configuration, with speed changes only.
        // Confirm their complete structural ordering before using the stable generator order as the correspondence.
        var oldIndex=shape.Template.Nodes.Select((n,i)=>(n.Id,i)).ToDictionary(p=>p.Id,p=>p.i);
        var newIndex=fresh.Nodes.Select((n,i)=>(n.Id,i)).ToDictionary(p=>p.Id,p=>p.i);
        Require(shape.Template.Connections.Select(e=>(oldIndex[e.FromNodeId],e.FromPortId,oldIndex[e.ToNodeId],e.ToPortId)).ToHashSet()
            .SetEquals(fresh.Connections.Select(e=>(newIndex[e.FromNodeId],e.FromPortId,newIndex[e.ToNodeId],e.ToPortId))));
        var replacements=new Dictionary<Guid,GraphNode>();
        for(int i=0;i<shape.Template.Nodes.Length;i++)
        {
            var old=shape.Template.Nodes[i];var next=fresh.Nodes[i];
            Require(old.NodeTypeId==next.NodeTypeId&&old.Properties.Keys.ToHashSet().SetEquals(next.Properties.Keys));
            if(!shape.Nodes.TryGetValue(old.Id,out Guid id))continue;
            var actual=shape.Source.Nodes.Single(n=>n.Id==id);var properties=new Dictionary<string,JsonElement>(actual.Properties);
            if(old.NodeTypeId==GraphNodeTypes.PlayerSpeed)
                properties["percent"]=next.Properties["percent"];
            else if(old.NodeTypeId==GraphNodeTypes.SetHudText&&old.Properties["text"].GetRawText()!=next.Properties["text"].GetRawText())
            {
                string prior=actual.Properties["text"].GetString()!,replacement=next.Properties["text"].GetString()!;
                int split=prior.LastIndexOf(" · ",StringComparison.Ordinal),newSplit=replacement.LastIndexOf(" · ",StringComparison.Ordinal);
                Require(split>=0&&newSplit>=0);
                properties["text"]=JsonSerializer.SerializeToElement(prior[..(split+3)]+replacement[(newSplit+3)..]);
            }
            else continue;
            replacements[id]=actual with{Properties=properties};
        }
        var buttons=shape.Plan.Options.Select((o,i)=>(o.Equip,Old:o.Option.SpeedPercent,New:settings.Options[i].SpeedPercent)).ToList();
        if(shape.Plan.Accessory is {} a&&settings.Accessory is {} b)buttons.Add((a.Equip,a.Option.SpeedPercent,b.SpeedPercent));
        var buttonMap=buttons.ToDictionary(x=>x.Equip);
        var hud=SceneHud.Read(shape.Plan.Scene);
        var scene=SceneHud.Write(shape.Plan.Scene,hud with{Buttons=hud.Buttons.Select(button=>buttonMap.TryGetValue(button.Id,out var change)?
            button with{Text=button.Text.Replace(" · "+change.Old+"%"," · "+change.New+"%",StringComparison.Ordinal)}:button).ToArray()});
        var document=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var post=Recognize(scene,document,items)??throw Unavailable();
        Require(post.Settings.AllOptions.SequenceEqual(settings.AllOptions)&&post.Entry==shape.Entry);
        SceneHud.ValidateBindings(scene,document);draft.ApplyGearDocument(shape.Source,document);
        return new(scene,draft,shape.Source,document,shape.Entry);
    }

    internal static void RequireActions(GraphDocument doc,GearEditResult result,IReadOnlyList<ForgeItemDefinition> items)
    {
        var actual=Recognize(result.Scene,doc,items)??throw Unavailable();
        var expected=Recognize(result.Scene,result.Expected,items)??throw Unavailable();
        var nodes=doc.Nodes.ToDictionary(n=>n.Id);
        Require(actual.Entry==expected.Entry&&actual.Settings.AllOptions.SequenceEqual(expected.Settings.AllOptions)&&
            actual.Settings.SlotKey==expected.Settings.SlotKey&&actual.Settings.AccessoryKey==expected.Settings.AccessoryKey&&
            actual.Settings.ToggleKey==expected.Settings.ToggleKey&&actual.Plan.Elements.SequenceEqual(expected.Plan.Elements)&&
            actual.Nodes.Values.ToHashSet().SetEquals(expected.Nodes.Values)&&
            doc.Nodes.Length==result.Expected.Nodes.Length&&result.Expected.Nodes.All(n=>nodes.TryGetValue(n.Id,out var current)&&
                current.NodeTypeId==n.NodeTypeId&&current.NodeVersion==n.NodeVersion&&current.Properties.Count==n.Properties.Count&&
                n.Properties.All(p=>current.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText()))&&
            doc.Connections.ToHashSet().SetEquals(result.Expected.Connections));
    }
}

internal sealed partial class SceneGraphDraft
{
    internal void ApplyGearDocument(GraphDocument source,GraphDocument document)
    {
        if(!ReferenceEquals(source,Document))throw GearEdit.Unavailable();
        _=CreateIsolatedDraft(document).Compile();Change(document);
    }
}
