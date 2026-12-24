using Avalonia;

namespace ProjectForge.Editor;

/// <summary>One transition for the controlled entity and a specific collider UUID.</summary>
internal readonly record struct PreviewTriggerEvent(Guid Other, bool Entered);

internal sealed partial class EngineRuntimeService
{
    private (Guid Id, CollisionIndex Index)[] _triggerZones = [];
    private readonly HashSet<Guid> _insideTriggers = new();
    private readonly Queue<PreviewTriggerEvent> _triggerEvents = new();
    private int _discardedTriggerEvents;
    private readonly HashSet<Guid> _collected = new();
    private int _goalCount;
    private bool _lockedFinish;
    internal bool GameWon { get; private set; }
    internal bool GameLost { get; private set; }
    internal bool GameEnded => GameWon || GameLost;

    /// <summary>Show progress only for scenes with gameplay actions.</summary>
    internal string GameStatus()
    {
        if (GameLost) return EditorLocalization.Get("GameLost");
        if (GameWon) return EditorLocalization.Get("GameWon");
        string count = _goalCount == 0 ? "" : EditorLocalization.Format("GameCount", _collected.Count, _goalCount);
        return _lockedFinish ? count + " · " + EditorLocalization.Get("GameLocked") : count;
    }

    /// <summary>Builds static trigger indexes once for only reciprocally allowed collider pairs.</summary>
    private void ConfigureTriggers(Guid player, SceneBox2D shape)
    {
        _insideTriggers.Clear();
        _collected.Clear();
        GameWon = GameLost = _lockedFinish = false;
        _triggerEvents.Clear();
        _discardedTriggerEvents = 0;
        _triggerZones = _movingBox.Length == 0 ? [] : _boxes
            .Where(pair => pair.Key != player && (shape.IsTrigger || pair.Value.Shape.IsTrigger) &&
                shape.CanCollide(pair.Value.Shape))
            .OrderBy(pair => pair.Value.Shape.TriggerAction).ThenBy(pair => pair.Key)
            .Select(pair => (pair.Key, new CollisionIndex(pair.Value.Parts))).ToArray();
        _goalCount = _triggerZones.Count(zone => _boxes[zone.Id].Shape.TriggerAction == 1);
    }

    /// <summary>Keeps the latest 256 transitions per drain, without unbounded event allocation.</summary>
    private void QueueTrigger(Guid other, bool entered)
    {
        // Apply actions before log truncation. A collected item disappears only in this session.
        if (entered && !GameEnded)
        {
            switch (_boxes[other].Shape.TriggerAction)
            {
                case 1:
                    _collected.Add(other);
                    if (_collected.Count == _goalCount) _lockedFinish = false;
                    break;
                case 2: GameLost = true; break;
                case 3:
                    GameWon = _collected.Count == _goalCount;
                    _lockedFinish = !GameWon;
                    break;
            }
        }
        if (_triggerEvents.Count == 256)
        {
            _triggerEvents.Dequeue();
            if (_discardedTriggerEvents < int.MaxValue) _discardedTriggerEvents++;
        }
        _triggerEvents.Enqueue(new(other, entered));
    }

    /// <summary>Returns and clears only this World’s pending transitions and overflow count.</summary>
    internal (PreviewTriggerEvent[] Events, int Dropped) DrainTriggerEvents()
    {
        var events = _triggerEvents.ToArray();
        _triggerEvents.Clear();
        var dropped = _discardedTriggerEvents;
        _discardedTriggerEvents = 0;
        return (events, dropped);
    }

    /// <summary>Uses the same bounded coordinates as the preview movement, including wall slide segments.</summary>
    private void ObserveClampedTriggers(Vector from, Vector to) =>
        ObserveTriggers(new(Math.Clamp(from.X, -10000, 10000), Math.Clamp(from.Y, -10000, 10000)),
                        new(Math.Clamp(to.X, -10000, 10000), Math.Clamp(to.Y, -10000, 10000)));

    /// <summary>Samples compound overlap at each executed segment endpoint. A swept pass wholly
    /// through a zone emits enter and exit even when neither endpoint overlaps it.</summary>
    private void ObserveTriggers(Vector from, Vector to)
    {
        foreach (var zone in _triggerZones)
        {
            if (_collected.Contains(zone.Id)) continue;
            bool before = _insideTriggers.Contains(zone.Id);
            bool after = _movingBox.Any(piece => zone.Index.HasOverlap(piece, to));
            if (after)
            {
                if (_insideTriggers.Add(zone.Id)) QueueTrigger(zone.Id, true);
            }
            else if (before)
            {
                _insideTriggers.Remove(zone.Id);
                QueueTrigger(zone.Id, false);
            }
            else if (from != to)
            {
                double time = 1;
                Vector normal = default;
                foreach (var piece in _movingBox)
                    zone.Index.FindHit(piece, from, to - from, ref time, ref normal);
                if (time < 1)
                {
                    QueueTrigger(zone.Id, true);
                    QueueTrigger(zone.Id, false);
                }
            }
        }
    }
}
