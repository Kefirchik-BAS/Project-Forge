using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    /// <summary>Review reusable group geometry without changing the HUD draft until explicit confirmation.</summary>
    private async Task ApplyGroupPresetAsync()
    {
        if(_manipulation.GestureActive)return;
        var ids=_manipulation.LayoutSelection().ToHashSet();
        if(ids.Count<2)return;
        int index=_list.SelectedIndex;
        var original=_draft;
        var source=original;
        if(index>=0)
        {
            if(!TryReadSelection(index,out var candidate,out var elements))return;
            if(!Items.SequenceEqual(elements))source=candidate;
        }
        var dialog=new Window{Name="HudArrangeWindow",Title=T("HudArrangeTitle"),Width=850,Height=610,MinWidth=550,MinHeight=420,
            WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var selected=new ListBox{Name="HudArrangeList"};
        var search=new TextBox{Name="HudArrangeSearch",MaxLength=128,PlaceholderText=T("HudArrangeSearch")};
        var gap=new TextBox{Name="HudArrangeGap",Text="12",MaxLength=8};
        var inset=new TextBox{Name="HudArrangeInset",Text="24",MaxLength=8};
        var aspect=new ComboBox{Name="HudArrangeAspect",ItemsSource=new[]{"16:9","4:3","9:16","21:9"},SelectedIndex=0};
        var list=HudGroupLayoutPresets.Presets();
        selected.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<HudGroupLayoutPresets.Preset>((p,_)=>p is null?null:
            new TextBlock{Text=T(p.Key),Tag=p.Key,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        var preview=new HudPreviewCanvas{Name="HudArrangePreview",ReadImage=_preview.ReadImage,ReadValue=_preview.ReadValue,Width=480,Height=270};
        // Keep authored controls and selection outlines separate; never modify the actual HUD preview.
        var outline=new Canvas{Name="HudArrangeSelectedOutline",IsHitTestVisible=false,ClipToBounds=true};
        var stage=new Grid{Width=480,Height=270,Background=Brush.Parse("#151C26"),Children={preview,outline}};
        var viewport=new Viewbox{Stretch=Stretch.Uniform,Child=stage};
        var note=new TextBlock{TextWrapping=TextWrapping.Wrap,Text=T("HudArrangeHelp")};
        var status=new TextBlock{Name="HudArrangeStatus",TextWrapping=TextWrapping.Wrap};
        var accept=new Button{Name="HudArrangeConfirm",Content=T("GraphApply"),IsDefault=true,IsEnabled=false};accept.Classes.Add("primary");
        var cancel=new Button{Name="HudArrangeCancel",Content=T("Cancel"),IsCancel=true};
        var layout=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("240,*"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=10,RowSpacing=8};
        Grid.SetColumnSpan(note,2);layout.Children.Add(note);
        var left=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={search}};
        Grid.SetRow(selected,1);left.Children.Add(selected);var leftSection=StudioDialog.Section(T("HudArrangeTitle"),left);
        Grid.SetRow(leftSection,1);layout.Children.Add(leftSection);
        var controls=new StackPanel{Spacing=5,Children={new TextBlock{Text=T("HudArrangeGap")},gap,
            new TextBlock{Text=T("HudArrangeInset")},inset,aspect,status}};
        var detail=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=6};
        detail.Children.Add(new Border{Child=viewport,ClipToBounds=true,Padding=new Thickness(8)});
        Grid.SetRow(controls,1);detail.Children.Add(controls);Grid.SetRow(detail,1);Grid.SetColumn(detail,1);layout.Children.Add(detail);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,accept}};
        Grid.SetRow(footer,2);Grid.SetColumnSpan(footer,2);layout.Children.Add(footer);dialog.Content=layout;
        (HudGroupLayoutPresets.Preset Preset,double Gap,double Inset)? reviewed=null;
        HudDocument? proposed=null;
        HudDocument shown=source;
        void DrawSelection()
        {
            outline.Children.Clear();
            foreach(var placed in HudLayout.Arrange(shown,stage.Width,stage.Height).Where(p=>ids.Contains(p.Element.Id)))
            {
                var mark=new Border{Tag=placed.Element.Id,Width=placed.Width,Height=placed.Height,
                    BorderBrush=Brush.Parse("#FFBC6C"),BorderThickness=new Thickness(1.5),IsHitTestVisible=false,
                    RenderTransformOrigin=new RelativePoint(.5,.5,RelativeUnit.Relative)};
                if(placed.Element.Rotation!=0)mark.RenderTransform=new RotateTransform(placed.Element.Rotation);
                Canvas.SetLeft(mark,placed.X);Canvas.SetTop(mark,placed.Y);outline.Children.Add(mark);
            }
        }
        void Show(HudDocument document){shown=document;preview.SetDocument(document);DrawSelection();}
        bool Number(TextBox field,out double value)=>(double.TryParse(field.Text,NumberStyles.Float,CultureInfo.InvariantCulture,out value)||
            double.TryParse(field.Text,NumberStyles.Float,CultureInfo.CurrentCulture,out value))&&double.IsFinite(value)&&value is >=0 and <=128;
        (HudGroupLayoutPresets.Preset Preset,double Gap,double Inset)? Read()
        {
            if(selected.SelectedItem is not HudGroupLayoutPresets.Preset preset||!HudGroupLayoutPresets.Matches(preset,search.Text)||
                !Number(gap,out var g))return null;
            double m=0;if(preset.Anchor!=HudAnchor.Center&&!Number(inset,out m))return null;
            return (preset,g,m);
        }
        void Update()
        {
            reviewed=null;proposed=null;accept.IsEnabled=false;
            inset.IsEnabled=selected.SelectedItem is not HudGroupLayoutPresets.Preset{Anchor:HudAnchor.Center};
            if(Read() is not {} request){Show(source);status.Text=T("HudArrangeInvalid");return;}
            try
            {
                proposed=HudGroupLayoutPresets.Arrange(source,ids,request.Preset,request.Gap,request.Inset);
                reviewed=request;Show(proposed);accept.IsEnabled=!ReferenceEquals(source,proposed);
                status.Text=accept.IsEnabled?EditorLocalization.Format("HudArrangeReviewed",ids.Count):T("HudGroupLayoutNoChange");
            }
            catch(Exception error) when(error is InvalidOperationException or InvalidDataException)
            {Show(source);status.Text=error.Message;}
        }
        void Filter()
        {
            var id=(selected.SelectedItem as HudGroupLayoutPresets.Preset)?.Key;
            var rows=list.Where(p=>HudGroupLayoutPresets.Matches(p,search.Text)).ToArray();
            selected.ItemsSource=rows;selected.SelectedItem=rows.FirstOrDefault(p=>p.Key==id)??rows.FirstOrDefault();Update();
        }
        // React to the actual bound text property, not delayed TextChanged, before a rapid confirmation.
        search.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Filter();};
        selected.SelectionChanged+=(_,_)=>Update();
        gap.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Update();};
        inset.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Update();};
        aspect.SelectionChanged+=(_,_)=>{
            (stage.Width,stage.Height)=aspect.SelectedIndex switch{1=>(360d,270d),2=>(270d,480d),3=>(630d,270d),_=>(480d,270d)};
            (preview.Width,preview.Height)=(stage.Width,stage.Height);DrawSelection();
        };
        cancel.Click+=(_,_)=>dialog.Close(null);
        accept.Click+=(_,_)=>{
            if(Read() is not {} current||reviewed!=current||proposed is null||ReferenceEquals(source,proposed)){Update();return;}
            dialog.Close(proposed);
        };
        Filter();var result=await dialog.ShowDialog<HudDocument?>(this);
        if(result is null||!ReferenceEquals(original,_draft)||_manipulation.GestureActive||!ids.SetEquals(_manipulation.LayoutSelection())||_list.SelectedIndex!=index)return;
        // Pending inspector values are committed only on success; cancellation does not refresh or apply them.
        if(index>=0&&(!TryReadSelection(index,out _,out var live)||!live.SequenceEqual(source.Texts.Concat(source.Images).Concat(source.Meters).Concat(source.Buttons))))
        {_status.Text=T("HudArrangeChanged");return;}
        _layoutBefore=source;_layoutAfter=result;_draft=result;Refresh(index);_status.Text=T("HudGroupLayoutDone");
    }
}
