using Avalonia;

namespace ProjectForge.Editor;

/// <summary>Doorway is a physical gap between independent static wall objects, not a script or hidden collider.</summary>
internal enum RoomOpening { None, Top, Right, Bottom, Left }
internal enum RoomLayoutPresetKind { Room, Hall, Corridor, Junction, Grid, LShape, UShape }
internal sealed record RoomLayoutPreset(double Width,double Height,double Thickness,RoomOpeningSpec[] Openings,int Columns=1,int Rows=1,double InnerDoorWidth=64,int? RoomMask=null);
internal sealed record RoomOpeningSpec(RoomOpening Side,double Width,double Offset);
internal sealed record RoomLayoutRequest(double X,double Y,double Width,double Height,double Thickness,RoomOpening Opening,double DoorWidth,double DoorOffset,PrototypeShape Material,
    RoomOpeningSpec[]? AdditionalOpenings=null,PrototypeShape? FloorMaterial=null,int Columns=1,int Rows=1,double InnerDoorWidth=64,int? RoomMask=null)
{
    internal double InteriorWidth=>Columns*Width+(Columns-1)*Thickness;
    internal double InteriorHeight=>Rows*Height+(Rows-1)*Thickness;
    internal int FullRoomMask=>(1<<(Columns*Rows))-1;
    internal int EffectiveRoomMask=>RoomMask??FullRoomMask;
    /// <summary>Query an occupied grid cell; out-of-range positions always represent the exterior.</summary>
    internal bool RoomAt(int column,int row)=>column>=0&&row>=0&&column<Columns&&row<Rows&&
        (EffectiveRoomMask&(1<<(row*Columns+column)))!=0;
    internal int RoomCount=>Enumerable.Range(0,Columns*Rows).Count(i=>(EffectiveRoomMask&(1<<i))!=0);
    /// <summary>Exact interior rectangle for a room, with the grid centred at the authored point.</summary>
    internal Rect RoomBounds(int column,int row)=>new(X-InteriorWidth/2+column*(Width+Thickness),
        Y-InteriorHeight/2+row*(Height+Thickness),Width,Height);
}
internal sealed record RoomWall(string Side,int Segment,Rect Bounds)
{
    internal ForgeTransform2D Pose=>new(Bounds.Center.X,Bounds.Center.Y,0,Bounds.Width/RoomLayoutPlan.LocalWallSize,Bounds.Height/RoomLayoutPlan.LocalWallSize);
}
internal sealed record RoomFloor(int Segment,Rect Bounds)
{
    internal ForgeTransform2D Pose=>new(Bounds.Center.X,Bounds.Center.Y,0,Bounds.Width/RoomLayoutPlan.LocalWallSize,Bounds.Height/RoomLayoutPlan.LocalWallSize);
}
internal sealed record RoomLayoutReview(RoomLayoutRequest Request,RoomWall[] Walls,RoomFloor[] Floors,string? Error)
{
    internal bool CanApply=>Error is null&&Walls.Length>0;
}

