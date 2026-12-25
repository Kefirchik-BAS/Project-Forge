using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class EngineRuntimeService
{
    internal HudDocument Hud { get; private set; } = HudDocument.Empty;

    /// <summary>Installs validated screen-interface data for this world; it is independent of native simulation.</summary>
    private void InitializeHud(HudDocument? document)
    {
        var next = document ?? HudDocument.Empty;
        HudLayout.Validate(next);
        Hud = next with { Texts = next.Texts.ToArray(), Buttons = next.Buttons.ToArray() };
    }
}
