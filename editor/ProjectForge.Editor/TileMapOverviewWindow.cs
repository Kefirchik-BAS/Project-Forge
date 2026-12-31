using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One occupied 16×16 region; counts describe authored tiles, not merged physics rectangles.</summary>
internal sealed record TileMapOverviewChunk(int X,int Y,int[] Layers,int[] SolidLayers)
{
    internal int Count(int layer)=>layer<0?Layers.Sum():Layers[layer];
    internal int Solid(int layer)=>layer<0?SolidLayers.Sum():SolidLayers[layer];
    internal (int X,int Y) ViewOrigin=>(X*SceneTileMap.ChunkSize+SceneTileMap.ChunkSize/2-TileMapEditorWindow.Columns/2,
        Y*SceneTileMap.ChunkSize+SceneTileMap.ChunkSize/2-TileMapEditorWindow.Rows/2);
}

internal sealed record TileMapOverviewRow(TileMapOverviewChunk Chunk,int Layer)
{
    internal int Count=>Chunk.Count(Layer);
    internal int Solid=>Chunk.Solid(Layer);
    public override string ToString()=>EditorLocalization.Format("TileOverviewRow",
        Chunk.X*SceneTileMap.ChunkSize,Chunk.Y*SceneTileMap.ChunkSize,Count,Solid);
}

/// <summary>Project the sparse draft into exact occupied chunks, without decoding images or altering history.</summary>
internal static class TileMapOverviewPlan
{
    internal static TileMapOverviewChunk[] Build(IEnumerable<TileCell> tiles)=>tiles
        .GroupBy(tile=>(X:SceneTileMap.ChunkOf(tile.X),Y:SceneTileMap.ChunkOf(tile.Y)))
        .OrderBy(group=>group.Key.Y).ThenBy(group=>group.Key.X).Select(group=>
        {
            var layers=new int[SceneTileMap.LayerCount];
            var solids=new int[SceneTileMap.LayerCount];
            foreach(var tile in group){layers[tile.Layer]++;if(tile.Solid)solids[tile.Layer]++;}
            return new TileMapOverviewChunk(group.Key.X,group.Key.Y,layers,solids);
        }).ToArray();

    /// <summary>Preserve signed chunk coordinates and omit only regions empty in the chosen layer.</summary>
    internal static TileMapOverviewRow[] Rows(TileMapOverviewChunk[] chunks,int layer)=>
        chunks.Where(chunk=>chunk.Count(layer)>0).Select(chunk=>new TileMapOverviewRow(chunk,layer)).ToArray();
}

