using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Existing textures stay in place; only independent local reflection and the center quarter-turn are changed.</summary>
internal enum TileOrientationOperation { Clockwise, Counterclockwise, HalfTurn, ReflectX, ReflectY, Reset, Brush }
internal sealed record TileOrientationRequest(int Layer,bool Whole,string? Asset,TileOrientationOperation Operation,
    TileOrientation Brush,int X,int Y,int Size,long Revision);
internal sealed record TileOrientationChange(TileCell Before,TileCell After);
internal sealed record TileOrientationReview(TileOrientationRequest Request,int Matched,int Skipped,TileOrientationChange[] Changes,string? Error)
{
    internal bool CanApply=>Error is null&&Changes.Length>0;

    /// <summary>Quarter turns are after local texture-axis reflection in the renderer; toggles preserve the existing turn.</summary>
    internal static TileOrientation Transform(TileOrientation before,TileOrientationOperation mode,TileOrientation brush)=>mode switch
    {
        TileOrientationOperation.Clockwise=>before with{QuarterTurns=(before.QuarterTurns+1)%4},
        TileOrientationOperation.Counterclockwise=>before with{QuarterTurns=(before.QuarterTurns+3)%4},
        TileOrientationOperation.HalfTurn=>before with{QuarterTurns=(before.QuarterTurns+2)%4},
        TileOrientationOperation.ReflectX=>before with{FlipX=!before.FlipX},
        TileOrientationOperation.ReflectY=>before with{FlipY=!before.FlipY},
        TileOrientationOperation.Reset=>default,
        TileOrientationOperation.Brush=>brush,
        _=>throw new InvalidDataException(EditorLocalization.Get("TileMapInvalidStroke"))
    };
}

