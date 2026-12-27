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
