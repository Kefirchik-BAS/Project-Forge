using Avalonia.Controls;

namespace ProjectForge.Editor;

/// <summary>Collect painter-ordered controls and update only changed membership or order in the world canvas.</summary>
internal sealed class PreviewVisualFrame
{
    private readonly List<Control> _next = new();
    private readonly HashSet<Control> _wanted = new(ReferenceEqualityComparer.Instance);

    /// <summary>Start a new frame without detaching active visuals.</summary>
    internal void Begin()
    {
        _next.Clear();
        _wanted.Clear();
    }

    /// <summary>Stage each control exactly once, in back-to-front order.</summary>
    internal void Add(Control control)
    {
        if (!_wanted.Add(control)) throw new InvalidOperationException("Duplicate preview visual.");
        _next.Add(control);
    }

    /// <summary>Leave unchanged controls attached; reconcile removals, additions and painter-order changes.</summary>
    internal void Apply(Controls children)
    {
        for (int i = children.Count - 1; i >= 0; i--)
            if (!_wanted.Contains(children[i])) children.RemoveAt(i);

        for (int i = 0; i < _next.Count; i++)
        {
            var control = _next[i];
            if (i == children.Count) { children.Add(control); continue; }
            if (ReferenceEquals(children[i], control)) continue;
            int index = children.IndexOf(control);
            if (index < 0) children.Insert(i, control);
            else children.Move(index, i);
        }
    }

    /// <summary>Detach and discard every staged reference on world replacement or close.</summary>
    internal void Clear(Controls children)
    {
        children.Clear();
        Begin();
    }
}
