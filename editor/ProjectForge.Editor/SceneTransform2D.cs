using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>
/// Stores the editable 2D position, rotation and scale of a scene object.
/// </summary>
public readonly record struct ForgeTransform2D(
    double PositionX,
    double PositionY,
    double RotationDegrees,
    double ScaleX,
    double ScaleY)
{
    /// <summary>
    /// Returns the default origin transform used for newly created scene objects.
    /// </summary>
    public static ForgeTransform2D Default => new(0, 0, 0, 1, 1);
}

/// <summary>
/// Reads and writes the versioned forge.transform2d scene component.
/// </summary>
public static class ForgeSceneTransform2D
{
    private const string ComponentTypeId = "forge.transform2d";

    /// <summary>
    /// Reads a scene object's 2D transform, returning identity values when the component is absent.
    /// </summary>
    public static ForgeTransform2D Read(ForgeSceneEntity entity)
    {
        var component = entity.Components.FirstOrDefault(candidate => candidate.TypeId == ComponentTypeId);
        if (component is null)
        {
            return ForgeTransform2D.Default;
        }

        return new ForgeTransform2D(
            ReadNumber(component.Data, "position_x", 0),
            ReadNumber(component.Data, "position_y", 0),
            ReadNumber(component.Data, "rotation_degrees", 0),
            ReadNumber(component.Data, "scale_x", 1),
            ReadNumber(component.Data, "scale_y", 1));
    }

    /// <summary>
    /// Replaces the object's transform component while preserving all unrelated components.
    /// </summary>
    public static ForgeSceneEntity Write(ForgeSceneEntity entity, ForgeTransform2D transform)
    {
        if (!double.IsFinite(transform.PositionX) ||
            !double.IsFinite(transform.PositionY) ||
            !double.IsFinite(transform.RotationDegrees) ||
            !double.IsFinite(transform.ScaleX) ||
            !double.IsFinite(transform.ScaleY) ||
            transform.ScaleX <= 0 ||
            transform.ScaleY <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(transform), "A 2D transform must contain finite values and positive scales.");
        }

        var transformComponent = new ForgeSceneComponent
        {
            TypeId = ComponentTypeId,
            SchemaVersion = 1,
            Data = new Dictionary<string, object?>
            {
                ["position_x"] = transform.PositionX,
                ["position_y"] = transform.PositionY,
                ["rotation_degrees"] = transform.RotationDegrees,
                ["scale_x"] = transform.ScaleX,
                ["scale_y"] = transform.ScaleY
            }
        };

        return entity with
        {
            Components = entity.Components
                .Where(component => component.TypeId != ComponentTypeId)
                .Append(transformComponent)
                .ToArray()
        };
    }

    /// <summary>
    /// Reads a numeric JSON component field from either a newly created CLR value or a deserialized JsonElement.
    /// </summary>
    private static double ReadNumber(
        IReadOnlyDictionary<string, object?> data,
        string key,
        double fallback)
    {
        if (!data.TryGetValue(key, out var value) || value is null)
        {
            return fallback;
        }

        if (value is JsonElement json && json.ValueKind == JsonValueKind.Number && json.TryGetDouble(out var parsed))
        {
            return parsed;
        }

        return value switch
        {
            double number => number,
            float number => number,
            int number => number,
            long number => number,
            decimal number => (double)number,
            _ => fallback
        };
    }
}
