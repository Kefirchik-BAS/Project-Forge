using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Templates;

namespace ProjectForge.Editor;

/// <summary>Exact asset usage in the currently selected scene scope.</summary>
internal sealed record TileAssetUsage(string Path,int Count,int Solid,int Regions,int Terrain)
{
    public override string ToString()=>EditorLocalization.Format("TileReplaceUsage",Path,Count,Solid,Regions,Terrain);
}

internal sealed record TileReplaceRequest(string Source,TileStampAssetRevision Target,int Layer,bool Whole,
    int X,int Y,int Size,long Revision);
internal sealed record TileReplaceReview(TileReplaceRequest Request,int Count,int Solid,int Invalid,string? Error)
{
    internal bool CanApply=>Error is null&&Count>0;
}

/// <summary>Search exact authored assets and replace their appearance without changing coordinates or collision.</summary>
internal sealed class TileMapAssetReplaceWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapAssetReplaceWindow(TileMapDraft draft,TileStampAssetRevision target,int x,int y,int size,int selected)
    {
        long revision=draft.Revision;
        Title=T("TileReplaceTitle");Width=800;Height=615;MinWidth=520;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layer=new ComboBox{Name="TileReplaceLayer",ItemsSource=new[]{T("TileOverviewAll")}.Concat(Enumerable.Range(0,SceneTileMap.LayerCount)
                .Select(i=>T("TileMapVisualLayer"+i))).ToArray(),SelectedIndex=Math.Clamp(selected,0,SceneTileMap.LayerCount-1)+1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var scope=new ComboBox{Name="TileReplaceScope",ItemsSource=new[]{T("TileLayerPage"),T("TileLayerWhole")},
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var search=new TextBox{Name="TileReplaceSearch",PlaceholderText=T("TileReplaceSearch")};
        var assets=new ListBox{Name="TileReplaceAssets",MinHeight=105};
        assets.ItemTemplate=new FuncDataTemplate<TileAssetUsage>((asset,_)=>asset is null?new TextBlock():
            new TextBlock{Text=asset.ToString(),TextWrapping=TextWrapping.Wrap});
        var summary=new TextBlock{Name="TileReplaceSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TileReplaceStatus",TextWrapping=TextWrapping.Wrap};
        var apply=new Button{Name="TileReplaceApply",Content=T("TileReplaceApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        TileAssetUsage[] usage=[];
        TileReplaceReview? shown=null;
        TileReplaceRequest? Request()=>assets.SelectedItem is TileAssetUsage source?
            new(source.Path,target,layer.SelectedIndex-1,scope.SelectedIndex==1,x,y,size,revision):null;
        void Review()
        {
            shown=null;apply.IsEnabled=false;summary.Text="";status.Foreground=Brushes.Gold;
            if(Request() is not {} request){status.Text=T("TileReplaceSelect");return;}
            var review=draft.ReviewReplacement(request);shown=review;
            summary.Text=EditorLocalization.Format("TileReplaceSummary",review.Count,review.Solid,review.Invalid);
            status.Text=review.Error is {} error?T(error):T("TileReplaceValid");
            status.Foreground=review.CanApply?Brushes.White:Brushes.Gold;apply.IsEnabled=review.CanApply;
        }
        void Filter()
        {
            string? old=(assets.SelectedItem as TileAssetUsage)?.Path;
            string query=search.Text?.Trim()??"";
            var rows=usage.Where(a=>a.Path.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            assets.ItemsSource=rows;assets.SelectedItem=rows.FirstOrDefault(a=>a.Path==old)??rows.FirstOrDefault();Review();
        }
        void Refresh()
        {
            usage=draft.AssetUsage(layer.SelectedIndex-1,scope.SelectedIndex==1,x,y)
                .Where(a=>a.Path!=target.Path).ToArray();
            Filter();
        }
        layer.SelectionChanged+=(_,_)=>Refresh();scope.SelectionChanged+=(_,_)=>Refresh();
        search.TextChanged+=(_,_)=>Filter();assets.SelectionChanged+=(_,_)=>Review();
        apply.Click+=(_,_)=>{if(shown is {CanApply:true} review&&Request()==review.Request)Close(review);else Review();};
        Avalonia.Automation.AutomationProperties.SetName(layer,T("TileMapVisualLayer"));
        Avalonia.Automation.AutomationProperties.SetName(scope,T("TileLayerScope"));
        var fields=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=8};
        fields.Children.Add(new StackPanel{Spacing=3,Children={new TextBlock{Text=T("TileMapVisualLayer")},layer}});
        var field=new StackPanel{Spacing=3,Children={new TextBlock{Text=T("TileLayerScope")},scope}};
        Grid.SetColumn(field,1);fields.Children.Add(field);
        var top=new StackPanel{Spacing=7,Children={
            new TextBlock{Text=T("TileReplaceHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Format("TileReplaceTarget",target.Path,target.Size.Width,target.Size.Height),TextWrapping=TextWrapping.Wrap},
            fields,search}};
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto,Auto"),RowSpacing=8};
        grid.Children.Add(top);
        var list=StudioDialog.Section(T("TileReplaceSource"),assets);Grid.SetRow(list,1);grid.Children.Add(list);
        var result=new StackPanel{Spacing=4,Children={summary,status}};Grid.SetRow(result,2);grid.Children.Add(result);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply}};
        Grid.SetRow(actions,3);grid.Children.Add(actions);Content=grid;Refresh();
    }
}
