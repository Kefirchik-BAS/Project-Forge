namespace ProjectForge.Editor;

public sealed partial class ProjectService
{
    /// <summary>Inspect all live scene-local mesh references and bounded direct OBJ resources without editing or exporting.</summary>
    internal async Task<AssetAuditEntry[]> InspectMeshAssetsAsync(ForgeProjectManifest project,ForgeSceneManifest? active=null)
    {
        var scenes=await LoadSceneCatalogAsync(project,active).ConfigureAwait(false);
        var directory=Path.GetDirectoryName(project.ProjectFilePath)!;
        // Exact spelling is portable; case collisions must be diagnosed instead of relying on the host filesystem.
        var references=new Dictionary<string,List<string>>(StringComparer.Ordinal);
        int total=0;
        foreach(var scene in scenes)
            foreach(var item in ScenePrimitives3D.Read(scene))
            {
                if(item.AssetPath is not string path)continue;
                if(++total>65536)throw new InvalidDataException("Mesh audit reference limit (65536).");
                if(!references.TryGetValue(path,out var uses))references.Add(path,uses=[]);
                uses.Add("Scenes/"+Path.GetFileName(scene.SceneFilePath)+" · "+item.Name+" · "+item.Id.ToString("D"));
            }

        var paths=new HashSet<string>(references.Keys,StringComparer.Ordinal);
        var catalog=ProjectMeshAssets.ListCatalog(directory,audit:true).ToHashSet(StringComparer.Ordinal);
        paths.UnionWith(catalog);
        if(paths.Count>512)throw new InvalidDataException("Mesh audit path limit (512).");
        // Validate at most the directory's documented 128 OBJ resources. Missing references are
        // classified before reading, so corrupt catalogs cannot cause unbounded geometry decoding.
        var ambiguous=paths.GroupBy(path=>path,StringComparer.OrdinalIgnoreCase).Where(group=>group.Count()>1)
            .SelectMany(group=>group).ToHashSet(StringComparer.Ordinal);
        return paths.Select(path=>
        {
            references.TryGetValue(path,out var uses);
            string? diagnostic;
            AssetAuditStatus status;
            try
            {
                if(ambiguous.Contains(path))throw new InvalidDataException(EditorLocalization.Get("MeshAuditCaseConflict"));
                if(!catalog.Contains(path))throw new InvalidDataException(EditorLocalization.Get("MeshAuditFileMissing"));
                var triangles=ProjectMeshAssets.Read(directory,path);
                diagnostic=EditorLocalization.Format("MeshLibraryTriangles",triangles.Length);
                status=uses is {Count:>0}?AssetAuditStatus.Used:AssetAuditStatus.NoKnownReferences;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException)
            {diagnostic=error.Message;status=AssetAuditStatus.MissingOrUnsafe;}
            return new AssetAuditEntry(path,status,uses?.Order(StringComparer.Ordinal).ToArray()??[],diagnostic);
        }).OrderBy(entry=>entry.Status==AssetAuditStatus.MissingOrUnsafe?0:entry.Status==AssetAuditStatus.NoKnownReferences?1:2)
            .ThenBy(entry=>entry.AssetPath,StringComparer.OrdinalIgnoreCase).ThenBy(entry=>entry.AssetPath,StringComparer.Ordinal).ToArray();
    }
}
