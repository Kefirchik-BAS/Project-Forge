namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    /// <summary>Match initial runtime conditions and deterministic modal focus, without changing game data.</summary>
    private bool InitialHudVisible(Guid id)
    {
        var elements=Items;
        bool Raw(ProjectForge.GameUI.HudText item)=>!item.HiddenAtStart&&
            (item.ShowKey is null||_initialSessionValue(item.ShowKey)==item.ShowValue);
        var target=elements.FirstOrDefault(x=>x.Id==id);
        if(target is null||!Raw(target))return false;
        string? foreground=elements.Where(x=>x.FocusPolicy==ProjectForge.GameUI.HudFocusPolicy.ModalPanelMember&&Raw(x))
            .Select(x=>x.Screen).OfType<string>().Order(StringComparer.Ordinal).LastOrDefault();
        return target.FocusPolicy switch
        {
            ProjectForge.GameUI.HudFocusPolicy.ModalPanelMember=>foreground is not null&&target.Screen==foreground,
            ProjectForge.GameUI.HudFocusPolicy.HideWhileModal=>foreground is null,
            _=>true
        };
    }

    /// <summary>Show the authored launch state on demand, while the ordinary layout editor still exposes all elements.</summary>
    private void UpdateHudInitialPreview()
    {
        bool initial=_initialPreview.IsChecked==true;
        _manipulation.IsVisible=!initial;
        if(initial)
        {
            _preview.IsElementVisible=InitialHudVisible;
            _preview.IsButtonEnabled=id=>_draft.Buttons.FirstOrDefault(b=>b.Id==id)?.DisabledAtStart!=true;
            _preview.RefreshVisibility();
        }
        else
        {
            // Restore controls in place, then clear the callbacks so passive layout keeps its fast translation path.
            _preview.IsElementVisible=_=>true;_preview.IsButtonEnabled=_=>true;
            _preview.RefreshVisibility();
            _preview.IsElementVisible=null;_preview.IsButtonEnabled=null;
            _manipulation.InvalidateVisual();
        }
    }
}
