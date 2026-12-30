using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Publish original generated sprite examples in the existing project-local sprite folder without replacing user assets.</summary>
internal static class GeneratedSpriteFile
{
    /// <summary>Use an internally chosen safe stem and a unique CreateNew file; fail before writing into any redirected folder.</summary>
    internal static string Create(string directory,string stem,SKData bytes)
    {
        if(stem.Length is <1 or >48||stem.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-')||bytes.Size<=0||bytes.Size>64L*1024*1024)
            throw new InvalidDataException("Invalid generated sprite data.");
        var root=Path.GetFullPath(directory);
        string folder=SafeFolder(root);
        string name=stem+"-"+Guid.NewGuid().ToString("N")[..12]+".png";
        string full=Path.Combine(folder,name);
        bool created=false;
        try
        {
            if(SafeFolder(root)!=folder)throw new IOException("Generated sprite folder changed.");
            using(var output=new FileStream(full,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {created=true;bytes.SaveTo(output);}
            return "Assets/Sprites/"+name;
        }
        catch
        {
            if(created&&SafeFolder(root)==folder)File.Delete(full);
            throw;
        }
    }

    /// <summary>Reuse only exact original atlas bytes from the known project asset list; otherwise publish a new file without overwriting.</summary>
    internal static string FindOrCreate(string directory,IEnumerable<string> paths,string stem,SKData png)
    {
        if(stem.Length is <1 or >48||stem.Any(c=>!char.IsAsciiLetterOrDigit(c)&&c!='-')||png.Size<=0||png.Size>64L*1024*1024)
            throw new InvalidDataException("Invalid generated sprite data.");
        byte[] expected=png.ToArray();
        string prefix="Assets/Sprites/"+stem+"-";
        foreach(string path in paths.Where(p=>p.StartsWith(prefix,StringComparison.Ordinal)&&p.EndsWith(".png",StringComparison.Ordinal)).Take(64))
        {
            string? full=ProjectSpritePath.Resolve(directory,path);
            if(full is null)continue;
            try
            {
                using var input=new FileStream(full,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(input.Length!=expected.Length)continue;
                var actual=new byte[expected.Length];input.ReadExactly(actual);
                if(actual.AsSpan().SequenceEqual(expected))return path;
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException){ }
        }
        return Create(directory,stem,png);
    }

    /// <summary>Reject all redirected or missing project directory segments before any write.</summary>
    private static string SafeFolder(string root)
    {
        var folder=root;
        foreach(string segment in new[]{"","Assets","Sprites"})
        {
            folder=Path.Combine(folder,segment);
            if((File.GetAttributes(folder)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
                throw new IOException("Generated sprite folder is missing or redirected.");
        }
        return folder;
    }
}
