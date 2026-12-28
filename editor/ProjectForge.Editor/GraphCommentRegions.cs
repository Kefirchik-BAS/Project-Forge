using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Presentation-only authored annotation following an explicit set of graph node UUIDs.</summary>
internal sealed record GraphCommentRegion(
    [property:JsonPropertyName("id")] Guid Id,
    [property:JsonPropertyName("title")] string Title,
    [property:JsonPropertyName("color")] string Color,
    [property:JsonPropertyName("nodes")] Guid[] Nodes);

internal static class GraphCommentRegions
{
    internal const string Key = "editor_comment_regions";
    internal const int Maximum = 16, MaximumMembers = 32;
    internal static readonly string[] Colors = ["blue", "teal", "amber", "purple", "rose", "green"];
    internal static bool ValidTitle(string? title) => title is { Length: >= 1 and <= 80 } &&
        !string.IsNullOrWhiteSpace(title) && !title.Any(char.IsControl);

    /// <summary>Read strict, bounded metadata; ambiguous or malformed annotations are never overwritten.</summary>
    internal static GraphCommentRegion[]? Read(GraphDocument document)
    {
        if (document.Metadata is not { } metadata) return [];
        if (metadata.ValueKind != JsonValueKind.Object) return null;
        var names = new HashSet<string>(StringComparer.Ordinal);
        foreach (var property in metadata.EnumerateObject()) if (!names.Add(property.Name)) return null;
        if (!metadata.TryGetProperty(Key, out var raw)) return [];
        if (raw.ValueKind != JsonValueKind.Array || raw.GetArrayLength() > Maximum) return null;
        var ids = new HashSet<Guid>();
        var regions = new List<GraphCommentRegion>();
        foreach (var item in raw.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object || !item.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal)
                .SequenceEqual(new[] { "color", "id", "nodes", "title" }, StringComparer.Ordinal) ||
                !GuidValue(item.GetProperty("id"), out var id) || !ids.Add(id) ||
                item.GetProperty("title").ValueKind != JsonValueKind.String || item.GetProperty("color").ValueKind != JsonValueKind.String ||
                !ValidTitle(item.GetProperty("title").GetString()) || !Colors.Contains(item.GetProperty("color").GetString()) ||
                item.GetProperty("nodes") is not { ValueKind: JsonValueKind.Array } nodes ||
                nodes.GetArrayLength() is < 1 or > MaximumMembers) return null;
            var members = new HashSet<Guid>();
            foreach (var node in nodes.EnumerateArray()) if (!GuidValue(node, out var member) || !members.Add(member)) return null;
            regions.Add(new(id, item.GetProperty("title").GetString()!, item.GetProperty("color").GetString()!, members.ToArray()));
        }
        return regions.ToArray();
    }

    private static bool GuidValue(JsonElement element, out Guid id)
    {
        id = default;
        return element.ValueKind == JsonValueKind.String && Guid.TryParseExact(element.GetString(), "D", out id) && id != Guid.Empty;
    }

    /// <summary>Replace only this editor-owned metadata array, leaving runtime graph and unrelated values untouched.</summary>
    internal static GraphDocument Write(GraphDocument document, GraphCommentRegion[] regions)
    {
        var metadata = document.Metadata is { ValueKind: JsonValueKind.Object } source
            ? source.EnumerateObject().ToDictionary(p => p.Name, p => p.Value, StringComparer.Ordinal)
            : new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (regions.Length == 0) metadata.Remove(Key);
        else metadata[Key] = JsonSerializer.SerializeToElement(regions);
        return document with { Metadata = metadata.Count == 0 ? null : JsonSerializer.SerializeToElement(metadata) };
    }
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _regionsDocument;
    private GraphCommentRegion[]? _regions;

    /// <summary>Cache annotations only for the current immutable draft revision.</summary>
    internal GraphCommentRegion[]? CommentRegions()
    {
        if (!ReferenceEquals(_regionsDocument, Document)) { _regionsDocument = Document; _regions = GraphCommentRegions.Read(Document); }
        return _regions;
    }

    /// <summary>Create or edit one annotation with exactly one Undo step, leaving member nodes untouched.</summary>
    internal Guid SetCommentRegion(Guid? id, string title, string color, IEnumerable<Guid> members)
    {
        var regions = CommentRegions() ?? throw new InvalidOperationException(EditorLocalization.Get("GraphRegionInvalid"));
        var nodes = members.Distinct().Order().ToArray();
        if (!GraphCommentRegions.ValidTitle(title) || !GraphCommentRegions.Colors.Contains(color) ||
            nodes.Length is < 1 or > GraphCommentRegions.MaximumMembers || nodes.Any(n => Find(n) is null) ||
            (id is null && regions.Length >= GraphCommentRegions.Maximum))
            throw new InvalidOperationException(EditorLocalization.Get("GraphRegionInvalid"));
        var old = id.HasValue ? regions.SingleOrDefault(r => r.Id == id) ?? throw new InvalidOperationException(EditorLocalization.Get("GraphRegionInvalid")) : null;
        var value = new GraphCommentRegion(old?.Id ?? Guid.NewGuid(), title.Trim(), color, nodes);
        if (old is not null && old.Title == value.Title && old.Color == value.Color && old.Nodes.Order().SequenceEqual(nodes)) return value.Id;
        var edited = old is null ? regions.Append(value).ToArray() : regions.Select(r => r.Id == old.Id ? value : r).ToArray();
        Change(GraphCommentRegions.Write(Document, edited)); return value.Id;
    }

    /// <summary>Delete one region only; member nodes and all flow are preserved.</summary>
    internal void RemoveCommentRegion(Guid id)
    {
        var regions = CommentRegions() ?? throw new InvalidOperationException(EditorLocalization.Get("GraphRegionInvalid"));
        if (!regions.Any(r => r.Id == id)) throw new InvalidOperationException(EditorLocalization.Get("GraphRegionInvalid"));
        Change(GraphCommentRegions.Write(Document, regions.Where(r => r.Id != id).ToArray()));
    }
}
