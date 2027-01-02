using System.Text.Json;
using System.Text.Json.Serialization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Gameplay;

/// <summary>A versioned, bounded gameplay checkpoint. It is not a serialized native World or a project edit.</summary>
public sealed record CheckpointSave
{
    public required string Format { get; init; }
    public required int Version { get; init; }
    public required Guid ProjectId { get; init; }
    public required Guid SceneId { get; init; }
    public required Guid PlayerId { get; init; }
    public required Guid ZoneId { get; init; }
    public required double X { get; init; }
    public required double Y { get; init; }
    public required Guid[] Collected { get; init; }
    public required Guid[] UsedHealing { get; init; }
    public required SavedSessionValue[] Session { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? Health { get; init; }
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public SavedWorldObject[]? WorldObjects {get;init;}
}

/// <summary>One opt-in sprite state, uniquely identified by scene and entity UUID.</summary>
public sealed record SavedWorldObject
{
    public required Guid SceneId {get;init;}
    public required Guid EntityId {get;init;}
    public required double X {get;init;}
    public required double Y {get;init;}
    public required bool Visible {get;init;}
}

/// <summary>One committed Int32 slot, with no executable or filesystem payload.</summary>
public sealed record SavedSessionValue
{
    public required string Key { get; init; }
    public required int Value { get; init; }
}

/// <summary>Strict checkpoint data contract, independent of the editor and native engine.</summary>
public static class CheckpointSaveCodec
{
    public const string Format = "forge-checkpoint";
    public const int Version = 1; // Legacy full-health checkpoints remain byte compatible.
    public const int HealthVersion = 2;
    public const int WorldVersion = 3, MaxWorldObjects = 128;
    public const int MaxBytes = 512 * 1024;
    public const int MaxPickups = 4096;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };

    /// <summary>Rejects missing, nonfinite, duplicated, oversized or wrong-project state.</summary>
    public static void Validate(CheckpointSave save, Guid project)
    {
        ArgumentNullException.ThrowIfNull(save);
        static bool ValidIds(Guid[]? ids) => ids is { Length: <= MaxPickups } &&
            ids.All(id => id != Guid.Empty) && ids.Distinct().Count() == ids.Length;
        if (save.Format != Format || !(save.Version == Version && save.Health is null && save.WorldObjects is null ||
               save.Version == HealthVersion && save.Health is >=1 and <=100 && save.WorldObjects is null ||
               save.Version == WorldVersion && (save.Health is null or >=1 and <=100) && save.WorldObjects is { Length: >0 and <=MaxWorldObjects }) || project == Guid.Empty || save.ProjectId != project ||
            save.SceneId == Guid.Empty || save.PlayerId == Guid.Empty || save.ZoneId == Guid.Empty ||
            save.PlayerId == save.ZoneId || !double.IsFinite(save.X) || !double.IsFinite(save.Y) ||
            Math.Abs(save.X) > 10000 || Math.Abs(save.Y) > 10000 ||
            !ValidIds(save.Collected) || !ValidIds(save.UsedHealing) ||
            save.Collected.Intersect(save.UsedHealing).Any() ||
            save.Collected.Contains(save.PlayerId) || save.Collected.Contains(save.ZoneId) ||
            save.UsedHealing.Contains(save.PlayerId) || save.UsedHealing.Contains(save.ZoneId) ||
            save.Session is null || save.Session.Length > GraphSessionState.MaxKeys ||
            save.Session.Any(value => value is null || !GraphSessionState.IsValidKey(value.Key)) ||
            save.Session.Select(value => value.Key).Distinct(StringComparer.Ordinal).Count() != save.Session.Length ||
            save.WorldObjects is {} objects && (objects.Any(o=>o is null || o.SceneId==Guid.Empty || o.EntityId==Guid.Empty ||
                o.SceneId==save.SceneId&&(o.EntityId==save.PlayerId||o.EntityId==save.ZoneId||save.Collected.Contains(o.EntityId)||save.UsedHealing.Contains(o.EntityId)) ||
                !double.IsFinite(o.X)||!double.IsFinite(o.Y)||Math.Abs(o.X)>10000||Math.Abs(o.Y)>10000)||
                objects.Select(o=>(o.SceneId,o.EntityId)).Distinct().Count()!=objects.Length))
            throw new InvalidDataException("Invalid checkpoint save.");
    }

    /// <summary>Rejects duplicate JSON names even where a general JSON parser would take the final value.</summary>
    private static void RejectDuplicateNames(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate checkpoint JSON property.");
                RejectDuplicateNames(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (var item in element.EnumerateArray()) RejectDuplicateNames(item);
    }

    /// <summary>Reads a strict size-limited byte snapshot; no partial or cross-project state is returned.</summary>
    public static CheckpointSave Decode(ReadOnlyMemory<byte> bytes, Guid project)
    {
        if (bytes.Length is < 1 or > MaxBytes) throw new InvalidDataException("Checkpoint size limit.");
        try
        {
            using var json = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 8 });
            RejectDuplicateNames(json.RootElement);
            var save = json.RootElement.Deserialize<CheckpointSave>(Options) ??
                throw new InvalidDataException("Empty checkpoint.");
            Validate(save, project);
            if(save.Version==Version && json.RootElement.TryGetProperty("health",out _))
                throw new InvalidDataException("Legacy checkpoint does not contain health.");
            if(save.Version!=WorldVersion&&json.RootElement.TryGetProperty("world_objects",out _))
                throw new InvalidDataException("Legacy checkpoint does not contain world objects.");
            return save;
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid checkpoint JSON.", error); }
    }

    /// <summary>Serializes only validated state, enforcing the same read limit.</summary>
    public static byte[] Encode(CheckpointSave save, Guid project)
    {
        Validate(save, project);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(save, Options);
        if (bytes.Length > MaxBytes) throw new InvalidDataException("Checkpoint size limit.");
        return bytes;
    }
}
