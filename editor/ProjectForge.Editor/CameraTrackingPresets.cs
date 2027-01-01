using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Ready tracking drafts, deliberately independent of the scene's zoom and optional limits.</summary>
internal static class CameraTrackingPresets
{
    internal sealed record Entry(string Id, CameraProfile Tracking)
    {
        public override string ToString()=>EditorLocalization.Get("CameraShelf-"+Id);
    }
    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]{
        new("exact",default),
        new("soft",new(0,0,24,24,.16)),
        new("platform",new(0,-48,96,64,.12)),
        new("topdown",new(0,0,80,80,.22)),
        new("look-right",new(160,0,80,40,.12)),
        new("look-left",new(-160,0,80,40,.12)),
        new("look-up",new(0,-120,48,100,.15)),
        new("look-down",new(0,120,48,100,.15)),
        new("wide",new(0,0,260,150,.25)),
        new("vertical",new(0,-24,36,180,.12)),
        new("cinematic",new(0,0,0,0,.65)),
        new("fast",new(0,0,8,8,.04))
    });

    /// <summary>Carry the draft world edges forward, replacing only the five follow parameters.</summary>
    internal static CameraProfile Combine(CameraProfile template, CameraProfile bounds) =>
        template with {Limited=bounds.Limited,Left=bounds.Left,Top=bounds.Top,Right=bounds.Right,Bottom=bounds.Bottom};

    /// <summary>Sample exactly the engine tracking function on a small, deterministic interactive path.</summary>
    internal static (Point Target,Point Center)[] Sample(CameraProfile profile,Point origin,Size viewport,double zoom,int path)
    {
        const int steps=60;
        var samples=new (Point Target,Point Center)[steps+1];
        Point? previous=null;
        for(int i=0;i<=steps;i++)
        {
            double t=i/(double)steps;
            var target=path switch
            {
                1=>new Point(origin.X+360*t,origin.Y-220*Math.Sin(t*Math.PI)),
                2=>new Point(origin.X+180*Math.Sin(2*Math.PI*t),origin.Y+120*(1-Math.Cos(2*Math.PI*t))),
                _=>new Point(origin.X+(t<=.5?480*t:480*(1-t)),origin.Y)
            };
            var center=profile.Track(target,previous,viewport,zoom,1d/30);
            samples[i]=(target,center);previous=center;
        }
        return samples;
    }
}
