using Avalonia;
using Avalonia.Media;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>One selected-sprite outline cache; the preview uses the same alpha cells as the light caster.</summary>
internal sealed class SpriteShadowGuide
{
    private WeakReference<Bitmap>? _bitmap;
    private TileSourceRect? _region;
    private int _quality = -1;
    private (Point A, Point B)[]? _lines;
    private bool _valid;

    /// <summary>Use canvas coordinates directly, avoiding shape stretch or bounds-origin translation.</summary>
    internal static Control Visual(StreamGeometry geometry,IBrush brush,Size viewport,string tag) =>
        new OutlineVisual(geometry,brush){Width=viewport.Width,Height=viewport.Height,Tag=tag,IsHitTestVisible=false};

    private sealed class OutlineVisual(StreamGeometry geometry,IBrush brush):Control
    {
        private readonly Pen _pen=new(brush,2);
        public override void Render(DrawingContext context)=>context.DrawGeometry(null,_pen,geometry);
    }

    /// <summary>Creates a non-filled silhouette (including holes), without retaining an old decoded sprite.</summary>
    internal StreamGeometry? Create(Bitmap bitmap, TileSourceRect? region, int quality,
        SceneSpritePresentation presentation, Func<double,double,Point> project)
    {
        // Limit the editor-only wire to 192 cells per side; game lighting uses the actual selected quality.
        quality=Math.Min(quality,1);
        if (_bitmap is null || !_bitmap.TryGetTarget(out var previous) || !ReferenceEquals(bitmap,previous) ||
            _region!=region || _quality!=quality)
        {
            _bitmap=new(bitmap); _region=region; _quality=quality; _lines=null; _valid=false;
            SpriteShadowMask? mask;
            try{mask=SpriteShadowMask.FromBitmap(bitmap,region,quality);}
            catch(ArgumentException){mask=null;}
            catch(InvalidOperationException){mask=null;}
            catch(NotSupportedException){mask=null;}
            if(mask is not null)
            {
                _valid=true;
                var lines=new List<(Point,Point)>();
                // Coalesce consecutive cell edges in each row and column; transparent holes stay open.
                for(int y=0;y<=mask.Height;y++)
                {
                    int start=-1;
                    for(int x=0;x<=mask.Width;x++)
                    {
                        bool edge=x<mask.Width&&mask.IsOpaque(x,y-1)!=mask.IsOpaque(x,y);
                        if(edge&&start<0)start=x;
                        else if(!edge&&start>=0)
                        { lines.Add((new(start/(double)mask.Width,y/(double)mask.Height),new(x/(double)mask.Width,y/(double)mask.Height)));start=-1; }
                    }
                }
                for(int x=0;x<=mask.Width;x++)
                {
                    int start=-1;
                    for(int y=0;y<=mask.Height;y++)
                    {
                        bool edge=y<mask.Height&&mask.IsOpaque(x-1,y)!=mask.IsOpaque(x,y);
                        if(edge&&start<0)start=y;
                        else if(!edge&&start>=0)
                        { lines.Add((new(x/(double)mask.Width,start/(double)mask.Height),new(x/(double)mask.Width,y/(double)mask.Height)));start=-1; }
                    }
                }
                _lines=lines.ToArray();
            }
        }
        if(!_valid||presentation.OpacityPercent==0)return null;
        var geometry=new StreamGeometry();
        Point Map(Point p)=>project(presentation.MirrorX?1-p.X:p.X,presentation.MirrorY?1-p.Y:p.Y);
        using(var path=geometry.Open())
        {
            foreach(var (a,b) in _lines!)
            {path.BeginFigure(Map(a),false);path.LineTo(Map(b));path.EndFigure(false);}
        }
        return geometry;
    }
}
