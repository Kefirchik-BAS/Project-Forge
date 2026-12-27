namespace ProjectForge.Editor;

/// <summary>Private library draft. Only clip routing identities change; frames and authored clips are preserved.</summary>
internal sealed class AnimationTransitionDraft
{
    private readonly SceneAnimationLibrary _original;
    private readonly EditHistory<SceneAnimationLibrary> _history = new();
    internal SceneAnimationLibrary Library { get; private set; }
    internal bool CanUndo => _history.CanUndo;
    internal bool CanRedo => _history.CanRedo;
    internal bool Changed => Library.DefaultId != _original.DefaultId || Library.MovingId != _original.MovingId ||
        Library.Clips.Where((clip,index)=>clip.NextId!=_original.Clips[index].NextId).Any();

    internal AnimationTransitionDraft(SceneAnimationLibrary library)
    {
        library.Validate();
        _original=Library=library;
    }

    /// <summary>Set or clear an end link; loop links are retained but inactive until the clip becomes one-shot.</summary>
    internal bool SetNext(Guid source, Guid? target)
    {
        var clip=Library.Find(source)??throw new InvalidDataException("Unknown source animation clip.");
        if(target==source || target.HasValue&&Library.Find(target) is null)
            throw new InvalidDataException("Invalid completion target.");
        if(clip.NextId==target) return false;
        return Change(Library with { Clips=Library.Clips.Select(item=>item.Id==source?item with {NextId=target}:item).ToArray() });
    }

    /// <summary>Changing the initial clip also clears a conflicting movement role.</summary>
    internal bool SetDefault(Guid clip)
    {
        if(Library.Find(clip) is null) throw new InvalidDataException("Unknown initial clip.");
        if(Library.DefaultId==clip) return false;
        return Change(Library with {DefaultId=clip,MovingId=Library.MovingId==clip?null:Library.MovingId});
    }

    /// <summary>The movement role must refer to a noninitial clip, or be absent.</summary>
    internal bool SetMoving(Guid? clip)
    {
        if(clip is Guid id&&(id==Library.DefaultId||Library.Find(id) is null)) throw new InvalidDataException("Invalid movement clip.");
        if(Library.MovingId==clip) return false;
        return Change(Library with {MovingId=clip});
    }

    /// <summary>Undo/redo only the private routing snapshot.</summary>
    internal void Move(bool redo) => Library=_history.Move(Library,redo);

    /// <summary>Reports only real cycles of active one-shot completion links, not paths into a cycle or dormant loop links.</summary>
    internal HashSet<Guid> CompletionCycles()
    {
        var cycles=new HashSet<Guid>();
        foreach(var clip in Library.Clips)
        {
            var path=new List<Guid>();
            Guid? current=clip.Id;
            while(current is Guid id&&Library.Find(id) is {} next&&!next.Clip.Loop&&next.NextId.HasValue)
            {
                int index=path.IndexOf(id);
                if(index>=0)
                {
                    cycles.UnionWith(path.Skip(index));
                    break;
                }
                path.Add(id);
                current=next.NextId;
            }
        }
        return cycles;
    }

    /// <summary>Validate the next complete snapshot before recording the previous value.</summary>
    private bool Change(SceneAnimationLibrary next)
    {
        next.Validate();
        _history.Record(Library);
        Library=next;
        return true;
    }
}
