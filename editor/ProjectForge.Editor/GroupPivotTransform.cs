namespace ProjectForge.Editor;

/// <summary>Uniform 2D transform around the shared midpoint of selected object origins.</summary>
internal readonly record struct GroupPivotTransform(double MoveX, double MoveY, double AngleDegrees, double Scale)
{
    /// <summary>Use the bounding rectangle of origins, independent of sprites, camera or render order.</summary>
    internal static (double X, double Y) Center(IReadOnlyList<ForgeTransform2D> poses) =>
        (poses.Min(p => p.PositionX) / 2 + poses.Max(p => p.PositionX) / 2,
         poses.Min(p => p.PositionY) / 2 + poses.Max(p => p.PositionY) / 2);

    /// <summary>Return exact right-angle rotations and reduce large finite angles before trig evaluation.</summary>
    private static (double Sin, double Cos) Rotation(double angle) => Math.IEEERemainder(angle, 360) switch
    {
        0 => (0, 1),
        90 => (1, 0),
        -90 => (-1, 0),
        180 or -180 => (0, -1),
        var reduced => Math.SinCos(reduced * Math.PI / 180)
    };

    /// <summary>Scale positions about the center, rotate in the viewport convention, then translate; reject invalid final poses.</summary>
    internal bool TryApply(ForgeTransform2D pose, (double X, double Y) center, out ForgeTransform2D next)
    {
        next = pose;
        if (!double.IsFinite(MoveX) || !double.IsFinite(MoveY) || !double.IsFinite(AngleDegrees) ||
            !double.IsFinite(Scale) || Scale <= 0 || !double.IsFinite(center.X) || !double.IsFinite(center.Y))
            return false;
        var (sin, cos) = Rotation(AngleDegrees);
        double x = pose.PositionX, y = pose.PositionY;
        // A translation or whole-turn rotation alone must not round otherwise unchanged coordinates.
        if (Scale != 1 || sin != 0 || cos != 1)
        {
            double dx = (x - center.X) * Scale, dy = (y - center.Y) * Scale;
            x = center.X + dx * cos - dy * sin;
            y = center.Y + dx * sin + dy * cos;
        }
        next = new ForgeTransform2D(x + MoveX, y + MoveY, pose.RotationDegrees + AngleDegrees,
            pose.ScaleX * Scale, pose.ScaleY * Scale);
        return InspectorTransformRules.IsValid(next);
    }
}
