using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    /// <summary>Confirm abandoning an unfinished session; the paused or ended world remains untouched while open.</summary>
    private Task<bool> ConfirmNewSessionAsync()
    {
        string L(string key)=>EditorLocalization.Get(key);
        var dialog=new Window{Title=L("GameNewSessionTitle"),Width=500,Height=245,MinWidth=360,MinHeight=220,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var message=new TextBlock{Text=L("GameNewSessionHelp"),TextWrapping=TextWrapping.Wrap};
        var cancel=new Button{Name="GameNewSessionCancel",Content=L("Cancel"),IsCancel=true};
        var confirm=new Button{Name="GameNewSessionConfirm",Content=L("GameNewSessionConfirm")};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,confirm}};
        cancel.Margin=new Thickness(0,0,8,4);confirm.Margin=new Thickness(0,0,0,4);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=message});dialog.Content=layout;
        cancel.Click+=(_,_)=>dialog.Close(false);confirm.Click+=(_,_)=>dialog.Close(true);
        dialog.KeyDown+=(_,e)=>{if(e.Key==Key.Escape){dialog.Close(false);e.Handled=true;}};
        dialog.Opened+=(_,_)=>cancel.Focus();
        return dialog.ShowDialog<bool>(this);
    }
}
