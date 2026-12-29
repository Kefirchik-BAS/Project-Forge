using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Capture a closed set of events from the current authored graph; reject cross-object or cross-event state.</summary>
    internal GraphDocument ExportObjectScript(Guid entry,Guid owner,string name,IReadOnlyCollection<Guid>? additional=null)
    {
        _=CompileDocument(Document);
        var requested = new[] { entry }.Concat(additional ?? Array.Empty<Guid>()).ToArray();
        if (requested.Length > 32 || requested.Distinct().Count() != requested.Length || !_sceneEntities.Contains(owner))
            throw GraphObjectScriptPackageFile.Invalid();
        var events = requested.Select(id => Document.Events.SingleOrDefault(e => e.EntryNodeId == id)
            ?? throw GraphObjectScriptPackageFile.Invalid()).ToArray();
        var ids = new HashSet<Guid>();
        foreach (var evt in events)
        {
            if (!GraphObjectScriptPackageFile.EventType(evt.EventTypeId)) throw GraphObjectScriptPackageFile.Invalid();
            ids.UnionWith(GraphObjectScriptPackageFile.Reachable(Document, evt.EntryNodeId));
        }
        if(Document.Events.Any(e=>!requested.Contains(e.EntryNodeId)&&ids.Contains(e.EntryNodeId))||
            Document.Connections.Any(e=>ids.Contains(e.ToNodeId)&&!ids.Contains(e.FromNodeId)))
            throw GraphObjectScriptPackageFile.Invalid();
        var used=new HashSet<Guid>();
        var nodes=Document.Nodes.Where(n=>ids.Contains(n.Id)).Select(n=>
        {
            var props=new Dictionary<string,JsonElement>(n.Properties);
            foreach(var p in n.Properties)
            {
                if(p.Key=="entity_id")
                {
                    if(ReadId(n,p.Key)!=owner)throw GraphObjectScriptPackageFile.Invalid();
                    props[p.Key]=JsonSerializer.SerializeToElement(GraphObjectScriptPackageFile.Self);
                }
                else if(GraphObjectScriptPackageFile.VariableProperty(p.Key)&&ReadId(n,p.Key) is Guid id)used.Add(id);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs"))
                    foreach(var binding in p.Value.EnumerateObject())
                        if(binding.Value.ValueKind==JsonValueKind.String&&binding.Value.TryGetGuid(out var variable))used.Add(variable);
            }
            return n with{Properties=props};
        }).ToArray();
        bool UsedVariable(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id)&&used.Contains(id);
        bool OutsideReference(GraphNode node)=>node.Properties.Any(p=>
            GraphObjectScriptPackageFile.VariableProperty(p.Key)&&UsedVariable(p.Value)||
            node.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs")&&p.Value.ValueKind==JsonValueKind.Object&&
            p.Value.EnumerateObject().Any(binding=>UsedVariable(binding.Value)));
        if(Document.Nodes.Any(n=>!ids.Contains(n.Id)&&OutsideReference(n)))
            throw GraphObjectScriptPackageFile.Invalid();
        var (functions,bodyIds)=GraphObjectScriptPackageFile.FunctionClosure(Document,nodes);
        if(bodyIds.Overlaps(ids))throw GraphObjectScriptPackageFile.Invalid();
        ids.UnionWith(bodyIds);
        var notes=GraphNodeNotes.Read(Document)??throw GraphObjectScriptPackageFile.Invalid();
        var graph=GraphNodeNotes.Write(new GraphDocument
        {
            Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name=name.Trim(),
            Nodes=nodes.Concat(Document.Nodes.Where(n=>bodyIds.Contains(n.Id))).ToArray(),Events=events,Variables=Document.Variables.Where(v=>used.Contains(v.Id)).ToArray(),
            Connections=Document.Connections.Where(e=>ids.Contains(e.FromNodeId)).ToArray(),Functions=functions.Select(f=>f.Write()).ToArray(),ExposedParameters=[],
            Metadata=JsonSerializer.SerializeToElement(new Dictionary<string,int>{{GraphObjectScriptPackageFile.VersionKey,events.Length>1?3:functions.Length==0?1:2}})
        },notes.Where(p=>ids.Contains(p.Key)).ToDictionary());
        GraphObjectScriptPackageFile.Validate(graph);
        // Detach caller-editable dictionaries/arrays from the scene graph.
        return GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph));
    }

    /// <summary>Compile an isolated candidate without touching scene source or undo history.</summary>
    internal void ValidateObjectScriptAttachment(GraphDocument package,Guid target,string? key=null)
        =>_ = PrepareObjectScriptAttachment(package,target,key);

    /// <summary>Publish one complete, independent copy with fresh local state and exact Self target.</summary>
    internal Guid AttachObjectScript(GraphDocument package,Guid target,string? key=null)
    {
        var (next,entry)=PrepareObjectScriptAttachment(package,target,key);
        Change(next);return entry;
    }

    private (GraphDocument Document,Guid Entry) PrepareObjectScriptAttachment(GraphDocument package,Guid target,string? key)
    {
        GraphObjectScriptPackageFile.Validate(package);
        var evt=package.Events[0];
        if(package.Events.Any(e=>!ObjectEventAvailable(target,e.EventTypeId))||Document.Events.Length+package.Events.Length>64||target==GraphObjectScriptPackageFile.Self||
            Document.Nodes.Length+package.Nodes.Length>GraphCompiler.MaxNodes||GraphNodeNotes.Read(Document) is not {} notes)
            throw GraphObjectScriptPackageFile.Invalid();
        if(IsKeyEvent(evt.EventTypeId))
        {
            key??=ReadValue(package.Nodes.Single(n=>n.Id==evt.EntryNodeId),"key");
            if(!GraphInputKeys.IsSupported(key)||Document.Nodes.Any(n=>n.NodeTypeId==evt.EventTypeId&&ReadValue(n,"key")==key))
                throw GraphObjectScriptPackageFile.Invalid();
        }
        else if(key is not null)throw GraphObjectScriptPackageFile.Invalid();
        var functions=package.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw GraphObjectScriptPackageFile.Invalid()).ToArray();
        var ids=package.Nodes.Select(n=>n.Id).Concat(functions.Select(f=>f.Id)).ToDictionary(id=>id,_=>Guid.NewGuid());
        var variables=package.Variables.Select(v=>v.Id).Concat(functions.SelectMany(f=>f.Inputs.Concat(f.Outputs).Select(p=>p.Id)))
            .ToDictionary(id=>id,_=>Guid.NewGuid());
        var names=Document.Variables.Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewName(string original)
        {
            string root=original.Length>65?original[..65]:original;string name=root;
            for(int i=2;!names.Add(name);i++)name=root+" "+i;
            return name;
        }
        var functionNames=LocalFunctions().Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string FunctionName(string original)
        {
            if(functionNames.Add(original))return original;
            for(int i=2;i<=GraphFunction.MaxFunctions+1;i++)
            {
                string suffix=" ("+i+")",name=original[..Math.Min(original.Length,80-suffix.Length)]+suffix;
                if(functionNames.Add(name))return name;
            }
            throw GraphObjectScriptPackageFile.Invalid();
        }
        GraphFunctionParameter Param(GraphFunctionParameter p)=>p with{Id=variables[p.Id]};
        var copiedFunctions=functions.Select(f=>(f with{Id=ids[f.Id],EntryNodeId=ids[f.EntryNodeId],Name=FunctionName(f.Name),
            Inputs=f.Inputs.Select(Param).ToArray(),Outputs=f.Outputs.Select(Param).ToArray()}).Write()).ToArray();
        JsonElement BindingValue(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id)
            ?JsonSerializer.SerializeToElement(variables[id]):value;
        double offset=Document.Nodes.Length==0?0:Document.Nodes.Max(n=>n.Position.Y)+360-package.Nodes.Min(n=>n.Position.Y);
        var copies=package.Nodes.Select(n=>
        {
            var props=new Dictionary<string,JsonElement>(n.Properties);
            foreach(var p in n.Properties)
                if(p.Key=="entity_id")props[p.Key]=JsonSerializer.SerializeToElement(target);
                else if(GraphObjectScriptPackageFile.VariableProperty(p.Key))props[p.Key]=JsonSerializer.SerializeToElement(variables[ReadId(n,p.Key)!.Value]);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&p.Key=="function_id")props[p.Key]=JsonSerializer.SerializeToElement(ids[ReadId(n,p.Key)!.Value]);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs"))
                    props[p.Key]=JsonSerializer.SerializeToElement(p.Value.EnumerateObject().ToDictionary(binding=>variables[Guid.Parse(binding.Name)].ToString("D"),binding=>BindingValue(binding.Value)));
            if(n.Id==evt.EntryNodeId&&key is not null)props["key"]=JsonSerializer.SerializeToElement(key);
            return n with{Id=ids[n.Id],Properties=props,Position=n.Position with{Y=n.Position.Y+offset}};
        }).ToArray();
        foreach(var note in GraphNodeNotes.Read(package)!)notes[ids[note.Key]]=note.Value;
        var next=GraphNodeNotes.Write(Document with
        {
            Nodes=Document.Nodes.Concat(copies).ToArray(),
            Functions=Document.Functions.Concat(copiedFunctions).ToArray(),
            Events=Document.Events.Concat(package.Events.Select(e=>e with{Id=Guid.NewGuid(),EntryNodeId=ids[e.EntryNodeId],Name=package.Name})).ToArray(),
            Variables=Document.Variables.Concat(package.Variables.Select(v=>v with{Id=variables[v.Id],Name=NewName(v.Name)})).ToArray(),
            Connections=Document.Connections.Concat(package.Connections.Select(e=>e with{Id=Guid.NewGuid(),FromNodeId=ids[e.FromNodeId],ToNodeId=ids[e.ToNodeId]})).ToArray()
        },notes);
        _=CompileDocument(next);
        return(next,ids[evt.EntryNodeId]);
    }
}
