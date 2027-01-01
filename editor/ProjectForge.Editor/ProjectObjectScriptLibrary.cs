using System.Security.Cryptography;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Local, direct package catalog. Browsing never creates folders or changes graphs.</summary>
internal static class ProjectObjectScriptLibrary
{
    internal const string RelativeFolder="Scripts/ObjectLibrary";
    private const int MaxEntries=512, MaxPackages=128;
    private const long MaxCatalogBytes=16L*1024*1024;

    internal sealed record Entry(string File,string? Digest,GraphDocument? Package,bool IsBuiltIn=false)
    {
        public override string ToString()=>Package is {} package
            ? IsBuiltIn?package.Name:package.Name+" · "+File
            : File+" · "+EditorLocalization.Get("ObjScriptLibraryInvalid");
    }
    internal sealed record Listing(Entry[] Entries,bool Incomplete);

    private static InvalidDataException Unsafe()=>new(EditorLocalization.Get("ObjScriptLibraryUnsafe"));
    private static InvalidDataException Stale()=>new(EditorLocalization.Get("ObjScriptLibraryStale"));

    /// <summary>Reject redirected or occupied directory paths even if a link is dangling.</summary>
    private static bool SafeDirectory(string path,bool create)
    {
        FileAttributes attributes;
        try{attributes=File.GetAttributes(path);}
        catch(Exception error) when(error is FileNotFoundException or DirectoryNotFoundException)
        {
            if(!create)return false;
            Directory.CreateDirectory(path);
            attributes=File.GetAttributes(path);
        }
        if((attributes&FileAttributes.Directory)==0||(attributes&FileAttributes.ReparsePoint)!=0)throw Unsafe();
        return true;
    }

    /// <summary>Resolve only the project root and two fixed child folders.</summary>
    internal static string? Folder(ForgeProjectManifest project,bool create,bool events=false)
    {
        string root=Path.GetDirectoryName(Path.GetFullPath(project.ProjectFilePath))!;
        if(!SafeDirectory(root,false))throw Unsafe();
        string scripts=Path.Combine(root,"Scripts");
        if(!SafeDirectory(scripts,create))return null;
        string folder=Path.Combine(scripts,events?"Events":"ObjectLibrary");
        return SafeDirectory(folder,create)?folder:null;
    }

    private static string FilePath(string folder,string file)
    {
        if(string.IsNullOrEmpty(file)||file.Length>200||file!=Path.GetFileName(file)||
            file.Any(c=>c<32||"<>:\"/\\|?*".Contains(c))||
            !string.Equals(Path.GetExtension(file),GraphObjectScriptPackageFile.Extension,StringComparison.OrdinalIgnoreCase))
            throw Unsafe();
        return Path.Combine(folder,file);
    }

    /// <summary>Read the bounded exact regular file and validate the detached closure.</summary>
    private static async Task<(byte[] Bytes,GraphDocument Package)> ReadAsync(string path,long remaining)
    {
        if((File.GetAttributes(path)&(FileAttributes.ReparsePoint|FileAttributes.Directory))!=0)throw Unsafe();
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,true);
        if(stream.Length is <1 or >GraphJson.MaxBytes||stream.Length>remaining)throw GraphObjectScriptPackageFile.Invalid();
        byte[] bytes=new byte[(int)stream.Length];
        await stream.ReadExactlyAsync(bytes).ConfigureAwait(false);
        if(stream.ReadByte()!=-1)throw GraphObjectScriptPackageFile.Invalid();
        return(bytes,GraphObjectScriptPackageFile.Parse(bytes));
    }

    /// <summary>List direct package files, including invalid rows, at fixed entry and aggregate byte limits.</summary>
    internal static async Task<Listing> ReadCatalogAsync(ForgeProjectManifest project)
    {
        string? folder=Folder(project,false);
        if(folder is null)return new([],false);
        var entries=Directory.EnumerateFileSystemEntries(folder).Take(MaxEntries+1).ToArray();
        var candidates=entries.Take(MaxEntries).Select(Path.GetFileName).OfType<string>()
            .Where(s=>string.Equals(Path.GetExtension(s),GraphObjectScriptPackageFile.Extension,StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.OrdinalIgnoreCase).ThenBy(s=>s,StringComparer.Ordinal).ToArray();
        bool incomplete=entries.Length>MaxEntries||candidates.Length>MaxPackages;
        var rows=new List<Entry>();long remaining=MaxCatalogBytes;
        foreach(string file in candidates.Take(MaxPackages))
        {
            try
            {
                string path=FilePath(folder,file);
                if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)throw Unsafe();
                long length=new FileInfo(path).Length;
                if(length>remaining){incomplete=true;break;}
                // Charge invalid files too, so malicious packages cannot bypass the aggregate read bound.
                remaining-=Math.Max(0,length);
                var (bytes,package)=await ReadAsync(path,length).ConfigureAwait(false);
                rows.Add(new(file,Convert.ToHexString(SHA256.HashData(bytes)),package));
            }
            catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or
                InvalidDataException or System.Text.Json.JsonException or GraphDiagnosticException or InvalidOperationException)
            {rows.Add(new(file,null,null));}
        }
        return new(rows.ToArray(),incomplete);
    }

    /// <summary>Re-read the exact selected revision; never substitute a changed source silently.</summary>
    internal static async Task<GraphDocument> ReadSelectedAsync(ForgeProjectManifest project,Entry entry)
    {
        if(entry.Digest is null||entry.Package is null)throw Stale();
        try
        {
            if(entry.IsBuiltIn)
            {
                // A built-in selection is an immutable reviewed in-memory revision, never a project path.
                byte[] source=GraphObjectScriptPackageFile.Serialize(entry.Package);
                if(Convert.ToHexString(SHA256.HashData(source))!=entry.Digest)throw Stale();
                return GraphObjectScriptPackageFile.Parse(source);
            }
            string folder=Folder(project,false)??throw Stale();
            var (bytes,package)=await ReadAsync(FilePath(folder,entry.File),GraphJson.MaxBytes).ConfigureAwait(false);
            if(Convert.ToHexString(SHA256.HashData(bytes))!=entry.Digest)throw Stale();
            return package;
        }
        catch(Exception error) when(error is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidDataException or System.Text.Json.JsonException or GraphDiagnosticException or InvalidOperationException)
        {throw Stale();}
    }

    /// <summary>Publish only after explicit review, under a unique readable name; never overwrite.</summary>
    internal static async Task<string> SaveNewAsync(ForgeProjectManifest project,GraphDocument package)
    {
        GraphObjectScriptPackageFile.Validate(package);
        string folder=Folder(project,true)!;
        string slug=new(package.Name.Take(48).Select(c=>char.IsLetterOrDigit(c)||c=='-'?c:'-').ToArray());
        string file="script-"+slug.Trim('-')+"-"+Guid.NewGuid().ToString("N")+GraphObjectScriptPackageFile.Extension;
        await GraphObjectScriptPackageFile.SaveNewAsync(FilePath(folder,file),package).ConfigureAwait(false);
        return RelativeFolder+"/"+file;
    }
}
