namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    /// <summary>Show the authored launch state on demand, while the ordinary layout editor still exposes all elements.</summary>
    private void UpdateHudInitialPreview()
    {
        bool initial=_initialPreview.IsChecked==true;
        _manipulation.IsVisible=!initial;
        if(initial)
        {
            _preview.IsElementVisible=id=>Items.FirstOrDefault(t=>t.Id==id)?.HiddenAtStart!=true;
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
