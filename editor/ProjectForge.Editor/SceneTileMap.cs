using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;

namespace ProjectForge.Editor;

/// <summary>One occupied cell on an independent ordered visual layer of the scene.</summary>
internal sealed record TileCell([property: JsonRequired] int X, [property: JsonRequired] int Y, [property: JsonRequired] string AssetPath,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool Solid = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int Layer = 0,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TileSourceRect? Region = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] TileOrientation Orientation=default,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool AutoTerrain=false);

/// <summary>Immutable sparse tile layer, with bounded 16×16 chunk lookup independent of ECS entities.</summary>
internal sealed class SceneTileMap
{
    internal const string Key = "forge.tilemap2d";
    internal const int LayerCount = 4, ForegroundStart = 2;
    internal const int MaxAssetChars = 1_048_576, MaxCollisionRects = 512;
    internal const int MaxCells = 16384, ChunkSize = 16, MinCellSize = 8, MaxCellSize = 256;
    internal static SceneTileMap Empty { get; } = new(32, []);
    // Entity-only scene revisions preserve the settings dictionary and its immutable tile JSON.
    private static readonly ConditionalWeakTable<Dictionary<string, object?>, Cached> Cache = new();
    private sealed record Cached(JsonElement Raw, SceneTileMap Map);
    private static readonly JsonSerializerOptions Options = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };
    private sealed record Source([property: JsonRequired] int Version, [property: JsonRequired] int CellSize, [property: JsonRequired] TileCell[] Cells,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int? CollisionLayer = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] int? CollisionMask = null);
    private readonly Dictionary<(int X, int Y), TileCell[]> _chunks;
    // Same resident arrays as the dictionary; stable chunk row-major order for wide sparse views.
    private readonly KeyValuePair<(int X, int Y), TileCell[]>[] _residentChunks;
    private readonly HashSet<(int X,int Y)> _solidCells;
    internal int CellSize { get; }
    internal int CollisionLayer { get; }
    internal int CollisionMask { get; }
    internal IReadOnlyList<TileCell> Cells { get; }
    internal bool HasBackground { get; }
    internal bool HasForeground { get; }
    internal bool HasRegions { get; }
    internal bool HasMirrored { get; }
    internal bool HasOrientations { get; }
    internal Rect? WorldBounds { get; }
    internal IReadOnlyList<Rect> CollisionRects { get; }

    /// <summary>Validate bounded cells and exact unique coordinates; keep a deterministic serialized order.</summary>
    internal SceneTileMap(int cellSize, IEnumerable<TileCell> cells, int collisionLayer=1, int collisionMask=255)
    {
        if (cellSize is < MinCellSize or > MaxCellSize) throw new InvalidDataException("Tile map cell size must be 8–256.");
        if (collisionLayer is <1 or >8 || collisionMask is <0 or >255)
            throw new InvalidDataException("Tile map collision layer or mask is invalid.");
        CollisionLayer=collisionLayer;CollisionMask=collisionMask;
        var copy = cells.Take(MaxCells + 1).ToArray();
        if (copy.Length > MaxCells || copy.Any(cell => cell is null || cell.Layer is <0 or >=LayerCount || !ValidCell(cellSize, cell.X, cell.Y) ||
            !TileAutoTerrain.Valid(cell) || !cell.Orientation.IsValid || cell.Region is { IsValid: false } || cell.AssetPath is null || cell.AssetPath.Length>1024 || !ForgeSceneSprite2D.IsValidAssetPath(cell.AssetPath)) ||
            copy.Select(cell => (cell.Layer,cell.X, cell.Y)).Distinct().Count() != copy.Length ||
            copy.Sum(cell => (long)cell.AssetPath.Length) > MaxAssetChars)
            throw new InvalidDataException("Invalid, duplicate or oversized tile map cells.");
        CellSize = cellSize;
        var sorted = copy.Select(cell => cell with { AssetPath = cell.AssetPath.Replace('\\', '/') })
            .OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ThenBy(cell => cell.Layer).ToArray();
        Cells = Array.AsReadOnly(sorted);
        if(sorted.Any(c=>c.AutoTerrain))
        {
            var indexed=sorted.ToDictionary(c=>(c.Layer,c.X,c.Y));
            if(sorted.Any(c=>c.AutoTerrain&&TileAutoTerrain.Resolve(c,(x,y)=>indexed.GetValueOrDefault((c.Layer,x,y)))!=c))
                throw new InvalidDataException("Invalid automatic terrain adjacency.");
        }
        _solidCells=sorted.Where(cell=>cell.Solid).Select(cell=>(cell.X,cell.Y)).ToHashSet();
        HasBackground=sorted.Any(cell=>cell.Layer<ForegroundStart);
        HasForeground=sorted.Any(cell=>cell.Layer>=ForegroundStart);
        HasRegions=sorted.Any(cell=>cell.Region.HasValue);
        HasMirrored=sorted.Any(cell=>cell.Orientation.IsMirrored);
        HasOrientations=sorted.Any(cell=>cell.Orientation!=default);
        CollisionRects = Array.AsReadOnly(BuildCollisionRects(cellSize, sorted));
        _chunks = sorted.GroupBy(cell => (ChunkOf(cell.X), ChunkOf(cell.Y))).ToDictionary(group => group.Key, group => group.ToArray());
        _residentChunks = [];
        if (sorted.Length > 0)
        {
            int minX = sorted.Min(cell => cell.X), minY = sorted.Min(cell => cell.Y);
            int maxX = sorted.Max(cell => cell.X), maxY = sorted.Max(cell => cell.Y);
            double left = (minX - 0.5) * cellSize, top = (minY - 0.5) * cellSize;
            double right = (maxX + 0.5) * cellSize, bottom = (maxY + 0.5) * cellSize;
            WorldBounds = new Rect(left, top, right - left, bottom - top);

            // A clipped view cannot cover more than this map-wide chunk rectangle,
            // including the adjacent cells touching its extent. Dense maps can never
            // benefit from the resident scan: avoid its allocation and branch math.
            long mapCandidates = ((long)ChunkOf(maxX + 1) - ChunkOf(minX - 1) + 1) *
                ((long)ChunkOf(maxY + 1) - ChunkOf(minY - 1) + 1);
            if (mapCandidates > 2L * _chunks.Count)
                _residentChunks = _chunks.OrderBy(chunk => chunk.Key.Y).ThenBy(chunk => chunk.Key.X).ToArray();
        }
    }

    /// <summary>Read authored solidity across every visual layer, independent of physics filters.</summary>
    internal bool IsSolidCell(int x,int y)=>_solidCells.Contains((x,y));

    /// <summary>Cell centers and edges remain within the authored world's ±10000 range.</summary>
    internal static bool ValidCell(int size, int x, int y) => size is >= MinCellSize and <= MaxCellSize &&
        (Math.Abs((long)x) + 0.5) * size <= 10000 && (Math.Abs((long)y) + 0.5) * size <= 10000;

    /// <summary>Floor division, including negative cells on the opposite side of the origin.</summary>
    internal static int ChunkOf(int cell) => cell >= 0 ? cell / ChunkSize : (int)(((long)cell - ChunkSize + 1) / ChunkSize);

    /// <summary>Read a valid sparse layer; older scenes without this setting remain empty.</summary>
    internal static SceneTileMap Read(ForgeSceneManifest? scene)
    {
        var settings = scene?.Settings;
        if (settings is null || !settings.TryGetValue(Key, out var raw)) return Empty;
        if (raw is not JsonElement { ValueKind: JsonValueKind.Object } element) throw new InvalidDataException("Invalid tile map.");
        lock(Cache)
        {
            if (Cache.TryGetValue(settings,out var cached) && cached.Raw.Equals(element)) return cached.Map;
            var map=Decode(element);
            Cache.Remove(settings);
            Cache.Add(settings,new(element,map));
            return map;
        }
    }

    /// <summary>Decode only a versioned scene-local value; invalid data is never silently discarded.</summary>
    private static SceneTileMap Decode(JsonElement element)
    {
        if (!element.TryGetProperty("Cells",out var array) || array.ValueKind!=JsonValueKind.Array || array.GetArrayLength()>MaxCells)
            throw new InvalidDataException("Tile map cell limit exceeded or cells missing.");
        try
        {
            var source = element.Deserialize<Source>(Options);
            if (source is null || source.Version is not (1 or 2 or 3 or 4 or 5 or 6 or 7) || source.Cells is null ||
                (source.Version == 1 && source.Cells.Any(cell => cell is { Solid: true })) ||
                (source.Version<7 && source.Cells.Any(cell=>cell is {AutoTerrain:true})) ||
                (source.Version<6 && source.Cells.Any(cell=>cell is not null&&cell.Orientation!=default)) ||
                (source.Version<5 && source.Cells.Any(cell=>cell?.Region is not null)) ||
                (source.Version <4 && source.Cells.Any(cell => cell is { Layer: not 0 })) ||
                (source.Version<3 && (source.CollisionLayer.HasValue||source.CollisionMask.HasValue)) ||
                (source.Version>=3 && (!source.CollisionLayer.HasValue||!source.CollisionMask.HasValue))) throw new InvalidDataException("Unknown tile map version.");
            return new SceneTileMap(source.CellSize, source.Cells, source.CollisionLayer??1, source.CollisionMask??255);
        }
        catch (JsonException error) { throw new InvalidDataException("Invalid tile map.", error); }
    }

    /// <summary>Preserve other scene settings, and emit the immutable versioned layer as a single authored edit.</summary>
    internal ForgeSceneManifest Write(ForgeSceneManifest scene)
    {
        var settings = scene.Settings is null ? new Dictionary<string, object?>() : new(scene.Settings);
        bool customFilter=CollisionLayer!=1||CollisionMask!=255;
        if (Cells.Count == 0 && CellSize == Empty.CellSize && !customFilter) settings.Remove(Key);
        else
        {
            bool layered=Cells.Any(cell=>cell.Layer!=0);
            settings[Key] = JsonSerializer.SerializeToElement(new Source(Cells.Any(c=>c.AutoTerrain) ? 7 : HasOrientations ? 6 : HasRegions ? 5 : layered ? 4 : customFilter ? 3 : CollisionRects.Count == 0 ? 1 : 2,
                CellSize, Cells.ToArray(), customFilter||layered||HasRegions||HasOrientations?CollisionLayer:null,customFilter||layered||HasRegions||HasOrientations?CollisionMask:null), Options);
        }
        var result = scene with { Settings = settings };
        if (settings.TryGetValue(Key,out var value) && value is JsonElement raw)
            lock(Cache) Cache.Add(settings,new(raw,this));
        return result;
    }

    /// <summary>Merge touching solid cells into deterministic, disjoint axis-aligned rectangles, never fill holes.</summary>
    internal static Rect[] BuildCollisionRects(int cellSize, IEnumerable<TileCell> cells)
    {
        if (cellSize is < MinCellSize or > MaxCellSize)
            throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidSize"));
        var occupied = cells.Where(cell => cell.Solid).Select(cell => (cell.X,cell.Y)).ToHashSet();
        var result = new List<Rect>();
        foreach (var (x,y) in occupied.OrderBy(cell => cell.Y).ThenBy(cell => cell.X).ToArray())
        {
            if (!occupied.Contains((x,y))) continue;
            int right = x+1, bottom = y+1;
            while (occupied.Contains((right,y))) right++;
            while (Enumerable.Range(x,right-x).All(i => occupied.Contains((i,bottom)))) bottom++;
            for(int j=y;j<bottom;j++)
            for(int i=x;i<right;i++) occupied.Remove((i,j));
            if (result.Count >= MaxCollisionRects)
                throw new InvalidDataException(EditorLocalization.Get("TileMapCollisionLimit"));
            result.Add(new Rect((x-.5)*cellSize,(y-.5)*cellSize,(right-x)*cellSize,(bottom-y)*cellSize));
        }
        return result.ToArray();
    }

    /// <summary>One stable reference per asset, including references in negative chunks.</summary>
    internal IEnumerable<string> Assets => Cells.Select(cell => cell.AssetPath).Distinct(StringComparer.Ordinal);

    /// <summary>Reject missing or redirected tiles before launch/export, while retaining editor diagnostics.</summary>
    internal static void ValidateAssets(string directory, ForgeSceneManifest scene)
    {
        var map=Read(scene);
        foreach (var asset in map.Assets)
            if (ProjectSpritePath.Resolve(directory, asset) is null)
                throw new InvalidDataException(EditorLocalization.Get("SpriteUnavailable") + ": " + asset);
        foreach(var asset in map.InvalidRegionAssets(directory))
            throw new InvalidDataException(EditorLocalization.Get("TileRegionInvalid")+": "+asset);
    }

    /// <summary>Validate atlas bounds once per referenced source, without decoding full images.</summary>
    internal IEnumerable<string> InvalidRegionAssets(string directory)
    {
        foreach(var group in Cells.Where(cell=>cell.Region.HasValue).GroupBy(cell=>cell.AssetPath,StringComparer.Ordinal))
        {
            var path=ProjectSpritePath.Resolve(directory,group.Key);
            if(path is null) continue;
            bool valid=false;
            try
            {
                using var codec=SkiaSharp.SKCodec.Create(path);
                valid=codec is not null&&group.All(cell=>TileAutoTerrain.Fits(cell,new PixelSize(codec.Info.Width,codec.Info.Height)));
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException) {}
            if(!valid) yield return group.Key;
        }
    }

    /// <summary>Render only chunks intersecting the camera rectangle, then filter their actual cells.</summary>
    internal IEnumerable<TileCell> Visible(Rect world, bool? foreground = null)
    {
        if (Cells.Count == 0 || !double.IsFinite(world.X) || !double.IsFinite(world.Y) ||
            !double.IsFinite(world.Width) || !double.IsFinite(world.Height) || world.Width <= 0 || world.Height <= 0 ||
            WorldBounds is not Rect extent || !world.Intersects(extent)) yield break;
        // The intersection is bounded by the validated map, even with an arbitrarily distant camera.
        var left = Math.Max(world.X, extent.X);
        var top = Math.Max(world.Y, extent.Y);
        var right = Math.Min(world.Right, extent.Right);
        var bottom = Math.Min(world.Bottom, extent.Bottom);
        int x0 = (int)Math.Ceiling(left / CellSize - 0.5), x1 = (int)Math.Floor(right / CellSize + 0.5);
        int y0 = (int)Math.Ceiling(top / CellSize - 0.5), y1 = (int)Math.Floor(bottom / CellSize + 0.5);
        if (x0 > x1 || y0 > y1) yield break;
        int cx0 = ChunkOf(x0), cx1 = ChunkOf(x1), cy0 = ChunkOf(y0), cy1 = ChunkOf(y1);
        // Fit-all on a sparse 8-unit map can otherwise probe nearly 25,000
        // empty chunk addresses per layer. Visit resident chunks only when that
        // rectangle is substantially larger than the entire resident catalogue.
        // Narrow or dense views retain the original coordinate/dictionary traversal.
        if (_residentChunks.Length != 0 &&
            ((long)cx1 - cx0 + 1) * ((long)cy1 - cy0 + 1) > 2L * _residentChunks.Length)
        {
            foreach (var resident in _residentChunks)
            {
                if (resident.Key.X < cx0 || resident.Key.X > cx1 || resident.Key.Y < cy0 || resident.Key.Y > cy1) continue;
                // Identical cell bounds and layer filter to the dense path; resident
                // chunks and their cells keep the original Y/X and authored order.
                foreach (var cell in resident.Value)
                    if (cell.X >= x0 && cell.X <= x1 && cell.Y >= y0 && cell.Y <= y1 &&
                        (!foreground.HasValue || foreground.Value == (cell.Layer >= ForegroundStart))) yield return cell;
            }
            yield break;
        }

        for (int cy = cy0; cy <= cy1; cy++)
        for (int cx = cx0; cx <= cx1; cx++)
        {
            if (!_chunks.TryGetValue((cx, cy), out var chunk)) continue;
            foreach (var cell in chunk)
                if (cell.X >= x0 && cell.X <= x1 && cell.Y >= y0 && cell.Y <= y1 &&
                    (!foreground.HasValue || foreground.Value == (cell.Layer >= ForegroundStart))) yield return cell;
        }
    }

    /// <summary>Convert a known cell to world-centered geometry shared by both preview backends.</summary>
    internal Rect BoundsOf(TileCell cell) => new((cell.X-0.5)*CellSize,(cell.Y-0.5)*CellSize,CellSize,CellSize);
}
