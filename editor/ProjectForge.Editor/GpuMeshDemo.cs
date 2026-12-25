using System.Numerics;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

/// <summary>A temporary, source-independent 3D GPU scene: two coloured cubes on a tiled floor.</summary>
internal sealed class GpuMeshDemo
{
    internal ForgeMeshVertex3D[] Vertices { get; }
    internal ushort[] Indices { get; }
    internal ForgeCamera3D Camera { get; } = new()
    {
        Size = (uint)Marshal.SizeOf<ForgeCamera3D>(),
        EyeX = 4, EyeY = 3.2f, EyeZ = 7, TargetY = -.35f, UpY = 1,
        VerticalFovDegrees = 55, NearPlane = .1f, FarPlane = 100
    };

    private readonly Vector3[] _cubeSource;
    private readonly int _largeCount;

    /// <summary>Build indexed opaque quads with per-face colour; source geometry is never mutated.</summary>
    internal GpuMeshDemo()
    {
        var vertices = new List<ForgeMeshVertex3D>();
        var indices = new List<ushort>();
        void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, uint color)
        {
            ushort first = checked((ushort)vertices.Count);
            foreach (var p in new[] { a,b,c,d }) vertices.Add(new(p.X,p.Y,p.Z,color));
            indices.AddRange([first,(ushort)(first+1),(ushort)(first+2),first,(ushort)(first+2),(ushort)(first+3)]);
        }
        void Cube(float half, uint[] colors)
        {
            Vector3 p000 = new(-half,-half,-half), p100 = new(half,-half,-half),
                p110 = new(half,half,-half), p010 = new(-half,half,-half),
                p001 = new(-half,-half,half), p101 = new(half,-half,half),
                p111 = new(half,half,half), p011 = new(-half,half,half);
            Quad(p000,p100,p110,p010,colors[0]);
            Quad(p001,p101,p111,p011,colors[1]);
            Quad(p000,p001,p011,p010,colors[2]);
            Quad(p100,p101,p111,p110,colors[3]);
            Quad(p000,p100,p101,p001,colors[4]);
            Quad(p010,p110,p111,p011,colors[5]);
        }
        Cube(.85f,[0xAD513FFF,0xF5A34DFF,0xD77237FF,0x9E3F50FF,0x733945FF,0xFFE0A0FF]);
        _largeCount = vertices.Count;
        Cube(.50f,[0x286D91FF,0x4AB0DEFF,0x4989B5FF,0x28738EFF,0x355574FF,0x9AE4F0FF]);
        _cubeSource = vertices.Select(v => new Vector3(v.X,v.Y,v.Z)).ToArray();
        for (int z=-3; z<3; z++)
            for (int x=-3; x<3; x++)
            {
                const float y=-1.2f;
                Quad(new(x,y,z),new(x+1,y,z),new(x+1,y,z+1),new(x,y,z+1),
                    (x+z)%2==0?0x526581FFu:0x34445BFFu);
            }
        Vertices = vertices.ToArray();
        Indices = indices.ToArray();
        Update(0);
    }

    /// <summary>Absolute-angle animation keeps the geometry bounded and avoids accumulated transform error.</summary>
    internal void Update(float radians)
    {
        var large = Matrix4x4.CreateRotationX(.12f) * Matrix4x4.CreateRotationY(radians);
        var small = Matrix4x4.CreateRotationY(-radians*1.35f+.5f);
        for (int i=0; i<_cubeSource.Length; i++)
        {
            var p = i<_largeCount
                ? Vector3.Transform(_cubeSource[i],large) + new Vector3(-.75f,-.15f,0)
                : Vector3.Transform(_cubeSource[i],small) + new Vector3(1.45f,-.7f,.45f);
            Vertices[i] = new(p.X,p.Y,p.Z,Vertices[i].Rgba);
        }
    }
}

/// <summary>ABI 1.15 right-handed perspective camera (56 bytes).</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeCamera3D
{
    internal uint Size, Flags;
    internal float EyeX, EyeY, EyeZ, TargetX, TargetY, TargetZ, UpX, UpY, UpZ;
    internal float VerticalFovDegrees, NearPlane, FarPlane;
}

/// <summary>ABI 1.15 opaque mesh vertex (16 bytes), immutable by the native renderer.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct ForgeMeshVertex3D(float x, float y, float z, uint rgba)
{
    internal float X=x,Y=y,Z=z;
    internal uint Rgba=rgba;
}
