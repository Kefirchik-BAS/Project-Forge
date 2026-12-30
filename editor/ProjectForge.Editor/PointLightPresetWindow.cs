using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using SkiaSharp;

namespace ProjectForge.Editor;

/// <summary>Review a ready radial or directional effect using the real light map on a neutral sample surface.</summary>
internal sealed class PointLightPresetWindow : Window
{
    private readonly LightMap2D _map=new();
    private readonly Image _preview=new(){Name="LightPresetPreview",Stretch=Stretch.Uniform,Height=245};
    private readonly TextBlock _details=new(){Name="LightPresetDetails",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _list=new(){Name="LightPresetList",ItemsSource=PointLightPresets.All};
    private readonly int _ambient;
    private readonly double _rotation;
    private Bitmap? _bitmap;

    internal PointLightPresetWindow(int ambient,double rotation)
    {
        _ambient=ambient;_rotation=rotation;
        Name="LightPresetWindow";Title=T("LightPresetTitle");Width=720;Height=495;MinWidth=450;MinHeight=350;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new RowDefinitions("Auto,*,Auto"),RowSpacing=8};
        grid.Children.Add(new TextBlock{Text=T("LightPresetHelp"),TextWrapping=TextWrapping.Wrap});
        var body=new Grid{ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12};
        _list.ItemTemplate=new FuncDataTemplate<PointLightPresets.Entry>((entry,_)=>entry is null?null:new TextBlock
        {Text=entry.ToString(),Margin=new Thickness(4),TextWrapping=TextWrapping.Wrap});
        body.Children.Add(_list);
        var right=new StackPanel{Spacing=8,Children={new Border{BorderBrush=Brush.Parse("#4B4A52"),BorderThickness=new Thickness(1),
            CornerRadius=new CornerRadius(5),Child=_preview},_details}};
        var scroll=new ScrollViewer{Content=right};Grid.SetColumn(scroll,1);body.Children.Add(scroll);
        Grid.SetRow(body,1);grid.Children.Add(body);
        var apply=new Button{Name="LightPresetApply",Content=T("LightPresetApply"),IsEnabled=false};
        var cancel=new Button{Name="LightPresetCancel",Content=T("Cancel")};
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={apply,cancel}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);
        Content=grid;
        _list.SelectionChanged+=(_,_)=>{apply.IsEnabled=_list.SelectedItem is PointLightPresets.Entry;RenderSelection();};
        apply.Click+=(_,_)=>{if(_list.SelectedItem is PointLightPresets.Entry choice)Close(choice.Settings);};
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{_preview.Source=null;_bitmap?.Dispose();_bitmap=null;};
        _list.SelectedIndex=0;
    }

    private static string T(string key)=>EditorLocalization.Get(key);

    /// <summary>Use the exact authored settings and scene ambient, then composite the real mask over a fixed neutral checkerboard.</summary>
    internal static SKBitmap RenderSample(LightMap2D map,PointLight2D light,int ambient,double rotation)
    {
        var mask=map.Get(new Rect(-600,-375,1200,750),ambient,[new(0,0,light,rotation)]);
        var image=new SKBitmap(LightMap2D.Width,LightMap2D.Height);
        for(int y=0;y<image.Height;y++)
        for(int x=0;x<image.Width;x++)
        {
            byte ground=(byte)(((x/10+y/10)%2==0)?138:159);
            int i=(y*image.Width+x)*4;
            int a=mask?[i+3]??0;
            byte Mix(int offset)=>(byte)(((mask?[i+offset]??0)*a+ground*(255-a)+127)/255);
            image.SetPixel(x,y,new SKColor(Mix(0),Mix(1),Mix(2),255));
        }
        return image;
    }

    private void RenderSelection()
    {
        if(_list.SelectedItem is not PointLightPresets.Entry entry)return;
        var light=entry.Settings;
        using var sample=RenderSample(_map,light,_ambient,_rotation);
        using var png=sample.Encode(SKEncodedImageFormat.Png,100);
        using var input=new MemoryStream(png.ToArray());
        var next=new Bitmap(input);var old=_bitmap;_bitmap=next;_preview.Source=next;old?.Dispose();
        _details.Text=EditorLocalization.Format("LightPresetDetails",light.Radius,light.Intensity,light.Rgb.ToString("X6"),
            light.Tint,light.ConeDegrees,_ambient);
    }
}
