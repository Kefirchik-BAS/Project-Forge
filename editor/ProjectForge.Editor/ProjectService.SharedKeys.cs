using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One authored exact-key reference in a known scene; never a live value.</summary>
internal sealed record ProjectSharedKeyReference(Guid SceneId,string SceneName,string SceneFile,SceneSessionKeyUsage Usage,SceneSessionKeySite[]? Sites=null,bool SitesTruncated=false,string? SavedGraphDigest=null);
internal sealed record ProjectSharedKeyRow(string Key,ProjectSharedKeyReference[] References,int? InitialValue=null,string? ItemName=null)
{
    // The title is optional: an exact key without authored display metadata must remain a key.
    internal string? FriendlyCaption
    {
        get
        {
            if(ItemName is {Length:>0})return ItemName;
            var captions=References.Select(r=>r.Usage.Caption).Where(c=>!string.IsNullOrEmpty(c)).Distinct(StringComparer.Ordinal).ToArray();
            // The same exact key can be referenced by several scenes. Don't choose an arbitrary label.
            return captions.Length==1?captions[0]:null;
        }
    }
    internal string Caption=>FriendlyCaption is string title?
        ItemName is {Length:>0}?title+" · "+Key:title+" ("+Key+")":Key;
    public override string ToString()=>Key+" · "+References.Length;
}
internal sealed record ProjectSharedKeyReport(ProjectSharedKeyRow[] Rows,int ScannedScenes,int TotalScenes,int UnreadableGraphs,bool Truncated)
{
    internal bool Incomplete=>UnreadableGraphs>0||Truncated||ScannedScenes!=TotalScenes;
}

public sealed partial class ProjectService
{
    /// <summary>Read authored public shared keys lazily, bounded by scene count, graph bytes and reference count.</summary>
    internal static async Task<ProjectSharedKeyReport> ReadProjectSharedKeysAsync(ForgeProjectManifest project,ForgeSceneManifest current,
        GraphDocument? currentGraph,ForgeSceneManifest[] catalog)
    {
        const int maxScenes=64,maxReferences=4096,maxSites=8192,maxSitesPerSceneKey=96;
        const long graphBudget=16L*1024*1024;
        long remaining=graphBudget;int scanned=0,unreadable=0,siteCount=0;bool truncated=false;
        var references=new List<ProjectSharedKeyReference>();
        foreach(var scene in catalog.OrderByDescending(s=>s.SceneId==current.SceneId).ThenBy(s=>s.Name,StringComparer.OrdinalIgnoreCase).ThenBy(s=>s.SceneId))
        {
            if(scanned>=maxScenes||references.Count>=maxReferences){truncated=true;break;}
            scanned++;GraphDocument? graph=null;string? graphDigest=null;
            try
            {
                if(scene.SceneId==current.SceneId)graph=currentGraph;
                else
                {
                    string path=GraphFilePath(project,scene.SceneId,false);
                    if(Directory.Exists(path))throw new InvalidDataException("Expected a graph file.");
                    if(File.Exists(path))
                    {
                        // Reserve the actual opened length before reading: concurrent growth cannot exceed the remaining budget.
                        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,useAsync:true);
                        long length=stream.Length;
                        if(length is <1 or >GraphJson.MaxBytes)throw new InvalidDataException("Graph size outside allowed limits.");
                        if(length>remaining)truncated=true;
                        else
                        {
                            remaining-=length;
                            var bytes=new byte[checked((int)length)];
                            await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
                            if(stream.Length!=length)throw new InvalidDataException("Graph changed during loading.");
                            graph=GraphJson.Parse(bytes);
                            graphDigest=Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                        }
                    }
                }
                // A parsed but structurally malformed source is still incomplete, not evidence that a key is absent.
                if(graph is not null&&(graph.Format!="forge-graph"||graph.SchemaVersion!=1||graph.Nodes is null||graph.Nodes.Length>GraphCompiler.MaxGraphNodes||
                    graph.Nodes.Any(n=>n is null||n.Id==Guid.Empty||string.IsNullOrWhiteSpace(n.NodeTypeId)||n.Properties is null)||
                    graph.Nodes.Select(n=>n.Id).Distinct().Count()!=graph.Nodes.Length))
                    throw new InvalidDataException("Invalid graph node catalogue.");
            }
            catch(Exception error) when(IsInspectionInputError(error)){unreadable++;graph=null;graphDigest=null;}
            // Even when a graph cannot be read, its valid scene HUD and known behaviours are still informative.
            var sites=new Dictionary<string,List<SceneSessionKeySite>>(StringComparer.Ordinal);
            var clipped=new HashSet<string>(StringComparer.Ordinal);
            void Retain(SceneSessionKeySite site)
            {
                if(!CollectibleScriptSettings.IsCounterKey(site.Key))return;
                if(siteCount>=maxSites){clipped.Add(site.Key);return;}
                if(!sites.TryGetValue(site.Key,out var list))sites.Add(site.Key,list=[]);
                if(list.Count>=maxSitesPerSceneKey){clipped.Add(site.Key);return;}
                list.Add(site);siteCount++;
            }
            var usages=SceneSessionKeyCatalog.Collect(graph,SceneHud.Read(scene),scene.Entities,Retain)
                .Where(u=>CollectibleScriptSettings.IsCounterKey(u.Key)).ToArray();
            int capacity=maxReferences-references.Count;
            if(usages.Length>capacity)truncated=true;
            references.AddRange(usages.Take(capacity).Select(u=>new ProjectSharedKeyReference(scene.SceneId,scene.Name,Path.GetFileName(scene.SceneFilePath),u,sites.GetValueOrDefault(u.Key)?.ToArray()??[],clipped.Contains(u.Key),graphDigest)));
        }
        var defaults=(project.SessionDefaults??[]).ToDictionary(d=>d.Key,d=>d.Value,StringComparer.Ordinal);
        var grouped=references.GroupBy(r=>r.Usage.Key,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.ToArray(),StringComparer.Ordinal);
        var itemNames=ProjectItems.List(project).ToDictionary(i=>i.QuantityKey,i=>i.Name,StringComparer.Ordinal);
        var rows=grouped.Keys.Union(defaults.Keys,StringComparer.Ordinal)
            .Union(itemNames.Keys,StringComparer.Ordinal).OrderBy(key=>key,StringComparer.Ordinal)
            .Select(key=>new ProjectSharedKeyRow(key,grouped.GetValueOrDefault(key)??[],defaults.TryGetValue(key,out int value)?value:null,itemNames.GetValueOrDefault(key))).ToArray();
        return new(rows,scanned,catalog.Length,unreadable,truncated);
    }
}
