using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>One read-only counter label with an exact existing shared key and stable proposed HUD identity.</summary>
internal sealed record HudInventoryCounter(Guid Id,string Key,string Caption);

internal static class HudInventoryCounters
{
    internal const int Maximum=8,CaptionLimit=24;
    private const double Width=300,Height=28,Gap=6,Margin=12,Font=16;
    private static readonly (double Width,double Height)[] Viewports=[(960,540),(640,420),(420,640),(1280,480)];

    /// <summary>Only actual authored public keys not already bound to another HUD element.</summary>
    internal static string[] AvailableKeys(HudDocument source,SceneSessionKeyUsage[] known)
    {
        var bound=source.Texts.Concat(source.Meters).Where(t=>t.Binding?.Source==HudValueSource.SessionInt)
            .Select(t=>t.Binding!.SessionKey).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return known.Select(k=>k.Key).Where(k=>CollectibleScriptSettings.IsCounterKey(k)&&!bound.Contains(k)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
    }

    /// <summary>Try a bounded contiguous corner stack without moving any existing element or obscuring it.</summary>
    internal static HudDocument? Create(HudDocument source,SceneSessionKeyUsage[] known,HudInventoryCounter[] counters,HudAnchor anchor)
    {
        if(counters.Length is <1 or >Maximum||source.Texts.Length+counters.Length>HudLayout.MaxTexts||
            anchor is not (HudAnchor.TopLeft or HudAnchor.TopRight or HudAnchor.BottomLeft or HudAnchor.BottomRight))return null;
        var available=AvailableKeys(source,known).ToHashSet(StringComparer.Ordinal);
        var ids=source.Texts.Concat(source.Images).Concat(source.Meters).Concat(source.Buttons).Select(e=>e.Id).ToHashSet();
        if(counters.Select(c=>c.Key).Distinct(StringComparer.Ordinal).Count()!=counters.Length||
            counters.Any(c=>c.Id==Guid.Empty||!ids.Add(c.Id)||!available.Contains(c.Key)||c.Caption is not {Length:>0 and <=CaptionLimit}||
                string.IsNullOrWhiteSpace(c.Caption)||c.Caption.Any(char.IsControl)))return null;
        double extent=counters.Length*Height+(counters.Length-1)*Gap;
        for(double top=Margin;top+extent<=HudLayout.ReferenceHeight-Margin;top+=Height+Gap)
        {
            var added=counters.Select((counter,index)=>new HudText{Id=counter.Id,Text=counter.Caption.TrimEnd()+": ",Anchor=anchor,
                OffsetX=Margin,OffsetY=top+index*(Height+Gap),Width=Width,Height=Height,FontSize=Font,Color="#A6E5FF",
                Binding=new HudBinding{Source=HudValueSource.SessionInt,SessionKey=counter.Key}}).ToArray();
            var candidate=source with{Texts=[..source.Texts,..added]};
            if(Viewports.All(view=>Fits(candidate,added,view.Width,view.Height)))return candidate;
        }
        return null;
    }

    /// <summary>Check conservative rotated bounding rectangles in reference, compact, tall and wide previews.</summary>
    private static bool Fits(HudDocument candidate,HudText[] added,double width,double height)
    {
        var placements=HudLayout.Arrange(candidate,width,height);
        var ids=added.Select(t=>t.Id).ToHashSet();
        static (double L,double T,double R,double B) Rect(HudPlacement p)
        {
            double angle=p.Element.Rotation*Math.PI/180;
            double w=Math.Abs(Math.Cos(angle))*p.Width+Math.Abs(Math.Sin(angle))*p.Height;
            double h=Math.Abs(Math.Sin(angle))*p.Width+Math.Abs(Math.Cos(angle))*p.Height;
            double x=p.X+p.Width/2,y=p.Y+p.Height/2;return(x-w/2,y-h/2,x+w/2,y+h/2);
        }
        var rectangles=placements.Select(p=>(Id:p.Element.Id,Box:Rect(p))).ToArray();
        foreach(var a in rectangles.Where(p=>ids.Contains(p.Id)))
            foreach(var b in rectangles.Where(p=>p.Id!=a.Id))
                if(Math.Min(a.Box.R,b.Box.R)-Math.Max(a.Box.L,b.Box.L)>.001&&Math.Min(a.Box.B,b.Box.B)-Math.Max(a.Box.T,b.Box.T)>.001)return false;
        return true;
    }
}
