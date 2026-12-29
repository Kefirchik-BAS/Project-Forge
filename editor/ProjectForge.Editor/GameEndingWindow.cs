using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Preview the optional authored victory/defeat captions before one scene edit.</summary>
internal sealed class GameEndingWindow : Window
{
    private readonly TextBox _win=new(){Name="GameEndingWin",AcceptsReturn=true,MaxLength=SceneGameEnding.MaximumLength,MinHeight=58,TextWrapping=TextWrapping.Wrap};
    private readonly TextBox _lose=new(){Name="GameEndingLose",AcceptsReturn=true,MaxLength=SceneGameEnding.MaximumLength,MinHeight=58,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _preview=new(){Name="GameEndingPreview",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GameEndingApply"};
    private readonly SceneGameEnding _original;

    internal GameEndingWindow(ForgeSceneManifest scene)
    {
        string L(string key)=>EditorLocalization.Get(key);
        _original=SceneGameEnding.Read(scene);
        Title=L("GameEndingTitle");Width=590;Height=485;MinWidth=380;MinHeight=320;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _win.Text=_original.Win;_lose.Text=_original.Lose;
        var fields=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("GameEndingHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameWon"),FontWeight=FontWeight.Bold},_win,
            new TextBlock{Text=L("GameLost"),FontWeight=FontWeight.Bold},_lose,
            new TextBlock{Text=L("GameEndingPreviewTitle"),FontWeight=FontWeight.Bold},_preview}};
        _apply.Content=L("ForgeApplyShort");
        var cancel=new Button{Name="GameEndingCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(_apply.IsEnabled)Close(Values());};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        cancel.Margin=new Thickness(0,0,8,4);buttons.Children.Add(cancel);buttons.Children.Add(_apply);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=fields});Content=layout;
        _win.TextChanged+=(_,_)=>Refresh();_lose.TextChanged+=(_,_)=>Refresh();Refresh();
    }

    private SceneGameEnding Values()=>new((_win.Text??"").Replace("\r\n","\n").Trim(),(_lose.Text??"").Replace("\r\n","\n").Trim());
    private void Refresh()
    {
        var next=Values();_apply.IsEnabled=next.IsValid&&next!=_original;
        string Preview(string key,string text)=>EditorLocalization.Get(key)+(text.Length>0?"\n"+text:"");
        _preview.Text=next.IsValid?Preview("GameWon",next.Win)+"\n\n"+Preview("GameLost",next.Lose):EditorLocalization.Get("GameEndingInvalid");
    }
}
