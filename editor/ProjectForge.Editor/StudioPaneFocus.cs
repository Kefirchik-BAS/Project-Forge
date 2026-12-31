using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace ProjectForge.Editor;

/// <summary>Temporarily give a canvas the inspector's width without changing authored content or the saved panel size.</summary>
internal static class StudioPaneFocus
{
    internal static Button Create(Window owner,Grid grid,Control divider,Control panel,string name,Func<bool>? canToggle=null)
    {
        var button=new Button{Name=name,Content=EditorLocalization.Get("GraphStudioFocus")};
        ToolTip.SetTip(button,EditorLocalization.Get("StudioCanvasFocusHelp"));
        bool focused=false;
        var dividerColumn=grid.ColumnDefinitions[1];var inspectorColumn=grid.ColumnDefinitions[2];
        GridLength oldDivider=dividerColumn.Width,oldInspector=inspectorColumn.Width;
        double oldMinimum=inspectorColumn.MinWidth;
        void Toggle()
        {
            if(canToggle?.Invoke()==false)return;
            if(!focused)
            {
                oldDivider=dividerColumn.Width;oldInspector=inspectorColumn.Width;oldMinimum=inspectorColumn.MinWidth;
                divider.IsVisible=panel.IsVisible=false;
                inspectorColumn.MinWidth=0;dividerColumn.Width=inspectorColumn.Width=new GridLength(0);
            }
            else
            {
                dividerColumn.Width=oldDivider;inspectorColumn.Width=oldInspector;inspectorColumn.MinWidth=oldMinimum;
                divider.IsVisible=panel.IsVisible=true;
            }
            focused=!focused;
            button.Content=EditorLocalization.Get(focused?"StudioCanvasRestore":"GraphStudioFocus");
        }
        button.Click+=(_,_)=>Toggle();
        owner.KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F11||e.KeyModifiers!=KeyModifiers.None)return;
            Toggle();e.Handled=true;
        };
        return button;
    }
}
