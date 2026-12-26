using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Uniform projection of only the validated draft, never the existing scene. Positive Y follows the editor's downward axis.</summary>
internal sealed class LocalAiLayoutProjection
{
    internal const double Width=560,Height=280,Padding=28;
    internal double Scale { get; }
    private readonly double _centerX,_centerY;
    /// <summary>Fit positions and complete collider extents, retaining one scale for both axes even at extreme coordinates.</summary>
    internal LocalAiLayoutProjection(LocalAiLayoutDraft draft)
    {
        double left=draft.Objects.Min(d=>d.X-(d.Width??0)/2),right=draft.Objects.Max(d=>d.X+(d.Width??0)/2);
        double top=draft.Objects.Min(d=>d.Y-(d.Height??0)/2),bottom=draft.Objects.Max(d=>d.Y+(d.Height??0)/2);
        _centerX=(left+right)/2;_centerY=(top+bottom)/2;
        Scale=Math.Min((Width-2*Padding)/Math.Max(1,right-left),(Height-2*Padding)/Math.Max(1,bottom-top));
    }

    /// <summary>Map the validated world coordinates to the diagram without changing the draft.</summary>
    internal Point Position(LocalAiCreateDraft value)=>new(Width/2+(value.X-_centerX)*Scale,Height/2+(value.Y-_centerY)*Scale);

    /// <summary>Map the actual collider bounds; empty objects have zero-area bounds and a separate point marker.</summary>
    internal Rect Bounds(LocalAiCreateDraft value)
    {
        var p=Position(value);double w=(value.Width??0)*Scale,h=(value.Height??0)*Scale;
        return new Rect(p.X-w/2,p.Y-h/2,w,h);
    }
}

/// <summary>Read-only diagram of checked geometry; numbers key the shapes to the complete text legend.</summary>
internal sealed class LocalAiLayoutPreviewWindow:Window
{
    /// <summary>All visuals come from the already parsed draft, not raw model text or local file data.</summary>
    internal LocalAiLayoutPreviewWindow(LocalAiLayoutDraft draft)
    {
        Title=T("LocalAiLayoutMap");Width=700;Height=570;MinWidth=420;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(OperatingSystem.IsWindows())FontFamily=new FontFamily("Segoe UI");
        var projection=new LocalAiLayoutProjection(draft);
        var map=new Canvas{Name="LocalAiLayoutCanvas",Width=LocalAiLayoutProjection.Width,Height=LocalAiLayoutProjection.Height,
            Background=new SolidColorBrush(Color.Parse("#18222E")),ClipToBounds=true,IsHitTestVisible=false};
        for(int i=0;i<draft.Objects.Count;i++)
        {
            var value=draft.Objects[i];if(value.Kind==LocalAiObjectKind.Empty)continue;
            var bounds=projection.Bounds(value);var color=ColorFor(value.Kind);
            var shape=new Border{Name="LocalAiLayoutShape"+(i+1),Width=bounds.Width,Height=bounds.Height,
                BorderBrush=new SolidColorBrush(color),BorderThickness=new Thickness(Math.Min(1,Math.Min(bounds.Width,bounds.Height)/2)),
                Background=new SolidColorBrush(Color.FromArgb(95,color.R,color.G,color.B))};
            Canvas.SetLeft(shape,bounds.X);Canvas.SetTop(shape,bounds.Y);map.Children.Add(shape);
        }
        var legend=new StackPanel{Spacing=5};
        for(int i=0;i<draft.Objects.Count;i++)
        {
            var value=draft.Objects[i];var point=projection.Position(value);var color=ColorFor(value.Kind);
            var marker=new Border{Name="LocalAiLayoutMarker"+(i+1),Width=23,Height=23,CornerRadius=new CornerRadius(12),
                Background=new SolidColorBrush(color),Child=new TextBlock{Text=(i+1).ToString(),Foreground=Brushes.Black,
                    FontWeight=FontWeight.Bold,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center}};
            Canvas.SetLeft(marker,point.X-11.5);Canvas.SetTop(marker,point.Y-11.5);map.Children.Add(marker);
            string kind=T(value.Kind switch{LocalAiObjectKind.Solid=>"LocalAiCreateSolid",LocalAiObjectKind.Trigger=>"LocalAiCreateTrigger",_=>"LocalAiCreateEmpty"});
            string size=value.Width is double w&&value.Height is double h?EditorLocalization.Format("LocalAiCreateSize",w,h):T("LocalAiCreateNoSize");
            var row=new TextBlock{Name="LocalAiLayoutLegend"+(i+1),Text=(i+1)+". "+EditorLocalization.Format("LocalAiLayoutRow",value.Name,kind,value.X,value.Y,size),
                TextWrapping=TextWrapping.Wrap};
            legend.Children.Add(row);
        }
        var close=new Button{Name="LocalAiLayoutMapClose",Content=T("InspectClose"),HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>Close();
        var body=new DockPanel{Margin=new Thickness(14),LastChildFill=true};
        var top=new TextBlock{Text=T("LocalAiLayoutMapHelp"),TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,0,0,8)};
        DockPanel.SetDock(top,Dock.Top);body.Children.Add(top);
        DockPanel.SetDock(close,Dock.Bottom);body.Children.Add(close);
        var content=new StackPanel{Spacing=10,Children={new Viewbox{Stretch=Stretch.Uniform,StretchDirection=StretchDirection.DownOnly,Child=map},legend}};
        body.Children.Add(new ScrollViewer{Content=content,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto});
        Content=body;
    }

    /// <summary>Fixed high-contrast palette. The text legend also identifies presets independently of color.</summary>
    private static Color ColorFor(LocalAiObjectKind kind)=>Color.Parse(kind switch
    {LocalAiObjectKind.Solid=>"#74B8F2",LocalAiObjectKind.Trigger=>"#FFCF7A",_=>"#D7E1EC"});
    private static string T(string key)=>EditorLocalization.Get(key);
}
