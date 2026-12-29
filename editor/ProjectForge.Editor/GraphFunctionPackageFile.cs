using System.Text.Json;
using ProjectForge.VisualLogic;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>A portable custom-node file uses the bounded, strict existing forgeGraph format and an explicit v1 root marker.
/// No file can grant execution, C# access, asset references or automatic installation.</summary>
internal static class GraphFunctionPackageFile
{
    internal const string Extension=".forgeFunction";
    private const string RootKey="forge_function_root",VersionKey="forge_function_version";

    /// <summary>Serialize only the validated dependency closure and a non-persistent synthetic entry graph.</summary>
    internal static byte[] Serialize(GraphFunctionPackage package)
    {
        package.Validate();
        var graph=package.CreateIsolatedDocument();
        graph=graph with {Name=package.Root.Name,Metadata=JsonSerializer.SerializeToElement(new Dictionary<string,object>
            { [RootKey]=package.RootId,[VersionKey]=1 })};
        graph=GraphNodeNotes.Write(graph,package.Notes);
        return GraphJson.Serialize(graph);
    }

    /// <summary>Parse, validate and detach exactly one portable closure without executing it or importing any external objects.</summary>
    internal static GraphFunctionPackage Parse(ReadOnlySpan<byte> bytes)
    {
        var graph=GraphJson.Parse(bytes);
        if(graph.Metadata is not {ValueKind:JsonValueKind.Object} meta||!meta.TryGetProperty(RootKey,out var root)||
            root.ValueKind!=JsonValueKind.String||!root.TryGetGuid(out var rootId)||rootId==Guid.Empty||
            !meta.TryGetProperty(VersionKey,out var version)||version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out int v)||v!=1||
            meta.EnumerateObject().Any(p=>p.Name is not (RootKey or VersionKey or GraphNodeNotes.Key))||
            graph.Variables is not {Length:0}||graph.ExposedParameters is not {Length:0}||graph.Events is not {Length:1}||
            graph.Nodes is null||graph.Connections is null||graph.Functions is null)
            throw Invalid();
        // Compilation enforces the full graph contract and portable capture excludes scene state and global variables.
        GraphCompiler.Compile(graph);
        var package=GraphFunctionPackage.Capture(graph,rootId);
        if(graph.Functions.Length!=package.Functions.Length||graph.Nodes.Length!=package.Nodes.Length+3||
            graph.Connections.Length!=package.Connections.Length+2||GraphNodeNotes.Read(graph)?.Count!=package.Notes.Count)
            throw Invalid();
        var ids=package.Nodes.Select(n=>n.Id).ToHashSet();
        var outer=graph.Nodes.Where(n=>!ids.Contains(n.Id)).ToArray();
        var start=outer.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        var call=outer.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.CallFunction);
        var end=outer.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.End);
        var entry=graph.Events[0];
        if(start is null||call is null||end is null||start.Properties.Count!=0||end.Properties.Count!=0||
           call.Properties.Count!=1||SceneGraphDraft.ReadId(call,"function_id")!=rootId||
           entry.EventTypeId!=GraphNodeTypes.Start||entry.EntryNodeId!=start.Id||entry.PayloadParameters is not {Length:0}||
           !graph.Connections.Any(e=>Link(e,start.Id,call.Id))||!graph.Connections.Any(e=>Link(e,call.Id,end.Id)))
            throw Invalid();
        return package;
    }

    /// <summary>Compare an exact synthetic control-flow edge, without following arbitrary links.</summary>
    private static bool Link(GraphConnection edge,Guid from,Guid to)=>edge.FromNodeId==from&&edge.ToNodeId==to&&
        edge.FromPortId=="out"&&edge.ToPortId=="in";

    private static InvalidDataException Invalid()=>new(EditorLocalization.Get("GraphFunctionFileInvalid"));

    /// <summary>Only read the explicitly selected local file; bound the stream before allocating.</summary>
    internal static async Task<GraphFunctionPackage> ReadAsync(string path)
    {
        CheckExtension(path);
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,useAsync:true);
        if(stream.Length is <1 or >GraphJson.MaxBytes)throw Invalid();
        var bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes);
        if(stream.ReadByte()!=-1)throw Invalid();
        return Parse(bytes);
    }

    /// <summary>Write beside the destination, then atomically move to a new name. Never overwrite an existing file.</summary>
    internal static async Task SaveNewAsync(string path,GraphFunctionPackage package)
    {
        path=Path.GetFullPath(path);
        CheckExtension(path);
        if(File.Exists(path))throw new IOException(EditorLocalization.Get("GraphFunctionFileExists"));
        var bytes=Serialize(package);
        string temporary=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid().ToString("N")+".forgeFunction.tmp");
        bool created=false;
        try
        {
            await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,useAsync:true))
            {
                created=true;
                await stream.WriteAsync(bytes);
                await stream.FlushAsync();
            }
            AtomicFilePublication.MoveNoReplace(temporary,path);
            created=false;
        }
        finally{if(created)File.Delete(temporary);}
    }

    /// <summary>A separate extension prevents accidentally writing over a scene/graph source.</summary>
    private static void CheckExtension(string path)
    {
        if(!string.Equals(Path.GetExtension(path),Extension,StringComparison.OrdinalIgnoreCase))throw Invalid();
    }
}