/// <summary>Navigation-only overview of the occupied chunks of the current draft; never edits a tile.</summary>
internal sealed class TileMapOverviewWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapOverviewWindow(TileMapOverviewChunk[] chunks,int currentX,int currentY)
    {
        Title=T("TileOverviewTitle");Width=920;Height=590;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var filter=new ComboBox{Name="TileOverviewLayer",ItemsSource=new[]{T("TileOverviewAll")}
            .Concat(Enumerable.Range(0,SceneTileMap.LayerCount).Select(i=>T("TileMapVisualLayer"+i))).ToArray(),
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        Avalonia.Automation.AutomationProperties.SetName(filter,T("TileMapVisualLayer"));
        var rows=new ListBox{Name="TileOverviewRows"};
        var summary=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var chosen=new TextBlock{TextWrapping=TextWrapping.Wrap};
        var map=new OverviewMap(currentX,currentY){Name="TileOverviewMap",MinWidth=270,MinHeight=200};
        var go=new Button{Name="TileOverviewGo",Content=T("TileOverviewGo"),IsEnabled=false};go.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};
        TileMapOverviewRow[] visible=[];
        void UpdateSelection()
        {
            var selected=rows.SelectedItem as TileMapOverviewRow;
            chosen.Text=selected is null?T("TileOverviewNone"):selected.ToString();
            go.IsEnabled=selected is not null;
            map.Show(visible,selected);
        }
        void Refresh()
        {
            var previous=(rows.SelectedItem as TileMapOverviewRow)?.Chunk;
            visible=TileMapOverviewPlan.Rows(chunks,filter.SelectedIndex-1);
            rows.ItemsSource=visible;
            rows.SelectedItem=visible.FirstOrDefault(row=>row.Chunk.X==previous?.X&&row.Chunk.Y==previous?.Y)
                ??visible.MinBy(row=>Math.Abs(row.Chunk.X*SceneTileMap.ChunkSize-(currentX+TileMapEditorWindow.Columns/2))+
                    Math.Abs(row.Chunk.Y*SceneTileMap.ChunkSize-(currentY+TileMapEditorWindow.Rows/2)));
            summary.Text=EditorLocalization.Format("TileOverviewSummary",visible.Length,chunks.Length,visible.Sum(row=>row.Count),
                currentX,currentY);
            UpdateSelection();
        }
        filter.SelectionChanged+=(_,_)=>Refresh();
        rows.SelectionChanged+=(_,_)=>UpdateSelection();
        map.Choose=row=>rows.SelectedItem=row;
        go.Click+=(_,_)=>{if(rows.SelectedItem is TileMapOverviewRow row&&visible.Contains(row))Close(row);};
        rows.DoubleTapped+=(_,_)=>{if(rows.SelectedItem is TileMapOverviewRow row&&visible.Contains(row))Close(row);};
        cancel.Click+=(_,_)=>Close(null);
        var layout=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("*,6,300"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=6,RowSpacing=8};
        layout.ColumnDefinitions[0].MinWidth=270;layout.ColumnDefinitions[2].MinWidth=240;
        var intro=new TextBlock{Text=T("TileOverviewHelp"),TextWrapping=TextWrapping.Wrap};Grid.SetColumnSpan(intro,3);layout.Children.Add(intro);
        var mapPanel=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=5,Children={map}};
        var legend=new TextBlock{Text=T("TileOverviewLegend"),TextWrapping=TextWrapping.Wrap};
        Grid.SetRow(legend,1);mapPanel.Children.Add(legend);
        var mapSection=StudioDialog.Section(T("TileOverviewTitle"),mapPanel);Grid.SetRow(mapSection,1);layout.Children.Add(mapSection);
        StudioDialog.Divider(layout,1,1,"TileOverviewDivider");
        var listPanel=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=6,Children={filter}};
        Grid.SetRow(summary,1);listPanel.Children.Add(summary);Grid.SetRow(rows,2);listPanel.Children.Add(rows);Grid.SetRow(chosen,3);listPanel.Children.Add(chosen);
        var listSection=StudioDialog.Section(T("TileOverviewRegions"),listPanel);Grid.SetRow(listSection,1);Grid.SetColumn(listSection,2);layout.Children.Add(listSection);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,go}};
        Grid.SetRow(actions,2);Grid.SetColumnSpan(actions,3);layout.Children.Add(actions);
        Content=layout;Refresh();
    }

    /// <summary>Render bounded sparse chunk rectangles into a fit-to-content map, and pick exact occupied chunk keys.</summary>
    private sealed class OverviewMap:Control
    {
        private TileMapOverviewRow[] _rows=[];
        private Dictionary<(int X,int Y),TileMapOverviewRow> _byChunk=new();
        private TileMapOverviewRow? _selected;
        internal Action<TileMapOverviewRow>? Choose{get;set;}
        private const int Size=SceneTileMap.ChunkSize;
        private readonly int _currentX,_currentY;
        private int _left,_top,_right,_bottom;
        internal OverviewMap(int x,int y)
        {
            _currentX=_left=x;_currentY=_top=y;
            _right=x+TileMapEditorWindow.Columns;_bottom=y+TileMapEditorWindow.Rows;
        }
        internal void Show(TileMapOverviewRow[] rows,TileMapOverviewRow? selected)
        {
            if(!ReferenceEquals(_rows,rows))
            {
                _rows=rows;
                _byChunk=rows.ToDictionary(row=>(row.Chunk.X,row.Chunk.Y));
                _left=Math.Min(_currentX,rows.Length==0?_currentX:rows.Min(r=>r.Chunk.X*Size));
                _top=Math.Min(_currentY,rows.Length==0?_currentY:rows.Min(r=>r.Chunk.Y*Size));
                _right=Math.Max(_currentX+TileMapEditorWindow.Columns,rows.Length==0?_currentX:rows.Max(r=>(r.Chunk.X+1)*Size));
                _bottom=Math.Max(_currentY+TileMapEditorWindow.Rows,rows.Length==0?_currentY:rows.Max(r=>(r.Chunk.Y+1)*Size));
            }
            _selected=selected;InvalidateVisual();
        }
        private (double Scale,Point Offset)? Frame()
        {
            const double pad=10;
            if(Bounds.Width<=2*pad||Bounds.Height<=2*pad)return null;
            double width=_right-_left,height=_bottom-_top;
            double scale=Math.Min((Bounds.Width-2*pad)/width,(Bounds.Height-2*pad)/height);
            return(scale,new Point((Bounds.Width-width*scale)/2-_left*scale,(Bounds.Height-height*scale)/2-_top*scale));
        }
        public override void Render(DrawingContext context)
        {
            base.Render(context);
            context.DrawRectangle(new SolidColorBrush(Color.Parse("#20252E")),null,new Rect(Bounds.Size));
            if(Frame() is not {} frame)return;
            Rect Map(int x,int y,int w,int h)=>new(frame.Offset.X+x*frame.Scale,frame.Offset.Y+y*frame.Scale,w*frame.Scale,h*frame.Scale);
            foreach(var row in _rows)
            {
                var chunk=Map(row.Chunk.X*Size,row.Chunk.Y*Size,Size,Size);
                context.DrawRectangle(row.Solid>0?Brushes.IndianRed:Brushes.Teal,null,chunk);
            }
            if(_selected is {} selected)
                context.DrawRectangle(null,new Pen(Brushes.White,2),Map(selected.Chunk.X*Size,selected.Chunk.Y*Size,Size,Size));
            context.DrawRectangle(null,new Pen(Brushes.Orange,1.5),
                Map(_currentX,_currentY,TileMapEditorWindow.Columns,TileMapEditorWindow.Rows));
        }
        protected override void OnPointerPressed(PointerPressedEventArgs e)
        {
            base.OnPointerPressed(e);
            if(!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed||Frame() is not {} frame)return;
            var point=e.GetPosition(this);
            int x=(int)Math.Floor((point.X-frame.Offset.X)/frame.Scale);
            int y=(int)Math.Floor((point.Y-frame.Offset.Y)/frame.Scale);
            if(_byChunk.TryGetValue((SceneTileMap.ChunkOf(x),SceneTileMap.ChunkOf(y)),out var row))
            {Choose?.Invoke(row);e.Handled=true;}
        }
    }
}
