using System.Globalization;
using Avalonia;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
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

    private ReadyHudControlFavorites? _readyControlFavorites;
    private sealed record ReadyHudRequest(string TemplateKey,string ThemeKey,HudAnchor Anchor,ReadyHudControlsCatalog.Layout Layout);

    /// <summary>Browse actual button composition, then apply exactly the reviewed candidate with fresh identities.</summary>
    private async Task AddReadyControlsAsync()
    {
        if(_draft.Buttons.Length>=HudLayout.MaxButtons){_status.Text=T("HudButtonLimit");return;}
        if(!Apply())return;
        var source=_draft;
        var templates=ReadyHudControlsCatalog.Templates();
        var themes=ReadyHudControlsCatalog.Themes();
        var favorites=_readyControlFavorites??=ReadyHudControlFavorites.LoadDefault();
        int remaining=HudLayout.MaxButtons-source.Buttons.Length;
        var dialog=new Window{Name="HudReadyControlsWindow",Title=T("HudReadyControls"),Width=1050,Height=690,
            MinWidth=680,MinHeight=520,WindowStartupLocation=WindowStartupLocation.CenterOwner};

        var search=new TextBox{Name="HudReadyControlsSearch",PlaceholderText=T("HudReadySearch"),MaxLength=128};
        var filters=Enum.GetValues<ReadyHudControlsCatalog.ShelfFilter>();
        var kind=new ComboBox{Name="HudReadyControlsKind",ItemsSource=filters.Select(ReadyHudControlsCatalog.FilterLabel).ToArray(),
            SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var favoritesOnly=new CheckBox{Name="HudReadyControlsFavoritesOnly",Content=T("DockFavorites")};
        var fitsOnly=new CheckBox{Name="HudReadyControlsFitsOnly",Content=T("HudReadyFitsOnly")};
        ToolTip.SetTip(fitsOnly,T("HudReadyFitsHelp"));
        var picker=new ComboBox{Name="HudReadyControlsTemplate",HorizontalAlignment=HorizontalAlignment.Stretch};
        var favorite=new Button{Name="HudReadyControlsFavorite",Content="☆",IsEnabled=false};
        var shelf=new ListBox{Name="HudReadyControlsShelf"};
        shelf.ItemTemplate=new FuncDataTemplate<ReadyHudControlsCatalog.TemplateRow>((row,_)=>row is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(3),Children={
                new TextBlock{Text=row.Caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("HudReadyShelfCount",row.Template.Buttons.Length)+" · "+
                    string.Join(" · ",row.Template.Buttons.Select(b=>T(b.LabelKey))),TextWrapping=TextWrapping.Wrap,FontSize=11},
                new TextBlock{Text=T(row.Fits?"HudReadyFitsCount":"HudReadyDoesNotFitCount"),FontSize=11,
                    Foreground=Brush.Parse(row.Fits?"#A4D7B3":"#FFA78F")}}});
        var shelfCount=new TextBlock{Name="HudReadyControlsShelfCount",TextWrapping=TextWrapping.Wrap,FontSize=11};
        var pickRow=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=5,Children={picker}};
        Grid.SetColumn(favorite,1);pickRow.Children.Add(favorite);
        var switches=new WrapPanel{Children={favoritesOnly,fitsOnly}};
        var shelfGrid=new Grid{RowDefinitions=new("Auto,Auto,Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(kind,1);shelfGrid.Children.Add(kind);Grid.SetRow(switches,2);shelfGrid.Children.Add(switches);
        Grid.SetRow(pickRow,3);shelfGrid.Children.Add(pickRow);Grid.SetRow(shelf,4);shelfGrid.Children.Add(shelf);
        Grid.SetRow(shelfCount,5);shelfGrid.Children.Add(shelfCount);

        var colors=new ComboBox{Name="HudReadyControlsTheme",ItemsSource=themes.Select(v=>T(v.NameKey)).ToArray(),HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=1};
        var position=new ComboBox{Name="HudReadyControlsAnchor",ItemsSource=new[]{"HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight","HudCenter"}.Select(T).ToArray(),
            HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=(int)HudAnchor.Center};
        var controls=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=8};
        var arrangements=Enum.GetValues<ReadyHudControlsCatalog.Arrangement>();
        var arrangement=new ComboBox{Name="HudReadyArrangement",ItemsSource=arrangements.Select(v=>T("HudReadyArrangement"+v)).ToArray(),
            HorizontalAlignment=HorizontalAlignment.Stretch,SelectedIndex=0};
        void Field(string title,Control input,int column)
        {
            var box=new StackPanel{Spacing=3,Children={new TextBlock{Text=T(title),FontSize=12},input}};
            Grid.SetColumn(box,column);controls.Children.Add(box);
        }
        Field("HudReadyTheme",colors,0);Field("HudAnchor",position,1);Field("HudReadyArrangement",arrangement,2);
        var metrics=new Grid{ColumnDefinitions=new("*,*,*,*,*"),ColumnSpacing=8};
        NumericUpDown Metric(string title,string name,int initial,int min,int max,int column)
        {
            // G preserves the actual decimal input instead of displaying a rounded integer for a fractional Value.
            var input=new NumericUpDown{Name=name,Minimum=min,Maximum=max,Value=initial,Increment=1,FormatString="G",
                ParsingNumberStyle=NumberStyles.Number,HorizontalAlignment=HorizontalAlignment.Stretch};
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
        var composition=new ListBox{Name="HudReadyControlsComposition",MaxHeight=126};
        composition.ItemTemplate=new FuncDataTemplate<ReadyHudControlsCatalog.CompositionRow>((row,_)=>{
            if(row is null)return null;
            var panel=new StackPanel{Spacing=2,Margin=new Thickness(3)};
            string role=ReadyHudControlsCatalog.RoleLabel(row.Role);
            var title=new TextBlock{Text=row.Caption+" · "+role,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
            if(row.Button is {} button)
            {
                title.Foreground=Brush.Parse(button.Color);
                panel.Children.Add(new Border{Background=Brush.Parse(button.Background),CornerRadius=new CornerRadius(4),
                    Padding=new Thickness(4),Child=title});
                panel.Children.Add(new TextBlock{Text=EditorLocalization.Format("HudReadyCompositionGeometry",T("Hud"+button.Anchor),
                    button.OffsetX,button.OffsetY,button.Width,button.Height,button.Id.ToString("D")),FontSize=11,TextWrapping=TextWrapping.Wrap});
            }
            else panel.Children.Add(title);
            return panel;
        });
        var previewColumn=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=6,Children={previewHost}};
        var compositionSection=StudioDialog.Section(T("HudReadyComposition"),composition);
        Grid.SetRow(compositionSection,1);previewColumn.Children.Add(compositionSection);
        var status=new TextBlock{Name="HudReadyControlsStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brush.Parse("#EEC27B")};
        ReadyHudControlsCatalog.Plan? plan=null;
        ReadyHudRequest? reviewed=null;
        bool syncing=false,filtering=false,saveFailed=false,updating=false;

        ReadyHudControlsCatalog.ShelfFilter CurrentFilter()=>filters[Math.Clamp(kind.SelectedIndex,0,filters.Length-1)];
        bool Matches(ReadyHudControlsCatalog.Template template)=>ReadyHudControlsCatalog.Matches(template,search.Text,CurrentFilter(),remaining,fitsOnly.IsChecked==true)&&
            (favoritesOnly.IsChecked!=true||favorites.Contains(template.NameKey));
        ReadyHudControlsCatalog.Template? SelectedTemplate()=>picker.SelectedItem is ReadyHudControlsCatalog.TemplateRow p&&
            shelf.SelectedItem is ReadyHudControlsCatalog.TemplateRow row&&p.Template.NameKey==row.Template.NameKey&&Matches(p.Template)?p.Template:null;

        bool MetricValue(NumericUpDown metric,out decimal result)
        {
            result=0;
            if(metric.Value is not decimal value)return false;
            // NumericUpDown keeps its last valid Value while the user is typing invalid text.
            // Compare the actual Text using the control's own number format and reject unresolved edits.
            if(string.IsNullOrWhiteSpace(metric.Text))
            {
                if(dialog.IsVisible)return false;
                result=value;
            }
            else if(!decimal.TryParse(metric.Text,metric.ParsingNumberStyle,metric.NumberFormat??CultureInfo.CurrentCulture.NumberFormat,out result)||result!=value)
                return false;
            return result>=metric.Minimum&&result<=metric.Maximum;
        }
        ReadyHudRequest? Request()
        {
            var template=SelectedTemplate();
            if(template is null||colors.SelectedIndex<0||colors.SelectedIndex>=themes.Length||
                position.SelectedIndex<0||position.SelectedIndex>=(int)HudAnchor.Center+1||arrangement.SelectedIndex<0||
                arrangement.SelectedIndex>=arrangements.Length||!ReferenceEquals(source,_draft))return null;
            var anchor=(HudAnchor)position.SelectedIndex;decimal d=0;
            if(!MetricValue(width,out var w)||!MetricValue(height,out var h)||!MetricValue(gap,out var g)||
                anchor!=HudAnchor.Center&&!MetricValue(inset,out d)||!MetricValue(font,out var f))return null;
            return new(template.NameKey,themes[colors.SelectedIndex].NameKey,anchor,
                new(arrangements[arrangement.SelectedIndex],(double)w,(double)h,(double)g,(double)d,(double)f));
        }

        // A delayed filter/metric notification cannot authorize the old plan. A changed input reopens the review instead.
        var confirm=new Button{Content=T("HudReadyInsert"),Margin=new Thickness(0,0,5,3),Name="HudReadyControlsConfirm"};
        confirm.Click+=(_,_)=>{if(plan is {Overlap:false}&&reviewed is not null&&Request()==reviewed)dialog.Close(plan);
            else {if(SelectedTemplate() is null)Filter();else Update();}};
        var cancel=Button("Cancel",()=>dialog.Close(null));cancel.Name="HudReadyControlsCancel";cancel.IsCancel=true;
        var actions=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=6,Children={cancel,confirm}};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto,Auto"),ColumnDefinitions=new("265,6,*"),Margin=new Thickness(14),RowSpacing=8,ColumnSpacing=5};
        layout.ColumnDefinitions[0].MinWidth=190;layout.ColumnDefinitions[2].MinWidth=280;
        Grid.SetColumnSpan(header,3);layout.Children.Add(header);
        var shelfSection=StudioDialog.Section(T("HudReadyShelfTitle"),shelfGrid);
        Grid.SetRow(shelfSection,1);layout.Children.Add(shelfSection);StudioDialog.Divider(layout,1,1,"HudReadyControlsDivider");
        Grid.SetRow(previewColumn,1);Grid.SetColumn(previewColumn,2);layout.Children.Add(previewColumn);
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=8};footer.Children.Add(status);Grid.SetColumn(aspect,1);footer.Children.Add(aspect);
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,3);layout.Children.Add(footer);
        Grid.SetRow(actions,3);Grid.SetColumnSpan(actions,3);layout.Children.Add(actions);dialog.Content=layout;

        // Composition mirrors exact added UUIDs when a plan exists; raw specifications carry no invented geometry.
        void ShowComposition(ReadyHudControlsCatalog.Template? template)
        {
            HudButton[] actual=plan is {} currentPlan?currentPlan.Candidate.Buttons.Where(b=>currentPlan.Added.Contains(b.Id)).ToArray():[];
            composition.ItemsSource=template?.Buttons.Select((spec,i)=>new ReadyHudControlsCatalog.CompositionRow(
                T(spec.LabelKey),spec.Kind,i<actual.Length?actual[i]:null)).ToArray()??[];
        }
        void Update()
        {
            if(updating||filtering||syncing)return;
            updating=true;
            try
            {
                inset.IsEnabled=position.SelectedIndex!=(int)HudAnchor.Center;
                var request=Request();
                if(request is not null&&request==reviewed&&plan is not null)
                {confirm.IsEnabled=!plan.Overlap;return;}
                plan=null;reviewed=null;confirm.IsEnabled=false;
                var template=SelectedTemplate();
                if(template is null||request is null)
                {
                    preview.SetDocument(source);ShowComposition(template);
                    status.Text=T(template is null?"HudReadyShelfNoMatch":"HudReadyLayoutInvalid");return;
                }
                try
                {
                    plan=ReadyHudControlsCatalog.Create(source,template,themes.Single(theme=>theme.NameKey==request.ThemeKey),
                        request.Anchor,request.Layout);
                    reviewed=request;preview.SetDocument(plan.Candidate);ShowComposition(template);
                    status.Text=plan.Overlap?T("HudReadyOverlap"):EditorLocalization.Format("HudReadyCount",plan.Added.Length,plan.Candidate.Buttons.Length,HudLayout.MaxButtons);
                    confirm.IsEnabled=!plan.Overlap;
                }
                catch(InvalidDataException error){preview.SetDocument(source);ShowComposition(template);status.Text=error.Message;}
            }
            finally{updating=false;}
        }
        void RefreshFavorite()
        {
            var template=SelectedTemplate();bool starred=template is not null&&favorites.Contains(template.NameKey);
            favorite.IsEnabled=template is not null;favorite.Content=starred?"★":"☆";
            var help=T(starred?"DockUnstar":"DockStar");ToolTip.SetTip(favorite,help);
            Avalonia.Automation.AutomationProperties.SetName(favorite,help);
        }
        void Filter()
        {
            if(filtering)return;
            filtering=true;
            try
            {
                string? previous=(picker.SelectedItem as ReadyHudControlsCatalog.TemplateRow)?.Template.NameKey??
                    (shelf.SelectedItem as ReadyHudControlsCatalog.TemplateRow)?.Template.NameKey;
                var rows=templates.Where(Matches).Select(template=>new ReadyHudControlsCatalog.TemplateRow(template,
                    (favorites.Contains(template.NameKey)?"★ ":"")+T(template.NameKey),favorites.Contains(template.NameKey),template.Buttons.Length<=remaining)).ToArray();
                var current=rows.FirstOrDefault(row=>row.Template.NameKey==previous)??rows.FirstOrDefault();
                picker.ItemsSource=rows;shelf.ItemsSource=rows;
                picker.SelectedItem=shelf.SelectedItem=current;
                if(current is not null&&dialog.IsVisible)shelf.ScrollIntoView(current);
                shelfCount.Text=EditorLocalization.Format("HudReadyShelfShown",rows.Length,templates.Length,remaining)+
                    (saveFailed?"\n"+T("DockFavoriteSession"):"");
            }
            finally{filtering=false;}
            RefreshFavorite();Update();
        }
        void Sync(SelectingItemsControl origin,SelectingItemsControl destination)
        {
            if(filtering||syncing)return;
            syncing=true;
            try
            {
                destination.SelectedItem=origin.SelectedItem;
                if(shelf.SelectedItem is {} item)shelf.ScrollIntoView(item);
            }
            finally{syncing=false;}
            RefreshFavorite();Update();
        }

        search.TextChanged+=(_,_)=>Filter();kind.SelectionChanged+=(_,_)=>Filter();
        favoritesOnly.IsCheckedChanged+=(_,_)=>Filter();fitsOnly.IsCheckedChanged+=(_,_)=>Filter();
        favorite.Click+=(_,_)=>{
            if(SelectedTemplate() is not {} template){Filter();return;}
            if(favorites.Toggle(template.NameKey)){saveFailed=!favorites.TrySave();Filter();}
        };
        picker.SelectionChanged+=(_,_)=>Sync(picker,shelf);shelf.SelectionChanged+=(_,_)=>Sync(shelf,picker);
        colors.SelectionChanged+=(_,_)=>Update();position.SelectionChanged+=(_,_)=>Update();arrangement.SelectionChanged+=(_,_)=>Update();
        foreach(var metric in new[]{width,height,gap,inset,font})
        {
            metric.ValueChanged+=(_,_)=>Update();
            metric.PropertyChanged+=(_,args)=>{if(args.Property==NumericUpDown.TextProperty)Update();};
        }
        dialog.Opened+=(_,_)=>{if(shelf.SelectedItem is {} item)shelf.ScrollIntoView(item);Update();};
        Filter();
        if(await dialog.ShowDialog<ReadyHudControlsCatalog.Plan?>(this) is not {Overlap:false} result||!ReferenceEquals(source,_draft))return;
        int first=Items.Length;_draft=result.Candidate;Refresh(first);_status.Text=T("HudReadyButtonNotWired");
    }
}
