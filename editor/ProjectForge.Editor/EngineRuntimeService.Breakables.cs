using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, SceneBreakable2D> _breakables = new();
    private readonly HashSet<Guid> _brokenIds = new();

    /// <summary>Reserve bounded shared state before any graph or behaviour observes the new world.</summary>
    private void InitializeBreakables(ForgeSceneEntity[] entities, Guid? player, CompiledGraph? graph)
    {
        SceneBreakable2D.ValidateScene(entities, player);
        foreach (var e in entities)
            if (SceneBreakable2D.Read(e) is {} settings) _breakables.Add(e.Id, settings);
        if (_breakables.Count == 0) return;
        var keys = SessionState.Inspect().ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal);
        int required = 0;
        foreach (var id in _breakables.Keys)
        {
            string damage = SceneBreakable2D.DamageKey(id), latch = SceneBreakable2D.LatchKey(id);
            if (!keys.ContainsKey(damage)) required++;
            if (!keys.TryGetValue(latch, out int state)) required++;
            else if (state is not (0 or 1)) throw new InvalidDataException("Invalid stored destruction state.");
            if (graph?.SessionWriteKeys.Contains(latch, StringComparer.OrdinalIgnoreCase) == true)
                throw new InvalidDataException("A graph cannot write the private destruction latch.");
        }
        if (keys.Count + required > GraphSessionState.MaxKeys)
            throw new InvalidDataException(ProjectItems.L("Недостаточно общих чисел для разрушаемых объектов (два на объект).",
                "Not enough shared numbers for breakable objects (two per object)."));
        foreach (var id in _breakables.Keys)
        {
            string damage = SceneBreakable2D.DamageKey(id), latch = SceneBreakable2D.LatchKey(id);
            if (!keys.ContainsKey(damage)) SessionState.TryWrite(damage, 0);
            if (!keys.ContainsKey(latch)) SessionState.TryWrite(latch, 0);
        }
        SyncBreakables();
    }

    /// <summary>After a successful graph transaction or a trusted behaviour tick, destroy the actual
    /// solid body once. Retain the identity and committed one-way latch for graph references and saves.</summary>
    private void SyncBreakables()
    {
        SyncNpcHealth();
        if (_breakables.Count == 0) return;
        bool geometryChanged = false;
        foreach (var (id, settings) in _breakables)
        {
            if (_brokenIds.Contains(id)) continue;
            string latch = SceneBreakable2D.LatchKey(id);
            if (SessionState.Read(latch) != 1 && SessionState.Read(SceneBreakable2D.DamageKey(id)) < settings.Durability) continue;
            if (_physicsEnabled)
                ThrowIfFailed(ForgeNative.RemovePhysicsBody2D(_engine, _world, _entityIndex.HandleOrDefault(id)), "Forge_RemovePhysicsBody2D");
            _boxes.Remove(id);
            _brokenIds.Add(id);
            _hiddenVisuals.Add(id);
            if (!SessionState.TryWrite(latch, 1)) throw new InvalidDataException("Destruction state could not be committed.");
            geometryChanged = true;
        }
        if (!geometryChanged || !_boxes.TryGetValue(_controlledId, out var box)) return;
        // Match ConfigureMovement's exact collision rules without resetting triggers, input or player pose.
        _obstacles = _physicsEnabled
            ? _boxes.Values.Where(other => !other.Shape.OneWay && !other.Shape.Dynamic && !other.Shape.Moving && !other.Shape.IsTrigger &&
                box.Shape.CanCollide(other.Shape)).SelectMany(other => other.Parts).ToArray()
            : _movingBox.Length == 0 ? [] : _boxes.Where(pair => pair.Key != _controlledId && !box.Shape.IsTrigger &&
                !pair.Value.Shape.IsTrigger && box.Shape.CanCollide(pair.Value.Shape)).SelectMany(pair => pair.Value.Parts).ToArray();
        _collisionIndex = _obstacles.Length > 16 ? new CollisionIndex(_obstacles) : null;
    }
}

internal static partial class ForgeNative
{
    /// <summary>Removes the native solver body while preserving its ECS identity.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_RemovePhysicsBody2D")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint RemovePhysicsBody2D(ulong engine, ulong world, ulong entity);
}
