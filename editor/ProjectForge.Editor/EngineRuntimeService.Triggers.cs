using Avalonia;

namespace ProjectForge.Editor;

/// <summary>One transition for the controlled entity and a specific collider UUID.</summary>
internal readonly record struct PreviewTriggerEvent(Guid Other, bool Entered);

internal sealed partial class EngineRuntimeService
{
    private (Guid Id, CollisionIndex Index)[] _triggerZones = [];
    private readonly HashSet<Guid> _insideTriggers = new();
    // Only the restored checkpoint needs boundary tolerance: its saved swept contact may
    // be exactly touching rather than positively overlapping. 0.002 covers native float
    // quantization across the bounded ±10000 world coordinates without changing ordinary triggers.
    private const double RestoredCheckpointContactTolerance = .002;
    private Guid? _restoredCheckpointZone;
    private readonly Queue<PreviewTriggerEvent> _triggerEvents = new();
    private int _discardedTriggerEvents;
    /// <summary>Completed fixed ticks in this World; a catch-up update may cover several ticks.</summary>
    internal long CompletedFixedTicks => _platformTick;
    private readonly HashSet<Guid> _collected = new();
    private int _goalCount;
    private readonly HashSet<Guid> _consumedHealing = new();
    private bool _hasHealthZones;
    private PreviewCheckpoint? _checkpoint;
    internal PreviewCheckpoint? RetryCheckpoint => GameLost ? _checkpoint : null;
    /// <summary>Whether the current scene has a reached checkpoint eligible for explicit game saving.</summary>
    internal bool HasCheckpoint => _checkpoint is not null;
    /// <summary>Changes only upon a newly reached checkpoint within this World, not on restore.</summary>
    internal ulong CheckpointRevision { get; private set; }
    internal Guid? CurrentCheckpointZone=>_checkpoint?.Zone;

    /// <summary>Copies the checkpoint for persistence; the caller cannot mutate the live retry snapshot.</summary>
    internal PreviewCheckpoint? CaptureCheckpoint() => _checkpoint is { } saved
        ? saved with { Collected = saved.Collected.ToArray(), UsedHealing = saved.UsedHealing.ToArray(),
            SharedState = saved.SharedState?.Clone() } : null;
    internal int PlayerHealth { get; private set; } = 100;
    internal bool HasHealthZones => _hasHealthZones || _logicHasHealth;
    internal int CollectedCount => _collected.Count;
    internal int GoalCount => _goalCount;

    /// <summary>Consumed pickups are hidden from runtime snapshots, never from authored scenes.</summary>
    private bool IsConsumedPickup(Guid id) => _collected.Contains(id) || _consumedHealing.Contains(id);
    private bool _lockedFinish;
    internal bool GameWon { get; private set; }
    internal bool GameLost { get; private set; }
    internal bool GameEnded => GameWon || GameLost;
    internal Guid? PendingScene { get; private set; }

    /// <summary>Show progress only for scenes with gameplay actions.</summary>
    internal string GameStatus()
    {
        if (GameLost) return EditorLocalization.Get("GameLost");
        if (GameWon) return EditorLocalization.Get("GameWon");
        string count = _goalCount == 0 ? "" : EditorLocalization.Format("GameCount", _collected.Count, _goalCount);
        string health = HasHealthZones ? EditorLocalization.Format("GameHealth", PlayerHealth) : "";
        return string.Join(" · ", new[] { health, count, _checkpoint is null ? "" : EditorLocalization.Get("GameCheckpoint"), _lockedFinish ? EditorLocalization.Get("GameLocked") : "" }
            .Where(x => x.Length != 0));
    }

    /// <summary>Builds static trigger indexes once for only reciprocally allowed collider pairs.</summary>
    private void ConfigureTriggers(Guid player, SceneBox2D shape, Vector origin)
    {
        _insideTriggers.Clear();
        _restoredCheckpointZone = null;
        _collected.Clear();
        _consumedHealing.Clear();
        _checkpoint = null;
        CheckpointRevision = 0;
        PlayerHealth = 100;
        GameWon = GameLost = _lockedFinish = false;
        PendingScene = null;
        _triggerEvents.Clear();
        _discardedTriggerEvents = 0;
        _triggerZones = _movingBox.Length == 0 ? [] : _boxes
            .Where(pair => pair.Key != player && (shape.IsTrigger || pair.Value.Shape.IsTrigger) &&
                shape.CanCollide(pair.Value.Shape))
            .OrderBy(pair => pair.Value.Shape.TriggerAction == 3 ? 8 : pair.Value.Shape.TriggerAction).ThenBy(pair => pair.Key)
            .Select(pair => (pair.Key, new CollisionIndex(pair.Value.Parts))).ToArray();
        // Spawn inside a portal without immediately bouncing back. Leave and re-enter to activate.
        foreach (var zone in _triggerZones)
            if (_boxes[zone.Id].Shape.TriggerAction == 7 && HasTriggerOverlap(zone.Index, origin))
                _insideTriggers.Add(zone.Id);
        _goalCount = _triggerZones.Count(zone => _boxes[zone.Id].Shape.TriggerAction == 1);
        _hasHealthZones = _triggerZones.Any(zone => _boxes[zone.Id].Shape.TriggerAction is 4 or 5);
    }

