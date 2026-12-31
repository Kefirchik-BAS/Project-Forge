using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Controls.Templates;

namespace ProjectForge.Editor;

/// <summary>Transfer authored tiles between two different visual layers of the same draft.</summary>
internal sealed record TileLayerRequest(int Source,int Target,bool Move,bool WholeMap,bool Overwrite,
    int X,int Y,int CellSize,long Revision);

internal sealed record TileLayerReview(TileLayerRequest Request,int SourceCount,int Written,int Removed,
    TileCell[] Conflicts,string? Error)
{
    internal bool CanApply=>Error is null&&(Written+Removed)>0;
}

/// <summary>Review the exact source scope and occupied destinations before applying a layer transfer.</summary>
internal sealed class TileMapLayerWindow:Window
{
    private static string T(string key)=>EditorLocalization.Get(key);
    internal TileMapLayerWindow(TileMapDraft draft,int x,int y,int size,int selected)
    {
        long revision=draft.Revision;
        Title=T("TileLayerTitle");Width=760;Height=570;MinWidth=500;MinHeight=400;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var layers=Enumerable.Range(0,SceneTileMap.LayerCount).Select(i=>T("TileMapVisualLayer"+i)).ToArray();
        ComboBox Pick(string name,string[] items,int index)=>new(){Name=name,ItemsSource=items,
            SelectedIndex=index,HorizontalAlignment=HorizontalAlignment.Stretch};
        var source=Pick("TileLayerSource",layers,Math.Clamp(selected,0,SceneTileMap.LayerCount-1));
        var target=Pick("TileLayerTarget",layers,(source.SelectedIndex+1)%SceneTileMap.LayerCount);
        var operation=Pick("TileLayerOperation",[T("TileLayerCopy"),T("TileLayerMove")],0);
        var scope=Pick("TileLayerScope",[T("TileLayerPage"),T("TileLayerWhole")],0);
        var overwrite=new CheckBox{Name="TileLayerOverwrite",Content=T("TileLayerOverwrite")};
        var summary=new TextBlock{Name="TileLayerSummary",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="TileLayerStatus",TextWrapping=TextWrapping.Wrap};
        var conflicts=new ListBox{Name="TileLayerConflicts",MinHeight=100};
        conflicts.ItemTemplate=new FuncDataTemplate<TileCell>((tile,_)=>tile is null?new TextBlock():
            new TextBlock{Text=$"X {tile.X}, Y {tile.Y} · "+tile.AssetPath,TextWrapping=TextWrapping.Wrap});
        var apply=new Button{Name="TileLayerApply",Content=T("TileLayerApply"),IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Content=T("Cancel"),IsCancel=true};cancel.Click+=(_,_)=>Close(null);
        TileLayerReview? shown=null;
        TileLayerRequest Request()=>new(source.SelectedIndex,target.SelectedIndex,operation.SelectedIndex==1,
            scope.SelectedIndex==1,overwrite.IsChecked==true,x,y,size,revision);
        void Refresh()
        {
            shown=null;apply.IsEnabled=false;summary.Text="";conflicts.ItemsSource=Array.Empty<TileCell>();
            status.Foreground=Brushes.Gold;
            try
            {
                var review=draft.ReviewLayer(Request());shown=review;
                summary.Text=EditorLocalization.Format("TileLayerSummary",review.SourceCount,review.Written,
                    review.Removed,Math.Min(128,review.Conflicts.Length),review.Conflicts.Length);
                conflicts.ItemsSource=review.Conflicts.Take(128).ToArray();
                status.Text=review.Error is {} error?T(error):T("TileLayerValid");
                status.Foreground=review.CanApply?Brushes.White:Brushes.Gold;
                apply.IsEnabled=review.CanApply;
            }
            catch(InvalidDataException error){status.Text=error.Message;}
        }
        foreach(var choice in new[]{source,target,operation,scope})choice.SelectionChanged+=(_,_)=>Refresh();
        overwrite.IsCheckedChanged+=(_,_)=>Refresh();
        apply.Click+=(_,_)=>{if(shown is {CanApply:true} review&&review.Request==Request())Close(review);else Refresh();};
        var choices=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=8,RowSpacing=8};
        void Field(string label,Control control,int row,int column)
        {
            Avalonia.Automation.AutomationProperties.SetName(control,T(label));
            var field=new StackPanel{Spacing=4,Children={new TextBlock{Text=T(label)},control}};
            Grid.SetRow(field,row);Grid.SetColumn(field,column);choices.Children.Add(field);
        }
        Field("TileLayerSource",source,0,0);Field("TileLayerTarget",target,0,1);
        Field("TileLayerOperation",operation,1,0);Field("TileLayerScope",scope,1,1);
        var top=new StackPanel{Spacing=7,Children={
            new TextBlock{Text=T("TileLayerHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Format("TileLayerPageBounds",x,y,x+TileMapEditorWindow.Columns-1,y+TileMapEditorWindow.Rows-1),TextWrapping=TextWrapping.Wrap},
            choices,overwrite,summary,status}};
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        grid.Children.Add(top);
        var list=StudioDialog.Section(T("TileLayerConflicts"),conflicts);Grid.SetRow(list,1);grid.Children.Add(list);
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,
            Children={cancel,apply}};
        Grid.SetRow(actions,2);grid.Children.Add(actions);Content=grid;Refresh();
    }
}
