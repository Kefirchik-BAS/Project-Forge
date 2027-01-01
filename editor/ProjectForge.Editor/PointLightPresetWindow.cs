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
    private readonly LightMap2D _map=new(),_currentMap=new();
    private readonly PointLight2D? _current;
    private readonly Image _currentPreview=new(){Name="LightPresetCurrentPreview",Stretch=Stretch.Uniform,Height=180};
    private readonly TextBlock _currentDetails=new(){Name="LightPresetCurrentDetails",FontSize=11,TextWrapping=TextWrapping.Wrap};
    private Bitmap? _currentBitmap;
    private readonly Image _preview=new(){Name="LightPresetPreview",Stretch=Stretch.Uniform,Height=180};
    private readonly TextBlock _details=new(){Name="LightPresetDetails",TextWrapping=TextWrapping.Wrap};
    private readonly ListBox _list=new(){Name="LightPresetList"};
    private readonly TextBox _search=new(){Name="LightPresetSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="LightPresetFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly ComboBox _sort=new(){Name="LightPresetSort",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly CheckBox _favoriteOnly=new(){Name="LightPresetFavoritesOnly",Content=EditorLocalization.Get("DockFavorites")};
    private readonly Button _favorite=new(){Name="LightPresetFavorite",IsEnabled=false};
    private readonly ReadyMediaBookmarks _bookmarks=ReadyMediaBookmarks.Light;
    private readonly Slider _ambientPreview=new(){Name="LightPresetAmbientPreview",Minimum=0,Maximum=100,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly Slider _anglePreview=new(){Name="LightPresetAnglePreview",Minimum=-180,Maximum=180,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly TextBlock _previewLabel=new(){Name="LightPresetPreviewValues",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontSize=16,FontWeight=FontWeight.SemiBold};
    private readonly int _ambient;
    private readonly double _rotation;
    private Bitmap? _bitmap;

    internal PointLightPresetWindow(int ambient,double rotation,PointLight2D? current=null)
    {
        _ambient=ambient;_rotation=rotation;_current=current;
        Name="LightPresetWindow";Title=T("LightPresetTitle");Width=850;Height=680;MinWidth=620;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _list.ItemTemplate=new FuncDataTemplate<PointLightPresets.Entry>((entry,_)=>entry is null?null:new StackPanel
        {
            Margin=new Thickness(4),Spacing=3,Children={
                new TextBlock{Text=(_bookmarks.Contains(entry.Id)?"★ ":"")+entry,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("LightPresetRowValues",entry.Settings.Radius,entry.Settings.Intensity,entry.Settings.ConeDegrees),
                    FontSize=11,Opacity=.7,TextWrapping=TextWrapping.Wrap}}
        });
        _filter.ItemsSource=new[]{T("LightPresetFilterAll"),T("LightPresetFilterRadial"),T("LightPresetFilterDirectional"),
            T("LightPresetFilterCompact"),T("LightPresetFilterLarge")};
        _filter.SelectedIndex=0;
        _sort.ItemsSource=new[]{T("PresetShelfSortOriginal"),T("PresetShelfSortTitle"),T("LightPresetSortRadius"),
            T("LightPresetSortIntensity")};_sort.SelectedIndex=0;
        _ambientPreview.Value=Math.Clamp(_ambient,0,100);
        _anglePreview.Value=((_rotation%360+540)%360)-180;
        var reset=new Button{Name="LightPresetPreviewReset",Content=T("LightPresetPreviewReset")};
        reset.Click+=(_,_)=>{_ambientPreview.Value=Math.Clamp(_ambient,0,100);_anglePreview.Value=((_rotation%360+540)%360)-180;};
        var settings=new StackPanel{Spacing=3,Children={
            new TextBlock{Text=T("LightPresetPreviewOnly"),TextWrapping=TextWrapping.Wrap,Opacity=.8},
            _previewLabel,
            new TextBlock{Text=T("LightPresetPreviewAmbient")},_ambientPreview,
            new TextBlock{Text=T("LightPresetPreviewAngle")},_anglePreview,reset}};
        Control previews;
        if(_current is not null)
        {
            var compare=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6};
            var before=StudioDialog.Section(T("LightPresetBefore"),_currentPreview);
            var after=StudioDialog.Section(T("LightPresetAfter"),_preview);
            compare.Children.Add(before);Grid.SetColumn(after,1);compare.Children.Add(after);previews=compare;
        }
        else previews=StudioAssetCatalog.Surface(_preview);
        var detailPanel=new StackPanel{Spacing=5,Children={_currentDetails,_details}};
        var right=new StackPanel{Spacing=8,Children={previews,StudioAssetCatalog.Surface(settings),StudioAssetCatalog.Surface(detailPanel)}};
        var filters=new StackPanel{Spacing=5,Children={_search,_filter,_sort,_favoriteOnly,_favorite}};
        var apply=new Button{Name="LightPresetApply",Content=T("LightPresetApply"),IsEnabled=false,IsDefault=true};
        apply.Classes.Add("primary");
        var cancel=new Button{Name="LightPresetCancel",Content=T("Cancel"),IsCancel=true};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=T("LightPresetHelp"),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,right,actions,"StudioLightPreset");
        PointLightPresets.Entry[] CurrentRows()
        {
            var terms=(_search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var rows=PointLightPresets.All.Where(entry=>_filter.SelectedIndex switch{1=>entry.Settings.ConeDegrees>=360,2=>entry.Settings.ConeDegrees<360,
                    3=>entry.Settings.Radius<=180,4=>entry.Settings.Radius>=400,_=>true})
                .Where(entry=>_favoriteOnly.IsChecked!=true||_bookmarks.Contains(entry.Id))
                .Where(entry=>terms.All(term=>entry.Id.Contains(term,StringComparison.OrdinalIgnoreCase)||
                    entry.ToString().Contains(term,StringComparison.OrdinalIgnoreCase)));
            return (_sort.SelectedIndex switch{1=>rows.OrderBy(entry=>entry.ToString(),StringComparer.CurrentCultureIgnoreCase),
                2=>rows.OrderBy(entry=>entry.Settings.Radius),3=>rows.OrderByDescending(entry=>entry.Settings.Intensity),_=>rows}).ToArray();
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
        _filter.SelectionChanged+=(_,_)=>Refresh();
        _sort.SelectionChanged+=(_,_)=>Refresh();
        _favoriteOnly.IsCheckedChanged+=(_,_)=>Refresh();
        _favorite.Click+=(_,_)=>{if(_list.SelectedItem is PointLightPresets.Entry selected&&CurrentRows().Contains(selected))
            {_bookmarks.Toggle(selected.Id);Refresh();}};
        _ambientPreview.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)RenderSelection();};
        _anglePreview.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)RenderSelection();};
        _list.DoubleTapped+=(_,_)=>Confirm();
        apply.Click+=(_,_)=>Confirm();
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{_preview.Source=null;_bitmap?.Dispose();_bitmap=null;
            _currentPreview.Source=null;_currentBitmap?.Dispose();_currentBitmap=null;};
        Opened+=(_,_)=>_search.Focus();
        Refresh();
    }

    private static string T(string key)=>EditorLocalization.Get(key);

    /// <summary>Use the exact authored settings and scene ambient, then composite the real mask over a fixed neutral checkerboard.</summary>
    internal static SKBitmap RenderSample(LightMap2D map,PointLight2D light,int ambient,double rotation)
    {
        var mask=map.Get(new Rect(-600,-375,1200,750),ambient,[new(0,0,light,rotation)]);
        var image=new SKBitmap(map.PixelWidth,map.PixelHeight);
        for(int y=0;y<image.Height;y++)
        for(int x=0;x<image.Width;x++)
        {
            byte ground=(byte)(((x*LightMap2D.Width/image.Width/10+y*LightMap2D.Height/image.Height/10)%2==0)?138:159);
            int i=(y*image.Width+x)*4;
            int a=mask?[i+3]??0;
            byte Mix(int offset)=>(byte)(((mask?[i+offset]??0)*a+ground*(255-a)+127)/255);
            image.SetPixel(x,y,new SKColor(Mix(0),Mix(1),Mix(2),255));
        }
        return image;
    }

    /// <summary>Render the same real neutral-surface image for current and proposed settings; release the prior bitmap.</summary>
    private static void ReplacePreview(LightMap2D map,PointLight2D light,int ambient,double rotation,Image image,ref Bitmap? bitmap)
    {
        using var sample=RenderSample(map,light,ambient,rotation);
        using var png=sample.Encode(SKEncodedImageFormat.Png,100);
        using var input=new MemoryStream(png.ToArray());
        var next=new Bitmap(input);var old=bitmap;bitmap=next;image.Source=next;old?.Dispose();
    }

    private static string Details(PointLight2D light,int ambient)=>EditorLocalization.Format("LightPresetDetails",
        light.Radius,light.Intensity,light.Rgb.ToString("X6"),light.Tint,light.ConeDegrees,ambient);

    private void RenderSelection()
    {
        var selected=_list.SelectedItem as PointLightPresets.Entry;
        _favorite.IsEnabled=selected is not null;
        _favorite.Content=T(selected is not null&&_bookmarks.Contains(selected.Id)?"DockUnstar":"DockStar");
        int ambient=(int)Math.Round(_ambientPreview.Value);
        double rotation=_anglePreview.Value;
        _previewLabel.Text=EditorLocalization.Format("LightPresetPreviewValues",ambient,rotation);
        if(_current is {} current)
        {
            ReplacePreview(_currentMap,current,ambient,rotation,_currentPreview,ref _currentBitmap);
            _currentDetails.Text=T("LightPresetBefore")+": "+Details(current,ambient);
        }
        else _currentDetails.Text=T("LightPresetBeforeNone");
        if(selected is not {} entry)
        {
            _selected.Text=T("PrototypeGalleryNoResults");_details.Text="";
            _preview.Source=null;_bitmap?.Dispose();_bitmap=null;return;
        }
        _selected.Text=entry.ToString();
        var light=entry.Settings;
        ReplacePreview(_map,light,ambient,rotation,_preview,ref _bitmap);
        _details.Text=T("LightPresetAfter")+": "+Details(light,ambient);
    }
}
