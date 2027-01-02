using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Choose an actual game data source, inspect its exact producers, and review one HUD edit.</summary>
internal sealed class HudGameDataWindow:Window
{
    internal sealed record Result(HudGameDataSources.Request Request,HudDocument Candidate,Guid Selection);
    internal HudGameDataWindow(HudDocument source,HudGameDataSources.Row[] rows,ProjectSharedKeyReport report,HudText? target,bool canRebind,
        Func<string,Avalonia.Media.Imaging.Bitmap?>? readImage,Func<HudBinding,int?>? readValue)
    {
        string T(string key)=>EditorLocalization.Get(key);
        Name="HudGameDataWindow";Title=T("HudDataTitle");Width=920;Height=690;MinWidth=650;MinHeight=450;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var search=new TextBox{Name="HudDataSearch",MaxLength=160,PlaceholderText=T("HudDataSearch")};
        var filter=new ComboBox{Name="HudDataFilter",ItemsSource=new[]{T("HudDataAll"),T("HudDataGraph"),T("HudDataShared")},SelectedIndex=0};
        var list=new ListBox{Name="HudDataSources"};
        list.ItemTemplate=new FuncDataTemplate<HudGameDataSources.Row>((row,_)=>row is null?null:new TextBlock{Text=row.Title,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(4)});
        var detail=new SelectableTextBlock{Name="HudDataSourceDetail",TextWrapping=TextWrapping.Wrap};
        var title=new TextBlock{FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var modes=canRebind?new[]{T("HudDataCounter"),T("HudDataMeter"),T("HudDataRebind")}:new[]{T("HudDataCounter"),T("HudDataMeter")};
        var mode=new ComboBox{Name="HudDataMode",ItemsSource=modes,SelectedIndex=0};
        var caption=new TextBox{Name="HudDataCaption",MaxLength=280};
        var low=new TextBox{Name="HudDataMinimum",MaxLength=11};var high=new TextBox{Name="HudDataMaximum",MaxLength=11};
        var range=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=6,Children={new StackPanel{Spacing=3,Children={new TextBlock{Text=T("HudMinimum")},low}}}};
        var highPanel=new StackPanel{Spacing=3,Children={new TextBlock{Text=T("HudMaximum")},high}};Grid.SetColumn(highPanel,1);range.Children.Add(highPanel);
        var anchor=new ComboBox{Name="HudDataAnchor",ItemsSource=new[]{"HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight"}.Select(T).ToArray(),SelectedIndex=0};
        var preview=new HudPreviewCanvas{Name="HudDataPreview",Width=480,Height=270,ReadImage=readImage};
        var sample=new TextBlock{Name="HudDataSample",TextWrapping=TextWrapping.Wrap};
        var status=new TextBlock{Name="HudDataStatus",TextWrapping=TextWrapping.Wrap};
        var count=new TextBlock{Opacity=.8};
        var apply=new Button{Name="HudDataApply",Content=T("GraphApply"),IsEnabled=false,IsDefault=true};apply.Classes.Add("primary");
        var cancel=new Button{Name="HudDataCancel",Content=T("Cancel"),IsCancel=true};
        var header=new StackPanel{Spacing=4,Children={new TextBlock{Text=T("HudDataHelp"),TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=EditorLocalization.Format(report.Incomplete?"ProjectSharedKeysPartial":"ProjectSharedKeysComplete",report.ScannedScenes,report.TotalScenes,report.UnreadableGraphs),TextWrapping=TextWrapping.Wrap}}};
        var configuration=new StackPanel{Spacing=6,Children={title,StudioAssetCatalog.Surface(new ScrollViewer{Content=detail,MaxHeight=135}),mode,caption,range,anchor,
            new Border{Child=new Viewbox{Stretch=Stretch.Uniform,Child=preview},Height=190,ClipToBounds=true},sample,status}};
        var filters=new StackPanel{Spacing=5,Children={search,filter}};
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
        Content=StudioAssetCatalog.Build(this,Title,header,search,filters,list,count,new TextBlock{Text=T("HudDataTitle"),FontWeight=FontWeight.SemiBold},configuration,footer,"HudDataCatalog");
        Guid newId=Guid.NewGuid();bool changing=false;
        // A search changes the visible sources, never the chosen binding or its edited caption/range.
        HudBinding? remembered=null;
        HudGameDataSources.Request? reviewed=null;HudDocument? candidate=null;
        bool Number(TextBox field,out int number)=>int.TryParse(field.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out number)||
            int.TryParse(field.Text,NumberStyles.Integer,CultureInfo.CurrentCulture,out number);
        HudGameDataSources.Request? Read()
        {
            if(list.SelectedItem is not HudGameDataSources.Row row||!HudGameDataSources.Matches(row,search.Text,filter.SelectedIndex)||
                mode.SelectedIndex<0||mode.SelectedIndex>=modes.Length)return null;
            var kind=(HudGameDataSources.Mode)mode.SelectedIndex;
            bool rebind=kind==HudGameDataSources.Mode.Rebind,wantsRange=kind==HudGameDataSources.Mode.Meter||rebind&&target is HudMeter;
            int min=row.Low,max=row.High;
            if(wantsRange&&(!Number(low,out min)||!Number(high,out max)||min>=max))return null;
            if(!rebind&&anchor.SelectedIndex is <0 or >3)return null;
            return new(row,kind,rebind?"":caption.Text??"",min,max,rebind?HudAnchor.TopLeft:(HudAnchor)anchor.SelectedIndex);
        }
        void Update()
        {
            if(changing)return;
            reviewed=null;candidate=null;apply.IsEnabled=false;
            bool rebind=mode.SelectedIndex==2;
            caption.IsVisible=anchor.IsVisible=!rebind;range.IsVisible=mode.SelectedIndex==1||rebind&&target is HudMeter;
            var row=list.SelectedItem as HudGameDataSources.Row;
            preview.ReadValue=b=>row is not null&&b==row.Binding?row.Sample:readValue?.Invoke(b);
            sample.Text=row is null?"":EditorLocalization.Format("HudDataPreviewSample",row.Sample);
            if(Read() is not {} request)
            {
                preview.SetDocument(source);
                status.Text=row is null&&remembered is not null?ProjectItems.L(
                    "Выбранный источник скрыт фильтром. Сбросьте фильтр или выберите другой источник.",
                    "Selected source is hidden by the filter. Clear the filter or choose another source."):T("HudDataInvalid");
                return;
            }
            try
            {
                candidate=HudGameDataSources.Create(source,request,newId,target?.Id,canRebind);
                reviewed=request;preview.SetDocument(candidate??source);apply.IsEnabled=candidate is not null;
                status.Text=T(candidate is null?"HudDataNoFit":"HudDataReady");
            }
            catch(Exception error)when(error is InvalidDataException or InvalidOperationException)
            {preview.SetDocument(source);status.Text=error.Message;}
        }
        HudBinding? configured=null;
        void Selection()
        {
            if(changing)return;
            var row=list.SelectedItem as HudGameDataSources.Row;
            if(row is not null)remembered=row.Binding;
            title.Text=row?.Title??T("HudDataNoSource");detail.Text=row?.Detail??"";
            if(row is not null&&row.Binding!=configured)
            {
                changing=true;
                configured=row.Binding;caption.Text=row.Label+": ";
                low.Text=(mode.SelectedIndex==2&&target is HudMeter m?m.Minimum:row.Low).ToString(CultureInfo.InvariantCulture);
                high.Text=(mode.SelectedIndex==2&&target is HudMeter n?n.Maximum:row.High).ToString(CultureInfo.InvariantCulture);
                changing=false;
            }
            Update();
        }
        void Filter(bool initial=false)
        {
            var items=rows.Where(r=>HudGameDataSources.Matches(r,search.Text,filter.SelectedIndex)).ToArray();
            changing=true;list.ItemsSource=items;
            list.SelectedItem=items.SingleOrDefault(r=>r.Binding==remembered)??(initial?items.FirstOrDefault():null);
            changing=false;
            count.Text=EditorLocalization.Format("StudioSharedKeyCount",items.Length,rows.Length);Selection();
        }
        search.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Filter();};filter.SelectionChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>Selection();
        mode.SelectionChanged+=(_,_)=>{
            if(mode.SelectedIndex==2&&target is HudMeter meter){changing=true;low.Text=meter.Minimum.ToString(CultureInfo.InvariantCulture);high.Text=meter.Maximum.ToString(CultureInfo.InvariantCulture);changing=false;}
            Update();
        };
        foreach(var field in new[]{caption,low,high})field.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)Update();};
        anchor.SelectionChanged+=(_,_)=>Update();
        cancel.Click+=(_,_)=>Close(null);
        apply.Click+=(_,_)=>{
            if(Read() is not {} request||request!=reviewed||candidate is null){Filter();return;}
            Close(new Result(request,candidate,request.Mode==HudGameDataSources.Mode.Rebind?target!.Id:newId));
        };
        Filter(initial:true);
    }
}
