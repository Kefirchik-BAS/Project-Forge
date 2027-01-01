using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    internal HudDocument Hud { get; private set; } = HudDocument.Empty;
    private readonly HashSet<Guid> _hiddenHud = new();
    private readonly HashSet<Guid> _disabledHudButtons = new();

    /// <summary>Queries world-local UI visibility without changing authored scene data.</summary>
    internal bool IsHudVisible(Guid id) => !_hiddenHud.Contains(id) &&
        (!_screenConditions.TryGetValue(id,out var rule) || SessionState.Read(rule.Key)==rule.Value);

    private readonly Dictionary<Guid,(string Key,int Value)> _screenConditions=new();

    /// <summary>Button availability is independent of visibility, caption and authored data.</summary>
    internal bool IsHudButtonEnabled(Guid id) => !_disabledHudButtons.Contains(id);

    /// <summary>Changes the live input gate without changing the existing graph event or HUD document.</summary>
    private void SetHudButtonEnabled(Guid id, bool enabled)
    {
        if (enabled) _disabledHudButtons.Remove(id);
        else if (Hud.Buttons.Any(button => button.Id == id)) _disabledHudButtons.Add(id);
    }

    /// <summary>Commits a validated visibility command for an element in the current HUD.</summary>
    private void SetHudVisible(Guid id, bool visible)
    {
        if (visible) _hiddenHud.Remove(id);
        else if (Hud.Texts.Any(t => t.Id == id) || Hud.Images.Any(t => t.Id == id) || Hud.Meters.Any(t => t.Id == id) || Hud.Buttons.Any(t => t.Id == id))
            _hiddenHud.Add(id);
    }

    /// <summary>Replace only the live caption of an unbound text element, leaving authoring and bindings untouched.</summary>
    private void SetHudText(Guid id, string caption)
    {
        if (!ProjectForge.VisualLogic.GraphNodeTypes.ValidHudText(caption) ||
            Hud.Texts.FirstOrDefault(item => item.Id == id && item.Binding is null) is not { } target ||
            target.Text == caption) return;
        Hud = Hud with { Texts = Hud.Texts.Select(item => item.Id == id ? item with { Text = caption } : item).ToArray() };
    }

    /// <summary>Replaces a live button caption without changing its UUID, input binding, layout or source scene.</summary>
    private void SetHudButtonText(Guid id, string caption)
    {
        if (!ProjectForge.VisualLogic.GraphNodeTypes.ValidHudText(caption) ||
            Hud.Buttons.FirstOrDefault(item => item.Id == id) is not { } target ||
            target.Text == caption) return;
        Hud = Hud with { Buttons = Hud.Buttons.Select(item => item.Id == id ? item with { Text = caption } : item).ToArray() };
    }

    /// <summary>Samples an authored read-only value; a stopped graph retains its last committed variables.</summary>
    internal int? ReadHudValue(HudBinding binding) => binding.Source switch
    {
        HudValueSource.Health => PlayerHealth,
        HudValueSource.Collected => CollectedCount,
        HudValueSource.Goal => GoalCount,
        HudValueSource.PlayerSpeedPercent => _controlledEntity == 0 ? 0 : _movementSpeedPercent,
        HudValueSource.PlayerMoving => _playerWasMoving ? 1 : 0,
        HudValueSource.GraphInt when binding.VariableId is Guid id => ReadHudGraphInt(id),
        HudValueSource.SessionInt when binding.SessionKey is string key => SessionState.Read(key),
        _ => null
    };

    private int? ReadHudGraphInt(Guid id)
    {
        if (_logic is { } graph && graph.TryReadInt(id, out int value)) return value;
        if (_logicStoppedSnapshot is { } stopped)
            foreach (var variable in stopped.Variables)
                if (variable.Id == id) return variable.Value;
        return null;
    }

    /// <summary>Installs validated screen-interface data for this world; it is independent of native simulation.</summary>
    private void InitializeHud(HudDocument? document)
    {
        var next = document ?? HudDocument.Empty;
        HudLayout.Validate(next);
        _hiddenHud.Clear();
        _disabledHudButtons.Clear();
        _screenConditions.Clear();
        foreach(var element in next.Texts.Concat(next.Images).Concat(next.Meters).Concat(next.Buttons))
        {
            if(element.HiddenAtStart)_hiddenHud.Add(element.Id);
            if(element.ShowKey is { } key)_screenConditions[element.Id]=(key,element.ShowValue);
        }
        foreach(var button in next.Buttons)
            if(button.DisabledAtStart)_disabledHudButtons.Add(button.Id);
        Hud = next with { Texts = next.Texts.ToArray(), Buttons = next.Buttons.ToArray(), Meters = next.Meters.ToArray(), Images = next.Images.ToArray() };
    }
}
