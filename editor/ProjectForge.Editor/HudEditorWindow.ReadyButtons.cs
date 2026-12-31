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
        var dialog=new Window{Name="HudReadyControlsWindow",Title=T("HudReadyControls"),Width=900,Height=650,
            MinWidth=680,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var picker=new ComboBox{Name="HudReadyControlsTemplate",ItemsSource=templates.Select(v=>T(v.NameKey)).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0};
        var colors=new ComboBox{Name="HudReadyControlsTheme",ItemsSource=themes.Select(v=>T(v.NameKey)).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=1};
        var position=new ComboBox{Name="HudReadyControlsAnchor",ItemsSource=new[]{"HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight","HudCenter"}.Select(T).ToArray(),
            HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=(int)HudAnchor.Center};
        var controls=new Grid{ColumnDefinitions=new("2*,*,*,*"),ColumnSpacing=8};
        var arrangements=Enum.GetValues<ReadyHudControlsCatalog.Arrangement>();
        var arrangement=new ComboBox{Name="HudReadyArrangement",ItemsSource=arrangements.Select(v=>T("HudReadyArrangement"+v)).ToArray(),
            HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0};
        void Field(string title,Control input,int column)
        {
            var box=new StackPanel{Spacing=3,Children={new TextBlock{Text=T(title),FontSize=12},input}};
            Grid.SetColumn(box,column);controls.Children.Add(box);
        }
        Field("HudReadyTemplate",picker,0);Field("HudReadyTheme",colors,1);Field("HudAnchor",position,2);Field("HudReadyArrangement",arrangement,3);
        var metrics=new Grid{ColumnDefinitions=new("*,*,*,*,*"),ColumnSpacing=8};
        NumericUpDown Metric(string title,string name,int initial,int min,int max,int column)
        {
            var input=new NumericUpDown{Name=name,Minimum=min,Maximum=max,Value=initial,Increment=1,FormatString="0",HorizontalAlignment=HorizontalAlignment.Stretch};
            var box=new StackPanel{Spacing=3,Children={new TextBlock{Text=T(title),FontSize=12},input}};
            Grid.SetColumn(box,column);metrics.Children.Add(box);return input;
        }
        var width=Metric("HudStudioWidthShort","HudReadyWidth",220,80,480,0);
        var height=Metric("HudStudioHeightShort","HudReadyHeight",46,28,120,1);
        var gap=Metric("HudReadyGap","HudReadyGap",10,4,64,2);
        var inset=Metric("HudReadyInset","HudReadyInset",22,0,96,3);
        var font=Metric("HudReadyFont","HudReadyFont",20,10,32,4);
        var header=new StackPanel{Spacing=6,Children={new TextBlock{Text=T("HudReadyControlsHelp"),TextWrapping=TextWrapping.Wrap},controls,metrics}};
        var preview=new HudPreviewCanvas{Name="HudReadyControlsPreview",ReadImage=_preview.ReadImage,ReadValue=_preview.ReadValue};
        var surface=new Border{Child=preview,Background=Brush.Parse("#171F30"),CornerRadius=new CornerRadius(8),ClipToBounds=true};
        var previewHost=new Grid{Background=Brush.Parse("#121721"),Children={surface}};
        var aspect=new ComboBox{Name="HudReadyPreviewAspect",ItemsSource=new[]{T("HudAspectAuto"),"16:9","4:3","21:9","9:16"},SelectedIndex=1,MinWidth=95};
        ToolTip.SetTip(aspect,T("HudAspectHelp"));
        void FitReviewAspect()
        {
            if(aspect.SelectedIndex<0)return;
            double ratio=HudAspectRatios[aspect.SelectedIndex];
            if(ratio==0){surface.Width=surface.Height=double.NaN;surface.HorizontalAlignment=HorizontalAlignment.Stretch;surface.VerticalAlignment=VerticalAlignment.Stretch;return;}
            double w=previewHost.Bounds.Width,h=previewHost.Bounds.Height;
            if(w<=0||h<=0)return;
            w=Math.Min(w,h*ratio);h=w/ratio;
            surface.HorizontalAlignment=HorizontalAlignment.Center;surface.VerticalAlignment=VerticalAlignment.Center;
            surface.Width=w;surface.Height=h;
        }
        previewHost.SizeChanged+=(_,_)=>FitReviewAspect();aspect.SelectionChanged+=(_,_)=>FitReviewAspect();
        var status=new TextBlock{Name="HudReadyControlsStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#EEC27B")};
        ReadyHudControlsCatalog.Plan? plan=null;
        var confirm=Button("HudReadyInsert",()=>{if(plan is {Overlap:false}&&ReferenceEquals(source,_draft))dialog.Close(plan);});
        confirm.Name="HudReadyControlsConfirm";
        var cancel=Button("Cancel",()=>dialog.Close(null));cancel.Name="HudReadyControlsCancel";cancel.IsCancel=true;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=6,Children={cancel,confirm}};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),Margin=new Thickness(14),RowSpacing=8};
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8};footer.Children.Add(status);Grid.SetColumn(aspect,1);footer.Children.Add(aspect);
        layout.Children.Add(header);Grid.SetRow(previewHost,1);layout.Children.Add(previewHost);Grid.SetRow(footer,2);layout.Children.Add(footer);Grid.SetRow(actions,3);layout.Children.Add(actions);
        dialog.Content=layout;
        void Update()
        {
            plan=null;confirm.IsEnabled=false;
            inset.IsEnabled=position.SelectedIndex!=(int)HudAnchor.Center;
            if(picker.SelectedIndex<0||colors.SelectedIndex<0||position.SelectedIndex<0||arrangement.SelectedIndex<0||!ReferenceEquals(source,_draft))return;
            if(width.Value is not decimal w||height.Value is not decimal h||gap.Value is not decimal g||inset.Value is not decimal d||font.Value is not decimal f)
            {preview.SetDocument(source);status.Text=T("HudReadyLayoutInvalid");return;}
            try
            {
                var geometry=new ReadyHudControlsCatalog.Layout(arrangements[arrangement.SelectedIndex],(double)w,(double)h,(double)g,(double)d,(double)f);
                plan=ReadyHudControlsCatalog.Create(source,templates[picker.SelectedIndex],themes[colors.SelectedIndex],(HudAnchor)position.SelectedIndex,geometry);
                preview.SetDocument(plan.Candidate);
                status.Text=plan.Overlap?T("HudReadyOverlap"):EditorLocalization.Format("HudReadyCount",plan.Added.Length,plan.Candidate.Buttons.Length,HudLayout.MaxButtons);
                confirm.IsEnabled=!plan.Overlap;
            }
            catch(InvalidDataException error){preview.SetDocument(source);status.Text=error.Message;}
        }
        picker.SelectionChanged+=(_,_)=>Update();colors.SelectionChanged+=(_,_)=>Update();position.SelectionChanged+=(_,_)=>Update();arrangement.SelectionChanged+=(_,_)=>Update();
        foreach(var metric in new[]{width,height,gap,inset,font})metric.ValueChanged+=(_,_)=>Update();
        Update();
        if(await dialog.ShowDialog<ReadyHudControlsCatalog.Plan?>(this) is not {Overlap:false} reviewed||!ReferenceEquals(source,_draft))return;
        int first=Items.Length;_draft=reviewed.Candidate;Refresh(first);_status.Text=T("HudReadyButtonNotWired");
    }
}
