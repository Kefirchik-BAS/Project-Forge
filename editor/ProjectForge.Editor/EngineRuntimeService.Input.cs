using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    private readonly Dictionary<Guid, (SceneBox2D Shape, WorldBox[] Parts)> _boxes = new();
    private WorldBox[] _movingBox = [];
    private CollisionIndex? _collisionIndex;
    private WorldBox[] _obstacles = [];
    private Guid _controlledId;
    private ulong _controlledEntity;
    private double _movementSpeed, _authoredMovementSpeed;
    private int _movementSpeedPercent = 100;
    private bool _playerWasMoving;

    /// <summary>Commit the completed motion sample for HUD and graph snapshots; render-only updates leave it unchanged.</summary>
    private void CommitPlayerMotion(uint steps, bool moving)
    {
        if (steps != 0) _playerWasMoving = moving;
    }

    /// <summary>Apply a noncompounding world-local input speed modifier, keeping the native speed range bounded.</summary>
    private void SetPlayerSpeedPercent(int percent)
    {
        if (_controlledEntity == 0) return;
        _movementSpeedPercent = Math.Clamp(percent, 0, 400);
        _movementSpeed = Math.Min(10000, _authoredMovementSpeed * _movementSpeedPercent / 100.0);
    }
    private byte _keys, _sentKeys;
    private bool _hasFocus, _sentFocus, _resetFocus;
    internal string? ControlledName { get; private set; }
    internal string MovementKeys { get; private set; } = SceneMovementKeys.Default;

    /// <summary>Maps configured physical letters and arrows to local actions for one active scene object.</summary>
    internal unsafe void ConfigureMovement(ForgeSceneEntity? selected, double speed, string keys, PreviewCheckpoint? checkpoint = null)
    {
        if (selected is null || !selected.Enabled) return;
        if (_physicsEnabled && SceneBox2D.Read(selected) is not { Dynamic: true }) return;
        if (!SceneMovementKeys.TryNormalize(keys, out var valid)) throw new ArgumentException("Invalid movement keys.", nameof(keys));
        MovementKeys = valid;
        var binding = _entityHandles.FirstOrDefault(item => item.Key == selected.Id);
        if (binding.Value == 0) return;
        var map = stackalloc PreviewBinding[8];
        for (ushort i = 0; i < 8; i++)
            map[i] = new PreviewBinding { Action = (uint)(i % 4 + 1), Device = 1, Control = SceneMovementKeys.HidUsage(MovementKeys, i) };
        ThrowIfFailed(ForgeNative.ConfigureInput(_engine, _world, (IntPtr)map, 8), "Forge_ConfigureDigitalInput");
        _movementSpeed = _authoredMovementSpeed = speed;
        _movementSpeedPercent = 100;
        _controlledId = selected.Id;
        _controlledEntity = binding.Value;
        var origin = ForgeSceneTransform2D.Read(selected);
        var offset = new Avalonia.Vector(origin.PositionX, origin.PositionY);
        _movingBox = _boxes.TryGetValue(selected.Id, out var box)
            ? box.Parts.Select(part => part with { Center = part.Center - offset }).ToArray() : [];
        if (_physicsEnabled)
        {
            _oneWay = _boxes.Values.Where(other => other.Shape.OneWay && box.Shape.CanCollide(other.Shape))
                .SelectMany(other => other.Parts).ToArray();
            _oneWayIndex = _oneWay.Length > 16 ? new CollisionIndex(_oneWay) : null;
            _obstacles = _boxes.Values.Where(other => !other.Shape.OneWay && !other.Shape.Dynamic && !other.Shape.Moving && !other.Shape.IsTrigger &&
                box.Shape.CanCollide(other.Shape)).SelectMany(other => other.Parts).ToArray();
            _collisionIndex = _obstacles.Length > 16 ? new CollisionIndex(_obstacles) : null;
            _playerPose = origin;
            _playerShape = box.Shape;
            _previousCenter = offset;
            ConfigureTriggers(selected.Id, box.Shape, offset);
            RestoreCheckpoint(checkpoint);
            StartLogic();
            RestoreWorldObjects();
            RefreshSeparateTriggerZones();
            ObserveTriggers(offset, offset);
            ControlledName = selected.Name;
            return;
        }
        _obstacles = _movingBox.Length == 0 ? [] : _boxes
            .Where(pair => pair.Key != selected.Id && !box.Shape.IsTrigger && !pair.Value.Shape.IsTrigger && box.Shape.CanCollide(pair.Value.Shape))
            .SelectMany(pair => pair.Value.Parts).ToArray();
        _collisionIndex = _obstacles.Length > 16 ? new CollisionIndex(_obstacles) : null;
        ConfigureTriggers(selected.Id, box.Shape, offset);
        RestoreCheckpoint(checkpoint);
        StartLogic();
        ControlledName = selected.Name;
    }

    /// <summary>Invalidates all held keys immediately on focus loss, including during pause.</summary>
    internal void SetPreviewFocus(bool active)
    {
        _hasFocus = active;
        if (active) return;
        ClearGraphInput();
        _jumpHeld = _jumpQueued = _jump3DQueued = false;
        _characterJumpGrace.Clear();
        _bufferTicks = _graceTicks = 0;
        _keys = 0;
        _resetFocus = true;
    }

    /// <summary>Stores the latest physical state, coalescing keyboard auto-repeat.</summary>
    internal void SetMovementKey(int index, bool down)
    {
        if (!_hasFocus || index is < 0 or > 7) return;
        var mask = 1 << index;
        _keys = (byte)(down ? _keys | mask : _keys & ~mask);
    }

    /// <summary>Queues at most ten events before an update or a manual simulation step.</summary>
    private void FlushMovementKeys()
    {
        if (_controlledEntity == 0) return;
        if (_resetFocus)
        {
            ThrowIfFailed(ForgeNative.InputFocus(_engine, _world, 0), "Forge_QueueInputFocus");
            _resetFocus = _sentFocus = false;
            _sentKeys = 0;
        }
        if (!_hasFocus) return;
        if (!_sentFocus)
        {
            ThrowIfFailed(ForgeNative.InputFocus(_engine, _world, 1), "Forge_QueueInputFocus");
            _sentFocus = true;
        }
        for (int i = 0; i < 8; i++)
        {
            int mask = 1 << i;
            if (((_sentKeys ^ _keys) & mask) == 0) continue;
            ThrowIfFailed(ForgeNative.InputButton(_engine, _world, 1, SceneMovementKeys.HidUsage(MovementKeys, i),
                (byte)((_keys & mask) == 0 ? 0 : 1)), "Forge_QueueInputButton");
        }
        _sentKeys = _keys;
    }

    /// <summary>Reads the held flag from the current native input snapshot.</summary>
    private int Held(uint action)
    {
        ThrowIfFailed(ForgeNative.ReadAction(_engine, _world, action, out var flags), "Forge_GetDigitalAction");
        return (int)(flags & 1);
    }

    /// <summary>Moves the controlled object in the 60 Hz preview World and reports whether the last executed step changed its position.</summary>
    private bool MovePreviewObject(uint steps)
    {
        if (_controlledEntity == 0 || steps == 0) return false;
        RefreshSeparateTriggerZones();
        if (_physicsEnabled) return ObserveBody();
        int x = _hasFocus ? Held(4) - Held(2) : 0;
        int y = _hasFocus ? Held(3) - Held(1) : 0;
        if (x == 0 && y == 0 && _triggerZones.Length == 0) return false;
        var transform = new ForgeAbiTransform2D { StructSize = (uint)Marshal.SizeOf<ForgeAbiTransform2D>() };
        ThrowIfFailed(ForgeNative.GetEntityTransform2D(_engine, _world, _controlledEntity, ref transform),
            "Forge_GetEntityTransform2D");
        var initial = new Avalonia.Vector(transform.PositionX, transform.PositionY);
        ObserveTriggers(initial, initial);
        if (x == 0 && y == 0) return false;
        double unit = (_movementSpeed / 60.0) / Math.Sqrt(x * x + y * y);
        // The last fixed step determines the final animation state, including when a batch hits the preview bounds.
        bool moved = false;
        for (uint step = 0; step < steps; step++)
        {
            var px = transform.PositionX;
            var py = transform.PositionY;
            var nx = Math.Clamp(px + x * unit, -10000, 10000);
            var ny = Math.Clamp(py + y * unit, -10000, 10000);
            var start = new Avalonia.Vector(px, py);
            if (_movingBox.Length > 0 && _obstacles.Length > 0)
            {
                var next = WorldBox.Move(_movingBox, _obstacles, start, new(nx - px, ny - py), _collisionIndex,
                    _triggerZones.Length == 0 ? null : ObserveClampedTriggers);
                nx = Math.Clamp(next.X, -10000, 10000);
                ny = Math.Clamp(next.Y, -10000, 10000);
            }
            else ObserveTriggers(start, new(nx, ny));
            moved = nx != px || ny != py;
            transform.PositionX = nx;
            transform.PositionY = ny;
        }
        ThrowIfFailed(ForgeNative.SetEntityTransform2D(_engine, _world, _controlledEntity, ref transform),
            "Forge_SetEntityTransform2D");
        return moved;
    }
}

/// <summary>Eight-byte ABI 1.4 action binding.</summary>
[StructLayout(LayoutKind.Sequential)]
internal struct PreviewBinding
{
    internal uint Action;
    internal ushort Device, Control;
}

internal static partial class ForgeNative
{
    /// <summary>Installs the World-local action map.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_ConfigureDigitalInput")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ConfigureInput(ulong engine, ulong world, IntPtr bindings, uint count);

    /// <summary>Queues a preview focus change.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_QueueInputFocus")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint InputFocus(ulong engine, ulong world, byte active);

    /// <summary>Queues one normalized physical control change.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_QueueInputButton")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint InputButton(ulong engine, ulong world, ushort device, ushort control, byte down);

    /// <summary>Returns the current flags for a World action.</summary>
    [LibraryImport("forge_abi", EntryPoint = "Forge_GetDigitalAction")]
    [UnmanagedCallConv(CallConvs = new[] { typeof(CallConvCdecl) })]
    internal static partial uint ReadAction(ulong engine, ulong world, uint action, out uint flags);
}
