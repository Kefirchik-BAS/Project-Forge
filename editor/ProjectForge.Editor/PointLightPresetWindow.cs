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
    private readonly ListBox _list=new(){Name="LightPresetList"};
    private readonly TextBox _search=new(){Name="LightPresetSearch",MaxLength=128};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontSize=16,FontWeight=FontWeight.SemiBold};
    private readonly int _ambient;
    private readonly double _rotation;
    private Bitmap? _bitmap;

    internal PointLightPresetWindow(int ambient,double rotation)
    {
        _ambient=ambient;_rotation=rotation;
        Name="LightPresetWindow";Title=T("LightPresetTitle");Width=850;Height=585;MinWidth=620;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _list.ItemTemplate=new FuncDataTemplate<PointLightPresets.Entry>((entry,_)=>entry is null?null:new StackPanel
        {
            Margin=new Thickness(4),Spacing=3,Children={
                new TextBlock{Text=entry.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=entry.Id,FontSize=11,Opacity=.65}}
        });
        var right=new StackPanel{Spacing=8,Children={StudioAssetCatalog.Surface(_preview),StudioAssetCatalog.Surface(_details)}};
        var apply=new Button{Name="LightPresetApply",Content=T("LightPresetApply"),IsEnabled=false,IsDefault=true};
        apply.Classes.Add("primary");
        var cancel=new Button{Name="LightPresetCancel",Content=T("Cancel"),IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=T("LightPresetHelp"),TextWrapping=TextWrapping.Wrap},
            _search,_search,_list,_count,_selected,right,actions,"StudioLightPreset");
        PointLightPresets.Entry[] CurrentRows()
        {
            string query=_search.Text?.Trim()??"";
            return PointLightPresets.All.Where(entry=>entry.Id.Contains(query,StringComparison.OrdinalIgnoreCase)||
                entry.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
        }
        void Confirm(){if(_list.SelectedItem is PointLightPresets.Entry choice&&CurrentRows().Contains(choice))Close(choice.Settings);}
        void Refresh()
        {
            var old=(_list.SelectedItem as PointLightPresets.Entry)?.Id;var rows=CurrentRows();
            _list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(entry=>entry.Id==old)??rows.FirstOrDefault();
            _count.Text=EditorLocalization.Format("StudioLightCount",rows.Length,PointLightPresets.All.Count);
            apply.IsEnabled=_list.SelectedItem is PointLightPresets.Entry;RenderSelection();
        }
        _list.SelectionChanged+=(_,_)=>{apply.IsEnabled=_list.SelectedItem is PointLightPresets.Entry;RenderSelection();};
        _search.TextChanged+=(_,_)=>Refresh();
        _list.DoubleTapped+=(_,_)=>Confirm();
        apply.Click+=(_,_)=>Confirm();
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{_preview.Source=null;_bitmap?.Dispose();_bitmap=null;};
        Opened+=(_,_)=>_search.Focus();
        Refresh();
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
        if(_list.SelectedItem is not PointLightPresets.Entry entry)
        {
            _selected.Text=T("PrototypeGalleryNoResults");_details.Text="";
            _preview.Source=null;_bitmap?.Dispose();_bitmap=null;return;
        }
        _selected.Text=entry.ToString();
        var light=entry.Settings;
        using var sample=RenderSample(_map,light,_ambient,_rotation);
        using var png=sample.Encode(SKEncodedImageFormat.Png,100);
        using var input=new MemoryStream(png.ToArray());
        var next=new Bitmap(input);var old=_bitmap;_bitmap=next;_preview.Source=next;old?.Dispose();
        _details.Text=EditorLocalization.Format("LightPresetDetails",light.Radius,light.Intensity,light.Rgb.ToString("X6"),
            light.Tint,light.ConeDegrees,_ambient);
    }
}
