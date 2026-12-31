using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Transform the armed pattern, not the map; show real composited tiles, empty slots and collision marks.</summary>
internal sealed class TileStampTransformWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileStampTransformWindow(TileMapStamp source,int size,Func<string,Bitmap?> bitmap)
    {
        Title=T("TileStampTransformTitle");Name="TileStampTransformWindow";Width=830;Height=570;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var current=source;
        var history=new Stack<TileMapStamp>();
        int layer=-1;
        var filter=new ComboBox{Name="TileStampTransformLayer",ItemsSource=source.AllLayers?
            new[]{T("TileOverviewAll")}.Concat(Enumerable.Range(0,SceneTileMap.LayerCount).Select(i=>T("TileMapVisualLayer"+i))).ToArray():
            new[]{T("TileOverviewAll")},SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=source.AllLayers};
        Avalonia.Automation.AutomationProperties.SetName(filter,T("TileMapVisualLayer"));
        var beforeLabel=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var afterLabel=new TextBlock{Name="TileStampTransformInfo",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TileStampTransformStatus",TextWrapping=TextWrapping.Wrap,FontSize=12};
        var before=new PatternPreview(()=>source,bitmap,()=>layer){MinHeight=160,Name="TileStampTransformBefore"};
        var after=new PatternPreview(()=>current,bitmap,()=>layer){MinHeight=160,Name="TileStampTransformAfter"};
        var operations=new WrapPanel{Orientation=Orientation.Horizontal};
        var choices=new List<(TileStampTransform Operation,Button Button)>();
        foreach(var op in Enum.GetValues<TileStampTransform>())
        {
            var button=new Button{Name="TileStampTransform"+op,Content=T("TileStampTransform"+op),Margin=new Thickness(3)};
            choices.Add((op,button));operations.Children.Add(button);
        }
        var undo=new Button{Name="TileStampTransformUndo",Content=T("GraphUndo"),Margin=new Thickness(3)};
        var reset=new Button{Name="TileStampTransformReset",Content=T("TileStampTransformReset"),Margin=new Thickness(3)};
        operations.Children.Add(undo);operations.Children.Add(reset);
        var apply=new Button{Name="TileStampTransformApply",Content=T("TileStampTransformApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="TileStampTransformCancel",Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        void Refresh(string? error=null)
        {
            beforeLabel.Text=EditorLocalization.Format("TileStampSize",source.Width,source.Height,source.Tiles.Count);
            afterLabel.Text=EditorLocalization.Format("TileStampSize",current.Width,current.Height,current.Tiles.Count);
            if(source.AllLayers)
            {
                beforeLabel.Text+=" · "+TileMapEditorWindow.CompositeLayerCounts(source.Tiles);
                afterLabel.Text+=" · "+TileMapEditorWindow.CompositeLayerCounts(current.Tiles);
            }
            status.Text=error??T(current.SamePattern(source)?"TileStampTransformUnchanged":"TileStampTransformReady");
            status.Foreground=error is null?Brushes.White:Brushes.Gold;
            apply.IsEnabled=!current.SamePattern(source);undo.IsEnabled=history.Count>0;
            reset.IsEnabled=history.Count>0||apply.IsEnabled;
            before.InvalidateVisual();after.InvalidateVisual();
        }
        void Perform(TileStampTransform op)
        {
            try
            {
                var next=current.Transform(op,size);
                if(next.SamePattern(current)){Refresh();return;}
                // Keep bounded local review history; the source itself remains available for Reset.
                if(history.Count>=32)history.Clear();
                history.Push(current);current=next;Refresh();
            }
            catch(InvalidDataException error){Refresh(error.Message);}
        }
        foreach(var (operation,button) in choices)button.Click+=(_,_)=>Perform(operation);
        undo.Click+=(_,_)=>{if(history.TryPop(out var previous)){current=previous;Refresh();}};
        reset.Click+=(_,_)=>{history.Clear();current=source;Refresh();};
        filter.SelectionChanged+=(_,_)=>{layer=filter.SelectedIndex-1;before.InvalidateVisual();after.InvalidateVisual();};
        apply.Click+=(_,_)=>{if(apply.IsEnabled&&!current.SamePattern(source))Close(current);};
        Control Card(string title,PatternPreview image,TextBlock label)
        {
            var grid=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=5,Children={image}};
            Grid.SetRow(label,1);grid.Children.Add(label);return StudioDialog.Section(T(title),grid);
        }
        var pictures=new Grid{ColumnDefinitions=new("*,6,*"),ColumnSpacing=6};
        pictures.Children.Add(Card("TileOrientationBefore",before,beforeLabel));
        StudioDialog.Divider(pictures,1,0,"TileStampTransformDivider");
        var right=Card("TileOrientationAfter",after,afterLabel);Grid.SetColumn(right,2);pictures.Children.Add(right);
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,Auto,*,Auto,Auto"),RowSpacing=6};
        layout.Children.Add(new TextBlock{Text=T("TileStampTransformHelp"),TextWrapping=TextWrapping.Wrap});
        var tools=new Grid{ColumnDefinitions=new("*,180"),ColumnSpacing=6,Children={operations}};
        Grid.SetColumn(filter,1);tools.Children.Add(filter);Grid.SetRow(tools,1);layout.Children.Add(tools);
        Grid.SetRow(pictures,2);layout.Children.Add(pictures);
        Grid.SetRow(status,3);layout.Children.Add(status);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply}};
        Grid.SetRow(actions,4);layout.Children.Add(actions);Content=layout;Refresh();
    }

    /// <summary>Paint exact relative cell positions with the same atlas crop and transform as the TileMap canvas.</summary>
    private sealed class PatternPreview(Func<TileMapStamp> stamp,Func<string,Bitmap?> bitmap,Func<int> layer):Control
    {
        public override void Render(DrawingContext context)
        {
            base.Render(context);var pattern=stamp();int selected=layer();
            double cell=Math.Min((Bounds.Width-12)/pattern.Width,(Bounds.Height-12)/pattern.Height);
            if(!double.IsFinite(cell)||cell<=0)return;
            double ox=(Bounds.Width-cell*pattern.Width)/2,oy=(Bounds.Height-cell*pattern.Height)/2;
            var grid=new Pen(new SolidColorBrush(Color.Parse("#46505F")),1);
            var solid=new Pen(Brushes.MediumAquamarine,2);
            var background=new SolidColorBrush(Color.Parse("#171C25"));
            for(int y=0;y<pattern.Height;y++)for(int x=0;x<pattern.Width;x++)
                context.DrawRectangle(background,grid,new Rect(ox+x*cell,oy+y*cell,cell,cell));
            foreach(var tile in pattern.Tiles.OrderBy(t=>t.Layer))
            {
                if(selected>=0&&tile.Layer!=selected)continue;
                var rect=new Rect(ox+tile.X*cell,oy+tile.Y*cell,cell,cell);
                TileMapCanvas.DrawTile(context,bitmap(tile.AssetPath),rect,tile.Region,tile.Orientation);
                if(tile.Solid&&cell>5)context.DrawRectangle(null,solid,rect.Deflate(2));
            }
        }
    }
}
