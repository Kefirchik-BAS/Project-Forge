using System.Globalization;
using System.Numerics;
using System.Text;

using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>One opaque triangle from a local OBJ's position data; no external material or texture resolution.</summary>
internal readonly record struct ObjTriangle(Vector3 A,Vector3 B,Vector3 C);

/// <summary>Small, bounded Wavefront OBJ reader and project-local non-overwriting resource library.</summary>
internal static class ProjectMeshAssets
{
    internal const int MaxBytes=2*1024*1024;
    internal const int MaxPositions=8192;
    internal const int MaxTriangles=4096;
    internal const int MaxSceneTriangles=8192;
    internal const int MaxCatalogFiles=128;
    internal const string Prefix="Assets/Meshes/";

    /// <summary>Accept only direct portable OBJ filenames under the project mesh library.</summary>
    internal static bool IsPath(string? path)
    {
        if(path is null||!path.StartsWith(Prefix,StringComparison.Ordinal))return false;
        string name=path[Prefix.Length..];
        if(name.Length is <5 or >100||!name.EndsWith(".obj",StringComparison.OrdinalIgnoreCase)||
            name.Any(c=>char.IsControl(c)||"/\\:*?\"<>|".Contains(c))||name.EndsWith(' ')||name.EndsWith('.'))return false;
        string stem=Path.GetFileNameWithoutExtension(name).TrimEnd(' ','.');
        if(stem.Length==0||stem!=Path.GetFileNameWithoutExtension(name))return false;
        string device=stem.Split('.')[0].ToUpperInvariant();
        return device is not ("CON" or "PRN" or "AUX" or "NUL")&&
            !(device.Length==4&&(device.StartsWith("COM")||device.StartsWith("LPT"))&&device[3] is >= '1' and <= '9');
    }

