using System;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>
/// Reads and writes the versioned forge.sprite2d scene component and validates project-relative asset paths.
/// </summary>
public static class ForgeSceneSprite2D
{
    private const string ComponentTypeId = "forge.sprite2d";

    /// <summary>
    /// Returns the asset path stored by a sprite component, or null when the entity has no sprite.
    /// </summary>
    public static string? ReadAssetPath(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(candidate => candidate.TypeId == ComponentTypeId);
        if (component is null || !component.Data.TryGetValue("asset_path", out var value))
        {
            return null;
        }

        return value switch
        {
            string path => path,
            JsonElement json when json.ValueKind == JsonValueKind.String => json.GetString(),
            _ => null
        };
    }

    /// <summary>
    /// Replaces the entity's sprite component with a reference to a validated project-local image.
    /// </summary>
    public static ForgeSceneEntity Write(ForgeSceneEntity entity, string assetPath)
    {
        if (!IsValidAssetPath(assetPath))
        {
            throw new ArgumentException("Sprite assets must be PNG or JPEG files under Assets/Sprites.", nameof(assetPath));
        }

        var component = new ForgeSceneComponent
        {
            TypeId = ComponentTypeId,
            SchemaVersion = 1,
            Data = new()
            {
                ["asset_path"] = assetPath.Replace('\\', '/')
            }
        };

        return entity with
        {
            Components = entity.Components
                .Where(candidate => candidate.TypeId != ComponentTypeId && candidate.TypeId != SceneSpriteRegion.TypeId)
                .Append(component)
                .ToArray()
        };
    }

    /// <summary>Removes only the sprite component; the asset file and other components remain untouched.</summary>
    public static ForgeSceneEntity Remove(ForgeSceneEntity entity) =>
        entity with { Components = entity.Components.Where(candidate => candidate.TypeId != ComponentTypeId && candidate.TypeId != SceneSpriteRegion.TypeId).ToArray() };

    /// <summary>
    /// Verifies that an asset reference is a relative PNG/JPEG path confined to Assets/Sprites.
    /// </summary>
    public static bool IsValidAssetPath(string? assetPath)
    {
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            return false;
        }

        // Preserve the existing slash normalization and exact ordinal project prefix.
        // On normal authored paths Replace returns the same string, and segment/extension
        // validation needs no split array or substring allocations.
        var normalized = assetPath.Replace('\\', '/').AsSpan();
        const string prefix = "Assets/Sprites/";
        if (!normalized.StartsWith(prefix, StringComparison.Ordinal) || normalized.Contains(':'))
            return false;

        var remaining = normalized[prefix.Length..];
        while (true)
        {
            int slash = remaining.IndexOf('/');
            var segment = slash < 0 ? remaining : remaining[..slash];
            if (segment.IsEmpty || segment.SequenceEqual(".") || segment.SequenceEqual(".."))
                return false;
            if (slash < 0) break;
            remaining = remaining[(slash + 1)..];
        }

        var extension = Path.GetExtension(normalized);
        return extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
               extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase);
    }
}
