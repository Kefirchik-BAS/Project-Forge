using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A detached, self-contained copy of a function and its transitive local dependencies.
/// Parameter-local arithmetic, branches, shared session operations and text messages are portable in this first project-library slice.</summary>
internal sealed record GraphFunctionPackage(Guid RootId,GraphFunction[] Functions,GraphNode[] Nodes,
    GraphConnection[] Connections,Dictionary<Guid,string> Notes)
{
    internal GraphFunction Root=>Functions.Single(f=>f.Id==RootId);

    internal sealed record Issue(Guid? NodeId,string? NodeTypeId,string Reason,string? Field=null,Guid? TargetId=null,string? Detail=null)
    {
        internal string Category=>Reason switch
        {
            "Portable"=>"portable","NodeUnsupported"=>"scene","ExternalVariable" or "FunctionMissing"=>"dependency",_=>"invalid"
        };
    }
    internal sealed record ReviewResult(GraphFunctionPackage? Package,Issue[] Issues,Issue[] Rows)
    {
        internal bool Allowed=>Package is not null&&Issues.Length==0;
    }

    /// <summary>Review the entire reachable function closure, including branches after incompatible nodes.
    /// No source mutations or asset reads. Capture remains the authoritative portability/compiler gate.</summary>
    internal static ReviewResult Review(GraphDocument source,Guid rootId)
    {
        var issues=new List<Issue>();
        var reached=new List<GraphNode>();
        var visitedNodes=new HashSet<Guid>();
        var byId=new Dictionary<Guid,GraphNode>();
        void Add(Guid? node,string reason,string? field=null,Guid? target=null,string? detail=null)
        {
            string? type=node is Guid id&&byId.TryGetValue(id,out var n)?n.NodeTypeId:null;
            var issue=new Issue(node,type,reason,field,target,detail);
            if(!issues.Contains(issue))issues.Add(issue);
        }
        try
        {
            if(source.Format!="forge-graph"||source.SchemaVersion!=1||source.Nodes is null||source.Nodes.Length>GraphCompiler.MaxGraphNodes||
                source.Connections is null||source.Connections.Length>GraphCompiler.MaxGraphConnections||source.Events is null||
                !SceneGraphDraft.SupportedFunctions(source.Functions))
                throw new InvalidDataException(EditorLocalization.Get("GraphUnsupported"));
            byId=source.Nodes.ToDictionary(n=>n.Id);
            var functions=source.Functions.Select(item=>GraphFunction.TryRead(item,out var f)?f!:throw new InvalidDataException())
                .ToDictionary(f=>f.Id);
            if(!functions.ContainsKey(rootId))Add(null,"FunctionMissing","function_id",rootId);
            var outgoing=source.Connections.ToLookup(e=>e.FromNodeId);
            var selectedFunctions=new HashSet<Guid>();
            var owner=new Dictionary<Guid,Guid>();
            var pendingFunctions=new Queue<Guid>();pendingFunctions.Enqueue(rootId);
            while(pendingFunctions.TryDequeue(out Guid functionId))
            {
                if(!selectedFunctions.Add(functionId)||!functions.TryGetValue(functionId,out var function))continue;
                var parameters=function.Inputs.Concat(function.Outputs).Select(p=>p.Id).ToHashSet();
                var pending=new Queue<Guid>();pending.Enqueue(function.EntryNodeId);
                var seen=new HashSet<Guid>();
                while(pending.TryDequeue(out Guid nodeId))
                {
                    if(!seen.Add(nodeId))continue;
                    if(!byId.TryGetValue(nodeId,out var node)){Add(nodeId,"MissingNode");continue;}
                    if(visitedNodes.Add(nodeId))reached.Add(node);
                    if(owner.TryGetValue(nodeId,out Guid previous)&&previous!=functionId)Add(nodeId,"SharedFlow",target:previous);
                    else owner[nodeId]=functionId;
                    if(!PortableNode(node.NodeTypeId))
                    {
                        bool identified=false;
                        foreach(string field in new[]{"entity_id","other_entity_id","element_id","button_id","scene_id","clip_id","marker_id"})
                            if(SceneGraphDraft.ReadId(node,field) is Guid target)
                            {Add(nodeId,"NodeUnsupported",field,target);identified=true;}
                        if(!identified)Add(nodeId,"NodeUnsupported");
                    }
                    // Only the owning function's parameters may be referenced in a detached function.
                    foreach(string field in new[]{"variable_id","operand_variable_id","secondary_operand_variable_id","tertiary_operand_variable_id"})
                        if(SceneGraphDraft.ReadId(node,field) is Guid value&&!parameters.Contains(value))
                            Add(nodeId,"ExternalVariable",field,value);
                    if(node.NodeTypeId==GraphNodeTypes.CallFunction)
                    {
                        Guid? target=SceneGraphDraft.ReadId(node,"function_id");
                        if(target is not Guid called||!functions.ContainsKey(called))Add(nodeId,"FunctionMissing","function_id",target);
                        else pendingFunctions.Enqueue(called);
                        foreach(string field in new[]{"inputs","outputs"})
                            if(node.Properties.TryGetValue(field,out var map)&&map.ValueKind==JsonValueKind.Object)
                                foreach(var binding in map.EnumerateObject())
                                    if(binding.Value.ValueKind==JsonValueKind.String&&binding.Value.TryGetGuid(out Guid value)&&!parameters.Contains(value))
                                        Add(nodeId,"ExternalVariable",field,value, binding.Name);
                    }
                    foreach(var edge in outgoing[nodeId])pending.Enqueue(edge.ToNodeId);
                }
            }
            foreach(var e in source.Events)
                if(owner.ContainsKey(e.EntryNodeId))Add(e.EntryNodeId,"SharedFlow",target:e.Id);
            foreach(var e in source.Connections)
                if(!owner.ContainsKey(e.FromNodeId)&&owner.ContainsKey(e.ToNodeId))Add(e.ToNodeId,"SharedFlow",target:e.FromNodeId);
            foreach(var f in functions.Values)
                if(!selectedFunctions.Contains(f.Id)&&owner.ContainsKey(f.EntryNodeId))Add(f.EntryNodeId,"SharedFlow",target:f.Id);
        }
        catch(Exception e) when(e is InvalidDataException or InvalidOperationException or ArgumentException or JsonException or NullReferenceException)
        {Add(null,"InvalidPackage",detail:e.Message);}

        GraphFunctionPackage? result=null;
        if(issues.Count==0)
        {
            try{result=Capture(source,rootId);}
            catch(GraphDiagnosticException e){Add(e.NodeId,"Compiler",detail:e.Message);}
            catch(Exception e) when(e is InvalidDataException or InvalidOperationException or ArgumentException or JsonException or NullReferenceException or KeyNotFoundException)
            {Add(null,"InvalidPackage",detail:e.Message);}
        }
        var rows=reached.SelectMany(n=>
        {
            Issue[] errors=issues.Where(i=>i.NodeId==n.Id).ToArray();
            return errors.Length==0?new[]{new Issue(n.Id,n.NodeTypeId,"Portable")}:errors;
        }).Concat(issues.Where(i=>i.NodeId is not Guid id||!visitedNodes.Contains(id))).ToArray();
        return new(result,issues.ToArray(),rows);
    }


    /// <summary>Capture and validate a dependency closure without running code or loading any referenced assets.</summary>
    internal static GraphFunctionPackage Capture(GraphDocument source,Guid rootId)
    {
        if(source.Format!="forge-graph"||source.SchemaVersion!=1||source.Nodes is null||source.Nodes.Length>GraphCompiler.MaxGraphNodes||
           source.Connections is null||source.Connections.Length>GraphCompiler.MaxGraphConnections||source.Events is null||!SceneGraphDraft.SupportedFunctions(source.Functions))
            throw new InvalidDataException(EditorLocalization.Get("GraphUnsupported"));
        var functions=source.Functions.Select(item=>GraphFunction.TryRead(item,out var f)?f!:throw new InvalidDataException()).ToDictionary(f=>f.Id);
        if(!functions.ContainsKey(rootId))throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
        var nodes=source.Nodes.ToDictionary(n=>n.Id);
        var outgoing=source.Connections.ToLookup(e=>e.FromNodeId);
        var selectedFunctions=new HashSet<Guid>();
        var owners=new Dictionary<Guid,Guid>();
        var queue=new Queue<Guid>();queue.Enqueue(rootId);
        while(queue.TryDequeue(out var functionId))
        {
            if(!selectedFunctions.Add(functionId))continue;
            if(!functions.TryGetValue(functionId,out var function))throw new InvalidDataException(EditorLocalization.Get("GraphFunctionMissing"));
            var pending=new Queue<Guid>();pending.Enqueue(function.EntryNodeId);
            while(pending.TryDequeue(out var id))
            {
                if(owners.TryGetValue(id,out var owner))
                {
                    if(owner!=functionId)throw new InvalidDataException(EditorLocalization.Get("GraphFunctionPortableScope"));
                    continue;
                }
                owners.Add(id,functionId);
                if(!nodes.TryGetValue(id,out var node)||!PortableNode(node.NodeTypeId))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionPortableScope"));
                if(node.NodeTypeId==GraphNodeTypes.CallFunction)
                {
                    if(SceneGraphDraft.ReadId(node,"function_id") is not Guid target)throw new InvalidDataException(EditorLocalization.Get("GraphFunctionMissing"));
                    queue.Enqueue(target);
                }
                foreach(var edge in outgoing[id])pending.Enqueue(edge.ToNodeId);
            }
        }
        // A body may not be shared with a caller event, an unrelated function or another body.
        if(source.Events.Any(e=>owners.ContainsKey(e.EntryNodeId))||
            source.Connections.Any(e=>!owners.ContainsKey(e.FromNodeId)&&owners.ContainsKey(e.ToNodeId))||
            functions.Values.Any(f=>!selectedFunctions.Contains(f.Id)&&owners.ContainsKey(f.EntryNodeId)))
            throw new InvalidDataException(EditorLocalization.Get("GraphFunctionPortableScope"));
        var package=new GraphFunctionPackage(rootId,functions.Values.Where(f=>selectedFunctions.Contains(f.Id)).ToArray(),
            source.Nodes.Where(n=>owners.ContainsKey(n.Id)).ToArray(),
            source.Connections.Where(e=>owners.ContainsKey(e.FromNodeId)&&owners.ContainsKey(e.ToNodeId)).ToArray(),
            (GraphNodeNotes.Read(source)??throw new InvalidDataException(EditorLocalization.Get("GraphNoteInvalid"))).Where(p=>owners.ContainsKey(p.Key)).ToDictionary());
        package.Validate();
        return package;
    }

    /// <summary>Reject scene entities, direct world operations, assets, and external variables at the portability boundary.</summary>
    private static bool PortableNode(string type)=>GraphNodeTypes.IsInteger(type)||
        type is GraphNodeTypes.RandomInt or GraphNodeTypes.FunctionEntry or GraphNodeTypes.ReturnFunction or GraphNodeTypes.CallFunction or
            GraphNodeTypes.Message or GraphNodeTypes.MessageInt or GraphNodeTypes.ClearMessage or
            GraphNodeTypes.BranchSessionInt or GraphNodeTypes.CommandSessionInt;

    /// <summary>Compile the closed package with an artificial entry/call/exit and no graph variables or scene dependencies.</summary>
    internal void Validate() => CompileIsolated(null);

    /// <summary>Execute only this validated portable package in a fresh, bounded graph with no scene or session data.</summary>
    internal GraphDispatchResult RunTest(IReadOnlyDictionary<Guid,int> inputs)
    {
        var instance=CompileIsolated(inputs).Instantiate();
        instance.CaptureFunctionCalls=true;
        return instance.Start();
    }

    private CompiledGraph CompileIsolated(IReadOnlyDictionary<Guid,int>? inputs)=>GraphCompiler.Compile(CreateIsolatedDocument(inputs));

    /// <summary>Build a closed graph containing only the package and a synthetic Start → Call → End.</summary>
    internal GraphDocument CreateIsolatedDocument(IReadOnlyDictionary<Guid,int>? inputs=null)
    {
        if(Functions.Length is <1 or >GraphFunction.MaxFunctions||Nodes.Length>GraphCompiler.MaxGraphNodes-3||
           Connections.Length>GraphCompiler.MaxGraphConnections-2||Nodes.Any(n=>!PortableNode(n.NodeTypeId)))
            throw new InvalidDataException(EditorLocalization.Get("GraphFunctionPortableScope"));
        GraphNode Create(string type,Dictionary<string,JsonElement>? properties=null)=>new()
        {Id=Guid.NewGuid(),NodeTypeId=type,NodeVersion=1,Ports=GraphNodeTypes.Ports(type),
            Position=new(){X=0,Y=0},Properties=properties??new()};
        var entry=Create(GraphNodeTypes.Start);
        var callProperties=new Dictionary<string,JsonElement>{["function_id"]=JsonSerializer.SerializeToElement(RootId)};
        if(inputs is { Count: > 0 })
        {
            if(inputs.Count>Root.Inputs.Length||inputs.Keys.Any(id=>!Root.Inputs.Any(p=>p.Id==id)))
                throw new InvalidDataException(EditorLocalization.Get("GraphFunctionTestInput"));
            callProperties["inputs"]=JsonSerializer.SerializeToElement(inputs.ToDictionary(p=>p.Key.ToString("D"),p=>p.Value));
        }
        var call=Create(GraphNodeTypes.CallFunction,callProperties);
        var exit=Create(GraphNodeTypes.End);
        GraphConnection Link(GraphNode from,GraphNode to)=>new(){Id=Guid.NewGuid(),FromNodeId=from.Id,FromPortId="out",ToNodeId=to.Id,ToPortId="in"};
        var test=new GraphDocument{Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name="Portable function",
            Variables=[],Functions=Functions.Select(f=>f.Write()).ToArray(),Events=[new GraphEvent{Id=Guid.NewGuid(),
                EntryNodeId=entry.Id,EventTypeId=GraphNodeTypes.Start,Name="Start",PayloadParameters=[]}],
            Nodes=Nodes.Concat([entry,call,exit]).ToArray(),Connections=Connections.Concat([Link(entry,call),Link(call,exit)]).ToArray(),
            ExposedParameters=[]};
        return test;
    }

    /// <summary>Remap declaration, parameter, node and edge IDs, local bindings and notes. Names are unique in the destination.</summary>
    internal GraphFunctionPackage Remap(IReadOnlySet<string> existingNames,double x,double y)
    {
        var ids=Functions.SelectMany(f=>new[]{f.Id}.Concat(f.Inputs.Concat(f.Outputs).Select(p=>p.Id)))
            .Concat(Nodes.Select(n=>n.Id)).Concat(Connections.Select(e=>e.Id)).ToDictionary(id=>id,_=>Guid.NewGuid());
        var names=new HashSet<string>(existingNames,StringComparer.OrdinalIgnoreCase);
        string Name(string source)
        {
            if(names.Add(source))return source;
            for(int n=2;n<100;n++)
            {
                string suffix=$" ({n})",candidate=source[..Math.Min(source.Length,80-suffix.Length)]+suffix;
                if(names.Add(candidate))return candidate;
            }
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionInvalid"));
        }
        GraphFunctionParameter Param(GraphFunctionParameter p)=>p with{Id=ids[p.Id]};
        var functions=Functions.Select(f=>f with{Id=ids[f.Id],Name=Name(f.Name),EntryNodeId=ids[f.EntryNodeId],
            Inputs=f.Inputs.Select(Param).ToArray(),Outputs=f.Outputs.Select(Param).ToArray()}).ToArray();
        double minX=Nodes.Min(n=>n.Position.X),minY=Nodes.Min(n=>n.Position.Y);
        JsonElement RemapValue(JsonElement value)
        {
            if(value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id))return JsonSerializer.SerializeToElement(ids[id]);
            return value;
        }
        Dictionary<string,JsonElement> Properties(GraphNode node)
        {
            var properties=new Dictionary<string,JsonElement>(node.Properties);
            foreach(string key in new[]{"variable_id","operand_variable_id","function_id"})
                if(properties.TryGetValue(key,out var value))properties[key]=RemapValue(value);
            foreach(string key in new[]{"inputs","outputs"})
                if(properties.TryGetValue(key,out var map))
                    properties[key]=JsonSerializer.SerializeToElement(map.EnumerateObject().ToDictionary(p=>ids[Guid.Parse(p.Name)].ToString("D"),p=>RemapValue(p.Value)));
            return properties;
        }
        var nodes=Nodes.Select(n=>n with{Id=ids[n.Id],Position=new(){X=x+n.Position.X-minX,Y=y+n.Position.Y-minY},Properties=Properties(n)}).ToArray();
        var edges=Connections.Select(e=>e with{Id=ids[e.Id],FromNodeId=ids[e.FromNodeId],ToNodeId=ids[e.ToNodeId]}).ToArray();
        var result=new GraphFunctionPackage(ids[RootId],functions,nodes,edges,Notes.ToDictionary(p=>ids[p.Key],p=>p.Value));
        result.Validate();
        return result;
    }
}
