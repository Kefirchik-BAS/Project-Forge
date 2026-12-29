namespace ProjectForge.Gameplay;

/// <summary>Opaque exact slot review; a bounded corrupt file remains occupied but has no decoded save.</summary>
public sealed class CheckpointSlotReview
{
    internal CheckpointSlotReview(string appData,Guid project,int slot,byte[]? bytes,CheckpointSave? save)
    { AppData=appData;Project=project;Slot=slot;Bytes=bytes;Save=save; }
    internal string AppData { get; }
    internal Guid Project { get; }
    internal int Slot { get; }
    internal byte[]? Bytes { get; }
    public bool Occupied=>Bytes is not null;
    public CheckpointSave? Save { get; }
}

/// <summary>The selected local slot no longer has the exact bytes reviewed by the player.</summary>
public sealed class CheckpointSlotChangedException():IOException("Checkpoint slot changed after review.") { }

/// <summary>Independent local slots per immutable project ID; writing requires an explicit Save call.</summary>
public sealed class CheckpointSaveStore
{
    public const int SlotCount = 3;
    private readonly string _appData;
    private readonly int _slot;
    private readonly Guid _project;

    /// <summary>Creates one of the three manual slots.</summary>
    public CheckpointSaveStore(string appData, Guid project, int slot = 1) : this(appData, project, slot, false) { }

    /// <summary>Opens the separate automatic slot; no manual slot can be overwritten by this store.</summary>
    public static CheckpointSaveStore Autosave(string appData, Guid project) => new(appData, project, 0, true);

    private CheckpointSaveStore(string appData, Guid project, int slot, bool automatic)
    {
        if (project == Guid.Empty || !Path.IsPathFullyQualified(appData) ||
            (automatic ? slot != 0 : slot is < 1 or > SlotCount))
            throw new ArgumentException("Expected an absolute app-data root, project identity and valid slot.");
        _appData = Path.GetFullPath(appData);
        _project = project;
        _slot = slot;
    }

    /// <summary>Rejects redirected or non-directory path segments beneath the application-data root.</summary>
    private static bool DirectoryReady(string directory, bool create)
    {
        if (!Directory.Exists(directory))
        {
            if (!create) return false;
            Directory.CreateDirectory(directory);
        }
        if ((File.GetAttributes(directory) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != FileAttributes.Directory)
            throw new InvalidDataException("Checkpoint folder is redirected.");
        return true;
    }

    /// <summary>Returns the fixed slot path only after checking all existing segments.</summary>
    private string? SlotPath(bool create)
    {
        string directory = _appData;
        if (!DirectoryReady(directory, create)) return null;
        foreach (var name in new[] { "ProjectForge", "Saves", _project.ToString("N") })
        {
            directory = Path.Combine(directory, name);
            if (!DirectoryReady(directory, create)) return null;
        }
        // Preserve the original SAVE-01 filename for slot 1.
        string fileName = _slot switch
        {
            0 => "checkpoint-auto.json",
            1 => "checkpoint.json",
            _ => "checkpoint-" + _slot.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".json"
        };
        string slot = Path.Combine(directory, fileName);
        // GetAttributes also rejects an existing dangling symlink on platforms that expose it.
        try
        {
            if ((File.GetAttributes(slot) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
                throw new InvalidDataException("Checkpoint slot is redirected.");
        }
        catch (FileNotFoundException) { }
        return slot;
    }

    /// <summary>Checks presence without creating directories or reading a save.</summary>
    public bool Exists()
    {
        var path = SlotPath(false);
        return path is not null && File.Exists(path);
    }

    /// <summary>Read a bounded exact slot snapshot, including an empty or corrupt file for safe overwrite review.</summary>
    private byte[]? ReadExistingBytes()
    {
        string? path=SlotPath(false);
        if(path is null||!File.Exists(path))return null;
        using var stream=File.Open(path,FileMode.Open,FileAccess.Read,FileShare.Read);
        long length=stream.Length;
        if(length>CheckpointSaveCodec.MaxBytes)throw new InvalidDataException("Checkpoint size limit.");
        var bytes=new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if(stream.ReadByte()!=-1)throw new InvalidDataException("Checkpoint changed during read.");
        return bytes;
    }

    /// <summary>Reads and validates the selected save without modifying its file.</summary>
    public CheckpointSave Load()=>CheckpointSaveCodec.Decode(ReadExistingBytes()??throw new FileNotFoundException("No checkpoint save."),_project);

    /// <summary>Review the exact bounded file bytes; corrupt or foreign data is not decoded as a playable save.</summary>
    public CheckpointSlotReview Review()
    {
        var bytes=ReadExistingBytes();CheckpointSave? save=null;
        if(bytes is not null)
        {
            try{save=CheckpointSaveCodec.Decode(bytes,_project);}catch(InvalidDataException){}
        }
        return new(_appData,_project,_slot,bytes,save);
    }

    /// <summary>Read the current slot and require exact reviewed bytes, without publishing or claiming cross-process CAS.</summary>
    public CheckpointSlotReview RequireCurrentReview(CheckpointSlotReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if(review.AppData!=_appData||review.Project!=_project||review.Slot!=_slot)
            throw new ArgumentException("Checkpoint review belongs to another slot.",nameof(review));
        var current=Review();
        if(current.Bytes is null?review.Bytes is not null:review.Bytes is null||!current.Bytes.AsSpan().SequenceEqual(review.Bytes))
            throw new CheckpointSlotChangedException();
        return current;
    }

    /// <summary>Atomically replaces the explicit slot only after successful validation and durable staging.</summary>
    public void Save(CheckpointSave save)=>SaveCore(save,null);

    /// <summary>Replace only the exact reviewed manual slot; this is a recheck, not a cross-process file CAS.</summary>
    public void SaveReviewed(CheckpointSave save,CheckpointSlotReview review)
    {
        ArgumentNullException.ThrowIfNull(review);
        if(_slot==0||review.AppData!=_appData||review.Project!=_project||review.Slot!=_slot)
            throw new ArgumentException("Checkpoint review belongs to another slot.",nameof(review));
        SaveCore(save,review);
    }

    private void SaveCore(CheckpointSave save,CheckpointSlotReview? review)
    {
        byte[] bytes = CheckpointSaveCodec.Encode(save, _project);
        string path = SlotPath(true)!;
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        bool owned = false;
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                owned = true;
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            // Recheck target before replacing the slot, never follow a redirected filename.
            if (SlotPath(false) != path) throw new IOException("Checkpoint directory changed.");
            if(review is not null)
            {
                var current=ReadExistingBytes();
                if(current is null?review.Bytes is not null:review.Bytes is null||!current.AsSpan().SequenceEqual(review.Bytes))
                    throw new CheckpointSlotChangedException();
            }
            // A reviewed empty slot must be published by the platform's atomic no-replace operation;
            // managed File.Move(overwrite:false) can race on Unix. Occupied review remains a byte recheck, not CAS.
            if(review is {Occupied:false})AtomicFilePublication.MoveNoReplace(temporary,path);
            else File.Move(temporary,path,overwrite:true);
        }
        finally { if (owned && File.Exists(temporary)) File.Delete(temporary); }
    }
}
