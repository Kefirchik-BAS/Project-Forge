using System.Text.Json;
using System.Text.Json.Serialization;

namespace ProjectForge.VisualLogic;

/// <summary>Versioned, UI-independent graph source. Unsupported node payloads remain readable as JSON.</summary>
public sealed record GraphDocument
{
    public required string Format { get; init; }
    public required int SchemaVersion { get; init; }
    public required Guid GraphId { get; init; }
    public required string Name { get; init; }
    public required GraphVariable[] Variables { get; init; }
    public required JsonElement[] Functions { get; init; }
    public required GraphEvent[] Events { get; init; }
    public required GraphNode[] Nodes { get; init; }
    public required GraphConnection[] Connections { get; init; }
    public required JsonElement[] ExposedParameters { get; init; }
    public JsonElement? Metadata { get; init; }
}

/// <summary>Stable graph variable declaration and an optional typed default.</summary>
public sealed record GraphVariable
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required string DataType { get; init; }
    public JsonElement? DefaultValue { get; init; }
    public bool? Exposed { get; init; }
}

/// <summary>Event entry point, using a local stable node UUID, not editor coordinates.</summary>
public sealed record GraphEvent
{
    public required Guid Id { get; init; }
    public required string EventTypeId { get; init; }
    public required string Name { get; init; }
    public required JsonElement[] PayloadParameters { get; init; }
    public required Guid EntryNodeId { get; init; }
}

/// <summary>Pure editor layout data; the compiler never uses it for execution order.</summary>
public sealed record GraphPosition
{
    public required double X { get; init; }
    public required double Y { get; init; }
}

/// <summary>Versioned graph node with an explicit port contract and uninterpreted source properties.</summary>
public sealed record GraphNode
{
    public required Guid Id { get; init; }
    public required string NodeTypeId { get; init; }
    public required int NodeVersion { get; init; }
    public required GraphPosition Position { get; init; }
    public required Dictionary<string, JsonElement> Properties { get; init; }
    public GraphPort[]? Ports { get; init; }
}

/// <summary>Stable named port, typed direction and cardinality.</summary>
public sealed record GraphPort
{
    public required string Id { get; init; }
    public required string Direction { get; init; }
    public required string DataType { get; init; }
    public string? Cardinality { get; init; }
    public JsonElement? DefaultValue { get; init; }
}

/// <summary>Connection between two graph-local node and port identities.</summary>
public sealed record GraphConnection
{
    public required Guid Id { get; init; }
    public required Guid FromNodeId { get; init; }
    public required string FromPortId { get; init; }
    public required Guid ToNodeId { get; init; }
    public required string ToPortId { get; init; }
}

/// <summary>Bounded serialization of forgeGraph v1. Compilation, not parsing, grants runtime execution.</summary>
public static class GraphJson
{
    public const int MaxBytes = 1024 * 1024;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        MaxDepth = 32,
        WriteIndented = true
    };

    /// <summary>Reads bounded UTF-8 data with the exact source contract; does not execute anything.</summary>
    public static GraphDocument Parse(ReadOnlySpan<byte> bytes)
    {
        if (bytes.Length is 0 or > MaxBytes) throw new InvalidDataException("Graph size is outside allowed limits.");
        // Reject ambiguous source fields before deserialization (including inside custom properties).
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 32 });
        var objects = new Stack<HashSet<string>>();
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.StartObject) objects.Push(new(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject) objects.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName && !objects.Peek().Add(reader.GetString()!))
                throw new JsonException("Duplicate graph property.");
        }
        return JsonSerializer.Deserialize<GraphDocument>(bytes, Options)
            ?? throw new InvalidDataException("Graph document is empty.");
    }

    /// <summary>Serializes a source graph, preserving unknown node property JSON without running it.</summary>
    public static byte[] Serialize(GraphDocument graph)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(graph, Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Graph size exceeds allowed limits.");
        return bytes;
    }
}
