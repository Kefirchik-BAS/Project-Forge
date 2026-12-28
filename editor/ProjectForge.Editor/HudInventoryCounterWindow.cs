using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Explicit existing-key selection and merged layout preview; no source mutation on cancel.</summary>
internal sealed class HudInventoryCounterWindow:Window
{
    private sealed record Row(Guid Id,string Key,CheckBox Select,TextBox Caption);

    internal HudInventoryCounterWindow(HudDocument source,SceneSessionKeyUsage[] known,Func<string, Avalonia.Media.Imaging.Bitmap?>? readImage)
    {
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("HudInventoryTitle");Width=900;Height=690;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var rows=HudInventoryCounters.AvailableKeys(source,known).Select((key,index)=>
        {
            string tail=key.Split('.').Last();if(string.IsNullOrWhiteSpace(tail))tail=key;
            var select=new CheckBox{Name="HudInventorySelect"+index,Content=key};
            var caption=new TextBox{Name="HudInventoryCaption"+index,Text=tail[..Math.Min(tail.Length,HudInventoryCounters.CaptionLimit)],MaxLength=HudInventoryCounters.CaptionLimit,IsEnabled=false};
            return new Row(Guid.NewGuid(),key,select,caption);
        }).ToArray();
        var corner=new ComboBox{Name="HudInventoryCorner",ItemsSource=new[]{"HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight"}.Select(L).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var fields=new StackPanel{Spacing=6,Children={new TextBlock{Text=L("HudInventoryCorner"),TextWrapping=TextWrapping.Wrap},corner}};
        foreach(var row in rows){fields.Children.Add(row.Select);fields.Children.Add(row.Caption);}
        var preview=new HudPreviewCanvas{ReadImage=readImage,ReadValue=b=>b.Source==HudValueSource.SessionInt?0:null};
        var frame=new Border{Background=new SolidColorBrush(Color.Parse("#161F30")),ClipToBounds=true,Child=preview,MinHeight=220};
        var status=new TextBlock{Name="HudInventoryStatus",TextWrapping=TextWrapping.Wrap,Foreground=Brushes.Gold};
        var description=new TextBlock{Name="HudInventoryPreview",TextWrapping=TextWrapping.Wrap};
        var body=new Grid{ColumnDefinitions=new("*,*"),ColumnSpacing=12};body.Children.Add(new ScrollViewer{Content=fields});
        var right=new Grid{RowDefinitions=new("*,Auto"),RowSpacing=8};right.Children.Add(frame);Grid.SetRow(description,1);right.Children.Add(description);Grid.SetColumn(right,1);body.Children.Add(right);
        var apply=new Button{Name="HudInventoryApply",Content=L("HudInventoryAdd")};var cancel=new Button{Name="HudInventoryCancel",Content=L("Cancel")};
        var footer=new StackPanel{Spacing=5,Children={status,new WrapPanel{Children={cancel,apply}}}};
        var grid=new Grid{Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        grid.Children.Add(new TextBlock{Text=L("HudInventoryHelp"),TextWrapping=TextWrapping.Wrap});Grid.SetRow(body,1);grid.Children.Add(body);Grid.SetRow(footer,2);grid.Children.Add(footer);Content=grid;
        HudDocument? candidate=null;
        void Update()
        {
            var selected=rows.Where(r=>r.Select.IsChecked==true).Select(r=>new HudInventoryCounter(r.Id,r.Key,r.Caption.Text??"")).ToArray();
            foreach(var row in rows)row.Caption.IsEnabled=row.Select.IsChecked==true;
            candidate=corner.SelectedIndex is >=0 and <=3?HudInventoryCounters.Create(source,known,selected,(HudAnchor)corner.SelectedIndex):null;
            apply.IsEnabled=candidate is not null;preview.SetDocument(candidate??source);
            description.Text=selected.Length<=HudInventoryCounters.Maximum?string.Join("\n",selected.Select(c=>c.Caption+": 0 · "+c.Key)):"";
            status.Text=candidate is not null?EditorLocalization.Format("HudInventoryCount",selected.Length):
                rows.Length==0?L("HudInventoryNoKeys"):selected.Length==0?L("HudInventoryChoose"):
                L("HudInventoryNoFit");
        }
        foreach(var row in rows){row.Select.IsCheckedChanged+=(_,_)=>Update();row.Caption.TextChanged+=(_,_)=>Update();}
        corner.SelectionChanged+=(_,_)=>Update();cancel.Click+=(_,_)=>Close();apply.Click+=(_,_)=>{if(candidate is not null)Close(candidate);};Update();
    }
}
