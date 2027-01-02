using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Editor-only annotations in the existing v1 metadata extension; never executable graph properties.</summary>
internal static class GraphNodeNotes
{
    internal const string Key="editor_node_notes";
    internal const int MaxLength=512;
    internal const int MaxCount=256;

    /// <summary>Read a bounded UUID-to-text map. Malformed reserved metadata stays intact and cannot be edited.</summary>
    internal static Dictionary<Guid,string>? Read(GraphDocument document)
    {
        if(document.Metadata is not { } metadata)return [];
        if(metadata.ValueKind!=JsonValueKind.Object)return null;
        if(!metadata.TryGetProperty(Key,out var value))return [];
        if(value.ValueKind!=JsonValueKind.Object)return null;
        var result=new Dictionary<Guid,string>();
        foreach(var entry in value.EnumerateObject())
        {
            if(result.Count>=MaxCount || !Guid.TryParseExact(entry.Name,"D",out Guid id) || id==Guid.Empty ||
                entry.Value.ValueKind!=JsonValueKind.String || entry.Value.GetString() is not { } note ||
                !Valid(note) || string.IsNullOrWhiteSpace(note) || !result.TryAdd(id,note))return null;
        }
        return result;
    }

    /// <summary>Accept multiline Unicode comments, but reject control characters other than line breaks and tabs.</summary>
    internal static bool Valid(string text) => text.Length<=MaxLength &&
        !text.Any(c=>char.IsControl(c) && c is not ('\r' or '\n' or '\t'));

    /// <summary>Write only the reserved map and preserve unrelated custom metadata verbatim as JSON values.</summary>
    internal static GraphDocument Write(GraphDocument document,Dictionary<Guid,string> notes, bool pruneStale = true)
    {
        var metadata=document.Metadata is {ValueKind:JsonValueKind.Object} source
            ? source.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value,StringComparer.Ordinal)
            : new Dictionary<string,JsonElement>(StringComparer.Ordinal);
        // Older editors can leave annotations of deleted nodes behind. Reclaim them on an explicit annotation edit.
        var live=document.Nodes.Select(n=>n.Id).ToHashSet();
        var values=notes.Where(p=>!pruneStale || live.Contains(p.Key)).OrderBy(p=>p.Key)
            .ToDictionary(p=>p.Key.ToString("D"),p=>p.Value,StringComparer.Ordinal);
        if(values.Count>MaxCount)throw new InvalidOperationException(EditorLocalization.Get("GraphNoteInvalid"));
        if(values.Count==0)metadata.Remove(Key);
        else metadata[Key]=JsonSerializer.SerializeToElement(values);
        return document with {Metadata=metadata.Count==0?null:JsonSerializer.SerializeToElement(metadata)};
    }

    /// <summary>Compact single-line preview; the inspector and tooltip retain the entire note.</summary>
    internal static string Preview(string note,int limit=72)
    {
        var compact=string.Join(" ",note.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
        if(compact.Length<=limit)return compact;
        if(char.IsHighSurrogate(compact[limit-1]))limit--;
        return compact[..limit]+"…";
    }
}
