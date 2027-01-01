using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Studio resource basket with exact ordered placement, static collider option and bounded real-image review.</summary>
internal sealed class SpriteBatchLayoutWindow:Window
{
    private readonly ProjectResourceEntry[] _all;
    private readonly List<ProjectResourceEntry> _chosen=[];
    private readonly Func<SpriteBatchRequest,CancellationToken,Task<SpriteBatchVisualReview>> _inspect;
    private readonly CancellationTokenSource _stop=new();
    private readonly SpriteBatchSelectionPreview _selectionPreview;
    private readonly SpriteBatchTemplateStore? _templates;
    private readonly Button _mySets=new(){Name="BatchSpriteMySets"};
    private readonly ListBox _available=new(){Name="BatchSpriteAvailable",SelectionMode=SelectionMode.Multiple};
    private readonly ListBox _basket=new(){Name="BatchSpriteBasket",SelectionMode=SelectionMode.Multiple};
    private readonly ListBox _rows=new(){Name="BatchSpriteRows"};
    private readonly TextBox _search=new(){Name="BatchSpriteSearch",MaxLength=200};
    private readonly ComboBox _mode=new(){Name="BatchSpriteMode",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBox _columns=new(){Name="BatchSpriteColumns",Text="4",MaxLength=2};
    private readonly TextBox _radius=new(){Name="BatchSpriteRadius",Text="0",MaxLength=16};
    private readonly TextBox _start=new(){Name="BatchSpriteStartDegrees",Text="-90",MaxLength=9};
    private readonly TextBox _span=new(){Name="BatchSpriteArcDegrees",Text="180",MaxLength=9};
    private readonly TextBox _repeat=new(){Name="BatchSpriteRepeat",Text="1",MaxLength=2};
    private readonly TextBox _gap=new(){Name="BatchSpriteGap",Text="16",MaxLength=3};
    private readonly TextBox _x=new(){Name="BatchSpriteX",MaxLength=24},_y=new(){Name="BatchSpriteY",MaxLength=24};
    private readonly CheckBox _collider=new(){Name="BatchSpriteCollider"};
    private readonly Button _add=new(){Name="BatchSpriteAdd"},_addAll=new(){Name="BatchSpriteAddAll"},_remove=new(){Name="BatchSpriteRemove"},
        _clear=new(){Name="BatchSpriteClear"},_up=new(){Name="BatchSpriteUp"},_down=new(){Name="BatchSpriteDown"};
    private readonly Button _reviewButton=new(){Name="BatchSpriteReview"},_apply=new(){Name="BatchSpriteApply",IsEnabled=false};
    private readonly SelectableTextBlock _report=new(){Name="BatchSpriteReport",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _count=new(){Name="BatchSpriteCount",TextWrapping=TextWrapping.Wrap},_found=new(){Name="BatchSpriteFound",FontSize=11};
    private readonly Canvas _scheme=new(){Name="BatchSpriteScheme",Width=540,Height=245,Background=Brush.Parse("#171C25"),IsVisible=false};
    private readonly TextBlock _placeholder=new(){TextWrapping=TextWrapping.Wrap,HorizontalAlignment=HorizontalAlignment.Center,
        VerticalAlignment=VerticalAlignment.Center,TextAlignment=TextAlignment.Center,MaxWidth=280,Opacity=.8};
    private readonly List<Border> _markers=[];
    private SpriteBatchVisualReview? _visual;
    private SpriteBatchReview? _review;
    private bool _busy,_closed,_refreshing,_choosingTemplates;
    private static string T(string key)=>EditorLocalization.Get(key);

    internal SpriteBatchLayoutWindow(ProjectResourceEntry? source,ProjectResourceEntry[] entries,double x,double y,
        Func<SpriteBatchRequest,CancellationToken,Task<SpriteBatchVisualReview>> inspect,
        Func<ProjectResourceEntry,CancellationToken,Task<SpriteBatchSelectionCard>> inspectSelected,SpriteBatchTemplateStore? templates=null)
    {
        _all=entries;_inspect=inspect;_selectionPreview=new(inspectSelected);_templates=templates;
        if(source is {} selected&&entries.FirstOrDefault(e=>e.RelativePath==selected.RelativePath) is {} initial)_chosen.Add(initial);
        _x.Text=x.ToString("0.########",CultureInfo.InvariantCulture);_y.Text=y.ToString("0.########",CultureInfo.InvariantCulture);
        Title=T("BatchSpriteTitle");Width=1100;Height=740;MinWidth=760;MinHeight=530;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("342,6,*"),RowSpacing=8,ColumnSpacing=6};
        root.ColumnDefinitions[0].MinWidth=240;root.ColumnDefinitions[2].MinWidth=330;
        var header=StudioAssetCatalog.Surface(new TextBlock{Text=T("BatchSpriteStudioHelp"),TextWrapping=TextWrapping.Wrap});
        Grid.SetColumnSpan(header,3);root.Children.Add(header);
        _search.PlaceholderText=T("ResourceSearch");
        foreach(var list in new[]{_available,_basket})
            list.ItemTemplate=new FuncDataTemplate<ProjectResourceEntry>((entry,_)=>
            {
                if(entry is null)return null;
                string prefix=ReferenceEquals(list,_basket)?(_chosen.FindIndex(e=>e.RelativePath==entry.RelativePath)+1)+". ":"";
                return new StackPanel{Spacing=2,Margin=new Thickness(3),Children={
                    new TextBlock{Text=prefix+Path.GetFileName(entry.RelativePath),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                    new TextBlock{Text=entry.RelativePath,FontSize=11,TextWrapping=TextWrapping.Wrap,Opacity=.8}}};
            });
        _add.Content=T("BatchSpriteAdd");_addAll.Content=T("BatchSpriteAddAll");_remove.Content=T("BatchSpriteRemove");
        _clear.Content=T("BatchSpriteClear");_up.Content=T("BatchSpriteUp");_down.Content=T("BatchSpriteDown");
        Grid Buttons(params Button[] buttons)
        {
            var grid=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=5,RowSpacing=4};
            for(int i=0;i<buttons.Length;i++)
            {buttons[i].HorizontalAlignment=HorizontalAlignment.Stretch;Grid.SetRow(buttons[i],i/2);Grid.SetColumn(buttons[i],i%2);grid.Children.Add(buttons[i]);}
            return grid;
        }
        var left=new Grid{RowDefinitions=new("Auto,*,Auto,Auto,Auto,*,Auto,Auto"),RowSpacing=5,Children={_search}};
        void Left(Control control,int row){Grid.SetRow(control,row);left.Children.Add(control);}
        Left(_available,1);Left(_found,2);Left(Buttons(_add,_addAll),3);Left(_count,4);Left(_basket,5);Left(Buttons(_up,_down,_remove,_clear),6);Left(_selectionPreview,7);
        var leftSection=StudioDialog.Section(T("BatchSpriteStudioCatalog"),left);Grid.SetRow(leftSection,1);root.Children.Add(leftSection);
        StudioDialog.Divider(root,1,1,"BatchSpriteDivider");
        _mode.ItemsSource=Enum.GetValues<SpriteBatchMode>().Select(mode=>T("BatchSpriteMode"+mode)).ToArray();_mode.SelectedIndex=0;
        var fields=new Grid{ColumnDefinitions=new("1.35*,Auto,*,*,*"),ColumnSpacing=6};
        StackPanel Field(string key,Control input)
        {
            Avalonia.Automation.AutomationProperties.SetName(input,T(key));
            return new StackPanel{Spacing=3,Children={new TextBlock{Text=T(key),TextWrapping=TextWrapping.Wrap,FontSize=12},input}};
        }
        var modeField=Field("BatchSpriteModeLabel",_mode);fields.Children.Add(modeField);
        var columnsField=Field("BatchSpriteColumns",_columns);columnsField.Width=94;Grid.SetColumn(columnsField,1);fields.Children.Add(columnsField);
        var boxes=new[]{_gap,_x,_y};string[] labels=["BatchSpriteGap","BatchSpriteX","BatchSpriteY"];
        for(int i=0;i<boxes.Length;i++)
        {
            var field=Field(labels[i],boxes[i]);Grid.SetColumn(field,i+2);fields.Children.Add(field);
        }
        var radial=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=6,IsVisible=false};
        radial.Children.Add(Field("BatchSpriteRadius",_radius));
        var startField=Field("BatchSpriteStartDegrees",_start);Grid.SetColumn(startField,1);radial.Children.Add(startField);
        var spanField=Field("BatchSpriteArcDegrees",_span);Grid.SetColumn(spanField,2);radial.Children.Add(spanField);
        var repeatField=Field("BatchSpriteRepeat",_repeat);
        repeatField.Width=136;
        var repeatRow=new Grid{ColumnDefinitions=new("Auto,*"),ColumnSpacing=8,Children={repeatField}};
        var repeatHelp=new TextBlock{Text=T("BatchSpriteRepeatHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11,VerticalAlignment=VerticalAlignment.Center};
        Grid.SetColumn(repeatHelp,1);repeatRow.Children.Add(repeatHelp);
        var settings=new StackPanel{Spacing=5,Children={fields,radial,repeatRow}};
        void FormationChanged()
        {
            var mode=(SpriteBatchMode)_mode.SelectedIndex;
            columnsField.IsVisible=mode==SpriteBatchMode.Grid;
            radial.IsVisible=mode is SpriteBatchMode.Ring or SpriteBatchMode.Arc;
            spanField.IsVisible=mode==SpriteBatchMode.Arc;
            Invalidate();
        }
        _mode.PropertyChanged+=(_,change)=>{if(change.Property==ComboBox.SelectedIndexProperty)FormationChanged();};
        foreach(var box in new[]{_columns,_gap,_x,_y,_radius,_start,_span})box.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Invalidate();};
        _repeat.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty){UpdateCount();Invalidate();}};
        _collider.Content=T("BatchSpriteCollider");ToolTip.SetTip(_collider,T("BatchSpriteColliderHelp"));_collider.PropertyChanged+=(_,change)=>{if(change.Property==CheckBox.IsCheckedProperty)Invalidate();};
        _placeholder.Text=T("BatchSpritePreviewFirst");
        var planPanel=new Grid{Children={new Viewbox{Stretch=Stretch.Uniform,Child=_scheme},_placeholder}};
        _rows.ItemTemplate=new FuncDataTemplate<SpriteBatchRow>((row,_)=>
        {
            if(row is null)return null;
            int index=Array.IndexOf(_review?.Rows??[],row);
            var image=new Image{Width=42,Height=42,Stretch=Stretch.Uniform,
                Source=_visual?.ThumbnailFor(row)};
            var text=new StackPanel{Spacing=2,Children={
                new TextBlock{Text=(index+1)+". "+row.Name+" · "+row.Asset.Entry.RelativePath,TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold},
                new TextBlock{Text=EditorLocalization.Format("BatchSpriteRowDetails",row.Asset.Size.Width,row.Asset.Size.Height,row.Transform.PositionX,row.Transform.PositionY),FontSize=11,TextWrapping=TextWrapping.Wrap}}};
            var grid=new Grid{Margin=new Thickness(3),ColumnDefinitions=new("46,*"),ColumnSpacing=6,Children={image}};
            Grid.SetColumn(text,1);grid.Children.Add(text);return grid;
        });
        var right=new Grid{RowDefinitions=new("Auto,Auto,1.1*,*,Auto"),RowSpacing=6,Children={settings}};
        Grid.SetRow(_collider,1);right.Children.Add(_collider);Grid.SetRow(planPanel,2);right.Children.Add(planPanel);
        Grid.SetRow(_rows,3);right.Children.Add(_rows);Grid.SetRow(_report,4);right.Children.Add(_report);
        var rightSection=StudioDialog.Section(T("BatchSpriteStudioPlan"),right);Grid.SetColumn(rightSection,2);Grid.SetRow(rightSection,1);root.Children.Add(rightSection);
        _reviewButton.Content=T("BatchSpriteReview");_apply.Content=T("BatchSpriteCreate");_apply.Classes.Add("primary");
        var cancel=new Button{Name="BatchSpriteCancel",Content=T("Cancel"),IsCancel=true};
        _mySets.Content=T("SpriteBatchTemplateTitle");ToolTip.SetTip(_mySets,T("SpriteBatchTemplateHelp"));
        _mySets.IsEnabled=_templates is not null;
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_mySets,cancel,_reviewButton,_apply}};
        Grid.SetColumnSpan(footer,3);Grid.SetRow(footer,2);root.Children.Add(footer);Content=root;
        _search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Filter();};_available.SelectionChanged+=(_,change)=>SelectionChanged(_available,change);
        _basket.SelectionChanged+=(_,change)=>SelectionChanged(_basket,change);_rows.SelectionChanged+=(_,_)=>Highlight();
        _add.Click+=(_,_)=>Add(false);_addAll.Click+=(_,_)=>Add(true);
        _remove.Click+=(_,_)=>{var selected=SelectedBasket();_chosen.RemoveAll(e=>selected.Contains(e.RelativePath));RefreshBasket();};
        _clear.Click+=(_,_)=>{_chosen.Clear();RefreshBasket();};
        _up.Click+=(_,_)=>Move(true);_down.Click+=(_,_)=>Move(false);
        _reviewButton.Click+=async(_,_)=>await ReviewAsync();
        _mySets.Click+=async(_,_)=>await OpenTemplatesAsync();
        _apply.Click+=(_,_)=>{if(!_busy&&_review is {} reviewed&&Request() is {} current&&reviewed.Request.Same(current))Close(reviewed);};
        cancel.Click+=(_,_)=>Close(null);
        Closed+=(_,_)=>{_closed=true;_stop.Cancel();_selectionPreview.Dispose();ClearVisual();};
        RefreshBasket();
        if(_chosen.FirstOrDefault() is { } initialSource)_selectionPreview.Select(initialSource);
    }

    /// <summary>Filtering never alters the chosen ordered paths or a valid reviewed placement.</summary>
    private void Filter()
    {
        var chosen=_chosen.Select(e=>e.RelativePath).ToHashSet(StringComparer.Ordinal);
        var available=ProjectResourceCatalog.Filter(_all,ProjectResourceKind.Sprite,_search.Text).Where(e=>!chosen.Contains(e.RelativePath)).ToArray();
        _available.ItemsSource=available;_found.Text=EditorLocalization.Format("BatchSpriteFound",available.Length);UpdateActions();
    }
    /// <summary>The most recently used list supplies the read-only preview; never change its actual multi-selection.</summary>
    private void SelectionChanged(ListBox list,SelectionChangedEventArgs change)
    {
        if(_refreshing)return;
        UpdateActions();
        var other=ReferenceEquals(list,_basket)?_available:_basket;
        _selectionPreview.Select(change.AddedItems.OfType<ProjectResourceEntry>().LastOrDefault()??list.SelectedItem as ProjectResourceEntry??other.SelectedItem as ProjectResourceEntry);
    }
    private HashSet<string> SelectedBasket()=>_basket.SelectedItems!.OfType<ProjectResourceEntry>().Select(e=>e.RelativePath).ToHashSet(StringComparer.Ordinal);
    private void UpdateActions()
    {
        if(_refreshing)return;
        var selected=SelectedBasket();
        _mySets.IsEnabled=!_busy&&!_choosingTemplates&&_templates is not null;
        _add.IsEnabled=!_busy&&_available.SelectedItems!.Count>0;
        _addAll.IsEnabled=!_busy&&_available.Items.Count>0;
        _remove.IsEnabled=!_busy&&selected.Count>0;_clear.IsEnabled=!_busy&&_chosen.Count>0;
        _up.IsEnabled=!_busy&&Enumerable.Range(1,Math.Max(0,_chosen.Count-1)).Any(i=>selected.Contains(_chosen[i].RelativePath)&&!selected.Contains(_chosen[i-1].RelativePath));
        _down.IsEnabled=!_busy&&Enumerable.Range(0,Math.Max(0,_chosen.Count-1)).Any(i=>selected.Contains(_chosen[i].RelativePath)&&!selected.Contains(_chosen[i+1].RelativePath));
    }
    private void RefreshBasket(IReadOnlySet<string>? retain=null)
    {
        _refreshing=true;
        try
        {
            _basket.ItemsSource=_chosen.ToArray();
            _basket.SelectedItems!.Clear();
            if(retain is not null)
                foreach(var entry in _chosen.Where(e=>retain.Contains(e.RelativePath)))_basket.SelectedItems!.Add(entry);
            UpdateCount();
            Filter();
        }
        finally{_refreshing=false;}
        UpdateActions();Invalidate();
        _selectionPreview.Select(_basket.SelectedItem as ProjectResourceEntry??_available.SelectedItem as ProjectResourceEntry);
    }
    /// <summary>Show the resulting object count separately from the unique resource basket.</summary>
    private void UpdateCount()
    {
        _count.Text=int.TryParse(_repeat.Text,out int repeat)&&repeat is >=1 and <=SpriteBatchLayout.Limit
            ?EditorLocalization.Format("BatchSpriteCountRepeated",_chosen.Count,_chosen.Count*repeat,SpriteBatchLayout.Limit)
            :EditorLocalization.Format("BatchSpriteCount",_chosen.Count,SpriteBatchLayout.Limit);
    }
    private void Add(bool all)
    {
        if(_busy)return;
        var requested=_available.SelectedItems!.OfType<ProjectResourceEntry>().Select(e=>e.RelativePath).ToHashSet(StringComparer.Ordinal);
        var adding=_available.Items.OfType<ProjectResourceEntry>().Where(e=>all||requested.Contains(e.RelativePath)).ToArray();
        if(_chosen.Count+adding.Length>SpriteBatchLayout.Limit)
        {_report.Text=EditorLocalization.Format("BatchSpriteLimit",SpriteBatchLayout.Limit);return;}
        if(adding.Length==0)return;
        _chosen.AddRange(adding);RefreshBasket(adding.Select(e=>e.RelativePath).ToHashSet(StringComparer.Ordinal));
    }
    private void Move(bool up)
    {
        if(_busy)return;
        var selected=SelectedBasket();bool changed=false;
        for(int i=up?1:_chosen.Count-2;up?i<_chosen.Count:i>=0;i+=up?1:-1)
        {
            int neighbor=up?i-1:i+1;
            if(selected.Contains(_chosen[i].RelativePath)&&!selected.Contains(_chosen[neighbor].RelativePath))
            {(_chosen[i],_chosen[neighbor])=(_chosen[neighbor],_chosen[i]);changed=true;}
        }
        if(changed)RefreshBasket(selected);
    }
    /// <summary>Load only the saved basket and formation at the current centre; a new exact review is mandatory.</summary>
    private async Task OpenTemplatesAsync()
    {
        if(_busy||_closed||_choosingTemplates||_templates is null)return;
        _choosingTemplates=true;UpdateActions();
        try
        {
            var current=Request();
            var reviewed=_review is {} plan&&current is not null&&plan.Request.Same(current)?plan.Request:null;
            var template=await new SpriteBatchTemplatesWindow(_templates,_all,reviewed).ShowDialog<SpriteBatchTemplate?>(this);
            if(_closed||_busy||template is null||template.Resolve(_all) is not {} entries)return;
            _chosen.Clear();_chosen.AddRange(entries);
            _mode.SelectedIndex=(int)template.Mode;
            _columns.Text=template.Columns.ToString(CultureInfo.InvariantCulture);
            _gap.Text=template.Gap.ToString(CultureInfo.InvariantCulture);
            _radius.Text=template.Radius.ToString("R",CultureInfo.InvariantCulture);
            _start.Text=template.StartDegrees.ToString("R",CultureInfo.InvariantCulture);
            _span.Text=template.ArcDegrees.ToString("R",CultureInfo.InvariantCulture);
            _repeat.Text=template.Repeat.ToString(CultureInfo.InvariantCulture);
            _collider.IsChecked=template.Collider;
            RefreshBasket();_report.Text=T("SpriteBatchTemplateLoaded");
        }
        catch(Exception error){if(!_closed)_report.Text=error.Message;}
        finally{_choosingTemplates=false;if(!_closed)UpdateActions();}
    }
    private SpriteBatchRequest? Request()
    {
        static bool Number(string? text,out double value)=>double.TryParse(text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value);
        var mode=(SpriteBatchMode)_mode.SelectedIndex;
        int columns=1;double radius=0,start=-90,span=180;
        if(!Enum.IsDefined(mode)||mode==SpriteBatchMode.Grid&&!int.TryParse(_columns.Text,out columns)||
            !int.TryParse(_repeat.Text,out int repeat)||!int.TryParse(_gap.Text,out int gap)||!Number(_x.Text,out double x)||!Number(_y.Text,out double y))return null;
        if(mode is SpriteBatchMode.Ring or SpriteBatchMode.Arc)
        {
            if(!Number(_radius.Text,out radius)||!Number(_start.Text,out start)||mode==SpriteBatchMode.Arc&&!Number(_span.Text,out span))return null;
        }
        var request=new SpriteBatchRequest(_chosen.ToArray(),columns,gap,x,y,_collider.IsChecked==true,mode,radius,start,span,repeat);
        return SpriteBatchLayout.Valid(request)?request:null;
    }
    private void ClearVisual()
    {
        _review=null;_rows.ItemsSource=Array.Empty<SpriteBatchRow>();_scheme.Children.Clear();_markers.Clear();
        _scheme.IsVisible=false;_placeholder.IsVisible=true;_visual?.Dispose();_visual=null;
    }
    private void Invalidate()
    {
        ClearVisual();_apply.IsEnabled=false;
        _reviewButton.IsEnabled=!_busy&&Request() is not null;
        _report.Text=int.TryParse(_repeat.Text,out int repeat)&&repeat is >=1 and <=SpriteBatchLayout.Limit&&
            _chosen.Count*repeat>SpriteBatchLayout.Limit?T("BatchSpriteRepeatLimit"):
            Request() is null?T("BatchSpriteInvalid"):T("BatchSpriteReviewFirst");
    }
    private void Highlight()
    {
        int selected=_rows.SelectedIndex;
        for(int i=0;i<_markers.Count;i++)
        {
            _markers[i].BorderBrush=i==selected?Brush.Parse("#FFC879"):_review?.Request.Collider==true?Brush.Parse("#D2A35D"):Brush.Parse("#66798C");
            _markers[i].BorderThickness=new Thickness(i==selected?2:1);
        }
    }
    /// <summary>Place thumbnails at their exact reviewed world bounds; selected list row lights up the corresponding rectangle.</summary>
    private void BuildPreview(SpriteBatchVisualReview visual)
    {
        var review=visual.Plan;
        if(review.Request.Entries.Length!=visual.Thumbnails.Length||review.Rows.Any(row=>visual.ThumbnailFor(row) is null))throw new InvalidDataException(T("BatchSpritePreviewInvalid"));
        double left=review.Rows.Min(r=>r.Transform.PositionX-r.Marker.Width/2),top=review.Rows.Min(r=>r.Transform.PositionY-r.Marker.Height/2);
        double width=review.Rows.Max(r=>r.Transform.PositionX+r.Marker.Width/2)-left,height=review.Rows.Max(r=>r.Transform.PositionY+r.Marker.Height/2)-top;
        double scale=Math.Min((_scheme.Width-24)/width,(_scheme.Height-24)/height);
        double ox=(_scheme.Width-width*scale)/2,oy=(_scheme.Height-height*scale)/2;
        for(int i=0;i<review.Rows.Length;i++)
        {
            var row=review.Rows[i];var image=new Image{Source=visual.ThumbnailFor(row),Stretch=Stretch.Fill};
            var number=new Border{Background=Brush.Parse("#D0171C25"),Padding=new Thickness(2),HorizontalAlignment=HorizontalAlignment.Left,
                VerticalAlignment=VerticalAlignment.Top,Child=new TextBlock{Text=(i+1).ToString(),FontSize=10,Foreground=Brushes.White}};
            var marker=new Border{Width=Math.Max(2,row.Marker.Width*scale),Height=Math.Max(2,row.Marker.Height*scale),
                Background=Brush.Parse("#27313F"),Child=new Grid{Children={image,number}}};
            Canvas.SetLeft(marker,ox+(row.Transform.PositionX-row.Marker.Width/2-left)*scale);
            Canvas.SetTop(marker,oy+(row.Transform.PositionY-row.Marker.Height/2-top)*scale);
            _scheme.Children.Add(marker);_markers.Add(marker);
        }
        _scheme.IsVisible=true;_placeholder.IsVisible=false;_rows.ItemsSource=review.Rows;_rows.SelectedIndex=0;Highlight();
    }
    private async Task ReviewAsync()
    {
        if(_busy||Request() is not {} request)return;
        _busy=true;Invalidate();UpdateActions();
        _search.IsEnabled=_available.IsEnabled=_basket.IsEnabled=_mode.IsEnabled=_columns.IsEnabled=_gap.IsEnabled=_x.IsEnabled=_y.IsEnabled=_radius.IsEnabled=_start.IsEnabled=_span.IsEnabled=_repeat.IsEnabled=_collider.IsEnabled=false;
        _report.Text=T("ResourceLoading");
        SpriteBatchVisualReview? pending=null;
        try
        {
            pending=await _inspect(request,_stop.Token);
            if(_closed||Request() is not {} current||!pending.Plan.Request.Same(current))return;
            _visual=pending;pending=null;_review=_visual.Plan;BuildPreview(_visual);
            _report.Text=EditorLocalization.Format(_review.Request.Collider?"BatchSpriteReviewedCollider":"BatchSpriteReviewed",_review.Rows.Length);
            if(_review.EffectiveRadius is {} radius)_report.Text+=" · "+EditorLocalization.Format("BatchSpriteEffectiveRadius",radius);
        }
        catch(Exception error){if(!_closed){ClearVisual();_report.Text=error.Message;}}
        finally
        {
            pending?.Dispose();_busy=false;
            if(!_closed)
            {
                _search.IsEnabled=_available.IsEnabled=_basket.IsEnabled=_mode.IsEnabled=_columns.IsEnabled=_gap.IsEnabled=_x.IsEnabled=_y.IsEnabled=_radius.IsEnabled=_start.IsEnabled=_span.IsEnabled=_repeat.IsEnabled=_collider.IsEnabled=true;
                UpdateActions();_reviewButton.IsEnabled=Request() is not null;_apply.IsEnabled=_review is not null;
            }
        }
    }
}
