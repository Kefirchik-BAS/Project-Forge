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
    private readonly TextBlock _winCount=new(){Name="GameEndingWinCount",FontSize=11};
    private readonly TextBlock _loseCount=new(){Name="GameEndingLoseCount",FontSize=11};
    private readonly TextBlock _winPreview=new(){Name="GameEndingWinPreview",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _losePreview=new(){Name="GameEndingLosePreview",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GameEndingApply"};
    private readonly SceneGameEnding _original;

    internal GameEndingWindow(ForgeSceneManifest scene)
    {
        string L(string key)=>EditorLocalization.Get(key);
        _original=SceneGameEnding.Read(scene);
        Title=L("GameEndingTitle");Width=850;Height=515;MinWidth=590;MinHeight=350;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _win.Text=_original.Win;_lose.Text=_original.Lose;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GameAuthorScene",scene.Name,scene.SceneId),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameEndingHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var clearWin=new Button{Name="GameEndingClearWin",Content=L("GameAuthorDefault"),HorizontalAlignment=HorizontalAlignment.Right};
        var clearLose=new Button{Name="GameEndingClearLose",Content=L("GameAuthorDefault"),HorizontalAlignment=HorizontalAlignment.Right};
        clearWin.Click+=(_,_)=>_win.Text="";clearLose.Click+=(_,_)=>_lose.Text="";
        var fields=new StackPanel{Spacing=8,Children={
            new TextBlock{Text=L("GameWon"),FontWeight=FontWeight.SemiBold},_win,_winCount,clearWin,
            new TextBlock{Text=L("GameLost"),FontWeight=FontWeight.SemiBold},_lose,_loseCount,clearLose}};
        var form=StudioDialog.Section(L("GameAuthorFields"),new ScrollViewer{Content=fields});Grid.SetRow(form,1);grid.Children.Add(form);
        StudioDialog.Divider(grid,1,1,"GameEndingReviewDivider");
        var cards=new StackPanel{Spacing=8,Children={
            StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={new TextBlock{Text=L("GameWon"),Foreground=Brushes.MediumTurquoise,FontSize=18,FontWeight=FontWeight.SemiBold},_winPreview}}),
            StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={new TextBlock{Text=L("GameLost"),Foreground=Brushes.Salmon,FontSize=18,FontWeight=FontWeight.SemiBold},_losePreview}}),
            _preview}};
        // Keep the full preview for existing inspection consumers; show separate cards without repeating the text.
        _preview.IsVisible=false;
        var review=StudioDialog.Section(L("GameEndingPreviewTitle"),new ScrollViewer{Content=cards});Grid.SetRow(review,1);Grid.SetColumn(review,2);grid.Children.Add(review);
        _apply.Content=L("ForgeApplyShort");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GameEndingCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(_apply.IsEnabled)Close(Values());};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        _win.TextChanged+=(_,_)=>Refresh();_lose.TextChanged+=(_,_)=>Refresh();Refresh();
    }

    private SceneGameEnding Values()=>new((_win.Text??"").Replace("\r\n","\n").Trim(),(_lose.Text??"").Replace("\r\n","\n").Trim());
    private void Refresh()
    {
        var next=Values();_apply.IsEnabled=next.IsValid&&next!=_original;
        string Preview(string key,string text)=>EditorLocalization.Get(key)+(text.Length>0?"\n"+text:"");
        string Card(string value)=>SceneGameEnding.Valid(value)?(value.Length>0?value:EditorLocalization.Get("GameAuthorDefaultMessage")):
            EditorLocalization.Get("GameEndingInvalid");
        string Count(string value)=>EditorLocalization.Format("GameEndingLength",value.Length,SceneGameEnding.MaximumLength,value.Length==0?0:value.Count(c=>c=='\n')+1);
        _winCount.Text=Count(next.Win);_loseCount.Text=Count(next.Lose);
        _winCount.Foreground=SceneGameEnding.Valid(next.Win)?Brush.Parse("#A9B6C5"):Brushes.Gold;
        _loseCount.Foreground=SceneGameEnding.Valid(next.Lose)?Brush.Parse("#A9B6C5"):Brushes.Gold;
        _winPreview.Text=Card(next.Win);_losePreview.Text=Card(next.Lose);
        _preview.Text=next.IsValid?Preview("GameWon",next.Win)+"\n\n"+Preview("GameLost",next.Lose):EditorLocalization.Get("GameEndingInvalid");
    }
}
