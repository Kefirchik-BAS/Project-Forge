using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Find real occupied cells, not guessed asset names or empty map coordinates.</summary>
internal static class TileMapFindPlan
{
    internal static TileCell[] Find(IEnumerable<TileCell> tiles,int layer,int state,string? asset,string search)
    {
        search=search.Trim();
        return tiles.Where(c=>(layer<0||c.Layer==layer)&&(asset is null||c.AssetPath==asset)&&
            (state switch{1=>c.Solid,2=>!c.Solid,3=>c.AutoTerrain,4=>c.Region.HasValue,_=>true})&&
            (search.Length==0||(c.AssetPath+" "+c.X+", "+c.Y+" "+c.X+" "+c.Y+" "+EditorLocalization.Get("TileMapVisualLayer"+c.Layer))
                .Contains(search,StringComparison.OrdinalIgnoreCase)))
            .OrderBy(c=>c.Layer).ThenBy(c=>c.Y).ThenBy(c=>c.X).ToArray();
    }
}

/// <summary>Navigate to one exact occupied cell; filtering, thumbnail display and navigation do not edit the draft.</summary>
internal sealed class TileMapFindWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapFindWindow(TileCell[] snapshot,Func<string,Bitmap?> bitmap,int selectedLayer,string? brushAsset)
    {
        Title=T("TileFindTitle");Width=850;Height=570;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ComboBox Pick(string name,string[] items,int selected)=>new(){Name=name,ItemsSource=items,SelectedIndex=selected,
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var layer=Pick("TileFindLayer",new[]{T("TileOverviewAll")}.Concat(Enumerable.Range(0,SceneTileMap.LayerCount)
            .Select(i=>T("TileMapVisualLayer"+i))).ToArray(),0);
        var state=Pick("TileFindState",[T("TileFindAll"),T("TileViewSolid"),T("TileViewNonSolid"),T("TileMapModeAutoTerrain"),T("TileFindAtlas")],0);
        var asset=Pick("TileFindAsset",brushAsset is null?[T("TileCollisionEditAllAssets")]:[T("TileCollisionEditAllAssets"),brushAsset],0);
        var search=new TextBox{Name="TileFindSearch",PlaceholderText=T("TileOrientationSearch"),MaxLength=160};
        var rows=new ListBox{Name="TileFindRows",ItemTemplate=new FuncDataTemplate<TileCell>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=T("TileMapVisualLayer"+row.Layer)+" · "+row.X+", "+row.Y+" · "+T(row.Solid?"TileViewSolid":"TileViewNonSolid"),
                    TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.AssetPath,FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}}})};
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var details=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=12};
        var go=new Button{Name="TileFindGo",Content=T("TileFindGo"),IsEnabled=false};go.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        TileCell[] visible=[];
        TileCell? chosen=null;
        var thumbnail=new TileFindSwatch(bitmap,()=>chosen){Width=140,Height=140,HorizontalAlignment=HorizontalAlignment.Center};
        void Select()
        {
            chosen=rows.SelectedItem as TileCell;
            if(chosen is not {} cell)details.Text=T("TileFindNone");
            else details.Text=EditorLocalization.Format("TileFindDetails",cell.X,cell.Y,T("TileMapVisualLayer"+cell.Layer),cell.AssetPath,
                T(cell.Solid?"TileViewSolid":"TileViewNonSolid"),cell.Orientation.Degrees,
                (cell.Orientation.FlipX?"↔ ":"")+(cell.Orientation.FlipY?"↕":""),cell.Region is {} r?EditorLocalization.Format("TileRegionInfo",r.X,r.Y,r.Width,r.Height):T("SimilarSceneFullImage"),
                cell.AutoTerrain?T("TileMapModeAutoTerrain"):"");
            go.IsEnabled=chosen is not null;thumbnail.InvalidateVisual();
        }
        void Refresh()
        {
            var previous=chosen;
            visible=TileMapFindPlan.Find(snapshot,layer.SelectedIndex-1,state.SelectedIndex,asset.SelectedIndex==1?brushAsset:null,search.Text??"");
            rows.ItemsSource=visible;rows.SelectedItem=visible.FirstOrDefault(c=>c==previous)??visible.FirstOrDefault(c=>c.Layer==selectedLayer)??visible.FirstOrDefault();
            summary.Text=EditorLocalization.Format("TileFindSummary",visible.Length,snapshot.Length);Select();
        }
        foreach(var choice in new[]{layer,state,asset})choice.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Refresh();rows.SelectionChanged+=(_,_)=>Select();
        void Accept(){if(chosen is {} cell&&visible.Contains(cell))Close(cell);}
        go.Click+=(_,_)=>Accept();rows.DoubleTapped+=(_,_)=>Accept();
        var left=new Grid{RowDefinitions=new("Auto,Auto,*"),RowSpacing=5,Children={search}};
        Grid.SetRow(summary,1);left.Children.Add(summary);Grid.SetRow(rows,2);left.Children.Add(rows);
        var settings=new StackPanel{Spacing=6};
        void Field(string label,Control input){settings.Children.Add(new TextBlock{Text=T(label),FontSize=12});settings.Children.Add(input);}
        Field("TileMapVisualLayer",layer);Field("TileFindStateLabel",state);Field("TileMapAssetLabel",asset);
        settings.Children.Add(thumbnail);settings.Children.Add(details);
        var layout=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("*,6,290"),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8,ColumnSpacing=6};
        var help=new TextBlock{Text=T("TileFindHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);layout.Children.Add(help);
        Grid.SetRow(left,1);layout.Children.Add(left);StudioDialog.Divider(layout,1,1,"TileFindDivider");
        var section=StudioDialog.Section(T("TileFindSelected"),new ScrollViewer{Content=settings});
        Grid.SetColumn(section,2);Grid.SetRow(section,1);layout.Children.Add(section);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,go}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);layout.Children.Add(buttons);Content=layout;Refresh();
    }

    /// <summary>Render the exact authored asset, atlas region and orientation without modifying the brush.</summary>
    private sealed class TileFindSwatch(Func<string,Bitmap?> bitmap,Func<TileCell?> tile):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);if(tile() is {} cell)TileMapCanvas.DrawTile(context,bitmap(cell.AssetPath),new Rect(Bounds.Size).Deflate(5),cell.Region,cell.Orientation);
        }
    }
}
