using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Reusable screen-region layouts for existing HUD elements, with conservative rotated bounds and exact runtime validation.</summary>
internal static class HudGroupLayoutPresets
{
    internal sealed record Preset(string Key,HudAnchor Anchor,int Columns);
    internal static Preset[] Presets()=>[
        new("HudArrangeTopLeftRow",HudAnchor.TopLeft,0),new("HudArrangeTopRightRow",HudAnchor.TopRight,0),
        new("HudArrangeBottomLeftRow",HudAnchor.BottomLeft,0),new("HudArrangeBottomRightRow",HudAnchor.BottomRight,0),
        new("HudArrangeLeftColumn",HudAnchor.TopLeft,1),new("HudArrangeRightColumn",HudAnchor.TopRight,1),
        new("HudArrangeBottomLeftColumn",HudAnchor.BottomLeft,1),new("HudArrangeBottomRightColumn",HudAnchor.BottomRight,1),
        new("HudArrangeCenterRow",HudAnchor.Center,0),new("HudArrangeCenterColumn",HudAnchor.Center,1),
        new("HudArrangeCenterGrid2",HudAnchor.Center,2),new("HudArrangeCenterGrid3",HudAnchor.Center,3)];
    internal static bool Matches(Preset preset,string? query)=>((query??"").Trim()).Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries)
        .All(word=>(preset.Key+" "+EditorLocalization.Get(preset.Key)).Contains(word,StringComparison.OrdinalIgnoreCase));

    /// <summary>Place in deterministic document order without resizing, changing style, or replacing any UUID.</summary>
    internal static HudDocument Arrange(HudDocument source,IReadOnlySet<Guid> selection,Preset preset,double gap,double inset)
    {
        if(selection.Count<2||!Presets().Contains(preset)||!double.IsFinite(gap)||gap is <0 or >128||
            !double.IsFinite(inset)||inset is <0 or >128)throw Unavailable();
        var items=source.Texts.Concat(source.Images).Concat(source.Meters).Concat(source.Buttons).Where(x=>selection.Contains(x.Id)).ToArray();
        if(items.Length!=selection.Count)throw Unavailable();
        var cells=items.Select(item=>{
            double angle=item.Rotation*Math.PI/180,c=Math.Abs(Math.Cos(angle)),s=Math.Abs(Math.Sin(angle));
            // Include the unrotated rectangle too, because runtime clamps before applying rotation.
            return (Width:Math.Max(item.Width,item.Width*c+item.Height*s),Height:Math.Max(item.Height,item.Width*s+item.Height*c));
        }).ToArray();
        int columns=preset.Columns==0?items.Length:Math.Min(items.Length,preset.Columns), rows=(items.Length+columns-1)/columns;
        var widths=new double[columns];var heights=new double[rows];
        for(int i=0;i<items.Length;i++){widths[i%columns]=Math.Max(widths[i%columns],cells[i].Width);heights[i/columns]=Math.Max(heights[i/columns],cells[i].Height);}
        double totalWidth=widths.Sum()+gap*(columns-1),totalHeight=heights.Sum()+gap*(rows-1);
        double margin=preset.Anchor==HudAnchor.Center?0:inset;
        if(totalWidth+2*margin>HudLayout.ReferenceWidth||totalHeight+2*margin>HudLayout.ReferenceHeight)throw Unavailable();
        bool right=preset.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight,bottom=preset.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
        bool center=preset.Anchor==HudAnchor.Center;
        var changed=new Dictionary<Guid,HudText>();
        for(int i=0;i<items.Length;i++)
        {
            var item=items[i];int col=i%columns,row=i/columns;
            double x=widths.Take(col).Sum()+col*gap+(widths[col]-item.Width)/2;
            double y=heights.Take(row).Sum()+row*gap+(heights[row]-item.Height)/2;
            double ox=center?x+item.Width/2-totalWidth/2:right?margin+totalWidth-x-item.Width:margin+x;
            double oy=center?y+item.Height/2-totalHeight/2:bottom?margin+totalHeight-y-item.Height:margin+y;
            changed.Add(item.Id,item with{Anchor=preset.Anchor,OffsetX=ox,OffsetY=oy});
        }
        HudText Map(HudText item)=>changed.GetValueOrDefault(item.Id,item);
        if(items.All(item=>changed[item.Id]==item))return source;
        var candidate=source with{Texts=source.Texts.Select(Map).ToArray(),Images=source.Images.Select(x=>(HudImage)Map(x)).ToArray(),
            Meters=source.Meters.Select(x=>(HudMeter)Map(x)).ToArray(),Buttons=source.Buttons.Select(x=>(HudButton)Map(x)).ToArray()};
        HudLayout.Validate(candidate);
        if(HudLayout.InspectSize(candidate,HudLayout.ReferenceWidth,HudLayout.ReferenceHeight).Any(x=>selection.Contains(x.ElementId)))throw Unavailable();
        return candidate;
    }
    private static InvalidOperationException Unavailable()=>new(EditorLocalization.Get("HudArrangeUnavailable"));
}
