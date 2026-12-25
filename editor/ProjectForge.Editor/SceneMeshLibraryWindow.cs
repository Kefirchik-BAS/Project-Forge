using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Read-only catalog preview and selection; files are never imported, modified or deleted here.</summary>
internal sealed class SceneMeshLibraryWindow : Window
{
    private readonly string _root;
    private readonly string[] _paths;
    private readonly TextBox _search=new(){Name="MeshLibrarySearch",MaxLength=96};
    private readonly ListBox _list=new(){Name="MeshLibraryList",MinHeight=140};
    private readonly TextBlock _status=new(){Name="MeshLibraryStatus",TextWrapping=TextWrapping.Wrap};
    private readonly Button _insert=new(){Name="MeshLibraryInsert",IsEnabled=false};
    private readonly Scene3DCanvas _preview=new(){Name="MeshLibraryPreview",MinHeight=200,ClipToBounds=true};
    private string? _selected;
    private bool _filtering;
    private readonly string? _replacementPath;

    /// <summary>List bounded project-local paths and render only the explicitly selected mesh.</summary>
    internal SceneMeshLibraryWindow(string root,string? replacementPath=null)
    {
        _root=root;_replacementPath=replacementPath;_paths=ProjectMeshAssets.ListCatalog(root);
        Title=T(replacementPath is null?"Scene3DMeshLibrary":"Scene3DReplaceMesh");Width=690;Height=450;MinWidth=480;MinHeight=340;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("MeshLibrarySearch");
        _insert.Content=T(replacementPath is null?"MeshLibraryInsert":"MeshLibraryReplace");_insert.Click+=(_,_)=>{if(_selected is not null)Close(_selected);};
        var cancel=new Button{Content=T("Cancel"),Name="MeshLibraryCancel"};cancel.Click+=(_,_)=>Close(null);
        var help=new TextBlock{Text=T(replacementPath is null?"MeshLibraryHelp":"MeshLibraryReplaceHelp"),TextWrapping=TextWrapping.Wrap};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(12),RowSpacing=10};layout.Children.Add(help);
        var contents=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};
        var listPanel=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6};listPanel.Children.Add(_search);
        Grid.SetRow(_list,1);listPanel.Children.Add(_list);contents.Children.Add(listPanel);
        var right=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=8};right.Children.Add(_preview);Grid.SetRow(_status,1);right.Children.Add(_status);
        Grid.SetColumn(right,1);contents.Children.Add(right);Grid.SetRow(contents,1);layout.Children.Add(contents);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_insert,cancel}};
        Grid.SetRow(buttons,2);layout.Children.Add(buttons);Content=layout;
        _search.TextChanged+=(_,_)=>Filter();_list.SelectionChanged+=(_,_)=>Preview();Filter();
    }

    /// <summary>Filter by portable filename while retaining the current selection when visible.</summary>
    private void Filter()
    {
        string? previous=(_list.SelectedItem as ListBoxItem)?.Tag as string??_replacementPath;
        string search=(_search.Text??"").Trim();
        var rows=_paths.Where(path=>Path.GetFileName(path).Contains(search,StringComparison.OrdinalIgnoreCase))
            .Select(path=>new ListBoxItem{Content=Path.GetFileName(path),Tag=path}).ToArray();
        _filtering=true;_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(row=>Equals(row.Tag,previous))??rows.FirstOrDefault();_filtering=false;
        Preview();
    }

    /// <summary>Validate the selected file and expose an isolated geometric preview or a useful error.</summary>
    private void Preview()
    {
        if(_filtering)return;
        _selected=null;_insert.IsEnabled=false;_preview.Items=[];_preview.Assets=null;
        if((_list.SelectedItem as ListBoxItem)?.Tag is not string path)
        {_status.Text=T("MeshLibraryEmpty");return;}
        try
        {
            var triangles=ProjectMeshAssets.Read(_root,path);
            _preview.Assets=new Dictionary<string,ObjTriangle[]>{{path,triangles}};
            _preview.Items=[new(Guid.NewGuid(),"OBJ",true,"obj",Vector3.Zero,Vector3.Zero,Vector3.One,0xC0C9D9,path)];
            _status.Text=EditorLocalization.Format("MeshLibraryTriangles",triangles.Length);_selected=path;_insert.IsEnabled=path!=_replacementPath;
        }
        catch(Exception e) when(e is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {_status.Text=T("Scene3DMeshMissing")+": "+e.Message;}
    }

    private static string T(string key)=>EditorLocalization.Get(key);
}
