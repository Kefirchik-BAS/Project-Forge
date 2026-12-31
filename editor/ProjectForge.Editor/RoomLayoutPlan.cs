using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Doorway is a physical gap between independent static wall objects, not a script or hidden collider.</summary>
internal enum RoomOpening { None, Top, Right, Bottom, Left }
internal sealed record RoomLayoutRequest(double X,double Y,double Width,double Height,double Thickness,RoomOpening Opening,double DoorWidth,double DoorOffset,PrototypeShape Material);
internal sealed record RoomWall(string Side,int Segment,Rect Bounds)
{
    internal ForgeTransform2D Pose=>new(Bounds.Center.X,Bounds.Center.Y,0,Bounds.Width/RoomLayoutPlan.LocalWallSize,Bounds.Height/RoomLayoutPlan.LocalWallSize);
}
internal sealed record RoomLayoutReview(RoomLayoutRequest Request,RoomWall[] Walls,string? Error)
{
    internal bool CanApply=>Error is null&&Walls.Length>0;
}

/// <summary>Compute a bounded, exact orthogonal room perimeter with optional adjustable doorway and no overlapping wall interiors.</summary>
internal static class RoomLayoutPlan
{
    internal const int MaximumSceneObjects=2048;
    internal const double LocalWallSize=64;
    internal static PrototypeShape[] Materials()=>[PrototypeShape.TerrainBrick,PrototypeShape.TerrainStone,PrototypeShape.TerrainWood,PrototypeShape.TerrainMetal];
    private const double MaxSegment=LocalWallSize*10;
    internal static RoomLayoutReview Review(RoomLayoutRequest request,int existingObjects)
    {
        RoomLayoutReview Fail(string key)=>new(request,[],key);
        double x=request.X,y=request.Y,w=request.Width,h=request.Height,t=request.Thickness;
        if(!new[]{x,y,w,h,t,request.DoorWidth,request.DoorOffset}.All(double.IsFinite)||!Enum.IsDefined(request.Opening)||
            w is <32 or >4096||h is <32 or >4096||t is <4 or >128||!Materials().Contains(request.Material))
            return Fail("RoomLayoutDimensionsInvalid");
        if(Math.Abs(x)+w/2+t>10000||Math.Abs(y)+h/2+t>10000)
            return Fail("RoomLayoutBounds");
        double sideLength=request.Opening is RoomOpening.Top or RoomOpening.Bottom?w:h;
        if(request.Opening!=RoomOpening.None&&(request.DoorWidth<8||Math.Abs(request.DoorOffset)+request.DoorWidth/2>sideLength/2-4))
            return Fail("RoomLayoutOpeningInvalid");
        var walls=new List<RoomWall>();
        void AddSide(string side,RoomOpening which,bool horizontal,double fixedCenter,double start,double end,double offset)
        {
            int number=0;
            void Segment(double a,double b)
            {
                if(b<=a)return;
                int count=(int)Math.Ceiling((b-a)/MaxSegment);
                for(int i=0;i<count;i++)
                {
                    double p=i==0?a:a+(b-a)*i/count,q=i==count-1?b:a+(b-a)*(i+1)/count;
                    var rect=horizontal?new Rect(p,fixedCenter-t/2,q-p,t):new Rect(fixedCenter-t/2,p,t,q-p);
                    walls.Add(new(side,++number,rect));
                }
            }
            if(request.Opening==which)
            {
                double midpoint=offset+request.DoorOffset;
                Segment(start,midpoint-request.DoorWidth/2);
                Segment(midpoint+request.DoorWidth/2,end);
            }
            else Segment(start,end);
        }
        // Top and bottom own the corners; left and right only cover the interior height.
        AddSide("RoomLayoutTop",RoomOpening.Top,true,y-(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutRight",RoomOpening.Right,false,x+(w+t)/2,y-h/2,y+h/2,y);
        AddSide("RoomLayoutBottom",RoomOpening.Bottom,true,y+(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutLeft",RoomOpening.Left,false,x-(w+t)/2,y-h/2,y+h/2,y);
        if(existingObjects<0||existingObjects>MaximumSceneObjects-walls.Count)
            return Fail("RoomLayoutLimit");
        if(walls.Any(wall=>!InspectorTransformRules.IsValid(wall.Pose)))
            return Fail("RoomLayoutBounds");
        return new(request,walls.ToArray(),null);
    }
}
