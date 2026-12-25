using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    internal HudDocument Hud { get; private set; } = HudDocument.Empty;

    /// <summary>Samples an authored read-only value; a stopped graph retains its last committed variables.</summary>
    internal int? ReadHudValue(HudBinding binding) => binding.Source switch
    {
        HudValueSource.Health => PlayerHealth,
        HudValueSource.Collected => CollectedCount,
        HudValueSource.Goal => GoalCount,
        HudValueSource.GraphInt when binding.VariableId is Guid id => ReadHudGraphInt(id),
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
        Hud = next with { Texts = next.Texts.ToArray(), Buttons = next.Buttons.ToArray(), Meters = next.Meters.ToArray() };
    }
}
