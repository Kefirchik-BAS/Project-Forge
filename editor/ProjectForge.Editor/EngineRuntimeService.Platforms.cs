using System.Runtime.InteropServices;
using Avalonia;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private sealed record Platform(ulong Handle, SceneBox2D Shape, ForgeTransform2D Start, int Ticks);
    private readonly Dictionary<Guid, Platform> _platforms = new();
    private long _platformTick;

    /// <summary>Expose authored endpoints in world space for F8, independent of the current phase.</summary>
    internal (Point Start, Point End)? PlatformRoute(Guid id)
    {
        if (!_platforms.TryGetValue(id, out var p)) return null;
        Point start = new(p.Start.PositionX, p.Start.PositionY);
        return (start, start + new Vector(p.Shape.TravelX, p.Shape.TravelY));
    }

    /// <summary>Read the solver position so numerical error cannot accumulate over round trips.</summary>
    private Vector PlatformPosition(Platform p)
    {
        var pose = new ForgeAbiTransform2D { StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>() };
        ThrowIfFailed(ForgeNative.GetEntityTransform2D(_engine, _world, p.Handle, ref pose), "Platform pose");
        return new Vector(pose.PositionX, pose.PositionY);
    }

    /// <summary>Move by velocity, preserving contact response. Ease in and out at both ends.</summary>
    private void DrivePlatforms()
    {
        foreach (var p in _platforms.Values)
        {
            long phase = (_platformTick + 1) % (2 * p.Ticks);
            double fraction = (1 - Math.Cos(Math.PI * phase / p.Ticks)) * 0.5;
            var target = new Vector(p.Start.PositionX + fraction * p.Shape.TravelX,
                p.Start.PositionY + fraction * p.Shape.TravelY);
            var velocity = (target - PlatformPosition(p)) * (60.0 / UnitsPerMetre);
            ThrowIfFailed(ForgeNative.SetPhysicsVelocity2D(_engine, _world, p.Handle,
                (float)velocity.X, (float)velocity.Y), "Platform velocity");
        }
    }

    /// <summary>Probe the moving support at its live location and compare relative vertical speed.</summary>
    private bool PlatformFooting(int direction, float playerY)
    {
        foreach (var p in _platforms.Values)
        {
            if (!_playerShape.CanCollide(p.Shape)) continue;
            var state = new BodyState { Size = (uint)Marshal.SizeOf<BodyState>() };
            ThrowIfFailed(ForgeNative.GetPhysicsBodyState2D(_engine, _world, p.Handle, ref state), "Platform state");
            if (direction * (playerY - state.Y) < -0.15f) continue;
            var pos = PlatformPosition(p);
            var parts = p.Shape.Parts(p.Start with { PositionX = pos.X, PositionY = pos.Y });
            var index = parts.Length > 16 ? new CollisionIndex(parts) : null;
            if (HasFooting(direction, parts, index)) return true;
        }
        return false;
    }
}