/// <summary>Compute a bounded orthogonal room layout with exact openings, shared partitions and disjoint wall interiors.</summary>
internal static class RoomLayoutPlan
{
    internal const int MaximumSceneObjects=2048;
    internal const double LocalWallSize=64;
    internal static PrototypeShape[] Materials()=>[PrototypeShape.TerrainBrick,PrototypeShape.TerrainStone,PrototypeShape.TerrainWood,PrototypeShape.TerrainMetal];
    internal static PrototypeShape[] FloorMaterials()=>[PrototypeShape.TerrainWood,PrototypeShape.TerrainStone,PrototypeShape.TerrainBrick,PrototypeShape.TerrainMetal,
        PrototypeShape.TerrainGrass,PrototypeShape.TerrainDirt,PrototypeShape.TerrainSand,PrototypeShape.TerrainChecker];
    private const double MaxSegment=LocalWallSize*10;
    // Leave sub-microunit slack so a fractional world origin cannot round a segment above the authored scale limit.
    private const double SegmentTarget=MaxSegment-0.000001;
    /// <summary>Ready geometric plans; applying a preset never changes the centre or selected materials.</summary>
    internal static RoomLayoutPreset Preset(RoomLayoutPresetKind kind)=>kind switch
    {
        RoomLayoutPresetKind.Room=>new(320,240,24,[new(RoomOpening.Bottom,64,0)]),
        RoomLayoutPresetKind.Hall=>new(640,480,32,[new(RoomOpening.Top,96,0),new(RoomOpening.Bottom,96,0)]),
        RoomLayoutPresetKind.Corridor=>new(480,96,20,[new(RoomOpening.Left,64,0),new(RoomOpening.Right,64,0)]),
        RoomLayoutPresetKind.Junction=>new(192,192,24,[new(RoomOpening.Top,64,0),new(RoomOpening.Right,64,0),new(RoomOpening.Bottom,64,0),new(RoomOpening.Left,64,0)]),
        RoomLayoutPresetKind.Grid=>new(240,160,20,[new(RoomOpening.Top,64,-130),new(RoomOpening.Bottom,64,130)],2,2,64),
        RoomLayoutPresetKind.LShape=>new(240,160,20,[new(RoomOpening.Top,64,130),new(RoomOpening.Bottom,64,-130)],2,2,64,0b0111),
        RoomLayoutPresetKind.UShape=>new(240,160,20,[new(RoomOpening.Top,64,260),new(RoomOpening.Bottom,64,-260)],3,2,64,0b101111),
        _=>throw new ArgumentOutOfRangeException(nameof(kind))
    };
    internal static RoomLayoutReview Review(RoomLayoutRequest request,int existingObjects)
    {
        RoomLayoutReview Fail(string key)=>new(request,[],[],key);
        double x=request.X,y=request.Y,cellW=request.Width,cellH=request.Height,t=request.Thickness;
        int columns=request.Columns,rows=request.Rows;
        double w=request.InteriorWidth,h=request.InteriorHeight;
        if(!new[]{x,y,w,h,t,cellW,cellH,request.DoorWidth,request.DoorOffset,request.InnerDoorWidth}.All(double.IsFinite)||!Enum.IsDefined(request.Opening)||
            cellW is <32 or >4096||cellH is <32 or >4096||columns is <1 or >4||rows is <1 or >4||t is <4 or >128||!Materials().Contains(request.Material)||
            request.FloorMaterial is {} floorAsset&&!FloorMaterials().Contains(floorAsset))
            return Fail("RoomLayoutDimensionsInvalid");
        int mask=request.EffectiveRoomMask;
        if(mask<=0||(mask&~request.FullRoomMask)!=0)return Fail("RoomLayoutMaskInvalid");
        if(mask!=request.FullRoomMask&&!Connected(request))return Fail("RoomLayoutMaskDisconnected");
        if((columns>1||rows>1)&&(request.InnerDoorWidth<8||columns>1&&request.InnerDoorWidth>cellH-8||rows>1&&request.InnerDoorWidth>cellW-8))
            return Fail("RoomLayoutInnerOpeningInvalid");
        if(Math.Abs(x)+w/2+t>10000||Math.Abs(y)+h/2+t>10000)
            return Fail("RoomLayoutBounds");
        var openings=new List<RoomOpeningSpec>();
        if(request.Opening!=RoomOpening.None)openings.Add(new(request.Opening,request.DoorWidth,request.DoorOffset));
        if(request.AdditionalOpenings is {Length:>4})return Fail("RoomLayoutOpeningInvalid");
        openings.AddRange(request.AdditionalOpenings??[]);
        if(openings.Count>4||openings.Select(door=>door.Side).Distinct().Count()!=openings.Count)
            return Fail("RoomLayoutOpeningInvalid");
        foreach(var door in openings)
        {
            double length=door.Side is RoomOpening.Top or RoomOpening.Bottom?w:h;
            if(door.Side==RoomOpening.None||!Enum.IsDefined(door.Side)||!double.IsFinite(door.Width)||!double.IsFinite(door.Offset)||
                door.Width<8||Math.Abs(door.Offset)+door.Width/2>length/2-4)return Fail("RoomLayoutOpeningInvalid");
            bool horizontal=door.Side is RoomOpening.Top or RoomOpening.Bottom;
            int count=horizontal?columns:rows;
            double cell=horizontal?cellW:cellH;
            // Each outer opening must lead into one clear room, never into a partition.
            if((count>1||mask!=request.FullRoomMask)&&!Enumerable.Range(0,count).Any(i=>
            {
                double start=-length/2+i*(cell+t);
                bool active=door.Side switch
                {
                    RoomOpening.Top=>request.RoomAt(i,0),RoomOpening.Bottom=>request.RoomAt(i,rows-1),
                    RoomOpening.Left=>request.RoomAt(0,i),RoomOpening.Right=>request.RoomAt(columns-1,i),_=>false
                };
                return active&&door.Offset-door.Width/2>=start+4&&door.Offset+door.Width/2<=start+cell-4;
            }))return Fail(mask==request.FullRoomMask?"RoomLayoutOuterPartitionConflict":"RoomLayoutMaskOuterConflict");
        }
        if(mask!=request.FullRoomMask)return ReviewMasked(request,openings,existingObjects);
        var walls=new List<RoomWall>();
        var numbers=new Dictionary<string,int>(StringComparer.Ordinal);
        void Segment(string side,bool horizontal,double center,double a,double b)
        {
            if(b<=a)return;
            int count=(int)Math.Ceiling((b-a)/SegmentTarget);
            for(int i=0;i<count;i++)
            {
                double p=i==0?a:a+(b-a)*i/count,q=i==count-1?b:a+(b-a)*(i+1)/count;
                var rect=horizontal?new Rect(p,center-t/2,q-p,t):new Rect(center-t/2,p,t,q-p);
                int number=numbers.GetValueOrDefault(side)+1;numbers[side]=number;
                walls.Add(new(side,number,rect));
            }
        }
        void AddSide(string side,RoomOpening which,bool horizontal,double fixedCenter,double start,double end,double offset)
        {
            if(openings.FirstOrDefault(door=>door.Side==which) is {} opening)
            {
                double midpoint=offset+opening.Offset;
                Segment(side,horizontal,fixedCenter,start,midpoint-opening.Width/2);
                Segment(side,horizontal,fixedCenter,midpoint+opening.Width/2,end);
            }
            else Segment(side,horizontal,fixedCenter,start,end);
        }
        // Top and bottom own the corners; left and right only cover the interior height.
        AddSide("RoomLayoutTop",RoomOpening.Top,true,y-(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutRight",RoomOpening.Right,false,x+(w+t)/2,y-h/2,y+h/2,y);
        AddSide("RoomLayoutBottom",RoomOpening.Bottom,true,y+(h+t)/2,x-w/2-t,x+w/2+t,x);
        AddSide("RoomLayoutLeft",RoomOpening.Left,false,x-(w+t)/2,y-h/2,y+h/2,y);
        // Vertical partitions own the intersections. A centred doorway connects each pair of neighbouring rooms.
        double leftInterior=x-w/2,topInterior=y-h/2,halfDoor=request.InnerDoorWidth/2;
        var verticalCenters=Enumerable.Range(1,columns-1).Select(i=>leftInterior+i*cellW+(i-.5)*t).ToArray();
        foreach(double center in verticalCenters)
        {
            double start=topInterior;
            for(int j=0;j<rows;j++)
            {
                double middle=topInterior+j*(cellH+t)+cellH/2;
                Segment("RoomLayoutPartitionVertical",false,center,start,middle-halfDoor);
                start=middle+halfDoor;
            }
            Segment("RoomLayoutPartitionVertical",false,center,start,topInterior+h);
        }
        for(int j=1;j<rows;j++)
        {
            double center=topInterior+j*cellH+(j-.5)*t;
            for(int i=0;i<columns;i++)
            {
                // Use the very same wall edges as the vertical rectangles, not a second accumulated grid coordinate.
                double start=i==0?leftInterior:verticalCenters[i-1]-t/2+t;
                double end=i==columns-1?leftInterior+w:verticalCenters[i]-t/2;
                double middle=start+(end-start)/2;
                Segment("RoomLayoutPartitionHorizontal",true,center,start,middle-halfDoor);
                Segment("RoomLayoutPartitionHorizontal",true,center,middle+halfDoor,end);
            }
        }
        var floors=new List<RoomFloor>();
        if(request.FloorMaterial.HasValue)
        {
            // Cover only the interior. Balanced partitions avoid tiny remainder cells and preserve exact outside bounds.
            int floorColumns=(int)Math.Ceiling(w/SegmentTarget),floorRows=(int)Math.Ceiling(h/SegmentTarget);
            double left=x-w/2,right=x+w/2,top=y-h/2,bottom=y+h/2;
            for(int j=0;j<floorRows;j++)
                for(int i=0;i<floorColumns;i++)
                {
                    double p=i==0?left:left+w*i/floorColumns,q=i==floorColumns-1?right:left+w*(i+1)/floorColumns;
                    double a=j==0?top:top+h*j/floorRows,b=j==floorRows-1?bottom:top+h*(j+1)/floorRows;
                    floors.Add(new(floors.Count+1,new Rect(p,a,q-p,b-a)));
                }
        }
        if(existingObjects<0||existingObjects>MaximumSceneObjects-walls.Count-floors.Count)
            return Fail("RoomLayoutLimit");
        if(walls.Any(wall=>!InspectorTransformRules.IsValid(wall.Pose))||floors.Any(floor=>!InspectorTransformRules.IsValid(floor.Pose)))
            return Fail("RoomLayoutBounds");
        return new(request,walls.ToArray(),floors.ToArray(),null);
    }

    /// <summary>Require one side-connected component; diagonal contact alone is not a passage.</summary>
    private static bool Connected(RoomLayoutRequest r)
    {
        int first=Enumerable.Range(0,r.Columns*r.Rows).First(i=>(r.EffectiveRoomMask&(1<<i))!=0);
        int seen=0;var pending=new Queue<(int X,int Y)>();pending.Enqueue((first%r.Columns,first/r.Columns));
        while(pending.TryDequeue(out var point))
        {
            if(!r.RoomAt(point.X,point.Y))continue;
            int bit=1<<(point.Y*r.Columns+point.X);
            if((seen&bit)!=0)continue;
            seen|=bit;
            pending.Enqueue((point.X-1,point.Y));pending.Enqueue((point.X+1,point.Y));
            pending.Enqueue((point.X,point.Y-1));pending.Enqueue((point.X,point.Y+1));
        }
        return seen==r.EffectiveRoomMask;
    }

    /// <summary>Decompose a nonrectangular plan into disjoint cell edges and junction squares.
    /// Adjacent occupied cells get one shared passage, while the outline remains closed except for reviewed exterior doors.</summary>
    private static RoomLayoutReview ReviewMasked(RoomLayoutRequest r,List<RoomOpeningSpec> openings,int existingObjects)
    {
        var walls=new List<RoomWall>();var floors=new List<RoomFloor>();var numbers=new Dictionary<string,int>(StringComparer.Ordinal);
        double t=r.Thickness,left=r.X-r.InteriorWidth/2,top=r.Y-r.InteriorHeight/2;
        var xs=Enumerable.Range(0,r.Columns+1).Select(i=>left+i*(r.Width+t)-t/2).ToArray();
        var ys=Enumerable.Range(0,r.Rows+1).Select(i=>top+i*(r.Height+t)-t/2).ToArray();
        // Precompute shared strip edges; all touching rectangles use these exact coordinates.
        var xl=xs.Select(x=>x-t/2).ToArray();var xr=xs.Select(x=>x+t/2).ToArray();
        var yt=ys.Select(y=>y-t/2).ToArray();var yb=ys.Select(y=>y+t/2).ToArray();
        void Wall(string side,Rect rectangle)
        {
            int number=numbers.GetValueOrDefault(side)+1;numbers[side]=number;
            walls.Add(new(side,number,rectangle));
        }
        void Strip(string side,bool horizontal,double a,double b,double low,double high,double? midpoint,double gap)
        {
            void Segment(double start,double end)
            {
                if(end<=start)return;
                int count=(int)Math.Ceiling((end-start)/SegmentTarget);
                for(int n=0;n<count;n++)
                {
                    double p=n==0?start:start+(end-start)*n/count,q=n==count-1?end:start+(end-start)*(n+1)/count;
                    Wall(side,horizontal?new Rect(p,low,q-p,high-low):new Rect(low,p,high-low,q-p));
                }
            }
            if(midpoint is {} m){Segment(a,m-gap/2);Segment(m+gap/2,b);}
            else Segment(a,b);
        }
        void Floor(Rect area)
        {
            if(!r.FloorMaterial.HasValue)return;
            int columns=(int)Math.Ceiling(area.Width/SegmentTarget),rows=(int)Math.Ceiling(area.Height/SegmentTarget);
            for(int j=0;j<rows;j++)for(int i=0;i<columns;i++)
            {
                double a=i==0?area.Left:area.Left+area.Width*i/columns,b=i==columns-1?area.Right:area.Left+area.Width*(i+1)/columns;
                double c=j==0?area.Top:area.Top+area.Height*j/rows,d=j==rows-1?area.Bottom:area.Top+area.Height*(j+1)/rows;
                floors.Add(new(floors.Count+1,new Rect(a,c,b-a,d-c)));
            }
        }
        RoomOpeningSpec? Door(RoomOpening side,double start,double end,double offset)=>
            openings.FirstOrDefault(o=>o.Side==side&&offset+o.Offset-o.Width/2>=start&&offset+o.Offset+o.Width/2<=end);
        // Vertical edges cover the cell height only. Junction squares own all intersections, avoiding overlapping colliders.
        for(int j=0;j<r.Rows;j++)for(int i=0;i<=r.Columns;i++)
        {
            bool a=r.RoomAt(i-1,j),b=r.RoomAt(i,j);
            if(!a&&!b)continue;
            bool shared=a&&b;double start=yb[j],end=yt[j+1];
            var door=shared?null:i==0?Door(RoomOpening.Left,start,end,r.Y):i==r.Columns?Door(RoomOpening.Right,start,end,r.Y):null;
            Strip(shared?"RoomLayoutPartitionVertical":a?"RoomLayoutRight":"RoomLayoutLeft",false,start,end,xl[i],xr[i],
                shared?(start+end)/2:door is {} d?r.Y+d.Offset:null,shared?r.InnerDoorWidth:door?.Width??0);
            if(shared)Floor(new Rect(xl[i],start,xr[i]-xl[i],end-start));
        }
        for(int j=0;j<=r.Rows;j++)for(int i=0;i<r.Columns;i++)
        {
            bool a=r.RoomAt(i,j-1),b=r.RoomAt(i,j);
            if(!a&&!b)continue;
            bool shared=a&&b;double start=xr[i],end=xl[i+1];
            var door=shared?null:j==0?Door(RoomOpening.Top,start,end,r.X):j==r.Rows?Door(RoomOpening.Bottom,start,end,r.X):null;
            Strip(shared?"RoomLayoutPartitionHorizontal":a?"RoomLayoutBottom":"RoomLayoutTop",true,start,end,yt[j],yb[j],
                shared?(start+end)/2:door is {} d?r.X+d.Offset:null,shared?r.InnerDoorWidth:door?.Width??0);
            if(shared)Floor(new Rect(start,yt[j],end-start,yb[j]-yt[j]));
        }
        for(int j=0;j<=r.Rows;j++)for(int i=0;i<=r.Columns;i++)
        {
            int count=(r.RoomAt(i-1,j-1)?1:0)+(r.RoomAt(i,j-1)?1:0)+(r.RoomAt(i-1,j)?1:0)+(r.RoomAt(i,j)?1:0);
            if(count==0)continue;
            var corner=new Rect(xl[i],yt[j],xr[i]-xl[i],yb[j]-yt[j]);
            Wall("RoomLayoutJunctionSquare",corner);
            if(count==4)Floor(corner);
        }
        for(int j=0;j<r.Rows;j++)for(int i=0;i<r.Columns;i++)
            if(r.RoomAt(i,j))Floor(new Rect(xr[i],yb[j],xl[i+1]-xr[i],yt[j+1]-yb[j]));
        if(existingObjects<0||existingObjects>MaximumSceneObjects-walls.Count-floors.Count)return new(r,[],[],"RoomLayoutLimit");
        if(walls.Any(wall=>!InspectorTransformRules.IsValid(wall.Pose))||floors.Any(floor=>!InspectorTransformRules.IsValid(floor.Pose)))
            return new(r,[],[],"RoomLayoutBounds");
        return new(r,walls.ToArray(),floors.ToArray(),null);
    }
}
