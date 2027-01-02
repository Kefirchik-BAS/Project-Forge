using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Recognized progression; its graph topology and shared identities remain fixed.</summary>
internal sealed record ProgressionEditShape(GraphDocument Source,ProgressionPlan Plan,GraphDocument Template,
    IReadOnlyDictionary<Guid,Guid> Nodes,Guid Entry)
{
    internal ProgressionSettings Settings=>Plan.Settings;
    internal bool Accepts(ProgressionSettings settings)=>settings.IsValid&&
        settings.ExperienceKey==Settings.ExperienceKey&&settings.LevelKey==Settings.LevelKey&&settings.PointsKey==Settings.PointsKey&&
        settings.ToggleKey==Settings.ToggleKey&&settings.Attributes.Length==Settings.Attributes.Length&&
        settings.Attributes.Zip(Settings.Attributes).All(pair=>pair.First.Name==pair.Second.Name&&pair.First.Key==pair.Second.Key&&
            (pair.First.MinimumLevel>0)==(pair.Second.MinimumLevel>0)&&pair.First.RequiredRankKey==pair.Second.RequiredRankKey);
    internal bool Matches(ProgressionSettings settings)=>Accepts(settings)&&settings.XpPerLevel==Settings.XpPerLevel&&
        settings.MaxLevel==Settings.MaxLevel&&settings.PointsPerLevel==Settings.PointsPerLevel&&settings.Attributes.SequenceEqual(Settings.Attributes);
}
internal sealed record ProgressionEditResult(ForgeSceneManifest Scene,SceneGraphDraft Draft,GraphDocument Baseline,GraphDocument Expected,Guid Entry);

internal static class ProgressionEdit
{
    internal static InvalidOperationException Unavailable()=>new(ProjectItems.L(
        "Развитие изменено вручную либо связано с другой логикой. Мастер не переписывает неизвестную структуру.",
        "Progression has manual changes or external logic. The editor does not replace unknown structure."));
    private static void Require(bool valid){if(!valid)throw Unavailable();}
    private static int Num(GraphNode node,string field="value")=>node.Properties.TryGetValue(field,out var v)&&v.ValueKind==JsonValueKind.Number&&v.TryGetInt32(out int n)?n:throw Unavailable();
    private static Guid Id(GraphNode node,string field)=>SceneGraphDraft.ReadId(node,field)??throw Unavailable();
    private static string Key(GraphNode node)=>SceneGraphDraft.ReadValue(node,"key");
    private static GraphNode One(IEnumerable<GraphNode> nodes)=>nodes.Take(2).ToArray() is [var n]?n:throw Unavailable();
    private static GraphNode Out(GraphDocument doc,GraphNode node,string port="out")
    {
        var links=doc.Connections.Where(e=>e.FromNodeId==node.Id&&e.FromPortId==port).Take(2).ToArray();
        Require(links.Length==1&&links[0].ToPortId=="in");
        return doc.Nodes.Single(n=>n.Id==links[0].ToNodeId);
    }
    private static GraphFunction[] Functions(GraphDocument doc)=>doc.Functions.Select(item=>
        GraphFunction.TryRead(item,out var f)&&f is not null?f:throw Unavailable()).ToArray();

    private static ProgressionAuthoring.Prepared Template(ProgressionPlan plan)
    {
        var hud=SceneHud.Read(plan.Scene);var ids=plan.Elements.ToHashSet();
        var scene=SceneHud.Write(plan.Scene,hud with{
            Texts=hud.Texts.Where(e=>ids.Contains(e.Id)).ToArray(),Images=hud.Images.Where(e=>ids.Contains(e.Id)).ToArray(),
            Buttons=hud.Buttons.Where(e=>ids.Contains(e.Id)).ToArray(),Meters=hud.Meters.Where(e=>ids.Contains(e.Id)).ToArray()});
        return ProgressionAuthoring.Prepare(plan with{Scene=scene},[scene],null);
    }

