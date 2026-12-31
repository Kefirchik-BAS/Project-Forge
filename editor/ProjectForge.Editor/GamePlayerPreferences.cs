using System.Text.Json;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Local player settings are independent of authored scene data and checkpoint progress.</summary>
internal sealed record GamePlayerPreferences(int Volume=100,bool Muted=false,bool FullScreen=false)
{
    internal int EffectiveVolume=>Muted?0:Volume;
}

/// <summary>Small versioned local file, scoped by immutable project identity. No redirects or unbounded reads.</summary>
internal sealed class GamePlayerPreferencesStore(string appData,Guid project)
{
    internal const int MaxBytes=4096;

    private static bool DirectoryReady(string directory,bool create)
    {
        if(!Directory.Exists(directory))
        {
            if(!create)return false;
            Directory.CreateDirectory(directory);
        }
        if((File.GetAttributes(directory)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=FileAttributes.Directory)
            throw new InvalidDataException("Player preferences folder is redirected.");
        return true;
    }

    private string? SettingsPath(bool create)
    {
        if(!Path.IsPathFullyQualified(appData)||project==Guid.Empty)throw new InvalidDataException("Player preferences unavailable.");
        string directory=Path.GetFullPath(appData);
        if(!DirectoryReady(directory,create))return null;
        foreach(var name in new[]{"ProjectForge","PlayerPreferences",project.ToString("N")})
        {
            directory=Path.Combine(directory,name);
            if(!DirectoryReady(directory,create))return null;
        }
        string path=Path.Combine(directory,"settings.json");
        try
        {
            if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)
                throw new InvalidDataException("Player preferences file is redirected.");
        }catch(FileNotFoundException){}
        return path;
    }

    private byte[]? ReadBytes()
    {
        string? path=SettingsPath(false);
        if(path is null||!File.Exists(path))return null;
        using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        long length=stream.Length;
        if(length>MaxBytes)throw new InvalidDataException("Player preferences size limit.");
        var bytes=new byte[checked((int)length)];stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new IOException("Player preferences changed during read.");
        return bytes;
    }

    /// <summary>Unknown, malformed or unavailable settings use safe defaults; opening never writes a file.</summary>
    internal GamePlayerPreferences Load(out bool unavailable,GamePlayerPreferences? defaults=null)
    {
        unavailable=false;
        try
        {
            if(ReadBytes() is not {} bytes)return defaults??new();
            using var json=JsonDocument.Parse(bytes,new JsonDocumentOptions{MaxDepth=2});
            var value=json.RootElement;
            if(value.ValueKind!=JsonValueKind.Object||value.EnumerateObject().Count()!=4||
                !value.TryGetProperty("version",out var version)||version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out int v)||v!=1||
                !value.TryGetProperty("volume",out var volume)||volume.ValueKind!=JsonValueKind.Number||!volume.TryGetInt32(out int level)||level is <0 or >100||
                !value.TryGetProperty("muted",out var muted)||muted.ValueKind is not(JsonValueKind.True or JsonValueKind.False)||
                !value.TryGetProperty("fullScreen",out var full)||full.ValueKind is not(JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid player preferences.");
            return new(level,muted.GetBoolean(),full.GetBoolean());
        }
        catch(Exception error)when(IsFileError(error)){unavailable=true;return defaults??new();}
    }

    /// <summary>Publish only an explicit player change, after staging and a bounded exact recheck of current file bytes.</summary>
    internal void Save(GamePlayerPreferences value)
    {
        if(value.Volume is <0 or >100)throw new ArgumentOutOfRangeException(nameof(value));
        byte[]? before=ReadBytes();
        byte[] bytes=JsonSerializer.SerializeToUtf8Bytes(new{version=1,volume=value.Volume,muted=value.Muted,fullScreen=value.FullScreen});
        if(before is not null&&before.SequenceEqual(bytes))return;
        string path=SettingsPath(true)!,temporary=path+"."+Guid.NewGuid().ToString("N")+".tmp";
        bool owned=false;
        try
        {
            using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {owned=true;stream.Write(bytes);stream.Flush(true);}
            if(SettingsPath(false)!=path)throw new IOException("Player preferences directory changed.");
            var current=ReadBytes();
            if(current is null?before is not null:before is null||!current.SequenceEqual(before))
                throw new IOException("Player preferences changed during save.");
            if(before is null)AtomicFilePublication.MoveNoReplace(temporary,path);
            else File.Move(temporary,path,overwrite:true);
        }
        finally{if(owned&&File.Exists(temporary))File.Delete(temporary);}
    }

    internal static bool IsFileError(Exception error)=>error is IOException or InvalidDataException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or JsonException;
}
