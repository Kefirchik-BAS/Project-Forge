using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly TextBlock _readyButtonGuide=new(){Name="HudReadyButtonGuide",TextWrapping=TextWrapping.Wrap,FontSize=12,Opacity=.85,IsVisible=false};

    /// <summary>Explain the next authoring step using the selected button's exact identity, not its text.</summary>
    private void RefreshReadyButtonGuide(HudButton? button)
    {
        _readyButtonGuide.IsVisible=button is not null;
        if(button is null)return;
        bool wired=_sessionGraph?.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&
            SceneGraphDraft.ReadId(n,"button_id")==button.Id)==true;
        _readyButtonGuide.Text=T(wired?"HudReadyButtonWired":"HudReadyButtonNotWired");
    }

    /// <summary>Preview the ordinary merged HUD document with the same renderer used by authoring. Apply exactly the reviewed candidate.</summary>
    private async Task AddReadyControlsAsync()
    {
        if(_draft.Buttons.Length>=HudLayout.MaxButtons){_status.Text=T("HudButtonLimit");return;}
        if(!Apply())return;
        var source=_draft;
        var templates=ReadyHudControlsCatalog.Templates();
        var themes=ReadyHudControlsCatalog.Themes();
        var dialog=new Window{Name="HudReadyControlsWindow",Title=T("HudReadyControls"),Width=800,Height=580,
            MinWidth=560,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var picker=new ComboBox{Name="HudReadyControlsTemplate",ItemsSource=templates.Select(v=>T(v.NameKey)).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0};
        var colors=new ComboBox{Name="HudReadyControlsTheme",ItemsSource=themes.Select(v=>T(v.NameKey)).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=1};
        var position=new ComboBox{Name="HudReadyControlsAnchor",ItemsSource=new[]{"HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight","HudCenter"}.Select(T).ToArray(),
            HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=(int)HudAnchor.Center};
        var controls=new Grid{ColumnDefinitions=new("2*,*,*"),ColumnSpacing=8};
        void Field(string title,Control input,int column)
        {
            var box=new StackPanel{Spacing=3,Children={new TextBlock{Text=T(title),FontSize=12},input}};
            Grid.SetColumn(box,column);controls.Children.Add(box);
        }
        Field("HudReadyTemplate",picker,0);Field("HudReadyTheme",colors,1);Field("HudAnchor",position,2);
        var header=new StackPanel{Spacing=6,Children={new TextBlock{Text=T("HudReadyControlsHelp"),TextWrapping=TextWrapping.Wrap},controls}};
        var preview=new HudPreviewCanvas{Name="HudReadyControlsPreview",ReadImage=_preview.ReadImage,ReadValue=_preview.ReadValue};
        var surface=new Border{Child=preview,Background=Brush.Parse("#171F30"),CornerRadius=new CornerRadius(8),ClipToBounds=true};
        var status=new TextBlock{Name="HudReadyControlsStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#EEC27B")};
        ReadyHudControlsCatalog.Plan? plan=null;
        var confirm=Button("HudReadyInsert",()=>{if(plan is {Overlap:false}&&ReferenceEquals(source,_draft))dialog.Close(plan);});
        confirm.Name="HudReadyControlsConfirm";
        var cancel=Button("Cancel",()=>dialog.Close(null));cancel.Name="HudReadyControlsCancel";cancel.IsCancel=true;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=6,Children={cancel,confirm}};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),Margin=new Thickness(14),RowSpacing=8};
        layout.Children.Add(header);Grid.SetRow(surface,1);layout.Children.Add(surface);Grid.SetRow(status,2);layout.Children.Add(status);Grid.SetRow(actions,3);layout.Children.Add(actions);
        dialog.Content=layout;
        void Update()
        {
            plan=null;confirm.IsEnabled=false;
            if(picker.SelectedIndex<0||colors.SelectedIndex<0||position.SelectedIndex<0||!ReferenceEquals(source,_draft))return;
            try
            {
                plan=ReadyHudControlsCatalog.Create(source,templates[picker.SelectedIndex],themes[colors.SelectedIndex],(HudAnchor)position.SelectedIndex);
                preview.SetDocument(plan.Candidate);
                status.Text=plan.Overlap?T("HudReadyOverlap"):EditorLocalization.Format("HudReadyCount",plan.Added.Length,plan.Candidate.Buttons.Length,HudLayout.MaxButtons);
                confirm.IsEnabled=!plan.Overlap;
            }
            catch(InvalidDataException error){preview.SetDocument(source);status.Text=error.Message;}
        }
        picker.SelectionChanged+=(_,_)=>Update();colors.SelectionChanged+=(_,_)=>Update();position.SelectionChanged+=(_,_)=>Update();
        Update();
        if(await dialog.ShowDialog<ReadyHudControlsCatalog.Plan?>(this) is not {Overlap:false} reviewed||!ReferenceEquals(source,_draft))return;
        int first=Items.Length;_draft=reviewed.Candidate;Refresh(first);_status.Text=T("HudReadyButtonNotWired");
    }
}
