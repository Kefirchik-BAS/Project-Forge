using Avalonia;
using System.Text.Json.Serialization;

namespace ProjectForge.Editor;

/// <summary>Local texture-axis reflection followed by clockwise quarter turns about a tile's centre.</summary>
internal readonly record struct TileOrientation(
    [property:JsonRequired] int QuarterTurns,
    [property:JsonRequired] bool FlipX,
    [property:JsonRequired] bool FlipY)
{
    internal bool IsValid=>QuarterTurns is >=0 and <=3;
    internal bool IsMirrored=>FlipX||FlipY;
    internal float Degrees=>QuarterTurns*90;
    internal uint RegionFlags=>(FlipX?1u:0)|(FlipY?2u:0);

    /// <summary>Avalonia uses the same local reflection then clockwise transform as the native sprite batch.</summary>
    internal Matrix Around(Point centre)
    {
        if(!IsValid) throw new InvalidDataException("Invalid tile orientation.");
        return Matrix.CreateTranslation(-centre.X,-centre.Y)*
            Matrix.CreateScale(FlipX?-1:1,FlipY?-1:1)*
            Matrix.CreateRotation(QuarterTurns*Math.PI/2)*
            Matrix.CreateTranslation(centre.X,centre.Y);
    }
}
