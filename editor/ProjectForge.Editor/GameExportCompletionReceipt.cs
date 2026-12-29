using System.Security.Cryptography;

namespace ProjectForge.Editor;

/// <summary>Ephemeral snapshot of the exact staged export. Failure to snapshot never invalidates the completed export.</summary>
internal sealed class GameExportCompletionReceipt
{
    private const int MaxEntries=4096,MaxDepth=24;
    private const long MaxBytes=1024L*1024*1024;
    private readonly Dictionary<string,string>? _files;
    internal string Executable{get;}
    internal string Folder{get;}
    internal bool HasPackagedCSharp{get;}
    internal bool CanQuickLaunch=>_files is not null&&!HasPackagedCSharp;

    private GameExportCompletionReceipt(string executable,bool csharp,Dictionary<string,string>? files)
    {
        Executable=Path.GetFullPath(executable);Folder=Path.GetDirectoryName(Executable)!;
        HasPackagedCSharp=csharp;_files=files;
    }

    /// <summary>Read a regular, nonredirected package before publication; only the UI export path requests this receipt.</summary>
    internal static GameExportCompletionReceipt Capture(string staging,string publishedExecutable,bool csharp)
    {
        Dictionary<string,string>? files=null;
        if(!csharp)
        {
            try{files=Snapshot(staging);}
            catch(Exception error)when(IsFileError(error)){}
        }
        return new(publishedExecutable,csharp,files);
    }

    private static void RequireDirectory(string path)
    {
        for(DirectoryInfo? directory=new(Path.GetFullPath(path));directory is not null;directory=directory.Parent)
            if((File.GetAttributes(directory.FullName)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
                throw new InvalidDataException("Unsafe exported directory.");
    }

    internal string RequireFolder()
    {
        RequireDirectory(Folder);return Folder;
    }

    /// <summary>Recheck exact published package bytes and paths; this is not a sandbox or an interprocess atomic guarantee.</summary>
    internal string RequireLaunch()
    {
        if(!CanQuickLaunch||_files is null)throw new InvalidDataException("Quick launch unavailable.");
        var actual=Snapshot(Folder);
        if(actual.Count!=_files.Count||actual.Any(pair=>!_files.TryGetValue(pair.Key,out var hash)||hash!=pair.Value))
            throw new InvalidDataException("Exported game changed.");
        RequireDirectory(Folder);
        if((File.GetAttributes(Executable)&(FileAttributes.Directory|FileAttributes.ReparsePoint|FileAttributes.Device))!=0)
            throw new InvalidDataException("Unsafe exported executable.");
        return Executable;
    }

    private static Dictionary<string,string> Snapshot(string root)
    {
        root=Path.GetFullPath(root);RequireDirectory(root);
        var files=new Dictionary<string,string>(StringComparer.Ordinal);
        var pending=new Stack<(string Path,int Depth)>();pending.Push((root,0));
        int entries=0;long bytes=0;
        var buffer=new byte[64*1024];
        while(pending.TryPop(out var folder))
        {
            if(folder.Depth>MaxDepth)throw new InvalidDataException("Export depth limit.");
            // Recheck each parent immediately before traversal, not only when queued.
            RequireDirectory(folder.Path);
            foreach(var path in Directory.EnumerateFileSystemEntries(folder.Path))
            {
                if(++entries>MaxEntries)throw new InvalidDataException("Export entry limit.");
                var attributes=File.GetAttributes(path);
                if((attributes&(FileAttributes.ReparsePoint|FileAttributes.Device))!=0)throw new InvalidDataException("Unsafe export entry.");
                if((attributes&FileAttributes.Directory)!=0){pending.Push((path,folder.Depth+1));continue;}
                // Every exported runtime/data file is nonempty; refuse special or empty entries before opening.
                long length=new FileInfo(path).Length;
                if(length<=0||length>MaxBytes-bytes)throw new InvalidDataException("Export snapshot size limit.");
                bytes+=length;
                using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
                if(stream.Length!=length)throw new IOException("Export file changed.");
                using var hash=IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
                for(long remaining=length;remaining>0;)
                {
                    int count=(int)Math.Min(remaining,buffer.Length);
                    stream.ReadExactly(buffer.AsSpan(0,count));hash.AppendData(buffer,0,count);remaining-=count;
                }
                if(stream.ReadByte()!=-1)throw new IOException("Export file changed.");
                files.Add(Path.GetRelativePath(root,path).Replace('\\','/'),Convert.ToHexString(hash.GetHashAndReset()));
            }
        }
        if(!files.ContainsKey("Game.exe")||!files.ContainsKey("Data/Project.forgeproj"))
            throw new InvalidDataException("Incomplete exported game.");
        return files;
    }

    internal static bool IsFileError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or CryptographicException or System.Security.SecurityException;
}
