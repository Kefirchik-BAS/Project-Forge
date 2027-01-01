namespace ProjectForge.Editor;

/// <summary>Normalized, resolution-independent contour entries for the existing cell-based collider editor.</summary>
internal static class ReadyMaskPresets
{
    internal enum Shape { Rectangle,Ellipse,CapsuleVertical,CapsuleHorizontal,Diamond,Ring,TriangleUp,TriangleDown,
        SlopeLeft,SlopeRight,PlatformStrip,Doorway }
    internal enum Merge { Replace,Union,Subtract }
    internal sealed record Entry(string Id,Shape Kind)
    {
        public override string ToString()=>EditorLocalization.Get("ReadyMask-"+Id);
        internal string Description=>EditorLocalization.Get("ReadyMaskHelp-"+Id);
    }
    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]{
        new("rectangle",Shape.Rectangle),new("ellipse",Shape.Ellipse),
        new("capsule-vertical",Shape.CapsuleVertical),new("capsule-horizontal",Shape.CapsuleHorizontal),
        new("diamond",Shape.Diamond),new("ring",Shape.Ring),new("triangle-up",Shape.TriangleUp),
        new("triangle-down",Shape.TriangleDown),new("slope-left",Shape.SlopeLeft),
        new("slope-right",Shape.SlopeRight),new("platform-strip",Shape.PlatformStrip),
        new("doorway",Shape.Doorway)
    });

    /// <summary>Read each exact cell center in [-1,1], fitted to the current authored collider bounds.
    /// No world transform, collision filtering or sprite properties are involved.</summary>
    internal static char[] Generate(Shape shape,int n)
    {
        if(n is not (16 or 32 or 64 or 128))throw new ArgumentOutOfRangeException(nameof(n));
        if(!Enum.IsDefined(shape))throw new ArgumentOutOfRangeException(nameof(shape));
        var cells=new char[n*n];
        for(int row=0;row<n;row++)
        for(int col=0;col<n;col++)
        {
            double x=(2d*col+1)/n-1,y=(2d*row+1)/n-1,ax=Math.Abs(x),ay=Math.Abs(y);
            double distance=x*x+y*y,cx=2*Math.Max(0,ax-.5),cy=2*Math.Max(0,ay-.5);
            // The door has straight jambs and an elliptical crown; the opening reaches the bottom row.
            bool opening=ax<.55&&(y>=-.35||(x/.55)*(x/.55)+((y+.35)/.42)*((y+.35)/.42)<1);
            bool filled=shape switch
            {
                Shape.Rectangle=>true,Shape.Ellipse=>distance<=1,
                Shape.CapsuleVertical=>x*x+cy*cy<=1,Shape.CapsuleHorizontal=>cx*cx+y*y<=1,
                Shape.Diamond=>ax+ay<=1,Shape.Ring=>distance<=1&&distance>=.45*.45,
                Shape.TriangleUp=>ax<=(y+1)/2,Shape.TriangleDown=>ax<=(1-y)/2,
                Shape.SlopeLeft=>y>=x,Shape.SlopeRight=>y>=-x,
                Shape.PlatformStrip=>y<-.5,Shape.Doorway=>!opening,_=>false
            };
            cells[row*n+col]=filled?'1':'0';
        }
        // The narrow triangle tip at an even-sided grid can be empty in its first row;
        // cell-centre rasterization is deliberate and shown exactly in the preview.
        return cells;
    }

    /// <summary>Compose a detached result from immutable source semantics. Empty drafts remain editable;
    /// the existing mask editor alone decides whether they can become a saved collider.</summary>
    internal static char[] Compose(char[] source,Shape shape,Merge mode)
    {
        if(source.Length is not (256 or 1024 or 4096 or 16384)||source.Any(c=>c is not ('0' or '1')))
            throw new ArgumentException("Invalid collider draft.",nameof(source));
        if(!Enum.IsDefined(mode))throw new ArgumentOutOfRangeException(nameof(mode));
        var result=Generate(shape,(int)Math.Sqrt(source.Length));
        for(int i=0;i<result.Length;i++)
            result[i]=mode switch
            {
                Merge.Union=>source[i]=='1'||result[i]=='1'?'1':'0',
                Merge.Subtract=>source[i]=='1'&&result[i]=='0'?'1':'0',_=>result[i]
            };
        return result;
    }
}
