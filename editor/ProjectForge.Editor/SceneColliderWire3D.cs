using System.Numerics;

namespace ProjectForge.Editor;

/// <summary>Bounded wire representation of an authored collider, explicitly independent of render scale.</summary>
internal static class SceneColliderWire3D
{
    internal const int CircleSegments=24;
    private static readonly (int A,int B)[] Edges=
        [(0,1),(1,3),(3,2),(2,0),(4,5),(5,7),(7,6),(6,4),(0,4),(1,5),(2,6),(3,7)];

    /// <summary>Return world-space box edges, cylinder rings and sides, capsule rings and hemispheres, or three great circles using the same pose order as the mesh.</summary>
    internal static IEnumerable<(Vector3 A,Vector3 B)> Segments(ScenePrimitive3D item)
    {
        if(!item.Enabled || item.Body is not {IsValid:true} body)yield break;
        // The collider sizes are already in metres; never multiply by the rendering scale.
        var rotation=(item with {Scale=Vector3.One}).Matrix;
        if(body.Shape=="box")
        {
            var corners=new Vector3[8];
            for(int i=0;i<8;i++)
                corners[i]=Vector3.Transform(new Vector3((i&1)==0?-body.HalfExtent.X:body.HalfExtent.X,
                    (i&2)==0?-body.HalfExtent.Y:body.HalfExtent.Y,(i&4)==0?-body.HalfExtent.Z:body.HalfExtent.Z),rotation);
            foreach(var edge in Edges)yield return(corners[edge.A],corners[edge.B]);
        }
        else if(body.Shape=="cylinder")
        {
            // Nominal cylinder rings and four generating lines, in local Y coordinates.
            Vector3 Point(int i,float y)
            {
                float angle=2*MathF.PI*(i%CircleSegments)/CircleSegments;
                return Vector3.Transform(new Vector3(body.Radius*MathF.Cos(angle),y,body.Radius*MathF.Sin(angle)),rotation);
            }
            for(int i=0;i<CircleSegments;i++)
            {
                yield return(Point(i,-body.HalfExtent.Y),Point(i+1,-body.HalfExtent.Y));
                yield return(Point(i,body.HalfExtent.Y),Point(i+1,body.HalfExtent.Y));
            }
            for(int i=0;i<CircleSegments;i+=CircleSegments/4)
                yield return(Point(i,-body.HalfExtent.Y),Point(i,body.HalfExtent.Y));
        }
        else if(body.Shape=="capsule")
        {
            // Two equator rings, four straight sides and two meridians per cap.
            // The authored Y half-extent measures the distance to the cap centre.
            Vector3 Point(float angle,float y,float radius) => Vector3.Transform(new Vector3(
                radius*MathF.Cos(angle),y,radius*MathF.Sin(angle)),rotation);
            float h=body.HalfExtent.Y,r=body.Radius;
            for(int i=0;i<CircleSegments;i++)
            {
                float a=2*MathF.PI*i/CircleSegments,b=2*MathF.PI*(i+1)/CircleSegments;
                yield return(Point(a,-h,r),Point(b,-h,r));
                yield return(Point(a,h,r),Point(b,h,r));
            }
            for(int i=0;i<4;i++)
            {
                float angle=i*MathF.PI/2;
                yield return(Point(angle,-h,r),Point(angle,h,r));
                for(int cap=-1;cap<=1;cap+=2)
                for(int j=0;j<CircleSegments/4;j++)
                {
                    float a=2*MathF.PI*j/CircleSegments,b=2*MathF.PI*(j+1)/CircleSegments;
                    yield return(Point(angle,cap*(h+r*MathF.Sin(a)),r*MathF.Cos(a)),
                        Point(angle,cap*(h+r*MathF.Sin(b)),r*MathF.Cos(b)));
                }
            }
        }
        else
        {
            for(int axis=0;axis<3;axis++)
            {
                Vector3 Point(int i)
                {
                    float angle=2*MathF.PI*(i%CircleSegments)/CircleSegments;
                    float a=body.Radius*MathF.Cos(angle),b=body.Radius*MathF.Sin(angle);
                    return Vector3.Transform(axis switch {0=>new Vector3(0,a,b),1=>new(a,0,b),_=>new(a,b,0)},rotation);
                }
                for(int i=0;i<CircleSegments;i++)yield return(Point(i),Point(i+1));
            }
        }
    }

    /// <summary>Expose a bounded one-quarter-second direction arrow while leaving reported speed unscaled.</summary>
    internal static IEnumerable<(Vector3 A,Vector3 B)> VelocitySegments(Vector3 position,Vector3 velocity)
    {
        float speed=velocity.Length();
        if(!float.IsFinite(speed)||speed<.02f)yield break;
        var direction=velocity/speed;
        float length=Math.Min(speed*.25f,3);
        var end=position+direction*length;
        var side=Vector3.Normalize(Vector3.Cross(direction,Math.Abs(direction.Y)<.95f?Vector3.UnitY:Vector3.UnitX));
        float head=Math.Min(.23f,length*.35f);
        yield return(position,end);
        yield return(end,end-direction*head+side*(head*.5f));
        yield return(end,end-direction*head-side*(head*.5f));
    }
}

/// <summary>Read-only actual native body velocity, not derived from authored motion or the render frame rate.</summary>
internal readonly record struct SceneBody3DDiagnostic(Guid Id,string Name,bool Dynamic,Vector3 Position,Vector3 Velocity,Vector3 AngularVelocity);
