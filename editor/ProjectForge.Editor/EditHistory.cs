namespace ProjectForge.Editor;

/// <summary>Bounded history for immutable document snapshots.</summary>
internal sealed class EditHistory<T>
{
    private readonly List<T> past = new();
    private readonly Stack<T> future = new();
    public bool CanUndo => past.Count != 0;
    public bool CanRedo => future.Count != 0;

    /// <summary>Starts a new timeline after a user edit.</summary>
    public void Record(T before)
    {
        if (past.Count == 100) past.RemoveAt(0);
        past.Add(before);
        future.Clear();
    }

    /// <summary>Swaps the current state with the nearest undo or redo snapshot.</summary>
    public T Move(T current, bool redo)
    {
        if (redo)
        {
            if (!CanRedo) return current;
            past.Add(current);
            return future.Pop();
        }
        if (!CanUndo) return current;
        future.Push(current);
        var previous = past[^1];
        past.RemoveAt(past.Count - 1);
        return previous;
    }

    /// <summary>Releases references when leaving a project.</summary>
    public void Clear()
    {
        past.Clear();
        future.Clear();
    }
}
