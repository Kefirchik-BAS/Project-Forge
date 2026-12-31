using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Arrange exact selected HUD layout rectangles in the current preview without changing their anchors.</summary>
internal static class HudGroupLayout
{
    internal enum Mode { Left, CenterX, Right, Top, CenterY, Bottom, HorizontalGap, VerticalGap, MatchWidth, MatchHeight, MatchSize }
    private const double Epsilon = 1e-7;

    /// <summary>Use measured screen rectangles, then invert the existing anchor transform; reject any impossible result.</summary>
    internal static HudDocument Arrange(HudDocument document, IReadOnlySet<Guid> selected, Mode mode,
        double width, double height, Guid? lead = null)
    {
        if (!Enum.IsDefined(mode) || selected.Count < (mode is Mode.HorizontalGap or Mode.VerticalGap ? 3 : 2))
            throw new InvalidOperationException(EditorLocalization.Get("HudGroupLayoutSelection"));
        var placements = HudLayout.Arrange(document, width, height);
        var group = placements.Where(p => selected.Contains(p.Element.Id)).ToArray();
        if (group.Length != selected.Count)
            throw new InvalidOperationException(EditorLocalization.Get("HudGroupLayoutUnavailable"));
        double scale = Math.Min(width / HudLayout.ReferenceWidth, height / HudLayout.ReferenceHeight);
        if (mode is Mode.MatchWidth or Mode.MatchHeight or Mode.MatchSize)
            return MatchDimensions(document, group, mode, lead, width, height, scale);
        bool horizontal = mode is Mode.Left or Mode.CenterX or Mode.Right or Mode.HorizontalGap;
        double Start(HudPlacement p) => horizontal ? p.X : p.Y;
        double Size(HudPlacement p) => horizontal ? p.Width : p.Height;
        double min = group.Min(Start), max = group.Max(p => Start(p) + Size(p));
        Dictionary<Guid, double> targets = new();
        if (mode is Mode.HorizontalGap or Mode.VerticalGap)
        {
            double gap = (max - min - group.Sum(Size)) / (group.Length - 1);
            if (gap < -Epsilon) throw new InvalidOperationException(EditorLocalization.Get("HudGroupLayoutOverlap"));
            double next = min;
            // Document order remains deterministic for equal coordinates.
            foreach (var placement in group.OrderBy(Start))
            {
                targets.Add(placement.Element.Id, next);
                next += Size(placement) + Math.Max(0, gap);
            }
        }
        else
            foreach (var placement in group)
                targets.Add(placement.Element.Id, mode switch
                {
                    Mode.Left or Mode.Top => min,
                    Mode.Right or Mode.Bottom => max - Size(placement),
                    _ => (min + max - Size(placement)) / 2
                });
        Dictionary<Guid, HudText> changed = new();
        foreach (var placement in group)
        {
            var item = placement.Element;
            double target = targets[item.Id];
            if (Math.Abs(target - Start(placement)) <= Epsilon) continue;
            bool center = item.Anchor == HudAnchor.Center;
            bool reverse = horizontal ? item.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight
                                      : item.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight;
            double viewport = horizontal ? width : height;
            double bound = horizontal ? HudLayout.ReferenceWidth : HudLayout.ReferenceHeight;
            double offset = (center ? target - (viewport - Size(placement)) / 2
                : reverse ? viewport - target - Size(placement) : target) / scale;
            double lower = center ? -bound : 0;
            if (!double.IsFinite(offset) || offset < lower - Epsilon || offset > bound + Epsilon ||
                target < -Epsilon || target + Size(placement) > viewport + Epsilon)
                throw new InvalidOperationException(EditorLocalization.Get("HudGroupLayoutUnavailable"));
            offset = Math.Clamp(offset, lower, bound);
            changed.Add(item.Id, horizontal ? item with { OffsetX = offset } : item with { OffsetY = offset });
        }
        if (changed.Count == 0) return document;
        var candidate = Replace(document, changed);
        // Re-run the actual renderer-neutral layout; never silently accept clamping or a mismatched anchor inverse.
        if (HudLayout.Arrange(candidate, width, height).Any(p => selected.Contains(p.Element.Id) &&
            Math.Abs(Start(p) - targets[p.Element.Id]) > Epsilon))
            throw new InvalidOperationException(EditorLocalization.Get("HudGroupLayoutUnavailable"));
        return candidate;
    }

