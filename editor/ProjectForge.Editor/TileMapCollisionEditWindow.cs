using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>One scope-bound operation on existing solidity flags, independent of image and brush settings.</summary>
internal sealed record TileCollisionRequest(int Layer,bool Whole,string? Asset,int Mode,int X,int Y,int Size,long Revision);
internal sealed record TileCollisionReview(TileCollisionRequest Request,int Matched,int Changed,int SolidTiles,
    int SolidCells,int Rectangles,string? Error)
{
    internal bool CanApply=>Error is null&&Changed>0;
}

/// <summary>Review bulk collision authoring, including actual merged physics rectangles across all layers.</summary>
internal sealed class TileMapCollisionEditWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapCollisionEditWindow(TileMapDraft draft,int x,int y,int size,int selected,string? brushAsset)
    {
        long revision=draft.Revision;
        Title=T("TileCollisionEditTitle");Width=670;Height=495;MinWidth=480;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        ComboBox Pick(string name,string[] items,int selectedIndex)=>new(){Name=name,ItemsSource=items,
            SelectedIndex=selectedIndex,HorizontalAlignment=HorizontalAlignment.Stretch};
        var layer=Pick("TileCollisionEditLayer",new[]{T("TileOverviewAll")}.Concat(Enumerable.Range(0,SceneTileMap.LayerCount)
            .Select(i=>T("TileMapVisualLayer"+i))).ToArray(),Math.Clamp(selected,0,SceneTileMap.LayerCount-1)+1);
        var scope=Pick("TileCollisionEditScope",[T("TileLayerPage"),T("TileLayerWhole")],0);
        var mode=Pick("TileCollisionEditMode",[T("TileCollisionEditSet"),T("TileCollisionEditClear"),T("TileCollisionEditInvert")],0);
        var asset=Pick("TileCollisionEditAsset",brushAsset is null?[T("TileCollisionEditAllAssets")]:
            [T("TileCollisionEditAllAssets"),brushAsset],0);
        var summary=new TextBlock{Name="TileCollisionEditSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TileCollisionEditStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="TileCollisionEditApply",Content=T("TileCollisionEditApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        TileCollisionReview? shown=null;
        TileCollisionRequest Request()=>new(layer.SelectedIndex-1,scope.SelectedIndex==1,asset.SelectedIndex==1?brushAsset:null,
            mode.SelectedIndex,x,y,size,revision);
        void Refresh()
        {
            shown=null;apply.IsEnabled=false;summary.Text="";status.Foreground=Brushes.Gold;
            var review=draft.ReviewCollisionEdit(Request());shown=review;
            summary.Text=EditorLocalization.Format("TileCollisionEditSummary",review.Matched,review.Changed,review.SolidTiles,
                review.SolidCells,review.Rectangles<0?"—":review.Rectangles.ToString(),SceneTileMap.MaxCollisionRects);
            status.Text=review.Error is {} error?T(error):T("TileCollisionEditValid");
            status.Foreground=review.CanApply?Brushes.White:Brushes.Gold;apply.IsEnabled=review.CanApply;
        }
        foreach(var choice in new[]{layer,scope,mode,asset})choice.SelectionChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{if(shown is {CanApply:true} review&&review.Request==Request())Close(review);else Refresh();};
        var fields=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=8,RowSpacing=8};
        void Field(string label,Control input,int row,int column)
        {
            Avalonia.Automation.AutomationProperties.SetName(input,T(label));
            var field=new StackPanel{Spacing=4,Children={new TextBlock{Text=T(label)},input}};
            Grid.SetRow(field,row);Grid.SetColumn(field,column);fields.Children.Add(field);
        }
        Field("TileMapVisualLayer",layer,0,0);Field("TileLayerScope",scope,0,1);
        Field("TileLayerOperation",mode,1,0);Field("TileMapAssetLabel",asset,1,1);
        var body=new StackPanel{Spacing=9,Children={new TextBlock{Text=T("TileCollisionEditHelp"),TextWrapping=TextWrapping.Wrap},
            fields,StudioDialog.Section(T("TileCollisionEditResult"),new StackPanel{Spacing=6,Children={summary,status}})}};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("*,Auto"),RowSpacing=8};
        layout.Children.Add(new ScrollViewer{Content=body});
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply}};
        Grid.SetRow(actions,1);layout.Children.Add(actions);Content=layout;Refresh();
    }
}
