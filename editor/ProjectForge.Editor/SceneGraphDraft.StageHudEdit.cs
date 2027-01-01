using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact generated state-caption function and the node identities of its editable literals.</summary>
internal sealed record StageHudEdit(GraphDocument Source,Guid Entry,Guid Function,StageHudSettings Initial,
    Guid[] CaptionNodes,Guid UnknownNode,HashSet<Guid> Nodes)
{
    internal bool Accepts(StageHudSettings values)=>values.IsValid&&values.Key==Initial.Key&&
        values.Target==Initial.Target&&values.Captions.Length==Initial.Captions.Length;
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _stageHudEditSource;
    private ForgeSceneManifest? _stageHudEditScene;
    private StageHudEdit[] _stageHudEdits=[];

    /// <summary>Recognize only complete read-only stage-caption functions with their exact startup and watch calls.</summary>
    internal StageHudEdit[] StageHudEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_stageHudEditSource,Document)&&ReferenceEquals(_stageHudEditScene,scene))return _stageHudEdits;
        _stageHudEditSource=Document;_stageHudEditScene=scene;
        _stageHudEdits=!SupportedFunctions(Document.Functions)?[]:LocalFunctions().Select(f=>RecognizeStageHud(scene,f))
            .OfType<StageHudEdit>().ToArray();
        return _stageHudEdits;
    }

    private StageHudEdit? RecognizeStageHud(ForgeSceneManifest scene,GraphFunction function)
    {
        var document=Document;
        try
        {
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            var nodes=document.Nodes.ToDictionary(n=>n.Id);
            var bodyEdges=new HashSet<GraphConnection>();
            var callEdges=new HashSet<GraphConnection>();
            GraphNode Out(GraphNode from,string port,HashSet<GraphConnection> edges)
            {
                var found=document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))
                    throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Kind(GraphNode node,string type)=>node.NodeTypeId==type?node:throw new InvalidDataException();
            void Exact(GraphNode node,params string[] properties)=>Require(node.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(properties));
            string Literal(GraphNode node,string property)=>node.Properties.TryGetValue(property,out var value)&&value.ValueKind==JsonValueKind.String
                ?value.GetString()!:throw new InvalidDataException();
            int Number(GraphNode node,string property)=>node.Properties.TryGetValue(property,out var value)&&value.ValueKind==JsonValueKind.Number&&
                value.TryGetInt32(out int number)?number:throw new InvalidDataException();
            Guid Identity(GraphNode node,string property)=>ReadId(node,property)??throw new InvalidDataException();
            void Event(GraphNode node)
            {
                var events=document.Events.Where(e=>e.EntryNodeId==node.Id).Take(2).ToArray();
                Require(events is [var registered]&&registered.EventTypeId==node.NodeTypeId);
            }

            Require(function.Inputs.Length==0&&function.Outputs.Length==0);
            var entry=Kind(nodes[function.EntryNodeId],GraphNodeTypes.FunctionEntry);Exact(entry);
            var branch=Kind(Out(entry,"out",bodyEdges),GraphNodeTypes.BranchSessionInt);
            string key=Literal(branch,"key");Require(GraphNodeTypes.IsSessionWatchKey(key));
            Guid? targetId=null,returnId=null;
            List<GraphNode> captions=[];
            GraphNode Caption(GraphNode node)
            {
                Kind(node,GraphNodeTypes.SetHudText);Exact(node,"element_id","text");
                var target=Identity(node,"element_id");
                Require(targetId is null||targetId==target);targetId=target;
                Require(GraphNodeTypes.ValidHudText(Literal(node,"text")));
                var result=Kind(Out(node,"out",bodyEdges),GraphNodeTypes.ReturnFunction);Exact(result);
                Require(returnId is null||returnId==result.Id);returnId=result.Id;
                return node;
            }
            GraphNode? unknown=null;
            for(int i=0;i<7;i++)
            {
                Exact(branch,"key","operation","value");
                Require(Literal(branch,"key")==key&&Literal(branch,"operation")=="eq"&&Number(branch,"value")==i);
                captions.Add(Caption(Out(branch,"true",bodyEdges)));
                var alternative=Out(branch,"false",bodyEdges);
                if(alternative.NodeTypeId==GraphNodeTypes.SetHudText){unknown=Caption(alternative);break;}
                branch=Kind(alternative,GraphNodeTypes.BranchSessionInt);
            }
            Require(captions.Count is >=3 and <=7&&unknown is not null&&targetId.HasValue);
            Guid target=targetId!.Value;
            var body=bodyEdges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // Count exact independent roles: entry, return, one branch and caption per state, unknown caption.
            Require(body.Count==2*captions.Count+3&&
                !document.Connections.Any(e=>(body.Contains(e.FromNodeId)||body.Contains(e.ToNodeId))&&!bodyEdges.Contains(e))&&
                !document.Events.Any(e=>body.Contains(e.EntryNodeId))&&
                _hudTexts.Contains(target)&&StageHudSettings.AvailableTexts(scene,document with
                {Nodes=document.Nodes.Where(n=>!body.Contains(n.Id)).ToArray()}).Any(t=>t.Id==target));

            var calls=document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==function.Id).ToArray();
            Require(calls.Length==2);
            foreach(var call in calls){Exact(call,"function_id");Require(Identity(call,"function_id")==function.Id);}
            GraphNode? watch=null,watchCall=null,startCall=null;
            GraphConnection Incoming(GraphNode node)
            {
                var input=document.Connections.Where(e=>e.ToNodeId==node.Id).Take(2).ToArray();
                if(input is not [var edge]||edge.FromPortId!="out"||edge.ToPortId!="in")throw new InvalidDataException();
                return edge;
            }
            foreach(var call in calls)
            {
                var incoming=Incoming(call);var parent=nodes[incoming.FromNodeId];
                if(parent.NodeTypeId==GraphNodeTypes.SessionIntChanged)
                {
                    Require(watch is null);watch=parent;watchCall=call;
                    Exact(parent,"key","change_direction");
                    Require(Literal(parent,"key")==key&&Number(parent,"change_direction")==0);
                    Event(parent);Require(Out(parent,"out",callEdges).Id==call.Id);
                }
                else{Require(startCall is null);startCall=call;}
            }
            if(watch is null||watchCall is null||startCall is null)throw new InvalidDataException();
            var watchEnd=Kind(Out(watchCall,"out",callEdges),GraphNodeTypes.End);Exact(watchEnd);

            // Walk backwards through the unique linear startup prefix. Later Stage HUD inserts or
            // panel setup may precede the call; a second event, merged input or branch is not accepted.
            var startupSeen=new HashSet<Guid>{startCall.Id};var current=startCall;
            while(true)
            {
                var incoming=Incoming(current);
                var parent=nodes[incoming.FromNodeId];var ports=parent.Ports??throw new InvalidDataException();
                Require(startupSeen.Add(parent.Id)&&!body.Contains(parent.Id)&&parent.Id!=watch.Id&&parent.Id!=watchCall.Id&&parent.Id!=watchEnd.Id);
                Require(document.Connections.Count(e=>e.FromNodeId==parent.Id)==1&&
                    ports.Count(p=>p.Direction=="output")==1&&ports.Any(p=>p.Direction=="output"&&p.Id=="out"));
                if(current.Id==startCall.Id)callEdges.Add(incoming);
                if(parent.NodeTypeId==GraphNodeTypes.Start)
                {
                    Exact(parent);Event(parent);Require(!document.Connections.Any(e=>e.ToNodeId==parent.Id));break;
                }
                Require(!IsEvent(parent.NodeTypeId)&&parent.NodeTypeId!=GraphNodeTypes.FunctionEntry&&
                    parent.NodeTypeId!=GraphNodeTypes.ReturnFunction&&ports.Count(p=>p.Direction=="input")==1&&
                    ports.Any(p=>p.Direction=="input"&&p.Id=="in"));
                current=parent;
            }
            var continuation=Out(startCall,"out",callEdges);
            var owned=new HashSet<Guid>(body){startCall.Id,watch.Id,watchCall.Id,watchEnd.Id};
            Require(!owned.Contains(continuation.Id)&&!startupSeen.Contains(continuation.Id)&&
                !document.Connections.Any(e=>(owned.Contains(e.FromNodeId)||owned.Contains(e.ToNodeId))&&!bodyEdges.Contains(e)&&!callEdges.Contains(e))&&
                document.Events.Count(e=>owned.Contains(e.EntryNodeId))==1&&
                TryReadObjectRuleOwners(document,out var owners)&&!owners.Keys.Any(owned.Contains));
            var settings=new StageHudSettings(key,target,captions.Select(c=>Literal(c,"text")).ToArray(),Literal(unknown!,"text"));
            return settings.IsValid?new(document,entry.Id,function.Id,settings,captions.Select(c=>c.Id).ToArray(),unknown!.Id,owned):null;
        }
        catch(Exception error)when(error is InvalidDataException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException or OverflowException)
        {return null;}
    }

    /// <summary>Edit only verified caption strings; preserve the entire generated topology and one Undo.</summary>
    internal bool EditStageHud(ForgeSceneManifest scene,StageHudEdit edit,StageHudSettings options)
    {
        if(!ReferenceEquals(edit.Source,Document)||!SupportedFunctions(Document.Functions)||
            LocalFunctions().SingleOrDefault(f=>f.Id==edit.Function&&f.EntryNodeId==edit.Entry) is not {} function||
            RecognizeStageHud(scene,function) is not {} current||!current.Accepts(options))
            throw new InvalidOperationException(EditorLocalization.Get("StageHudEditUnavailable"));
        var patch=new Dictionary<Guid,string>();
        for(int i=0;i<current.CaptionNodes.Length;i++)
            if(current.Initial.Captions[i]!=options.Captions[i])patch.Add(current.CaptionNodes[i],options.Captions[i]);
        if(current.Initial.Unknown!=options.Unknown)patch.Add(current.UnknownNode,options.Unknown);
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var text)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){["text"]=JsonSerializer.SerializeToElement(text)}}:n).ToArray()};
        _=CreateIsolatedDraft(candidate).Compile();Change(candidate);return true;
    }
}
