using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Restricts erasure to simple, fitted grid sprites matching the selected asset.</summary>
internal static class GridErasePolicy
{
    /// <summary>Collects all graph UUID strings conservatively, including unknown nested node properties.</summary>
    internal static HashSet<Guid> GraphReferences(ReadOnlyMemory<byte> bytes)
    {
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
        var result = new HashSet<Guid>();
        Collect(document.RootElement);
        return result;

        void Collect(JsonElement element)
        {
            switch (element.ValueKind)
            {
                case JsonValueKind.String:
                    if (Guid.TryParse(element.GetString(), out var id)) result.Add(id);
                    break;
                case JsonValueKind.Array:
                    foreach (var child in element.EnumerateArray()) Collect(child);
                    break;
                case JsonValueKind.Object:
                    foreach (var property in element.EnumerateObject())
                    {
                        if (Guid.TryParse(property.Name, out var keyId)) result.Add(keyId);
                        Collect(property.Value);
                    }
                    break;
            }
        }
    }

    /// <summary>Returns no more than one frontmost matching simple sprite per visited cell.</summary>
    internal static HashSet<Guid> Select(ForgeSceneManifest scene, string path, int step,
        GridSpriteGeometry geometry, IReadOnlyList<(int X, int Y)> cells, IReadOnlySet<Guid> protectedIds, TileSourceRect? region = null)
    {
        var excluded = protectedIds.ToHashSet();
        foreach (var entity in scene.Entities)
            if (entity.ParentId is Guid parent) excluded.Add(parent);
        if (ScenePlayer.Read(scene).Id is Guid player) excluded.Add(player);
        if (SceneCamera.Read(scene).Target is Guid camera) excluded.Add(camera);

        var remaining = cells.Select(cell => ((double)cell.X * step, (double)cell.Y * step)).ToHashSet();
        var result = new HashSet<Guid>();
        foreach (var entity in SceneSpritePresentation.DrawOrder(scene.Entities, SceneDepthSort.Read(scene)).Reverse())
        {
            if (ForgeSceneSprite2D.ReadAssetPath(entity) != path || SceneSpriteRegion.Read(entity) != region) continue;
            var t = ForgeSceneTransform2D.Read(entity);
            // Do not infer identity from a rounded coordinate: only exact placement origins qualify.
            if (!remaining.Contains((t.PositionX, t.PositionY)) || t.RotationDegrees != 0 ||
                !Near(t.ScaleX, geometry.Scale) || !Near(t.ScaleY, geometry.Scale)) continue;
            // Do not reach through a protected matching foreground sprite to delete one underneath it.
            remaining.Remove((t.PositionX, t.PositionY));
            if (excluded.Contains(entity.Id) || !entity.Enabled || entity.ParentId.HasValue ||
                entity.Components.Any(c => c.TypeId is not ("forge.transform2d" or "forge.sprite2d" or SceneBox2D.TypeId or SceneSpriteRegion.TypeId)))
                continue;
            if (SceneBox2D.Read(entity) is { } box &&
                (!Near(box.Width, geometry.Width) || !Near(box.Height, geometry.Height) ||
                 (box with { Width = geometry.Width, Height = geometry.Height }) != new SceneBox2D(geometry.Width, geometry.Height)))
                continue;
            result.Add(entity.Id);
        }
        return result;
    }

    /// <summary>Tolerates only insignificant floating-point round-trip differences.</summary>
    private static bool Near(double a, double b) => Math.Abs(a - b) <= 1e-8;
}