/// <summary>Inspect all affected cells, with real texture before/after thumbnails, before applying one draft undo entry.</summary>
internal sealed class TileMapOrientationWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapOrientationWindow(TileMapDraft draft,Func<string,Bitmap?> bitmap,int x,int y,int size,int selected,
        string? brushAsset,TileOrientation brush)
    {
        long revision=draft.Revision;
        Title=T("TileOrientationTitle");Width=800;Height=570;MinWidth=600;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ComboBox Pick(string name,string[] items,int selectedIndex)=>new(){Name=name,ItemsSource=items,
            SelectedIndex=selectedIndex,HorizontalAlignment=HorizontalAlignment.Stretch};
        var layer=Pick("TileOrientationLayer",new[]{T("TileOverviewAll")}.Concat(Enumerable.Range(0,SceneTileMap.LayerCount)
            .Select(i=>T("TileMapVisualLayer"+i))).ToArray(),Math.Clamp(selected,0,SceneTileMap.LayerCount-1)+1);
        var scope=Pick("TileOrientationScope",[T("TileLayerPage"),T("TileLayerWhole")],0);
        var operation=Pick("TileOrientationOperation",Enum.GetValues<TileOrientationOperation>().Select(op=>T("TileOrientation"+op)).ToArray(),0);
        var asset=Pick("TileOrientationAsset",brushAsset is null?[T("TileCollisionEditAllAssets")]:[T("TileCollisionEditAllAssets"),brushAsset],0);
        var search=new TextBox{Name="TileOrientationSearch",PlaceholderText=T("TileOrientationSearch"),MaxLength=160};
        var summary=new TextBlock{Name="TileOrientationSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TileOrientationStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="TileOrientationApply",Content=T("TileOrientationApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        TileOrientationChange? selectedChange=null;
        TileOrientationReview? shown=null;
        string Angle(TileOrientation o)=>o.Degrees+"°"+(o.FlipX?" ↔":"")+(o.FlipY?" ↕":"");
        var rows=new ListBox{Name="TileOrientationRows",ItemTemplate=new FuncDataTemplate<TileOrientationChange>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=T("TileMapVisualLayer"+row.Before.Layer)+" · "+row.Before.X+", "+row.Before.Y+" · "+
                    Angle(row.Before.Orientation)+" → "+Angle(row.After.Orientation),TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=row.Before.AssetPath,FontSize=11,Opacity=.8,TextWrapping=TextWrapping.Wrap}}})};
        var oldView=new OrientationSwatch(bitmap,()=>selectedChange?.Before){Width=100,Height=100};
        var newView=new OrientationSwatch(bitmap,()=>selectedChange?.After){Width=100,Height=100};
        var previews=new StackPanel{Orientation=Orientation.Horizontal,Spacing=14,HorizontalAlignment=HorizontalAlignment.Center,
            Children={new StackPanel{Children={new TextBlock{Text=T("TileOrientationBefore"),HorizontalAlignment=HorizontalAlignment.Center},oldView}},
                new StackPanel{Children={new TextBlock{Text=T("TileOrientationAfter"),HorizontalAlignment=HorizontalAlignment.Center},newView}}}};
        var previewStatus=new TextBlock{TextWrapping=TextWrapping.Wrap,FontSize=11,Opacity=.8};
        rows.SelectionChanged+=(_,_)=>{
            selectedChange=rows.SelectedItem as TileOrientationChange;
            previewStatus.Text=selectedChange is {} row?row.Before.AssetPath+" · "+Angle(row.Before.Orientation)+" → "+Angle(row.After.Orientation):"";
            oldView.InvalidateVisual();newView.InvalidateVisual();
        };
        TileOrientationRequest Request()=>new(layer.SelectedIndex-1,scope.SelectedIndex==1,asset.SelectedIndex==1?brushAsset:null,
            (TileOrientationOperation)operation.SelectedIndex,brush,x,y,size,revision);
        void Filter()
        {
            string q=search.Text?.Trim()??"";
            rows.ItemsSource=shown?.Changes.Where(row=>(row.Before.AssetPath+" "+row.Before.X+", "+row.Before.Y+" "+T("TileMapVisualLayer"+row.Before.Layer))
                .Contains(q,StringComparison.OrdinalIgnoreCase)).ToArray()??[];
            rows.SelectedIndex=rows.Items.Count>0?0:-1;
        }
        void Refresh()
        {
            shown=draft.ReviewOrientation(Request());
            summary.Text=EditorLocalization.Format("TileOrientationSummary",shown.Matched,shown.Changes.Length,shown.Skipped);
            status.Text=shown.Error is {} error?T(error):T("TileOrientationValid");
            status.Foreground=shown.CanApply?Brushes.White:Brushes.Gold;
            apply.IsEnabled=shown.CanApply;Filter();
        }
        foreach(var choice in new[]{layer,scope,operation,asset})choice.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Filter();
        apply.Click+=(_,_)=>{if(shown is {CanApply:true} review&&review.Request==Request())Close(review);else Refresh();};
        var settings=new StackPanel{Spacing=6};
        void Field(string label,Control input)
        {
            settings.Children.Add(new TextBlock{Text=T(label),FontSize=12});settings.Children.Add(input);
        }
        Field("TileMapVisualLayer",layer);Field("TileLayerScope",scope);Field("TileLayerOperation",operation);Field("TileMapAssetLabel",asset);
        settings.Children.Add(new TextBlock{Text=EditorLocalization.Format("TileOrientationBrushInfo",Angle(brush)),TextWrapping=TextWrapping.Wrap,FontSize=11});
        settings.Children.Add(summary);settings.Children.Add(status);
        var right=new Grid{RowDefinitions=new("Auto,Auto,Auto,*"),RowSpacing=5,Children={previews}};
        Grid.SetRow(previewStatus,1);right.Children.Add(previewStatus);Grid.SetRow(search,2);right.Children.Add(search);
        Grid.SetRow(rows,3);right.Children.Add(rows);
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("270,6,*"),RowSpacing=8,ColumnSpacing=6};
        var help=new TextBlock{Text=T("TileOrientationHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(help,3);layout.Children.Add(help);
        var left=StudioDialog.Section(T("TileOrientationTitle"),new ScrollViewer{Content=settings});
        Grid.SetRow(left,1);layout.Children.Add(left);StudioDialog.Divider(layout,1,1,"TileOrientationDivider");
        var result=StudioDialog.Section(T("TileOrientationPreview"),right);Grid.SetRow(result,1);Grid.SetColumn(result,2);layout.Children.Add(result);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);layout.Children.Add(actions);Content=layout;Refresh();
    }

    /// <summary>Use the actual atlas crop and native-equivalent authored orientation in each comparison thumbnail.</summary>
    private sealed class OrientationSwatch(Func<string,Bitmap?> bitmap,Func<TileCell?> tile):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);var bounds=new Rect(Bounds.Size);context.DrawRectangle(Brushes.Transparent,null,bounds);
            if(tile() is {} cell)TileMapCanvas.DrawTile(context,bitmap(cell.AssetPath),bounds.Deflate(5),cell.Region,cell.Orientation);
        }
    }
}
