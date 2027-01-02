using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Document a declaration without altering bindings, body or runtime semantics; one undo.</summary>
    internal void SetFunctionDescription(Guid id,string? description)
    {
        description=description?.Trim();
        if(string.IsNullOrEmpty(description))description=null;
        if(description?.Length>512)throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionDescriptionInvalid"));
        var functions=LocalFunctions();
        var original=functions.Single(f=>f.Id==id);
        if(original.Description==description)return;
        Change(Document with {Functions=functions.Select(f=>f.Id==id?(f with {Description=description}).Write():f.Write()).ToArray()});
    }

    /// <summary>Import a validated portable closure as independent declarations with fresh identities and one undo step.</summary>
    internal Guid ImportFunctionPackage(GraphFunctionPackage source,double x,double y,GraphPosition? callPosition=null)
    {
        if(Document.Functions.Length+source.Functions.Length>GraphFunction.MaxFunctions||
           Document.Nodes.Length+source.Nodes.Length+(callPosition is null?0:1)>GraphCompiler.MaxGraphNodes||
           Document.Connections.Length+source.Connections.Length>GraphCompiler.MaxGraphConnections)
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        source.Validate();
        var copy=source.Remap(LocalFunctions().Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase),x,y);
        var next=Document with{
            Functions=Document.Functions.Concat(copy.Functions.Select(f=>f.Write())).ToArray(),
            Nodes=Document.Nodes.Concat(copy.Nodes).ToArray(),
            Connections=Document.Connections.Concat(copy.Connections).ToArray()
        };
        if(copy.Notes.Count>0)
        {
            if(Notes() is not { } original)throw new InvalidOperationException(EditorLocalization.Get("GraphNoteInvalid"));
            var notes=new Dictionary<Guid,string>(original);
            foreach(var pair in copy.Notes)notes.Add(pair.Key,pair.Value);
            next=GraphNodeNotes.Write(next,notes);
        }
        // Optionally create a disconnected call to the newly remapped declaration, never to the source UUID.
        // Both copy and call are one undoable change; the author chooses how to wire the new call.
        Guid selected=copy.Root.EntryNodeId;
        if(callPosition is { } position)
        {
            if(!double.IsFinite(position.X)||!double.IsFinite(position.Y)||Math.Abs(position.X)>100000||Math.Abs(position.Y)>100000)
                throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
            var call=new GraphNode {Id=Guid.NewGuid(),NodeTypeId=GraphNodeTypes.CallFunction,NodeVersion=1,
                Position=position,Properties=new(){["function_id"]=System.Text.Json.JsonSerializer.SerializeToElement(copy.RootId)},
                Ports=GraphNodeTypes.Ports(GraphNodeTypes.CallFunction)};
            next=next with {Nodes=next.Nodes.Append(call).ToArray()};selected=call.Id;
        }
        // The isolated package has already been compiled twice. No external edges, variables or resource references
        // are introduced; this remains safe even when the user's destination draft has unfinished unrelated nodes.
        Change(next);
        return selected;
    }

    internal const int MaxExtractNodes=32;

    /// <summary>List safe terminal choices along a linear chain. Stop before branches, exits or shared continuation nodes.</summary>
    internal GraphNode[] ExtractableChain(Guid first)
    {
        if(Document.Functions.Length>=GraphFunction.MaxFunctions||Document.Nodes.Length>GraphCompiler.MaxGraphNodes-3||
            Document.Connections.Length>GraphCompiler.MaxGraphConnections-3)return [];
        var chain=new List<GraphNode>();
        var seen=new HashSet<Guid>();
        var id=first;
        while(chain.Count<MaxExtractNodes && seen.Add(id) && Find(id) is { } node)
        {
            var ports=GraphNodeTypes.Ports(node.NodeTypeId);
            if(ports.Length!=2||!ports.Any(p=>p.Direction=="input"&&p.Id=="in")||
               !ports.Any(p=>p.Direction=="output"&&p.Id=="out"))break;
            var incoming=Document.Connections.Where(e=>e.ToNodeId==id).ToArray();
            if(incoming.Length==0||incoming.Any(e=>e.ToPortId!="in")||
                chain.Count>0&&(incoming.Length!=1||incoming[0].FromNodeId!=chain[^1].Id))break;
            var outgoing=Document.Connections.Where(e=>e.FromNodeId==id).ToArray();
            if(outgoing.Length!=1||outgoing[0].FromPortId!="out"||outgoing[0].ToPortId!="in"||
                Find(outgoing[0].ToNodeId) is null||seen.Contains(outgoing[0].ToNodeId))break;
            chain.Add(node);
            id=outgoing[0].ToNodeId;
        }
        return chain.ToArray();
    }

    /// <summary>Move a complete linear chain into a new local function, keeping source UUIDs and notes.
    /// The original flow is replaced by one call. Compile both source and replacement before a single undoable commit.</summary>
    internal Guid ExtractFunction(Guid first,Guid last,string name,GraphPosition entryPosition,
        GraphPosition returnPosition,IReadOnlyDictionary<Guid,GraphPosition> bodyPositions)
    {
        name=FunctionName(name);
        var choices=ExtractableChain(first);
        int end=Array.FindIndex(choices,n=>n.Id==last);
        if(end<0)throw new InvalidOperationException(EditorLocalization.Get("GraphExtractInvalid"));
        var chain=choices.Take(end+1).ToArray();
        var body=chain.Select(n=>n.Id).ToHashSet();
        static bool Valid(GraphPosition p)=>double.IsFinite(p.X)&&double.IsFinite(p.Y)&&Math.Abs(p.X)<=100000&&Math.Abs(p.Y)<=100000;
        if(!Valid(entryPosition)||!Valid(returnPosition)||chain.Any(n=>!bodyPositions.TryGetValue(n.Id,out var p)||!Valid(p)))
            throw new InvalidOperationException(EditorLocalization.Get("GraphPlacementUnavailable"));
        // A valid source rules out hidden cycles, invalid scope links and malformed property references.
        Compile();
        var finalEdge=Document.Connections.Single(e=>e.FromNodeId==last);
        var entry=new GraphNode { Id=Guid.NewGuid(), NodeTypeId=GraphNodeTypes.FunctionEntry,NodeVersion=1,
            Position=entryPosition,Properties=new(),Ports=GraphNodeTypes.Ports(GraphNodeTypes.FunctionEntry) };
        var function=new GraphFunction(Guid.NewGuid(),name,entry.Id);
        var exit=new GraphNode { Id=Guid.NewGuid(), NodeTypeId=GraphNodeTypes.ReturnFunction,NodeVersion=1,
            Position=returnPosition,Properties=new(),Ports=GraphNodeTypes.Ports(GraphNodeTypes.ReturnFunction) };
        var call=new GraphNode { Id=Guid.NewGuid(), NodeTypeId=GraphNodeTypes.CallFunction,NodeVersion=1,
            Position=chain[0].Position,Properties=new(){["function_id"]=System.Text.Json.JsonSerializer.SerializeToElement(function.Id)},
            Ports=GraphNodeTypes.Ports(GraphNodeTypes.CallFunction) };
        GraphConnection Link(Guid from,Guid to)=>new(){Id=Guid.NewGuid(),FromNodeId=from,FromPortId="out",ToNodeId=to,ToPortId="in"};
        var connections=Document.Connections.Where(e=>e.Id!=finalEdge.Id).Select(e=>e.ToNodeId==first
            ?e with{ToNodeId=call.Id}:e).Concat([Link(call.Id,finalEdge.ToNodeId),Link(entry.Id,first),Link(last,exit.Id)]).ToArray();
        var next=Document with{
            Functions=Document.Functions.Append(function.Write()).ToArray(),
            Nodes=Document.Nodes.Select(n=>body.Contains(n.Id)?n with{Position=bodyPositions[n.Id]}:n).Concat([entry,exit,call]).ToArray(),
            Connections=connections };
        CompileDocument(next);
        Change(next);
        return call.Id;
    }
}
