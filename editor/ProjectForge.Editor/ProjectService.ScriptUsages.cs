using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact recorded usage candidate in a known scene. This report never writes a scene or source package.</summary>
internal sealed record ProjectScriptUsageEvent(Guid Id,string Name);

internal sealed record ProjectScriptUsageRow(Guid SceneId,string SceneName,string SceneFile,bool CurrentDraft,
    string OwnerName,SceneGraphDraft.ScriptUsageInstance Instance,ProjectScriptUsageEvent[] LocalEvents,bool MissingOwner,int PackageEvents,string? SavedGraphDigest)
{
    internal string EventNames=>string.Join(" · ",LocalEvents.Select(e=>e.Name));
    internal bool Incomplete=>MissingOwner||Instance.MissingEvents>0||Instance.SourceEvents.Length!=PackageEvents;
}

internal sealed record ProjectScriptUsageReport(ProjectScriptUsageRow[] Rows,int ScannedScenes,int TotalScenes,int UnreadableGraphs,bool Truncated)
{
    internal bool Incomplete=>Truncated||UnreadableGraphs>0||ScannedScenes!=TotalScenes;
}

public sealed partial class ProjectService
{
    /// <summary>Find exact stored object-script event bindings across the current draft and saved scene graphs, with hard read limits.</summary>
    internal static async Task<ProjectScriptUsageReport> ReadProjectScriptUsagesAsync(ForgeProjectManifest project,ForgeSceneManifest current,
        GraphDocument currentGraph,ForgeSceneManifest[] catalog,GraphDocument package)
    {
        GraphObjectScriptPackageFile.Validate(package);
        var sourceEvents=package.Events.Select(e=>e.EntryNodeId).ToHashSet();
        const int maxScenes=64,maxRows=1024;
        long remaining=16L*1024*1024;
        var scenes=catalog.Append(current).GroupBy(scene=>scene.SceneId).Select(group=>group.Key==current.SceneId?current:group.First())
            .OrderByDescending(scene=>scene.SceneId==current.SceneId).ThenBy(scene=>scene.Name,StringComparer.OrdinalIgnoreCase)
            .ThenBy(scene=>scene.SceneId).ToArray();
        int scanned=0,unreadable=0;bool truncated=false;
        var rows=new List<ProjectScriptUsageRow>();
        foreach(var scene in scenes)
        {
            if(scanned>=maxScenes||rows.Count>=maxRows){truncated=true;break;}
            scanned++;
            try
            {
                bool isCurrent=scene.SceneId==current.SceneId;
                GraphDocument? graph=isCurrent?currentGraph:null;
                string? graphDigest=null;
                if(!isCurrent)
                {
                    string path=GraphFilePath(project,scene.SceneId,false);
                    if(Directory.Exists(path))throw new InvalidDataException("Expected a graph file.");
                    if(File.Exists(path))
                    {
                        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,useAsync:true);
                        long length=stream.Length;
                        if(length is <1 or >GraphJson.MaxBytes)throw new InvalidDataException("Graph size outside allowed limits.");
                        if(length>remaining){truncated=true;continue;}
                        remaining-=length;
                        var bytes=new byte[checked((int)length)];
                        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
                        if(stream.ReadByte()!=-1)throw new InvalidDataException("Graph changed during loading.");
                        graph=GraphJson.Parse(bytes);
                        graphDigest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                    }
                }
                if(graph is null)continue;
                if(graph.Format!="forge-graph"||graph.SchemaVersion!=1||graph.Nodes is null||graph.Events is null||
                    graph.Nodes.Length>GraphCompiler.MaxGraphNodes||graph.Events.Length>GraphCompiler.MaxEvents||
                    graph.Nodes.Any(n=>n is null||n.Id==Guid.Empty||n.Properties is null)||
                    graph.Nodes.Select(n=>n.Id).Distinct().Count()!=graph.Nodes.Length||
                    graph.Events.Any(e=>e is null||e.EntryNodeId==Guid.Empty)||
                    graph.Events.Select(e=>e.EntryNodeId).Distinct().Count()!=graph.Events.Length)
                    throw new InvalidDataException("Invalid graph catalogue.");
                var eventNames=graph.Events.ToDictionary(e=>e.EntryNodeId,e=>e.Name);
                var instances=SceneGraphDraft.FindScriptUsages(graph,sourceEvents);
                int capacity=maxRows-rows.Count;
                if(instances.Length>capacity)truncated=true;
                foreach(var instance in instances.Take(capacity))
                {
                    var owner=scene.Entities.SingleOrDefault(e=>e.Id==instance.Owner);
                    rows.Add(new(scene.SceneId,scene.Name,Path.GetFileName(scene.SceneFilePath),isCurrent,
                        owner?.Name??"",instance,instance.LocalEvents.Select(id=>new ProjectScriptUsageEvent(id,eventNames[id])).ToArray(),owner is null,sourceEvents.Count,graphDigest));
                }
            }
            catch(Exception error) when(IsInspectionInputError(error)){unreadable++;}
        }
        return new(rows.ToArray(),scanned,scenes.Length,unreadable,truncated);
    }
}
