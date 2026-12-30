using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace ProjectForge.Editor;

/// <summary>Choose an original built-in sprite visually; until confirmation all images exist only in memory.</summary>
internal sealed class PrototypeSpriteGalleryWindow : Window
{
    internal sealed record Result(PrototypeShape Shape,bool Place);
    private sealed record Entry(PrototypeShape Shape,PrototypeSpriteCategory Category,string Title,Bitmap Image);
    private sealed record CategoryOption(PrototypeSpriteCategory? Category,string Title)
    {
        public override string ToString()=>Title;
    }
    private readonly Entry[] _entries;
    private readonly ComboBox _category=new(){Name="PrototypeGalleryCategory",MinWidth=155};
    private readonly TextBox _search=new(){Name="PrototypeGallerySearch",MaxLength=128};
    private readonly ListBox _list=new(){Name="PrototypeGalleryList"};
    private readonly Image _preview=new(){Name="PrototypeGalleryPreview",Width=180,Height=180,Stretch=Stretch.Uniform};
    private readonly TextBlock _title=new(){Name="PrototypeGallerySelected",FontSize=21,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _count=new(){Name="PrototypeGalleryCount",Opacity=.8};
    private readonly Button _import=new(){Name="PrototypeGalleryImport",MinWidth=125,IsEnabled=false};
    private readonly Button _place=new(){Name="PrototypeGalleryPlace",MinWidth=140,IsEnabled=false,IsDefault=true};
    private static string T(string key)=>EditorLocalization.Get(key);

    /// <summary>Build a compact categorized thumbnail list and a larger exact-image preview.</summary>
    internal PrototypeSpriteGalleryWindow()
    {
        Title=T("PrototypeGalleryTitle");Width=800;Height=550;MinWidth=590;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var entries=new List<Entry>();
        try
        {
            foreach(var shape in Enum.GetValues<PrototypeShape>())
            {
                using var png=PrototypeShapeAsset.Encode(shape);
                using var stream=new MemoryStream(png.ToArray());
                entries.Add(new(shape,PrototypeShapeAsset.Category(shape),T(PrototypeShapeAsset.NameKey(shape)),new Bitmap(stream)));
            }
        }
        catch
        {
            foreach(var entry in entries)entry.Image.Dispose();
            throw;
        }
        _entries=entries.ToArray();
        _category.ItemsSource=new[]{new CategoryOption(null,T("PrototypeGalleryAll"))}.Concat(
            Enum.GetValues<PrototypeSpriteCategory>().Select(c=>new CategoryOption(c,T(PrototypeShapeAsset.CategoryKey(c))))).ToArray();
        _category.SelectedIndex=0;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _import.Content=T("PrototypeGalleryImport");_place.Content=T("PrototypeGalleryPlace");
        var cancel=new Button{Name="PrototypeGalleryCancel",Content=T("Cancel"),IsCancel=true,MinWidth=80};
        _list.ItemTemplate=new FuncDataTemplate<Entry>((entry,_)=>entry is null?null:new StackPanel
        {
            Orientation=Orientation.Horizontal,Spacing=10,Margin=new Thickness(4),
            Children=
            {
                new Border{Background=new SolidColorBrush(Color.Parse("#252C3B")),CornerRadius=new CornerRadius(5),Padding=new Thickness(4),
                    Child=new Image{Source=entry.Image,Width=40,Height=40,Stretch=Stretch.Uniform}},
                new StackPanel{VerticalAlignment=VerticalAlignment.Center,Spacing=3,Children=
                {
                    new TextBlock{Text=entry.Title,FontWeight=FontWeight.SemiBold},
                    new TextBlock{Text=T(PrototypeShapeAsset.CategoryKey(entry.Category)),FontSize=11,Opacity=.8}
                }}
            }
        });
        var filters=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=8};
        filters.Children.Add(_category);Grid.SetColumn(_search,1);filters.Children.Add(_search);
        var header=new StackPanel{Spacing=8,Children=
        {
            new TextBlock{Text=Title,FontSize=21,FontWeight=FontWeight.SemiBold},
            new TextBlock{Text=T("PrototypeGalleryHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.85},filters,_count
        }};
        var details=new Border{Background=new SolidColorBrush(Color.Parse("#252C3B")),CornerRadius=new CornerRadius(8),Padding=new Thickness(14),
            Child=new StackPanel{Spacing=14,HorizontalAlignment=HorizontalAlignment.Stretch,Children=
            {
                _title,_preview,new TextBlock{Text=T("PrototypeGalleryDetails"),TextWrapping=TextWrapping.Wrap,Opacity=.85}
            }}};
        var body=new Grid{ColumnDefinitions=new("1*,1*"),ColumnSpacing=12};body.Children.Add(_list);
        Grid.SetColumn(details,1);body.Children.Add(details);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,_import,_place}};
        var root=new Grid{RowDefinitions=new("Auto,*,Auto"),RowSpacing=12,Margin=new Thickness(16)};
        root.Children.Add(header);Grid.SetRow(body,1);root.Children.Add(body);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        _category.SelectionChanged+=(_,_)=>Refresh();
        _search.TextChanged+=(_,_)=>Refresh();
        _list.SelectionChanged+=(_,_)=>ShowSelection();
        _place.Click+=(_,_)=>Confirm(true);_import.Click+=(_,_)=>Confirm(false);
        _list.DoubleTapped+=(_,_)=>Confirm(true);
        cancel.Click+=(_,_)=>Close();
        Opened+=(_,_)=>_search.Focus();
        Closed+=(_,_)=>{_preview.Source=null;_list.ItemsSource=null;foreach(var entry in _entries)entry.Image.Dispose();};
        Refresh();
    }

    /// <summary>Filter by category and either the localized or stable English asset name.</summary>
    private Entry[] CurrentRows()
    {
        var category=(_category.SelectedItem as CategoryOption)?.Category;
        string search=_search.Text?.Trim()??"";
        return _entries.Where(e=>(category is null||e.Category==category)&&(e.Title.Contains(search,StringComparison.OrdinalIgnoreCase)||
            e.Shape.ToString().Contains(search,StringComparison.OrdinalIgnoreCase))).ToArray();
    }

    /// <summary>Retain the selected entry when it still matches; empty results cannot be confirmed.</summary>
    private void Refresh()
    {
        var selected=(_list.SelectedItem as Entry)?.Shape;
        var rows=CurrentRows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(e=>e.Shape==selected)??rows.FirstOrDefault();
        _count.Text=EditorLocalization.Format("PrototypeGalleryCount",rows.Length,_entries.Length);
        ShowSelection();
    }

    /// <summary>Display the exact 64-pixel PNG used for both placement and standalone resource import.</summary>
    private void ShowSelection()
    {
        var selected=_list.SelectedItem as Entry;_preview.Source=selected?.Image;
        _title.Text=selected?.Title??T("PrototypeGalleryNoResults");_place.IsEnabled=_import.IsEnabled=selected is not null;
    }

    /// <summary>Re-evaluate live filters before closing, without writing any files or scene data.</summary>
    private void Confirm(bool place)
    {
        if(_list.SelectedItem is Entry selected&&CurrentRows().Any(e=>e.Shape==selected.Shape))Close(new Result(selected.Shape,place));
    }
}
