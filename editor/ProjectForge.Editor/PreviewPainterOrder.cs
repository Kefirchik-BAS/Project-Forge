using System.Collections;

namespace ProjectForge.Editor;

/// <summary>
/// Remembers a stable layer/depth permutation for immutable runtime frames. A changed
/// pose or sprite does not itself require a sort; the current keys still must prove it.
/// </summary>
internal sealed class PreviewPainterOrder<T>(Func<T, int> layer, Func<T, double> depth)
{
    private IReadOnlyList<T>? _source;
    private IReadOnlyList<T>? _ordered;
    // A published view owns this array; never mutate it when a later frame changes order.
    private int[]? _permutation;
    private bool _depth;

    /// <summary>Release cached frame references on world disposal without changing detached orders.</summary>
    internal void Clear()
    {
        _source = null;
        _ordered = null;
        _permutation = null;
        _depth = false;
    }

    /// <summary>
    /// Return the original list when already ordered, otherwise a stable order. Only
    /// caller-owned immutable snapshots opt into caching. Mutable input retains the
    /// previous deferred LINQ order so edits are not hidden by a stale cache.
    /// </summary>
    internal IEnumerable<T> Order(IReadOnlyList<T> source, bool depthSort, bool immutable)
    {
        if (!immutable)
            return IsOrdered(source, depthSort, null) ? source :
                source.OrderBy(layer).ThenBy(value => depthSort ? depth(value) : 0);

        bool sameDepth = depthSort == _depth;
        if (sameDepth && ReferenceEquals(source, _source) && _ordered is not null)
        {
            // Static frames may be redrawn indefinitely. Promote a reused view once
            // to a contiguous private array; iteration then costs the old cached-array path.
            if (_ordered is OrderedFrame view) view.Promote();
            return _ordered;
        }

        if (sameDepth && _permutation is { } existing && existing.Length == source.Count &&
            IsOrdered(source, depthSort, existing))
            return Publish(source, depthSort, existing);

        if (IsOrdered(source, depthSort, null))
            return Publish(source, depthSort, null);

        // A strict key (layer, depth, authored index) makes Array.Sort stable
        // in effect while avoiding LINQ's separate buffers for each key selector.
        // On the first sort of a shape/mode, retain the same contiguous result
        // used by the legacy static-frame cache. Later changing frames need only
        // a projection; a reused projection can be promoted if it becomes static.
        bool initialSort = _permutation is null || !sameDepth || _permutation.Length != source.Count;
        var keys = new SortKey[source.Count];
        for (int i = 0; i < keys.Length; i++)
        {
            var value = source[i];
            keys[i] = new(layer(value), i, depthSort ? depth(value) : 0);
        }
        Array.Sort(keys);
        var order = new int[keys.Length];
        for (int i = 0; i < order.Length; i++) order[i] = keys[i].Index;
        return Publish(source, depthSort, order, initialSort);
    }

    /// <summary>Total ordering: authored index makes equal layer/depth values deterministic and stable.</summary>
    private readonly record struct SortKey(int Layer, int Index, double Depth) : IComparable<SortKey>
    {
        public int CompareTo(SortKey other)
        {
            int compare = Layer.CompareTo(other.Layer);
            if (compare != 0) return compare;
            compare = Depth.CompareTo(other.Depth);
            return compare != 0 ? compare : Index.CompareTo(other.Index);
        }
    }

    /// <summary>Validate all adjacent keys in the proposed order, including authored tie order.</summary>
    private bool IsOrdered(IReadOnlyList<T> source, bool depthSort, int[]? permutation)
    {
        if (source.Count < 2) return true;
        int previousIndex = permutation is null ? 0 : permutation[0];
        var previous = source[previousIndex];
        int previousLayer = layer(previous);
        double previousDepth = depthSort ? depth(previous) : 0;
        for (int position = 1; position < source.Count; position++)
        {
            int index = permutation is null ? position : permutation[position];
            var current = source[index];
            int currentLayer = layer(current);
            double currentDepth = depthSort ? depth(current) : 0;
            if (currentLayer < previousLayer) return false;
            if (currentLayer == previousLayer)
            {
                // CompareTo, like default LINQ ordering, includes deterministic NaN
                // behavior for synthetic callers; validated native poses are finite.
                int comparison = depthSort ? currentDepth.CompareTo(previousDepth) : 0;
                if (comparison < 0 || (comparison == 0 && index < previousIndex)) return false;
            }
            previousIndex = index;
            previousLayer = currentLayer;
            previousDepth = currentDepth;
        }
        return true;
    }

    /// <summary>Bind the proven order to *this* frame only; previously published views remain unchanged.</summary>
    private IReadOnlyList<T> Publish(IReadOnlyList<T> source, bool depthSort, int[]? permutation, bool materialize = false)
    {
        _source = source;
        _depth = depthSort;
        _permutation = permutation;
        if (permutation is null) return _ordered = source;
        if (!materialize) return _ordered = new OrderedFrame(source, permutation);
        // As with the old internal cache, this detached array is published once
        // and never written by the painter. The immutable source is not modified.
        var rows = new T[permutation.Length];
        for (int i = 0; i < rows.Length; i++) rows[i] = source[permutation[i]];
        return _ordered = rows;
    }

    /// <summary>Read-only projection over immutable records; a persistently reused frame can be compacted once.</summary>
    private sealed class OrderedFrame(IReadOnlyList<T> source, int[] permutation) : IReadOnlyList<T>
    {
        private T[]? _materialized;
        public int Count => permutation.Length;
        public T this[int index] => _materialized is { } rows ? rows[index] : source[permutation[index]];

        /// <summary>Keep the same view identity while allowing repeated static draws to enumerate a contiguous array.</summary>
        internal void Promote()
        {
            if (_materialized is not null) return;
            var rows = new T[permutation.Length];
            for (int i = 0; i < rows.Length; i++) rows[i] = source[permutation[i]];
            _materialized = rows;
        }

        public IEnumerator<T> GetEnumerator() => _materialized is { } rows
            ? ((IEnumerable<T>)rows).GetEnumerator() : Project().GetEnumerator();

        private IEnumerable<T> Project()
        {
            foreach (int index in permutation)
                yield return source[index];
        }

        IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();
    }
}
