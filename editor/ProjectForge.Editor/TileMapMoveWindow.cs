using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One local, revision-bound selection; never persisted as a stamp library entry.</summary>
internal sealed record TileMapMoveSource((int X,int Y) Origin,int CellSize,int Layer,long Revision,TileMapStamp Stamp);
internal sealed record TileMapMoveReview((int X,int Y) Target,bool Overwrite,TileCell[] Conflicts,int Changed,string? Error)
{
    internal bool CanApply=>Error is null&&Changed>0;
}

/// <summary>Review an explicit move destination and any overwritten occupied cells before altering the local draft.</summary>
internal sealed class TileMapMoveWindow:Window
{
    private readonly TileMapMoveSource _source;
    private readonly TileMapDraft _draft;
    private readonly TextBox _x=new(){Name="TileMoveX",Width=96,MaxLength=7};
    private readonly TextBox _y=new(){Name="TileMoveY",Width=96,MaxLength=7};
    private readonly CheckBox _overwrite=new(){Name="TileMoveOverwrite",Content=T("TileMoveOverwrite")};
    private readonly TextBlock _summary=new(){Name="TileMoveSummary",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){Name="TileMoveStatus",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _conflicts=new(){Name="TileMoveConflicts"};
    private readonly Button _apply=new(){Name="TileMoveApply",Content=T("TileMoveApply"),IsEnabled=false};
    private TileMapMoveReview? _shown;
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapMoveWindow(TileMapMoveSource source,TileMapDraft draft)
    {
        _source=source;_draft=draft;Title=T("TileMoveRegion");
        Width=690;Height=445;MinWidth=480;MinHeight=350;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _x.Text=source.Origin.X.ToString();_y.Text=source.Origin.Y.ToString();
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        var top=new StackPanel{Spacing=5,Children={
            new TextBlock{Text=T("TileMoveInstructions"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Format("TileMoveSource",source.Origin.X,source.Origin.Y,source.Stamp.Width,
                source.Stamp.Height,source.Stamp.Tiles.Count,source.Stamp.AllLayers?T("TileStampAllLayers"):T("TileMapVisualLayer"+source.Layer)),
                TextWrapping=TextWrapping.Wrap},
            new WrapPanel{Children={new TextBlock{Text=T("TileMoveTarget")+" X",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(0,0,6,0)},
                _x,new TextBlock{Text="Y",VerticalAlignment=VerticalAlignment.Center,Margin=new Thickness(12,0,6,0)},_y}},
            _overwrite,_summary,_status}};
        Avalonia.Automation.AutomationProperties.SetName(_x,T("TileMoveTarget")+" X");
        Avalonia.Automation.AutomationProperties.SetName(_y,T("TileMoveTarget")+" Y");
        grid.Children.Add(top);
        _conflicts.ItemTemplate=new FuncDataTemplate<TileCell>((tile,_)=>tile is null?new TextBlock():
            new TextBlock{Text=T("TileMapVisualLayer"+tile.Layer)+$" · X {tile.X}, Y {tile.Y} · "+tile.AssetPath,
                TextWrapping=TextWrapping.Wrap});
        Grid.SetRow(_conflicts,1);grid.Children.Add(_conflicts);
        var cancel=new Button{Name="TileMoveCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close();
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Grid.SetRow(buttons,2);grid.Children.Add(buttons);Content=grid;
        _x.TextChanged+=(_,_)=>Refresh();_y.TextChanged+=(_,_)=>Refresh();_overwrite.IsCheckedChanged+=(_,_)=>Refresh();
        _apply.Click+=(_,_)=>Accept();Refresh();
    }
    private (int X,int Y)? Target()=>int.TryParse(_x.Text,out int x)&&int.TryParse(_y.Text,out int y)?(x,y):null;

    /// <summary>Show all conflict counts and up to 128 exact outside cells; a checked option is required for overwrite.</summary>
    private void Refresh()
    {
        _shown=null;_apply.IsEnabled=false;_summary.Text="";_status.Text="";_status.Foreground=Brushes.Gold;
        _conflicts.ItemsSource=Array.Empty<TileCell>();
        if(Target() is not {} target){_status.Text=T("TileMoveOutside");return;}
        try
        {
            var review=_draft.ReviewMove(_source,target,_overwrite.IsChecked==true);
            _shown=review;_conflicts.ItemsSource=review.Conflicts.Take(128).ToArray();
            _summary.Text=EditorLocalization.Format("TileMoveReview",review.Changed,Math.Min(128,review.Conflicts.Length),review.Conflicts.Length);
            _status.Text=review.Error is {} error?T(error):T("TileMoveValid");
            _status.Foreground=review.CanApply?Brushes.White:Brushes.Gold;
            _apply.IsEnabled=review.CanApply;
        }
        catch(InvalidDataException error){_status.Text=error.Message;}
    }

    /// <summary>Raw fields and the entire current conflict set must still equal the displayed review.</summary>
    private void Accept()
    {
        if(Target() is not {} target||_shown is not {CanApply:true} shown||shown.Target!=target||
            shown.Overwrite!=(_overwrite.IsChecked==true)){Refresh();return;}
        try
        {
            var current=_draft.ReviewMove(_source,target,shown.Overwrite);
            if(current.CanApply&&current.Changed==shown.Changed&&current.Conflicts.SequenceEqual(shown.Conflicts))Close(current);
            else Refresh();
        }
        catch(InvalidDataException){Refresh();}
    }
}
