namespace ProjectForge.Editor;

/// <summary>Bounded history for immutable document snapshots.</summary>
internal sealed record EditHistoryReview<T>(long Revision,int CurrentIndex,T[] States);

internal sealed class EditHistory<T>
{
    private readonly List<T> past = new();
    private readonly Stack<T> future = new();
    public long Revision { get; private set; }

    /// <summary>Chronological retained snapshots; the future stack enumerates nearest redo first.</summary>
    public EditHistoryReview<T> Capture(T current) =>
        new(Revision,past.Count,past.Append(current).Concat(future).ToArray());

    /// <summary>Move through exactly the existing undo/redo states, without recording a new edit or refreshing UI between steps.</summary>
    public bool TryMoveTo(T current,long expectedRevision,int index,out T state)
    {
        state=current;
        int from=past.Count;
        if(expectedRevision!=Revision||index<0||index>=past.Count+1+future.Count||index==from)return false;
        bool redo=index>from;
        for(int i=0;i<Math.Abs(index-from);i++)state=Move(state,redo);
        return true;
    }
    public bool CanUndo => past.Count != 0;
    public bool CanRedo => future.Count != 0;

    /// <summary>Starts a new timeline after a user edit.</summary>
    public void Record(T before)
    {
        if (past.Count == 100) past.RemoveAt(0);
        past.Add(before);
        future.Clear();
        Revision++;
    }

    /// <summary>Swaps the current state with the nearest undo or redo snapshot.</summary>
    public T Move(T current, bool redo)
    {
        if (redo)
        {
            if (!CanRedo) return current;
            past.Add(current);
            Revision++;
            return future.Pop();
        }
        if (!CanUndo) return current;
        future.Push(current);
        var previous = past[^1];
        past.RemoveAt(past.Count - 1);
        Revision++;
        return previous;
    }

    /// <summary>Releases references when leaving a project.</summary>
    public void Clear()
    {
        past.Clear();
        future.Clear();
        Revision++;
    }
}