    /// <summary>Change one screen anchor and invert its offsets against the measured preview, keeping its visible rectangle fixed.</summary>
    internal static HudDocument Reanchor(HudDocument document,Guid id,HudAnchor anchor,double width,double height)
    {
        if(id==Guid.Empty||!Enum.IsDefined(anchor))
            throw new InvalidOperationException(EditorLocalization.Get("HudReanchorUnavailable"));
        var placement=HudLayout.Arrange(document,width,height).FirstOrDefault(p=>p.Element.Id==id);
        if(placement.Element is not HudText item)
            throw new InvalidOperationException(EditorLocalization.Get("HudReanchorUnavailable"));
        if(item.Anchor==anchor)return document;
        double scale=Math.Min(width/HudLayout.ReferenceWidth,height/HudLayout.ReferenceHeight);
        bool center=anchor==HudAnchor.Center;
        double Offset(double start,double size,double extent,double bound,bool reverse)
        {
            double value=(center?start-(extent-size)/2:reverse?extent-start-size:start)/scale;
            double low=center?-bound:0;
            if(!double.IsFinite(value)||value<low-Epsilon||value>bound+Epsilon)
                throw new InvalidOperationException(EditorLocalization.Get("HudReanchorUnavailable"));
            return Math.Clamp(value,low,bound);
        }
        double x=Offset(placement.X,placement.Width,width,HudLayout.ReferenceWidth,anchor is HudAnchor.TopRight or HudAnchor.BottomRight);
        double y=Offset(placement.Y,placement.Height,height,HudLayout.ReferenceHeight,anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight);
        var candidate=Replace(document,new Dictionary<Guid,HudText>{{id,item with {Anchor=anchor,OffsetX=x,OffsetY=y}}});
        var actual=HudLayout.Arrange(candidate,width,height).Single(p=>p.Element.Id==id);
        if(Math.Abs(actual.X-placement.X)>Epsilon||Math.Abs(actual.Y-placement.Y)>Epsilon||
            actual.Width!=placement.Width||actual.Height!=placement.Height||actual.FontSize!=placement.FontSize)
            throw new InvalidOperationException(EditorLocalization.Get("HudReanchorUnavailable"));
        return candidate;
    }

    /// <summary>Copy only the requested logical dimensions from the exact selected lead, without changing its anchor or inset.</summary>
    private static HudDocument MatchDimensions(HudDocument document, HudPlacement[] group, Mode mode,
        Guid? lead, double viewportWidth, double viewportHeight, double scale)
    {
        if (lead is not Guid leadId || group.FirstOrDefault(p => p.Element.Id == leadId).Element is not HudText source)
            throw new InvalidOperationException(EditorLocalization.Get("HudGroupSizeLeadUnavailable"));
        var changed = new Dictionary<Guid, HudText>();
        foreach (var placement in group)
        {
            var item = placement.Element;
            var target = item with
            {
                Width = mode is Mode.MatchWidth or Mode.MatchSize ? source.Width : item.Width,
                Height = mode is Mode.MatchHeight or Mode.MatchSize ? source.Height : item.Height
            };
            if (target == item) continue;
            bool center = item.Anchor == HudAnchor.Center;
            // Each changed axis must fit its existing unclamped anchor and inset in this preview.
            bool Fits(double size, double offset, double viewport, bool opposite)
            {
                double pixels = size * scale, inset = offset * scale;
                double start = center ? (viewport - pixels) / 2 + inset : opposite ? viewport - pixels - inset : inset;
                return start >= -Epsilon && start + pixels <= viewport + Epsilon;
            }
            if ((target.Width != item.Width && !Fits(target.Width, item.OffsetX, viewportWidth,
                    item.Anchor is HudAnchor.TopRight or HudAnchor.BottomRight)) ||
                (target.Height != item.Height && !Fits(target.Height, item.OffsetY, viewportHeight,
                    item.Anchor is HudAnchor.BottomLeft or HudAnchor.BottomRight)))
                throw new InvalidOperationException(EditorLocalization.Get("HudGroupSizeUnavailable"));
            changed.Add(item.Id, target);
        }
        if (changed.Count == 0) return document;
        var candidate = Replace(document, changed);
        HudLayout.Validate(candidate);
        return candidate;
    }

    /// <summary>Replace only exact changed identities, preserving type, order and all other record fields.</summary>
    private static HudDocument Replace(HudDocument document, IReadOnlyDictionary<Guid, HudText> changed)
    {
        HudText Item(HudText item) => changed.GetValueOrDefault(item.Id, item);
        return document with
        {
            Texts = document.Texts.Select(Item).ToArray(),
            Images = document.Images.Select(item => (HudImage)Item(item)).ToArray(),
            Meters = document.Meters.Select(item => (HudMeter)Item(item)).ToArray(),
            Buttons = document.Buttons.Select(item => (HudButton)Item(item)).ToArray()
        };
    }
}
