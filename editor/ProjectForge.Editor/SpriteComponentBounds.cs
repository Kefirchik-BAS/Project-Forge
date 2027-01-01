using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Fit authored local shapes or world-space light reach to the same sprite basis the renderer uses.</summary>
internal static class SpriteComponentBounds
{
    internal static bool Valid(Size size) =>
        double.IsFinite(size.Width) && double.IsFinite(size.Height) &&
        size.Width is >= .1 and <= 20000 && size.Height is >= .1 and <= 20000;

    /// <summary>Cover the centered nominal geometry of every authored frame and atlas region, with one metadata
    /// read per exact source path. An unresolved frame rejects the whole fit rather than shrinking the result.</summary>
    internal static bool TryEnvelope(IEnumerable<SpriteFrameReference> frames,Func<string,PixelSize?> source,out Size basis)
    {
        basis=default;double width=0,height=0;
        var sizes=new Dictionary<string,PixelSize>(StringComparer.Ordinal);
        foreach(var frame in frames.Distinct())
        {
            if(!ForgeSceneSprite2D.IsValidAssetPath(frame.Path))return false;
            if(!sizes.TryGetValue(frame.Path,out var pixels))
            {
                if(source(frame.Path) is not {} actual||actual.Width<=0||actual.Height<=0)return false;
                sizes.Add(frame.Path,pixels=actual);
            }
            if(frame.Region is {} region&&!region.Fits(pixels))return false;
            var size=SpritePreviewGeometry.BaseSize(frame.Region is {} r?new PixelSize(r.Width,r.Height):pixels);
            if(!Valid(size))return false;
            width=Math.Max(width,size.Width);height=Math.Max(height,size.Height);
        }
        basis=new Size(width,height);
        return Valid(basis);
    }

    /// <summary>Retain mask cells, physics, trigger actions and filters; only geometry is replaced.</summary>
    internal static SceneBox2D Collider(SceneBox2D current, Size size) =>
        current with { Width = size.Width, Height = size.Height, OffsetX = 0, OffsetY = 0 };

    /// <summary>Light radius is a world-space value. Cover all four sprite corners even with nonuniform scale.</summary>
    internal static PointLight2D Light(PointLight2D current, Size size, ForgeTransform2D pose)
    {
        double x = size.Width * pose.ScaleX / 2, y = size.Height * pose.ScaleY / 2;
        return current with { Radius = (int)Math.Clamp(Math.Ceiling(Math.Sqrt(x*x + y*y)), 16, 2000) };
    }

    /// <summary>Shadow caster applies ECS scaling itself. Round outward to the valid integral local dimensions.</summary>
    internal static ShadowBox2D Shadow(ShadowBox2D current, Size size) =>
        current with { Width = (int)Math.Clamp(Math.Ceiling(size.Width), 4, 2000),
            Height = (int)Math.Clamp(Math.Ceiling(size.Height), 4, 2000), OffsetX = 0, OffsetY = 0 };
}
