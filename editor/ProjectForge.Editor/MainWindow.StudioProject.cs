using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Shared, keyboard-accessible dividers and section surfaces for Studio windows.</summary>
internal static class StudioDialog
{
    internal static GridSplitter Divider(Grid grid,int column,int row,string name)
    {
        var grip=new GridSplitter {Name=name, ResizeDirection=GridResizeDirection.Columns,
            ResizeBehavior=GridResizeBehavior.PreviousAndNext, HorizontalAlignment=HorizontalAlignment.Stretch,
            VerticalAlignment=VerticalAlignment.Stretch};
        ToolTip.SetTip(grip,EditorLocalization.Get("StudioResizeSection"));
        Grid.SetColumn(grip,column); Grid.SetRow(grip,row); grid.Children.Add(grip);
        return grip;
    }

    /// <summary>Keep labels visible above scrollable content.</summary>
    internal static Border Section(string title,Control content)
    {
        var body=new Grid {RowDefinitions=new("Auto,*"),RowSpacing=6};
        body.Children.Add(new TextBlock {Text=title,FontWeight=FontWeight.SemiBold,Foreground=Brush.Parse("#FFC070"),
            TextTrimming=TextTrimming.CharacterEllipsis});
        Grid.SetRow(content,1);body.Children.Add(content);
        return new Border {Child=body,Padding=new Thickness(8),CornerRadius=new CornerRadius(5),
            Background=Brush.Parse("#202732"),BorderBrush=Brush.Parse("#353F4E"),BorderThickness=new Thickness(1)};
    }
}

public partial class MainWindow
{
    private sealed record StudioDestination(int Group,string Key,string Keywords,Action<object?,RoutedEventArgs> Open,Control? Source=null);

    /// <summary>Route through existing editor commands so validation, confirmations and undo stay in one place.</summary>
    private async void OnStudioProjectClick(object? sender,RoutedEventArgs args)
    {
        if(!_layoutOpen||_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming)return;
        string L(string key)=>EditorLocalization.Get(key);
        string[] groups=[L("StudioAll"),L("StudioPlayer"),L("StudioScenes"),L("StudioAudio"),L("StudioRelease")];
        StudioDestination[] pages=[
            new(1,"ControlMapTitle","input keyboard keys управление клавиши",OnSceneControlMapClick,SceneControlMapButton),
            new(1,"HudEditor","hud ui интерфейс игрока",OnSceneHudClick,WorkspaceHudTool),
            new(1,"GameBriefingTitle","intro help обучение старт",OnGameBriefingClick,SceneGameBriefingButton),
            new(1,"GameEndingTitle","ending финал конец",OnGameEndingClick,SceneGameEndingButton),
            new(2,"SceneArchive","scenes сцены архив",OnSceneArchiveClick,SceneArchiveButton),
            new(2,"SceneConnections","links переходы связи",OnSceneConnectionsClick,SceneConnectionsButton),
            new(2,"SceneEvents","events события",OnSceneEventsClick),
            new(3,"AudioAssets","sound music звук музыка",OnAudioAssetsClick),
            new(3,"AudioAudit","sound check проверка звуков",OnAudioAuditClick),
            new(4,"ProjectInspect","validation errors диагностика ошибки",OnProjectInspectClick),
            new(4,"ExportGame","exe windows build сборка выпуск",OnExportGame)
        ];
        bool Available(StudioDestination item)=>(item.Source?.IsEnabled??true)&&
            (item.Group!=4||(_runtimeService is null&&!_boundPreviewBusy));
        var window=new Window {Name="StudioProjectWindow",Title=L("StudioProject")+" · "+scene.Name,
            Width=780,Height=550,MinWidth=590,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new Grid {Margin=new Thickness(12),ColumnDefinitions=new("190,6,*"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=4,RowSpacing=10};
        root.ColumnDefinitions[0].MinWidth=135;root.ColumnDefinitions[2].MinWidth=275;
        var query=new TextBox {Name="StudioProjectSearch",PlaceholderText=L("StudioProjectHint"),MaxLength=150};
        Grid.SetColumnSpan(query,3);root.Children.Add(query);
        var categories=new ListBox {Name="StudioProjectCategories",ItemsSource=groups,SelectedIndex=0};
        var nav=StudioDialog.Section(L("StudioSections"),categories);
        Grid.SetRow(nav,1);root.Children.Add(nav);
        StudioDialog.Divider(root,1,1,"StudioProjectDivider");
        var results=new ListBox {Name="StudioProjectResults"};
        var panel=StudioDialog.Section(L("StudioProject"),results);
        Grid.SetColumn(panel,2);Grid.SetRow(panel,1);root.Children.Add(panel);
        var footer=new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right};
        var open=new Button {Content=L("StudioGo"),Name="StudioProjectOpen",Margin=new Thickness(0,0,6,0)};
        open.Classes.Add("primary");
        var close=new Button {Content=L("Cancel")};
        footer.Children.Add(open);footer.Children.Add(close);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);root.Children.Add(footer);
        window.Content=root;
        StudioDestination? Selected()=> (results.SelectedItem as ListBoxItem)?.Tag as StudioDestination;
        void Choose()
        {
            if(Selected() is {} item&&Available(item))window.Close(item);
        }
        // Search both supported languages and allow several terms in any order.
        void RefreshPages()
        {
            var words=(query.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            var rows=pages.Where(p=>(categories.SelectedIndex<=0||categories.SelectedIndex==p.Group)&&
                words.All(w=>EditorLocalization.DialogContains(p.Key,w)||groups[p.Group].Contains(w,StringComparison.OrdinalIgnoreCase)||
                    p.Keywords.Contains(w,StringComparison.OrdinalIgnoreCase))).Select(p=>{
                var label=new TextBlock {Text=L(p.Key),TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
                var sub=new TextBlock {Text=groups[p.Group],FontSize=11,Foreground=Brush.Parse("#B4C1D3")};
                return new ListBoxItem {Tag=p,IsEnabled=Available(p),Content=new StackPanel {Spacing=2,Children={label,sub}}};
            }).ToArray();
            results.ItemsSource=rows.Length==0?new[]{new ListBoxItem {Content=L("RuleNone"),IsEnabled=false}}:rows;
            results.SelectedItem=rows.FirstOrDefault(r=>r.IsEnabled);
            open.IsEnabled=Selected() is not null;
            if(results.SelectedIndex>=0)results.ScrollIntoView(results.SelectedIndex);
        }
        results.SelectionChanged+=(_,_)=>open.IsEnabled=Selected() is not null;
        results.DoubleTapped+=(_,_)=>Choose();open.Click+=(_,_)=>Choose();close.Click+=(_,_)=>window.Close();
        categories.SelectionChanged+=(_,_)=>RefreshPages();query.TextChanged+=(_,_)=>RefreshPages();
        window.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;if(string.IsNullOrEmpty(query.Text))window.Close();else query.Text="";}
            else if(e.Key==Key.Enter&&(query.IsFocused||results.IsKeyboardFocusWithin)){e.Handled=true;Choose();}
            else if(e.Key==Key.F&&e.KeyModifiers==KeyModifiers.Control){query.Focus();query.SelectAll();e.Handled=true;}
        };
        window.Opened+=(_,_)=>query.Focus();RefreshPages();
        var chosen=await window.ShowDialog<StudioDestination?>(this);
        if(chosen is null||!ReferenceEquals(project,_currentProject)||!ReferenceEquals(scene,_currentScene)||
            _switching||_saving||_confirming||!Available(chosen))return;
        chosen.Open(chosen.Source??this,new RoutedEventArgs());
    }
}
