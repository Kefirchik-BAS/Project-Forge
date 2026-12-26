namespace ProjectForge.Editor;

/// <summary>Immutable group-edit input with stable identity and exact authored pose.</summary>
internal sealed record GroupTransformTarget(Guid Id, string Name, ForgeTransform2D Pose);

/// <summary>Shared authored 2D transform limits and field access for single and group inspector edits.</summary>
internal static class InspectorTransformRules
{
    internal enum Field { PositionX, PositionY, Rotation, ScaleX, ScaleY }

    /// <summary>Require finite values and enforce the existing authored position and scale limits.</summary>
    internal static bool IsValid(Field field, double value) => double.IsFinite(value) && (field switch
    {
        Field.PositionX or Field.PositionY => Math.Abs(value) <= 10000,
        Field.ScaleX or Field.ScaleY => value is > 0 and <= 10,
        Field.Rotation => true,
        _ => false
    });

    /// <summary>Validate all five fields of a transform before writing any scene data.</summary>
    internal static bool IsValid(ForgeTransform2D value) =>
        IsValid(Field.PositionX, value.PositionX) && IsValid(Field.PositionY, value.PositionY) &&
        IsValid(Field.Rotation, value.RotationDegrees) && IsValid(Field.ScaleX, value.ScaleX) &&
        IsValid(Field.ScaleY, value.ScaleY);

    /// <summary>Read the selected field without formatting or rounding.</summary>
    internal static double Read(ForgeTransform2D pose, Field field) => field switch
    {
        Field.PositionX => pose.PositionX,
        Field.PositionY => pose.PositionY,
        Field.Rotation => pose.RotationDegrees,
        Field.ScaleX => pose.ScaleX,
        Field.ScaleY => pose.ScaleY,
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Change only the specified field of an immutable pose.</summary>
    internal static ForgeTransform2D With(ForgeTransform2D pose, Field field, double value) => field switch
    {
        Field.PositionX => pose with { PositionX = value },
        Field.PositionY => pose with { PositionY = value },
        Field.Rotation => pose with { RotationDegrees = value },
        Field.ScaleX => pose with { ScaleX = value },
        Field.ScaleY => pose with { ScaleY = value },
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };
}
