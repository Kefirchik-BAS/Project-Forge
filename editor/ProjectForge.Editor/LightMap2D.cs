using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Current world-space source; camera and parallax do not mutate authored light parameters.</summary>
internal readonly record struct LightSource2D(double X, double Y, PointLight2D Settings, double RotationDegrees = 0);

/// <summary>
/// Generates one bounded, reusable straight RGBA screen-space overlay. This is an ambient darkness and
/// radial/directional colored glow pass with sprite silhouettes and optional rectangular occluders, not a physical normal-map renderer.
/// </summary>
internal sealed class LightMap2D
{
    internal const int Width = 160, Height = 100;
    private Rect _view;
    private int _ambient = -1;
    private LightSource2D[] _sources = [];
    private ShadowCaster2D[] _casters = [];
    private byte[]? _pixels, _uniformPixels;
    private int _uniformAmbient = -1;
    internal int PixelWidth { get; private set; } = Width;
    internal int PixelHeight { get; private set; } = Height;
    private double[] _sampleX = new double[Width], _sampleY = new double[Height];
    private PixelTotals[]? _totals;
    // Keep only current and previous active sprite/light pairs, bounded by the existing authored scene budgets.
    private readonly record struct SpriteRayKey(ShadowCaster2D Caster,double X,double Y,int Radius);
    private Dictionary<SpriteRayKey,ShadowRayBox2D?> _spriteRays=new(),_nextSpriteRays=new();

    private struct PixelTotals
    {
        internal double Illumination, TintWeight, Red, Green, Blue;
    }

    /// <summary>Returns the same immutable pixel buffer for an unchanged camera, ambient and active source set.</summary>
    internal byte[]? Get(Rect view, int ambient, LightSource2D[] sources, ShadowCaster2D[]? casters = null)
    {
        casters ??= [];
        if (ambient is < 0 or > 100 || !double.IsFinite(view.X) || !double.IsFinite(view.Y) ||
            !double.IsFinite(view.Width) || !double.IsFinite(view.Height) || view.Width <= 0 ||
            view.Height <= 0 || sources.Length > SceneLighting2D.Limit ||
            sources.Any(s => !s.Settings.IsValid || !double.IsFinite(s.X) || !double.IsFinite(s.Y) || !double.IsFinite(s.RotationDegrees)) ||
            casters.Length > SceneShadow2D.Limit || casters.Any(c => !c.IsValid))
            throw new ArgumentOutOfRangeException(nameof(view), "Invalid light map input.");
        if (_ambient == ambient && _view == view && _sources.SequenceEqual(sources) && _casters.SequenceEqual(casters)) return _pixels;
        _ambient = ambient; _view = view; _sources = sources.ToArray(); _casters = casters.ToArray();
        _nextSpriteRays.Clear();
        bool anySource=sources.Any(s=>CanAffect(s.Settings,ambient));
        // A shared mask uses the highest active authored quality; all channels stay in one ordered compositing pass.
        int quality=anySource?Math.Max(sources.Where(s=>CanAffect(s.Settings,ambient)).Max(s=>s.Settings.Quality),
            casters.Length==0?0:casters.Max(c=>c.Quality)):0;
        int width=quality switch{1=>240,2=>320,3=>480,_=>Width};
        int height=quality switch{1=>150,2=>200,3=>300,_=>Height};
        if(width!=PixelWidth||height!=PixelHeight)
        {
            PixelWidth=width;PixelHeight=height;_sampleX=new double[width];_sampleY=new double[height];
            _totals=null;_uniformPixels=null;_uniformAmbient=-1;
        }
        if(!anySource){_spriteRays.Clear();return _pixels=Uniform(ambient);}

        // Sample coordinates use exactly the same ordering of floating-point operations as the original raster.
        for (int x = 0; x < PixelWidth; x++) _sampleX[x] = view.X + (x + .5) * view.Width / PixelWidth;
        for (int y = 0; y < PixelHeight; y++) _sampleY[y] = view.Y + (y + .5) * view.Height / PixelHeight;
        bool active = false;
        foreach (var source in sources)
        {
            var s = source.Settings;
            if (!CanAffect(s, ambient)) continue;
            // Binary-search monotonic sample centers, not projected integer estimates, including degenerate
            // floating-point duplicates. An off-screen disk never allocates a blocker array.
            int left = LowerBound(_sampleX, source.X - s.Radius), right = UpperBound(_sampleX, source.X + s.Radius);
            int top = LowerBound(_sampleY, source.Y - s.Radius), bottom = UpperBound(_sampleY, source.Y + s.Radius);
            if (left == right || top == bottom) continue;
            if (!active)
            {
                _totals ??= new PixelTotals[PixelWidth * PixelHeight];
                Array.Clear(_totals);
                active = true;
            }
            Accumulate(source, casters, left, right, top, bottom);
        }
        if (!active){_spriteRays.Clear();return _pixels = Uniform(ambient);}

        var pixels = new byte[PixelWidth * PixelHeight * 4];
        // Unlit pixels already have the exact ambient color; avoid per-pixel arithmetic there.
        Uniform(ambient)?.CopyTo(pixels, 0);
        for (int i = 0; i < _totals!.Length; i++)
        {
            ref readonly var total = ref _totals[i];
            if (total.Illumination == 0) continue;
            double dark = (1 - ambient / 100.0) * (1 - Math.Min(1, total.Illumination));
            double glow = Math.Min(.5, total.TintWeight * .5);
            double alpha = dark * (1 - glow) + glow;
            int index = i * 4;
            if (alpha > 0 && total.TintWeight > 0)
            {
                double coefficient = glow / (alpha * total.TintWeight);
                pixels[index] = Byte(total.Red * coefficient);
                pixels[index + 1] = Byte(total.Green * coefficient);
                pixels[index + 2] = Byte(total.Blue * coefficient);
            }
            pixels[index + 3] = Byte(alpha * 255);
        }
        (_spriteRays,_nextSpriteRays)=(_nextSpriteRays,_spriteRays);_nextSpriteRays.Clear();
        return _pixels = pixels;
    }

