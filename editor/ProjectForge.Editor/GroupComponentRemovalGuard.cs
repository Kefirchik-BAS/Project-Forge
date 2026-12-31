using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One saved graph snapshot. Addressed objects are conservatively protected from bulk component deletion.</summary>
internal sealed record GroupComponentRemovalGuard(bool Known,string? Digest,IReadOnlySet<Guid> References)
{
    internal static GroupComponentRemovalGuard Unknown=>new(false,null,new HashSet<Guid>());

    /// <summary>Use exact authored object IDs, including disconnected nodes and object event owners.</summary>
    internal static GroupComponentRemovalGuard From(SceneGraphSource? source)
    {
        if(source is null)return new(true,null,new HashSet<Guid>());
        var references=source.Document.Nodes.SelectMany(node=>new[]{
            SceneGraphDraft.ReadId(node,"entity_id"),SceneGraphDraft.ReadId(node,"other_entity_id")}).OfType<Guid>().ToHashSet();
        references.UnionWith(SceneGraphDraft.ObjectRuleOwners(source.Document).Values);
        // Deletion must fail closed even for future nested reference fields not known to this editor.
        references.UnionWith(GridErasePolicy.GraphReferences(source.Bytes));
        return new(true,source.Digest,references);
    }

    /// <summary>Unreadable saved graph means deletion is unavailable, rather than assuming no references.</summary>
    internal static async Task<GroupComponentRemovalGuard> ReadAsync(ForgeProjectManifest project,ForgeSceneManifest scene)
    {
        try
        {
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,scene);
            if(source is not null)return From(source);
            // File.Exists can report false for inaccessible paths. Confirm absence rather than granting removal on that basis.
            string path=Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
            foreach(string segment in new[]{"Scripts","Logic",$"{scene.SceneId:N}.forgeGraph"})
            {
                path=Path.Combine(path,segment);
                FileAttributes attributes;
                try{attributes=File.GetAttributes(path);}
                catch(FileNotFoundException){return From(null);}
                catch(DirectoryNotFoundException){return From(null);}
                if((attributes&FileAttributes.ReparsePoint)!=0)return Unknown;
                if(segment!="Scripts"&&segment!="Logic")return Unknown; // a file appeared or is not readable
                if((attributes&FileAttributes.Directory)==0)return Unknown;
            }
            return Unknown;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException)
        {return Unknown;}
    }

    /// <summary>Protect exact revision and target set across the modal review.</summary>
    internal bool SameRevision(GroupComponentRemovalGuard other)=>Known&&other.Known&&Digest==other.Digest&&References.SetEquals(other.References);

    /// <summary>Effect-specific human-readable outcome; external arbitrary C# is not analyzed.</summary>
    internal string? EffectBlocked(ForgeSceneEntity entity)=>!Known?"GroupEffectRemoveGraphUnavailable":
        References.Contains(entity.Id)||SceneCSharpBehaviour.Read(entity) is not null?"GroupEffectRemoveReferenced":null;
}
