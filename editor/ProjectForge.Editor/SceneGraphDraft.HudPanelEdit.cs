using System.Text.Json;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact generated panel, with its private default visibility variable and authored node identities.</summary>
internal sealed record HudPanelEdit(GraphDocument Source,Guid Entry,Guid Function,HudPanelSettings Initial,Guid State,HashSet<Guid> Nodes);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _hudPanelEditSource;
    private ForgeSceneManifest? _hudPanelEditScene;
    private HudPanelEdit[] _hudPanelEdits=[];

    /// <summary>Recognize only complete generated panels, leaving unrelated graph and HUD bindings alone.</summary>
    internal HudPanelEdit[] HudPanelEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_hudPanelEditSource,Document)&&ReferenceEquals(_hudPanelEditScene,scene))return _hudPanelEdits;
        _hudPanelEditSource=Document;_hudPanelEditScene=scene;
        _hudPanelEdits=!SupportedFunctions(Document.Functions)?[]:LocalFunctions().Select(f=>RecognizeHudPanel(scene,f)).OfType<HudPanelEdit>().ToArray();
        return _hudPanelEdits;
    }

    private HudPanelEdit? RecognizeHudPanel(ForgeSceneManifest scene,GraphFunction function)
    {
        var document=Document;
        try
        {
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            var nodes=document.Nodes.ToDictionary(n=>n.Id);
            var edges=new HashSet<GraphConnection>();
            var owned=new HashSet<Guid>();
            GraphNode Kind(GraphNode n,string type)=>n.NodeTypeId==type?n:throw new InvalidDataException();
            void Own(GraphNode n)=>Require(owned.Add(n.Id));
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
            GraphConnection[] Incoming(GraphNode n)=>document.Connections.Where(e=>e.ToNodeId==n.Id).Take(3).ToArray();
            GraphNode Parent(GraphNode n,string port="out")
            {
                var links=Incoming(n);
                if(links is not [var link]||link.FromPortId!=port||link.ToPortId!="in"||!nodes.TryGetValue(link.FromNodeId,out var parent))
                    throw new InvalidDataException();
                edges.Add(link);return parent;
            }
            void Registered(GraphNode n)
            {
                var events=document.Events.Where(e=>e.EntryNodeId==n.Id).Take(2).ToArray();
                Require(events is [var registered]&&registered.EventTypeId==n.NodeTypeId);
            }

            Require(function.Inputs.Length==0&&function.Outputs.Length==0);
            var entry=Kind(nodes[function.EntryNodeId],GraphNodeTypes.FunctionEntry);Own(entry);Exact(entry);
            var branch=Kind(Out(entry),GraphNodeTypes.BranchIntEq);Own(branch);Exact(branch,"variable_id","value");
            Guid state=Id(branch,"variable_id");Require(Num(branch,"value")==1);
            var variable=document.Variables.Single(v=>v.Id==state);
            Require(variable.DataType=="Int32"&&variable.Exposed!=true&&variable.DefaultValue is JsonElement def&&
                def.ValueKind==JsonValueKind.Number&&def.TryGetInt32(out int v)&&v is 0 or 1);
            bool initial=variable.DefaultValue!.Value.GetInt32()==1;
            Guid? returnId=null;
            Guid[] Chain(bool visible)
            {
                var node=Out(branch,visible?"true":"false");List<Guid> targets=[];
                while(node.NodeTypeId==GraphNodeTypes.SetHudVisible)
                {
                    Require(targets.Count<HudPanelSettings.MaximumElements);Own(node);Exact(node,"element_id","visible");
                    Require(node.Properties["visible"].ValueKind==(visible?JsonValueKind.True:JsonValueKind.False));
                    targets.Add(Id(node,"element_id"));node=Out(node);
                }
                Kind(node,GraphNodeTypes.ReturnFunction);Exact(node);
                Require(targets.Count>=2&&targets.Distinct().Count()==targets.Count);
                if(returnId is null){Own(node);returnId=node.Id;}else Require(returnId==node.Id);
                return targets.ToArray();
            }
            var elements=Chain(true);Require(Chain(false).SequenceEqual(elements)&&elements.All(_hudElements.Contains));

            var calls=document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==function.Id).ToArray();
            Require(calls.Length is >=2 and <=4);
            GraphNode? startup=null;string? toggleKey=null;Guid? openButton=null,closeButton=null;
            var inputEvents=new HashSet<Guid>();
            void StateNode(GraphNode n,int value)
            {
                Kind(n,GraphNodeTypes.SetInt);Own(n);Exact(n,"variable_id","value");Require(Id(n,"variable_id")==state&&Num(n,"value")==value);
            }
            void Finish(GraphNode call)
            {
                var end=Kind(Out(call),GraphNodeTypes.End);Own(end);Exact(end);
            }
            void Input(GraphNode n,string type){Kind(n,type);Own(n);Registered(n);Require(inputEvents.Add(n.Id));}
            foreach(var call in calls)
            {
                Own(call);Exact(call,"function_id");Require(Id(call,"function_id")==function.Id);
                var incoming=Incoming(call);
                Require(incoming.All(e=>e.FromPortId=="out"&&e.ToPortId=="in"));
                if(incoming.Length==2)
                {
                    Require(toggleKey is null);
                    var sets=incoming.Select(e=>nodes[e.FromNodeId]).ToArray();
                    var hide=sets.Single(n=>Num(n,"value")==0);var show=sets.Single(n=>Num(n,"value")==1);
                    StateNode(hide,0);StateNode(show,1);
                    Require(Out(hide).Id==call.Id&&Out(show).Id==call.Id);
                    var decide=Kind(Parent(hide,"true"),GraphNodeTypes.BranchIntEq);Own(decide);Exact(decide,"variable_id","value");
                    Require(Id(decide,"variable_id")==state&&Num(decide,"value")==1&&Parent(show,"false").Id==decide.Id);
                    var source=Parent(decide);Input(source,GraphNodeTypes.KeyDown);Exact(source,"key");toggleKey=Literal(source,"key");
                    Finish(call);
                }
                else if(incoming.Length==1&&nodes[incoming[0].FromNodeId] is {NodeTypeId:GraphNodeTypes.SetInt} set&&ReadId(set,"variable_id")==state)
                {
                    int value=Num(set,"value");Require(value is 0 or 1);StateNode(set,value);Require(Out(set).Id==call.Id);
                    var source=Parent(set);Input(source,GraphNodeTypes.UiClick);Exact(source,"button_id");
                    Guid button=Id(source,"button_id");
                    if(value==1){Require(openButton is null);openButton=button;}
                    else{Require(closeButton is null);closeButton=button;}
                    Finish(call);
                }
                else{Require(startup is null&&incoming.Length==1);startup=call;}
            }
            if(startup is null)throw new InvalidDataException();

            // Allow subsequent linear Start additions before this call, but no shared or conditional route.
            var seen=new HashSet<Guid>{startup.Id};GraphNode current=startup;
            while(true)
            {
                var links=Incoming(current);
                if(links is not [var link]||link.FromPortId!="out"||link.ToPortId!="in")throw new InvalidDataException();
                var predecessor=nodes[link.FromNodeId];var ports=predecessor.Ports??throw new InvalidDataException();
                Require(seen.Add(predecessor.Id)&&!owned.Contains(predecessor.Id)&&
                    document.Connections.Count(e=>e.FromNodeId==predecessor.Id)==1&&ports.Count(p=>p.Direction=="output")==1&&
                    ports.Any(p=>p.Direction=="output"&&p.Id=="out"));
                if(current.Id==startup.Id)edges.Add(link);
                if(predecessor.NodeTypeId==GraphNodeTypes.Start)
                {Exact(predecessor);Registered(predecessor);Require(!document.Connections.Any(e=>e.ToNodeId==predecessor.Id));break;}
                Require(!IsEvent(predecessor.NodeTypeId)&&predecessor.NodeTypeId!=GraphNodeTypes.FunctionEntry&&
                    predecessor.NodeTypeId!=GraphNodeTypes.ReturnFunction&&ports.Count(p=>p.Direction=="input")==1&&
                    ports.Any(p=>p.Direction=="input"&&p.Id=="in"));
                current=predecessor;
            }
            var continuation=Out(startup);
            Require(!owned.Contains(continuation.Id)&&!seen.Contains(continuation.Id)&&
                !document.Connections.Any(e=>(owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId))&&!edges.Contains(e))&&
                document.Events.Where(e=>owned.Contains(e.EntryNodeId)).Select(e=>e.EntryNodeId).ToHashSet().SetEquals(inputEvents)&&
                document.Events.Count(e=>owned.Contains(e.EntryNodeId))==inputEvents.Count&&
                TryReadObjectRuleOwners(document,out var owners)&&!owners.Keys.Any(owned.Contains)&&
                !document.Nodes.Any(n=>!owned.Contains(n.Id)&&UsesVariable(n,state))&&
                !SceneHud.Elements(scene).Any(item=>item.Binding is {Source:HudValueSource.GraphInt,VariableId:var bound}&&bound==state));

            // Own visibility writers are removed only for eligibility review; external writers remain blockers.
            var remaining=document with{Nodes=document.Nodes.Where(n=>!owned.Contains(n.Id)).ToArray()};
            var settings=new HudPanelSettings(elements,toggleKey,openButton,closeButton,initial);
            return settings.SourcesAvailable(scene,remaining)?new(document,entry.Id,function.Id,settings,state,owned):null;
        }
        catch(Exception error)when(error is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {return null;}
    }

    /// <summary>Only the default of the verified private state variable changes. Existing events and HUD are untouched.</summary>
    internal bool EditHudPanel(ForgeSceneManifest scene,HudPanelEdit shape,bool initiallyVisible)
    {
        if(!ReferenceEquals(shape.Source,Document)||!SupportedFunctions(Document.Functions)||
            LocalFunctions().SingleOrDefault(f=>f.Id==shape.Function&&f.EntryNodeId==shape.Entry) is not {} function||
            RecognizeHudPanel(scene,function) is not {} current||current.State!=shape.State)
            throw new InvalidOperationException(EditorLocalization.Get("HudPanelEditUnavailable"));
        if(current.Initial.InitiallyVisible==initiallyVisible)return false;
        var candidate=Document with{Variables=Document.Variables.Select(v=>v.Id==current.State?v with
            {DefaultValue=JsonSerializer.SerializeToElement(initiallyVisible?1:0)}:v).ToArray()};
        _=CreateIsolatedDraft(candidate).Compile();Change(candidate);return true;
    }
}