    internal static ProgressionEditShape? Recognize(ForgeSceneManifest scene,GraphDocument? source)
    {
        if(source is null||!SceneHud.Elements(scene).Any(e=>e.Screen==ProgressionAuthoring.Screen))return null;
        try
        {
            var draft=GearEdit.Draft(scene,[scene],source);
            var hud=SceneHud.Read(scene);var members=SceneHud.Elements(scene).Where(e=>e.Screen==ProgressionAuthoring.Screen).Select(e=>e.Id).ToHashSet();
            var panel=draft.HudPanelEdits(scene).SingleOrDefault(p=>p.Initial.Elements.ToHashSet().SetEquals(members))??throw Unavailable();
            Require(!panel.Initial.InitiallyVisible&&panel.Initial.OpenButton is null&&panel.Initial.CloseButton.HasValue&&panel.Initial.ToggleKey is not null);
            var elements=panel.Initial.Elements;
            Require(elements.Length>=7&&(elements.Length-5)%2==0);
            int count=(elements.Length-5)/2;
            Require(count is >=1 and <=ProgressionSettings.MaximumAttributes);
            var status=elements[0];var xp=elements[1];var level=elements[2];var points=elements[3];
            var ranks=elements.Skip(4).Take(count).ToArray();var upgrades=elements.Skip(4+count).Take(count).ToArray();var close=elements[^1];
            Require(close==panel.Initial.CloseButton&&hud.Texts.Single(t=>t.Id==status).Binding is null);
            string Bound(Guid id)
            {
                var t=hud.Texts.Single(t=>t.Id==id);Require(t.Binding is {Source:HudValueSource.SessionInt,SessionKey:not null});
                return t.Binding!.SessionKey!;
            }
            string expKey=Bound(xp),levelKey=Bound(level),pointsKey=Bound(points);
            Require((hud.Texts.Single(t=>t.Id==xp).Text is "Опыт: " or "XP: ")&&
                (hud.Texts.Single(t=>t.Id==level).Text is "Уровень: " or "Level: ")&&
                (hud.Texts.Single(t=>t.Id==points).Text is "Очки навыков: " or "Skill points: "));
            GraphNode Click(Guid id)=>One(source.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&SceneGraphDraft.ReadId(n,"button_id")==id));
            var first=Out(source,Click(upgrades[0]));Require(first.NodeTypeId==GraphNodeTypes.CallFunction);
            Guid fn=Id(first,"function_id");var function=Functions(source).Single(f=>f.Id==fn);
            var entry=source.Nodes.Single(n=>n.Id==function.EntryNodeId);
            var load=Out(source,entry);var nonnegative=Out(source,load);var divide=Out(source,nonnegative,"true");var cap=Out(source,divide);
            var add=Out(source,cap,"true");var storeLevel=Out(source,add);var copy=Out(source,storeLevel);var subtract=Out(source,copy);var earned=Out(source,subtract);
            int threshold=Num(divide),maxLevel=checked(Num(cap)+1),perLevel=Num(earned);
            var attributes=new List<ProgressionAttribute>();
            for(int i=0;i<count;i++)
            {
                string key=Bound(ranks[i]);var label=hud.Texts.Single(t=>t.Id==ranks[i]).Text;
                Require(label.EndsWith(": ",StringComparison.Ordinal));
                var call=Out(source,Click(upgrades[i]));Require(call.NodeTypeId==GraphNodeTypes.CallFunction&&Id(call,"function_id")==fn);
                var next=Out(source,call);int min=0,required=0;string? requiredKey=null;
                if(Key(next)==levelKey){min=Num(next);Require(min>0);next=Out(source,next,"true");}
                if(attributes.Any(a=>a.Key==Key(next))){requiredKey=Key(next);required=Num(next);next=Out(source,next,"true");}
                Require(Key(next)==pointsKey);int cost=Num(next);
                var limit=Out(source,next,"true");Require(Key(limit)==key);
                int max=Num(limit);
                var attribute=new ProgressionAttribute(label[..^2],key,cost,max,min,requiredKey,required);
                string ru=(attribute.HasPrerequisite?"Улучшить* · ":"Улучшить · ")+cost,en=(attribute.HasPrerequisite?"Upgrade* · ":"Upgrade · ")+cost;
                Require(hud.Buttons.Single(b=>b.Id==upgrades[i]).Text==ru||hud.Buttons.Single(b=>b.Id==upgrades[i]).Text==en);
                attributes.Add(attribute);
            }
            var settings=new ProgressionSettings(expKey,levelKey,pointsKey,threshold,maxLevel,perLevel,panel.Initial.ToggleKey!,attributes.ToArray());
            Require(settings.IsValid);
            var plan=new ProgressionPlan(scene,settings,status,xp,level,points,ranks,upgrades,close);
            Require(plan.Elements.SequenceEqual(elements));

            var reference=Template(plan);var template=reference.Draft.Document;
            var referencePanel=reference.Draft.HudPanelEdits(scene).SingleOrDefault(p=>p.Initial.Elements.SequenceEqual(elements))??throw Unavailable();
            var baseline=reference.Baseline.Nodes.Select(n=>n.Id).ToHashSet();
            var expected=template.Nodes.Where(n=>!baseline.Contains(n.Id)&&!referencePanel.Nodes.Contains(n.Id)).Select(n=>n.Id).ToHashSet();
            var compare=new Matcher(template,source,expected,settings);
            var owners=SceneGraphDraft.ObjectRuleOwners(source);
            foreach(var e in template.Events.Where(e=>expected.Contains(e.EntryNodeId)&&e.EventTypeId==GraphNodeTypes.UiClick))
            {
                var root=template.Nodes.Single(n=>n.Id==e.EntryNodeId);
                compare.Match(root,Click(Id(root,"button_id")));
            }
            Require(compare.Functions.Count==1&&compare.Functions.Values.Single()==fn&&compare.Variables.Count==3);
            var expectedStart=Out(template,One(template.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start)));
            var startChain=StartChain(source);
            var start=One(startChain.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(n,"function_id")==fn));
            compare.Match(expectedStart,start,skipOutgoing:true);
            foreach(var e in template.Events.Where(e=>expected.Contains(e.EntryNodeId)&&e.EventTypeId==GraphNodeTypes.SessionIntChanged))
            {
                var root=template.Nodes.Single(n=>n.Id==e.EntryNodeId);
                var watch=One(source.Nodes.Where(n=>n.NodeTypeId==root.NodeTypeId&&Key(n)==Key(root)&&
                    source.Connections.Any(edge=>edge.FromNodeId==n.Id&&edge.FromPortId=="out"&&source.Nodes.Any(call=>
                    call.Id==edge.ToNodeId&&call.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(call,"function_id")==fn))));
                compare.Match(root,watch);
            }
            Require(compare.Nodes.Keys.ToHashSet().SetEquals(expected));
            var ownedIds=compare.Nodes.Values.ToHashSet();
            Require(!ownedIds.Any(owners.ContainsKey));
            foreach(var edge in source.Connections.Where(e=>e.FromNodeId==start.Id||e.ToNodeId==start.Id))compare.Edges.Add(edge.Id);
            Require(source.Connections.Where(e=>ownedIds.Contains(e.FromNodeId)||ownedIds.Contains(e.ToNodeId)).All(e=>compare.Edges.Contains(e.Id)));
            var actualEvents=source.Events.Where(e=>ownedIds.Contains(e.EntryNodeId)).ToArray();
            var expectedEvents=template.Events.Where(e=>expected.Contains(e.EntryNodeId)).ToArray();
            Require(actualEvents.Length==expectedEvents.Length&&expectedEvents.All(e=>actualEvents.Count(a=>
                a.EntryNodeId==compare.Nodes[e.EntryNodeId]&&a.EventTypeId==e.EventTypeId&&a.PayloadParameters.Length==0)==1));
            var privateIds=compare.Variables.Values.Append(fn).Concat(members).ToHashSet();
            bool Ref(JsonElement value)=>value.ValueKind switch
            {
                JsonValueKind.String=>Guid.TryParse(value.GetString(),out Guid id)&&privateIds.Contains(id),
                JsonValueKind.Array=>value.EnumerateArray().Any(Ref),
                JsonValueKind.Object=>value.EnumerateObject().Any(p=>Ref(p.Value)),_=>false
            };
            Require(source.Nodes.Where(n=>!ownedIds.Contains(n.Id)&&!panel.Nodes.Contains(n.Id)).All(n=>
                !((n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&settings.Outputs.Contains(Key(n)))&&
                !n.Properties.Any(p=>Ref(p.Value)))&&
                !source.ExposedParameters.Any(Ref));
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
    private sealed class Matcher(GraphDocument expected,GraphDocument actual,HashSet<Guid> expectedIds,ProgressionSettings settings)
    {
        internal Dictionary<Guid,Guid> Nodes{get;}=new();
        internal Dictionary<Guid,Guid> Functions{get;}=new();
        internal HashSet<Guid> Edges{get;}=[];
        internal Dictionary<Guid,Guid> Variables{get;}=new();
        private readonly Dictionary<Guid,Guid> _reverse=new();
        private readonly Dictionary<Guid,Guid> _reverseFunctions=new();
        internal void Match(GraphNode e,GraphNode a,bool skipOutgoing=false)
        {
            Require(expectedIds.Contains(e.Id));
            if(Nodes.TryGetValue(e.Id,out Guid old)){Require(old==a.Id);return;}
            Require(!_reverse.ContainsKey(a.Id)&&e.NodeTypeId==a.NodeTypeId&&e.NodeVersion==a.NodeVersion&&JsonSerializer.Serialize(e.Ports)==JsonSerializer.Serialize(a.Ports)&&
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
                    var ef=ProgressionEdit.Functions(expected).Single(f=>f.Id==wanted);var af=ProgressionEdit.Functions(actual).Single(f=>f.Id==found);
                    Require(ef.Inputs.Length==0&&ef.Outputs.Length==0&&af.Inputs.Length==0&&af.Outputs.Length==0);
                    Match(expected.Nodes.Single(n=>n.Id==ef.EntryNodeId),actual.Nodes.Single(n=>n.Id==af.EntryNodeId));
                }
                else if(key is "variable_id" or "operand_variable_id")
                {
                    Guid wanted=value.GetGuid(),found=current.GetGuid();
                    if(Variables.TryGetValue(wanted,out Guid existing)){Require(existing==found);continue;}
                    Require(!Variables.ContainsValue(found));
                    var ev=expected.Variables.Single(v=>v.Id==wanted);var av=actual.Variables.Single(v=>v.Id==found);
                    Require(ev.DataType==av.DataType&&av.Exposed!=true&&ev.DefaultValue?.GetRawText()==av.DefaultValue?.GetRawText());
                    Variables.Add(wanted,found);
                }
                else if(key=="text"&&e.NodeTypeId is GraphNodeTypes.Message or GraphNodeTypes.SetHudText)
                    Require(value.ValueKind==JsonValueKind.String&&current.ValueKind==JsonValueKind.String&&Equivalent(value.GetString()!,current.GetString()!));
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
        private bool Equivalent(string expectedText,string actualText)
        {
            if(expectedText==actualText)return true;
            IEnumerable<(string Ru,string En)> captions=[
                ("Развитие · * — условия","Progression · * = requirements"),
                ("Развитие персонажа","Character progression"),
                ("Некорректный опыт или ранг. Улучшения отключены.","Invalid XP or rank. Upgrades disabled."),
                ("Недостаточно очков или достигнут предел.","Not enough points or rank cap reached.")];
            captions=captions.Concat(settings.Attributes.Where(a=>a.MinimumLevel>0).Select(a=>
                ("Требуется уровень ≥ "+a.MinimumLevel,"Requires level ≥ "+a.MinimumLevel)))
                .Concat(settings.Attributes.Where(a=>a.RequiredRankKey is not null).Select(a=>{
                    string name=settings.Attributes.Single(p=>p.Key==a.RequiredRankKey).Name;
                    return ("Требуется ранг «"+name+"» ≥ "+a.RequiredRank,"Requires rank “"+name+"” ≥ "+a.RequiredRank);
                }));
            return captions.Any(c=>expectedText==c.Ru&&actualText==c.En||expectedText==c.En&&actualText==c.Ru);
        }
    }

    internal static bool SourcesAvailable(ProgressionEditShape shape,ProjectSharedKeyReport report)
    {
        if(report.Incomplete)return false;
        var xp=report.Rows.SingleOrDefault(r=>r.Key==shape.Settings.ExperienceKey);
        if(xp?.ItemName is not null||xp?.InitialValue is <0)return false;
        foreach(string key in shape.Settings.Outputs)
        {
            int writes=shape.Source.Nodes.Count(n=>(n.NodeTypeId is GraphNodeTypes.CommandSessionInt or GraphNodeTypes.StoreSessionInt)&&Key(n)==key);
            var row=report.Rows.SingleOrDefault(r=>r.Key==key);
            if(row is null||row.ItemName is not null||row.InitialValue is not (null or 0)||
                row.References.Sum(r=>r.Usage.BehaviourWrites)!=0||row.References.Sum(r=>r.Usage.GraphWrites)!=writes||
                row.References.Any(r=>r.SceneId!=shape.Plan.Scene.SceneId&&r.Usage.GraphWrites!=0))return false;
        }
        return true;
    }

    internal static ProgressionEditResult Apply(ProgressionEditShape shape,ProgressionSettings settings,ForgeSceneManifest[] catalog)
    {
        Require(shape.Accepts(settings));
        var verified=Recognize(shape.Plan.Scene,shape.Source)??throw Unavailable();
        Require(verified.Accepts(settings)&&verified.Entry==shape.Entry);
        shape=verified;
        var draft=GearEdit.Draft(shape.Plan.Scene,catalog,shape.Source);
        draft.SetDestructionTargets(ProjectService.GraphDestructionTargets(shape.Plan.Scene));
        if(shape.Matches(settings))return new(shape.Plan.Scene,draft,shape.Source,shape.Source,shape.Entry);
        var fresh=Template(shape.Plan with{Settings=settings}).Draft.Document;
        Require(shape.Template.Nodes.Length==fresh.Nodes.Length);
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
            if(old.Properties.TryGetValue("value",out var prior)&&next.Properties.TryGetValue("value",out var replacement)&&prior.GetRawText()!=replacement.GetRawText())
                properties["value"]=replacement;
            if(old.NodeTypeId==GraphNodeTypes.Message&&old.Properties["text"].GetRawText()!=next.Properties["text"].GetRawText())
            {
                string previous=actual.Properties["text"].GetString()!,updated=next.Properties["text"].GetString()!;
                int split=previous.LastIndexOf(" ≥ ",StringComparison.Ordinal),newSplit=updated.LastIndexOf(" ≥ ",StringComparison.Ordinal);
                Require(split>=0&&newSplit>=0);
                properties["text"]=JsonSerializer.SerializeToElement(previous[..(split+3)]+updated[(newSplit+3)..]);
            }
            replacements[id]=actual with{Properties=properties};
        }
        var buttons=shape.Plan.Upgrade.Select((id,i)=>(id,Old:shape.Settings.Attributes[i].Cost,New:settings.Attributes[i].Cost)).ToDictionary(x=>x.id);
        var hud=SceneHud.Read(shape.Plan.Scene);
        var scene=SceneHud.Write(shape.Plan.Scene,hud with{Buttons=hud.Buttons.Select(b=>buttons.TryGetValue(b.Id,out var change)?
            b with{Text=b.Text.Replace(" · "+change.Old," · "+change.New,StringComparison.Ordinal)}:b).ToArray()});
        var doc=shape.Source with{Nodes=shape.Source.Nodes.Select(n=>replacements.GetValueOrDefault(n.Id,n)).ToArray()};
        var post=Recognize(scene,doc)??throw Unavailable();
        Require(post.Matches(settings)&&post.Entry==shape.Entry);
        SceneHud.ValidateBindings(scene,doc);draft.ApplyGearDocument(shape.Source,doc);
        return new(scene,draft,shape.Source,doc,shape.Entry);
    }

    internal static void RequireActions(GraphDocument doc,ProgressionEditResult result)
    {
        var expected=Recognize(result.Scene,result.Expected)??throw Unavailable();
        var actual=Recognize(result.Scene,doc)??throw Unavailable();
        var nodes=doc.Nodes.ToDictionary(n=>n.Id);
        Require(actual.Entry==expected.Entry&&actual.Matches(expected.Settings)&&actual.Plan.Elements.SequenceEqual(expected.Plan.Elements)&&
            actual.Nodes.Values.ToHashSet().SetEquals(expected.Nodes.Values)&&doc.Nodes.Length==result.Expected.Nodes.Length&&
            result.Expected.Nodes.All(n=>nodes.TryGetValue(n.Id,out var current)&&current.NodeTypeId==n.NodeTypeId&&current.NodeVersion==n.NodeVersion&&
                n.Properties.Count==current.Properties.Count&&n.Properties.All(p=>current.Properties.TryGetValue(p.Key,out var value)&&value.GetRawText()==p.Value.GetRawText()))&&
            doc.Connections.ToHashSet().SetEquals(result.Expected.Connections));
    }
}