    /// <summary>List direct portable OBJ resources without parsing; audit additionally returns unsafe names for classification.</summary>
    internal static string[] ListCatalog(string root,bool audit=false)
    {
        string full=Path.GetFullPath(root);
        if(!Directory.Exists(full)||(File.GetAttributes(full)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Project root is unavailable or redirected.");
        string assets=Path.Combine(full,"Assets"),meshes=Path.Combine(assets,"Meshes");
        if(!Directory.Exists(assets))return [];
        if((File.GetAttributes(assets)&FileAttributes.ReparsePoint)!=0)throw new InvalidDataException("Mesh library is redirected.");
        if(!Directory.Exists(meshes))return [];
        string directory=DirectoryPath(full,false);
        var entries=Directory.EnumerateFileSystemEntries(directory).Take(513).ToArray();
        if(entries.Length>512)throw new InvalidDataException("Mesh catalog directory entry limit.");
        var paths=entries.Where(path=>audit||(File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))==0)
            .Select(path=>Prefix+Path.GetFileName(path)).Where(IsPath).OrderBy(path=>path,StringComparer.OrdinalIgnoreCase).ToArray();
        if(paths.Length>MaxCatalogFiles||!audit&&paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)
            throw new InvalidDataException("Mesh catalog limit or ambiguous asset paths.");
        return paths;
    }

    /// <summary>Read a regular, non-redirected project resource and validate bounded bytes.</summary>
    internal static ObjTriangle[] Read(string root,string assetPath)
    {
        if(!IsPath(assetPath))throw new InvalidDataException("Invalid mesh resource path.");
        var directory=DirectoryPath(root,false);
        string file=Path.Combine(directory,assetPath[Prefix.Length..]);
        return Parse(ReadBytes(file));
    }

    /// <summary>Validate the selected file once, then publish an isolated copy without overwriting an asset.</summary>
    internal static (string Path,ObjTriangle[] Triangles) Import(string root,string source)
    {
        var full=Path.GetFullPath(source);string name=Path.GetFileName(full);
        if(!IsPath(Prefix+name))throw new InvalidDataException("Invalid OBJ filename.");
        byte[] bytes=ReadBytes(full);var triangles=Parse(bytes);
        var directory=DirectoryPath(root,true);
        var comparison=OperatingSystem.IsWindows()?StringComparison.OrdinalIgnoreCase:StringComparison.Ordinal;
        if(string.Equals(Path.GetDirectoryName(full),directory,comparison))return(Prefix+name,triangles);
        var names=Directory.EnumerateFileSystemEntries(directory).Select(Path.GetFileName).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string stem=Path.GetFileNameWithoutExtension(name);
        string destination=name;
        for(int i=2;names.Contains(destination);i++)
        {
            if(i>10000)throw new IOException("Mesh resource name collision limit.");
            destination=stem[..Math.Min(stem.Length,85)]+"-"+i+".obj";
        }
        var temporary=Path.Combine(directory,".forge-mesh-"+Guid.NewGuid().ToString("N")+".tmp");
        bool owned=false;
        try
        {
            using(var output=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {owned=true;output.Write(bytes);}
            DirectoryPath(root,false);
            AtomicFilePublication.MoveNoReplace(temporary,Path.Combine(directory,destination));owned=false;
        }
        finally
        {
            if(owned)try{DirectoryPath(root,false);File.Delete(temporary);}
                catch(Exception e) when(e is IOException or UnauthorizedAccessException or InvalidDataException){}
        }
        return(Prefix+destination,triangles);
    }

    /// <summary>Load each referenced mesh once and enforce the total triangle budget across all instances.</summary>
    internal static Dictionary<string,ObjTriangle[]> Load(string root,IEnumerable<ScenePrimitive3D> items)
    {
        var result=LoadDistinct(root,items);
        if(!WithinBudget(items,result))throw new InvalidDataException("Scene 3D triangle limit exceeded (8192).");
        return result;
    }

    /// <summary>Validate all levels with one bounded asset cache, not repeated unbounded file reads.</summary>
    internal static void ValidateCatalog(string root,IEnumerable<ForgeSceneManifest> catalog)
    {
        var levels=catalog.Select(ScenePrimitives3D.Read).ToArray();
        var assets=LoadDistinct(root,levels.SelectMany(items=>items));
        if(levels.Any(items=>!WithinBudget(items,assets)))throw new InvalidDataException("Scene 3D triangle limit exceeded (8192).");
    }

    /// <summary>Resolve at most 128 distinct assets, rejecting ambiguous case before reading project files.</summary>
    private static Dictionary<string,ObjTriangle[]> LoadDistinct(string root,IEnumerable<ScenePrimitive3D> items)
    {
        var paths=items.Select(p=>p.AssetPath).OfType<string>().Distinct(StringComparer.Ordinal).ToArray();
        if(paths.Length>MaxCatalogFiles||paths.Distinct(StringComparer.OrdinalIgnoreCase).Count()!=paths.Length)
            throw new InvalidDataException("Mesh catalog limit or ambiguous asset paths.");
        var result=new Dictionary<string,ObjTriangle[]>(StringComparer.Ordinal);
        foreach(var path in paths)result[path]=Read(root,path);
        return result;
    }

    /// <summary>Bound even disabled instances so re-enabling an authored object remains safe.</summary>
    internal static bool WithinBudget(IEnumerable<ScenePrimitive3D> items,IReadOnlyDictionary<string,ObjTriangle[]> assets)
    {
        int count=0;
        foreach(var p in items)
        {
            count+=TriangleBudget(p,assets);
            if(count>MaxSceneTriangles)return false;
        }
        return true;
    }

    /// <summary>Upper bound before applying pose; degenerate transformed faces may contribute fewer triangles.</summary>
    internal static int TriangleBudget(ScenePrimitive3D p,IReadOnlyDictionary<string,ObjTriangle[]> assets)=>p.Kind switch
    {
        "cube"=>12,"plane"=>2,"sphere"=>SceneBuiltInMeshes.SphereTriangleCount,"cylinder"=>SceneBuiltInMeshes.CylinderTriangleCount,
        "obj" when p.AssetPath is { } path&&assets.TryGetValue(path,out var triangles)=>triangles.Length,_=>0
    };

    /// <summary>Parse only positions and triangular/convex quadrilateral faces; other OBJ statements are inert.</summary>
    internal static ObjTriangle[] Parse(byte[] bytes)
    {
        if(bytes.Length is <=0 or >MaxBytes)throw new InvalidDataException("OBJ must be nonempty and at most 2 MiB.");
        string text;
        try{text=new UTF8Encoding(false,true).GetString(bytes);}
        catch(DecoderFallbackException){throw new InvalidDataException("OBJ is not valid UTF-8.");}
        var positions=new List<Vector3>();var triangles=new List<ObjTriangle>();
        using var reader=new StringReader(text.TrimStart('\uFEFF'));
        while(reader.ReadLine() is { } line)
        {
            if(line.Length>4096)throw new InvalidDataException("OBJ line exceeds 4096 characters.");
            var fields=line.Split('#',2)[0].Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(fields.Length==0)continue;
            if(fields[0]=="v")
            {
                if(fields.Length!=4||positions.Count>=MaxPositions)throw new InvalidDataException("OBJ position limit or unsupported vertex format.");
                positions.Add(new(Number(fields[1]),Number(fields[2]),Number(fields[3])));
            }
            else if(fields[0]=="f")
            {
                if(fields.Length is not (4 or 5))throw new InvalidDataException("OBJ supports triangle and convex quad faces only.");
                var points=fields.Skip(1).Select(token=>Position(token,positions)).ToArray();
                if(points.Length==4&&!ConvexQuad(points))throw new InvalidDataException("Triangulate non-convex or non-planar OBJ quads before import.");
                for(int i=1;i<points.Length-1;i++)
                {
                    if(triangles.Count>=MaxTriangles||Vector3.Cross(points[i]-points[0],points[i+1]-points[0]).LengthSquared()<1e-12f)
                        throw new InvalidDataException("OBJ triangle limit or degenerate face.");
                    triangles.Add(new(points[0],points[i],points[i+1]));
                }
            }
        }
        if(triangles.Count==0)throw new InvalidDataException("OBJ contains no mesh faces.");
        return triangles.ToArray();
    }

    /// <summary>Only convex, coplanar quads are fan-triangulated; ambiguous polygons are rejected.</summary>
    private static bool ConvexQuad(Vector3[] p)
    {
        var cross=Vector3.Cross(p[1]-p[0],p[2]-p[0]);if(cross.LengthSquared()<1e-12f)return false;
        var normal=Vector3.Normalize(cross);
        if(MathF.Abs(Vector3.Dot(p[3]-p[0],normal))>.0001f)return false;
        for(int i=0;i<4;i++)
            if(Vector3.Dot(Vector3.Cross(p[(i+1)%4]-p[i],p[(i+2)%4]-p[(i+1)%4]),normal)<=1e-6f)return false;
        return true;
    }

    /// <summary>Resolve signed OBJ position index; texture/normal indices are never dereferenced.</summary>
    private static Vector3 Position(string token,List<Vector3> positions)
    {
        string[] fields=token.Split('/');
        if(fields.Length>3||!int.TryParse(fields[0],NumberStyles.AllowLeadingSign,CultureInfo.InvariantCulture,out int index)||index==0)
            throw new InvalidDataException("Invalid OBJ face index.");
        long i=index>0?(long)index-1:(long)positions.Count+index;
        if(i<0||i>=positions.Count)throw new InvalidDataException("OBJ position index out of range.");
        return positions[(int)i];
    }

    /// <summary>Reject non-finite/excessive coordinates without locale-dependent interpretation.</summary>
    private static float Number(string value)
    {
        if(!float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out float n)||!float.IsFinite(n)||MathF.Abs(n)>100)
            throw new InvalidDataException("Invalid or excessive OBJ position.");
        return n;
    }

    /// <summary>Read an exact bounded regular file; a changed file length is a failed import.</summary>
    private static byte[] ReadBytes(string path)
    {
        var file=new FileInfo(path);
        if(!file.Exists||(file.Attributes&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
            throw new InvalidDataException("Mesh file is missing or redirected.");
        using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        if(stream.Length is <=0 or >MaxBytes)throw new InvalidDataException("OBJ exceeds the 2 MiB byte limit.");
        var bytes=new byte[(int)stream.Length];stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new InvalidDataException("OBJ file changed while reading.");
        return bytes;
    }

    /// <summary>Check each library directory segment before any file operation; optionally create it.</summary>
    private static string DirectoryPath(string root,bool create)
    {
        string value=Path.GetFullPath(root);
        if(!Directory.Exists(value)||(File.GetAttributes(value)&FileAttributes.ReparsePoint)!=0)
            throw new InvalidDataException("Project root is unavailable or redirected.");
        foreach(string segment in new[]{"Assets","Meshes"})
        {
            value=Path.Combine(value,segment);
            if(create&&!Directory.Exists(value))Directory.CreateDirectory(value);
            if(!Directory.Exists(value)||(File.GetAttributes(value)&FileAttributes.ReparsePoint)!=0)
                throw new InvalidDataException("Mesh library is unavailable or redirected.");
        }
        return value;
    }
}