    /// <summary>Keeps the latest 256 transitions per drain, without unbounded event allocation.</summary>
    private void QueueTrigger(Guid other, bool entered, Vector position)
    {
        // Apply actions before log truncation. A collected item disappears only in this session.
        if (!GameEnded && PendingScene is null) ObserveLogicTrigger(other, entered);
        if (entered && !GameEnded && PendingScene is null)
        {
            var shape = _boxes[other].Shape;
            // A graph terminal outcome suppresses this trigger's preset action.
            switch (shape.TriggerAction)
            {
                case 1:
                    _collected.Add(other);
                    if (_collected.Count == _goalCount) _lockedFinish = false;
                    break;
                case 2: PlayerHealth = 0; GameLost = true; break;
                case 4:
                    PlayerHealth = Math.Max(0, PlayerHealth - shape.TriggerAmount);
                    GameLost = PlayerHealth == 0;
                    break;
                case 5:
                    if (PlayerHealth < 100 && _consumedHealing.Add(other))
                        PlayerHealth = Math.Min(100, PlayerHealth + shape.TriggerAmount);
                    break;
                case 6:
                    _checkpoint = new(_controlledId, other, position, _collected.ToArray(), _consumedHealing.ToArray(), SessionState.Clone());
                    CheckpointRevision++;
                    break;
                case 7:
                    PendingScene = shape.TargetScene;
                    break;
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

    /// <summary>Short-circuit compound overlap without allocating a predicate for every trigger and sample.</summary>
    private bool HasTriggerOverlap(CollisionIndex index, Vector origin, double tolerance = 0)
    {
        foreach (var piece in _movingBox)
        {
            // The restore-only tolerance expands both half-extents exactly as the previous predicate did.
            var test = tolerance == 0 ? piece : piece with
            {
                HalfX = piece.HalfX + tolerance,
                HalfY = piece.HalfY + tolerance
            };
            if (index.HasOverlap(test, origin)) return true;
        }
        return false;
    }

    /// <summary>Samples compound overlap at each executed segment endpoint. A swept pass wholly
    /// through a zone emits enter and exit even when neither endpoint overlaps it.</summary>
    private void ObserveTriggers(Vector from, Vector to)
    {
        // Resolve entries in swept path order rather than applying a later pickup before damage.
        // Equal-time entries retain the deterministic zone order from ConfigureTriggers.
        List<(double Time, Guid Id, bool Entered)>? transitions = null;
        void Record(double time, Guid id, bool entered) =>
            (transitions ??= new()).Add((time, id, entered));

        foreach (var zone in _triggerZones)
        {
            if (IsConsumedPickup(zone.Id)) continue;
            bool before = _insideTriggers.Contains(zone.Id);
            bool after = HasTriggerOverlap(zone.Index, to);
            if (before)
            {
                if (_restoredCheckpointZone == zone.Id)
                {
                    if (!after && HasTriggerOverlap(zone.Index, to, RestoredCheckpointContactTolerance))
                        continue; // An idle touch is not a departure; inward motion must not replay the entry.
                    // Positive overlap or genuine separation ends the special restore-only rule.
                    _restoredCheckpointZone = null;
                }
                if (!after)
                {
                    _insideTriggers.Remove(zone.Id);
                    Record(1, zone.Id, false);
                }
                continue;
            }
            double time = 1;
            if (HasTriggerOverlap(zone.Index, from))
                time = 0;
            else if (from != to)
            {
                Vector normal = default;
                foreach (var piece in _movingBox)
                    zone.Index.FindHit(piece, from, to - from, ref time, ref normal, positiveOverlap:true);
            }
            if (after)
            {
                _insideTriggers.Add(zone.Id);
                Record(time, zone.Id, true);
            }
            else if (time < 1)
            {
                Record(time, zone.Id, true);
                Record(1, zone.Id, false);
            }
        }
        if (transitions is null) return;
        // OrderBy is stable. Exits at the endpoint keep the existing enter/exit contract.
        foreach (var transition in transitions.OrderBy(t => t.Time))
            QueueTrigger(transition.Id, transition.Entered, from + (to - from) * transition.Time);
    }
}