    /// <summary>At full ambient, only a nonzero tint can contribute; zero intensity contributes nowhere.</summary>
    private static bool CanAffect(PointLight2D s, int ambient) => s.Intensity != 0 && (ambient != 100 || s.Tint != 0);

    /// <summary>Uniform ambient is independent of viewport, shadows and off-screen sources.</summary>
    private byte[]? Uniform(int ambient)
    {
        if (ambient == 100) return null;
        if (_uniformAmbient == ambient && _uniformPixels is not null) return _uniformPixels;
        byte alpha = Byte((1 - ambient / 100.0) * 255);
        byte[] pixels = new byte[PixelWidth * PixelHeight * 4];
        for (int i = 3; i < pixels.Length; i += 4) pixels[i] = alpha;
        _uniformAmbient = ambient;
        return _uniformPixels = pixels;
    }

    /// <summary>Reuse a sprite's angular mask when only the viewport changes.</summary>
    private ShadowRayBox2D? PrepareBlocker(ShadowCaster2D caster,LightSource2D source)
    {
        if(caster.Mask is null)return caster.ForLight(source); // unchanged exact rectangle path
        var key=new SpriteRayKey(caster,source.X,source.Y,source.Settings.Radius);
        if(!_nextSpriteRays.TryGetValue(key,out var result))
        {
            if(!_spriteRays.TryGetValue(key,out result))result=caster.ForLight(source);
            _nextSpriteRays.Add(key,result);
        }
        return result;
    }

    /// <summary>Rasterize one light only inside its conservative screen rectangle, retaining authored source order.</summary>
    private void Accumulate(LightSource2D source, ShadowCaster2D[] casters, int left, int right, int top, int bottom)
    {
        var s = source.Settings;
        var blockers = casters.Length == 0 ? [] : casters.Select(caster => PrepareBlocker(caster,source))
            .Where(item => item.HasValue).Select(item => item!.Value).ToArray();
        double radiusSquared = (double)s.Radius * s.Radius;
        int red = (s.Rgb >> 16) & 255, green = (s.Rgb >> 8) & 255, blue = s.Rgb & 255;
        bool directional = s.ConeDegrees < 360;
        double directionX = 0, directionY = 0, outerCos = 0, innerCos = 0;
        if (directional)
        {
            double angle = source.RotationDegrees % 360 * Math.PI / 180;
            double half = s.ConeDegrees * Math.PI / 360;
            directionX = Math.Cos(angle); directionY = Math.Sin(angle);
            outerCos = Math.Cos(half); innerCos = Math.Cos(half * .8);
        }
        for (int y = top; y < bottom; y++)
        {
            double wy = _sampleY[y], dy = wy - source.Y;
            for (int x = left; x < right; x++)
            {
                double wx = _sampleX[x], dx = wx - source.X;
                double squared = dx * dx + dy * dy;
                double fall = 1 - squared / radiusSquared;
                if (fall <= 0) continue;
                double angular = 1;
                if (directional && squared > 0)
                {
                    double cosine = (dx * directionX + dy * directionY) / Math.Sqrt(squared);
                    if (cosine <= outerCos) continue;
                    if (cosine < innerCos)
                    {
                        // Smooth penumbra over the outer 20% of the half-angle; radial lights retain their exact hot path.
                        double t = (cosine - outerCos) / (innerCos - outerCos);
                        angular = t * t * (3 - 2 * t);
                    }
                }
                double transmission=1;
                // Rectangular quality zero retains the exact binary ray test; masked sprites preserve alpha coverage.
                for(int i=0;i<blockers.Length;i++)
                {
                    if(blockers[i].SpriteMap is null&&blockers[i].Feather<=0)
                    {
                        if(blockers[i].Blocks(wx,wy)){transmission=0;break;}
                    }
                    else
                    {
                        transmission*=blockers[i].Transmission(wx,wy);
                        if(transmission<=0)break;
                    }
                }
                if (transmission<=0) continue;
                double strength = fall * fall * s.Intensity / 100;
                if(transmission!=1)strength*=transmission;
                if (directional) strength *= angular;
                double tint = strength * s.Tint / 100;
                ref var total = ref _totals![y * PixelWidth + x];
                total.Illumination += strength;
                total.TintWeight += tint;
                total.Red += tint * red;
                total.Green += tint * green;
                total.Blue += tint * blue;
            }
        }
    }

    /// <summary>Index of the first sample at or above the source's minimum world coordinate.</summary>
    private static int LowerBound(double[] samples, double coordinate)
    {
        int lo = 0, hi = samples.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (samples[mid] < coordinate) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>Index after the last sample at or below the source's maximum world coordinate.</summary>
    private static int UpperBound(double[] samples, double coordinate)
    {
        int lo = 0, hi = samples.Length;
        while (lo < hi)
        {
            int mid = lo + (hi - lo) / 2;
            if (samples[mid] <= coordinate) lo = mid + 1; else hi = mid;
        }
        return lo;
    }

    /// <summary>Converts a bounded channel using deterministic rounding.</summary>
    private static byte Byte(double value) => (byte)Math.Clamp(Math.Round(value), 0, 255);
}
