namespace ProjectForge.GameSdk;

/// <summary>Signed scene tile coordinate; its world centre is coordinate multiplied by the returned cell size.</summary>
public readonly record struct TileNavigationCell(int X, int Y);

/// <summary>Explicit rectangular search area, independent of the visible editor page or camera.</summary>
public readonly record struct TileNavigationQuery2D(TileNavigationCell Origin, int Width, int Height,
    TileNavigationCell Start, TileNavigationCell Goal)
{
    /// <summary>Maximum width or height of the search rectangle.</summary>
    public const int MaxDimension = 128;
    /// <summary>Maximum number of cells searched or returned.</summary>
    public const int MaxCells = MaxDimension * MaxDimension;

    /// <summary>Check dimensions and signed coordinate overflow; endpoints outside the area are completed misses.</summary>
    public bool IsValid => Width is >= 1 and <= MaxDimension && Height is >= 1 and <= MaxDimension &&
        (long)Origin.X + Width - 1 <= int.MaxValue && (long)Origin.Y + Height - 1 <= int.MaxValue;

    /// <summary>Determine whether a cell belongs to this explicitly bounded search area.</summary>
    public bool Contains(TileNavigationCell cell) => (long)cell.X - Origin.X >= 0 && (long)cell.X - Origin.X < Width &&
        (long)cell.Y - Origin.Y >= 0 && (long)cell.Y - Origin.Y < Height;
}

/// <summary>Completed misses are distinct from an unavailable runtime.</summary>
public enum TileNavigationStatus
{
    /// <summary>The query could not be completed.</summary>
    Unavailable,
    /// <summary>A complete shortest path was found.</summary>
    Found,
    /// <summary>At least one endpoint is outside the search rectangle.</summary>
    OutsideBounds,
    /// <summary>The starting cell is blocked.</summary>
    BlockedStart,
    /// <summary>The goal cell is blocked.</summary>
    BlockedGoal,
    /// <summary>No walkable path connects the endpoints within the rectangle.</summary>
    Unreachable
}

/// <summary>RequiredCount includes both route endpoints if found; other completed results require no cells.</summary>
public readonly record struct TileNavigationInfo(TileNavigationStatus Status, int CellSize, int RequiredCount, int Explored);
