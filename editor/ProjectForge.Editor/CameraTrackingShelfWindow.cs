using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Compare an actual inspector draft with a ready tracking profile on the same simulated path.</summary>
internal sealed class CameraTrackingShelfWindow : Window
{
    private readonly ListBox _list=new(){Name="CameraShelfList"};
    private readonly TextBox _search=new(){Name="CameraShelfSearch",MaxLength=128};
    private readonly ComboBox _filter=new(){Name="CameraShelfFilter"};
    private readonly ComboBox _path=new(){Name="CameraShelfPath"};
    private readonly Slider _time=new(){Name="CameraShelfTime",Minimum=0,Maximum=60,Value=30,TickFrequency=1,IsSnapToTickEnabled=true};
    private readonly TextBlock _count=new(){Opacity=.8};
    private readonly TextBlock _selected=new(){TextWrapping=TextWrapping.Wrap,FontWeight=FontWeight.SemiBold};
    private readonly TextBlock _compare=new(){Name="CameraShelfCompare",TextWrapping=TextWrapping.Wrap};
    private readonly TextBlock _status=new(){TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly Canvas _before=new(){Name="CameraShelfBefore",Width=360,Height=144,ClipToBounds=true};
    private readonly Canvas _after=new(){Name="CameraShelfAfter",Width=360,Height=144,ClipToBounds=true};
    private static string T(string key)=>EditorLocalization.Get(key);
    private static string N(double n)=>n.ToString("0.###",CultureInfo.CurrentCulture);

    internal CameraTrackingShelfWindow(string objectName,string?[] raw,CameraProfile? draft,CameraProfile edges,
        Point origin,Size viewport,double zoom)
    {
        Title=T("CameraShelfTitle");Name="CameraShelfWindow";Width=880;Height=690;MinWidth=650;MinHeight=420;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _search.PlaceholderText=T("PrototypeGallerySearch");
        _filter.ItemsSource=new[]{T("CameraShelfAll"),T("CameraShelfImmediate"),T("CameraShelfOffset"),
            T("CameraShelfZone"),T("CameraShelfSmooth"),T("CameraShelfFavorites")};_filter.SelectedIndex=0;
        _path.ItemsSource=new[]{T("CameraShelfHorizontal"),T("CameraShelfJump"),T("CameraShelfLoop")};_path.SelectedIndex=0;
        _list.ItemTemplate=new FuncDataTemplate<CameraTrackingPresets.Entry>((p,_)=>p is null?null:
            new StackPanel{Spacing=3,Margin=new Thickness(4),Children={
                new TextBlock{Text=p.ToString(),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
                new TextBlock{Text=EditorLocalization.Format("CameraShelfRow",N(p.Tracking.DeadWidth),N(p.Tracking.DeadHeight),N(p.Tracking.HalfLife)),FontSize=11,Opacity=.75,TextWrapping=TextWrapping.Wrap}}});
        var favorite=new Button{Name="CameraShelfBookmark",HorizontalAlignment=HorizontalAlignment.Stretch};
        var apply=new Button{Name="CameraShelfUse",Content=T("CameraShelfUse"),IsDefault=true,IsEnabled=false};apply.Classes.Add("primary");
        var cancel=new Button{Name="CameraShelfCancel",Content=T("Cancel"),IsCancel=true};
        var filters=new StackPanel{Spacing=5,Children={_search,_filter,favorite}};
        var actions=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}};
        Control View(string key,Canvas canvas)=>new StackPanel{Spacing=4,Children={new TextBlock{Text=T(key),FontWeight=FontWeight.SemiBold},
            new Viewbox{Stretch=Stretch.Uniform,Child=canvas}}};
        var right=new StackPanel{Spacing=7,Children={
            StudioAssetCatalog.Surface(_compare),
            StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={new TextBlock{Text=T("CameraShelfPreview"),TextWrapping=TextWrapping.Wrap},_path,_time,_status,
                View("CameraShelfCurrent",_before),View("CameraShelfProposed",_after)}})}};
        Content=StudioAssetCatalog.Build(this,Title,new TextBlock{Text=EditorLocalization.Format("CameraShelfHelp",objectName),TextWrapping=TextWrapping.Wrap},
            _search,filters,_list,_count,_selected,right,actions,"StudioCameraShelf");
        CameraTrackingPresets.Entry[] Rows()
        {
            var tokens=(_search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            return CameraTrackingPresets.All.Where(p=>_filter.SelectedIndex switch
            {
                1=>p.Tracking.HalfLife==0,2=>p.Tracking.OffsetX!=0||p.Tracking.OffsetY!=0,
                3=>p.Tracking.DeadWidth>0||p.Tracking.DeadHeight>0,4=>p.Tracking.HalfLife>0,
                5=>ReadyMediaBookmarks.Camera.Contains(p.Id),_=>true
            }).Where(p=>tokens.All(token=>p.Id.Contains(token,StringComparison.OrdinalIgnoreCase)||
                p.ToString().Contains(token,StringComparison.OrdinalIgnoreCase))).ToArray();
        }
        void Refresh()
        {
            var old=(_list.SelectedItem as CameraTrackingPresets.Entry)?.Id;
            var rows=Rows();_list.ItemsSource=rows;_list.SelectedItem=rows.FirstOrDefault(p=>p.Id==old)??rows.FirstOrDefault();
            _count.Text=EditorLocalization.Format("CameraShelfCount",rows.Length,CameraTrackingPresets.All.Count);Render();
        }
        void Render()
        {
            var p=_list.SelectedItem as CameraTrackingPresets.Entry;
            apply.IsEnabled=p is not null;favorite.IsEnabled=p is not null;
            favorite.Content=T(p is not null&&ReadyMediaBookmarks.Camera.Contains(p.Id)?"CameraShelfUnfavorite":"CameraShelfFavorite");
            _selected.Text=p?.ToString()??T("PrototypeGalleryNoResults");
            _before.Children.Clear();_after.Children.Clear();_status.Text="";_compare.Text="";
            if(p is null)return;
            var v=p.Tracking;
            _compare.Text=EditorLocalization.Format("CameraShelfCompare",raw[0]??"",raw[1]??"",N(v.OffsetX),N(v.OffsetY),
                raw[2]??"",raw[3]??"",N(v.DeadWidth),N(v.DeadHeight),raw[4]??"",N(v.HalfLife));
            if(!edges.Valid||zoom is not (>=.15 and <=4)||!double.IsFinite(origin.X)||!double.IsFinite(origin.Y))
            {_status.Text=T("CameraShelfInvalidPreview");return;}
            if(draft is null)_status.Text=T("CameraShelfInvalidDraft");
            var chosen=CameraTrackingPresets.Sample(CameraTrackingPresets.Combine(v,edges),origin,viewport,zoom,_path.SelectedIndex);
            var prior=draft is {} d?CameraTrackingPresets.Sample(d,origin,viewport,zoom,_path.SelectedIndex):null;
            PaintBoth(prior,chosen,viewport,zoom,(int)Math.Round(_time.Value));
        }
        _list.SelectionChanged+=(_,_)=>Render();_search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Refresh();};
        _filter.SelectionChanged+=(_,_)=>Refresh();_path.SelectionChanged+=(_,_)=>Render();
        _time.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)Render();};
        favorite.Click+=(_,_)=>{if(_list.SelectedItem is CameraTrackingPresets.Entry p&&Rows().Contains(p)){ReadyMediaBookmarks.Camera.Toggle(p.Id);Refresh();}};
        apply.Click+=(_,_)=>{if(_list.SelectedItem is CameraTrackingPresets.Entry p&&Rows().Contains(p))Close(p);else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Opened+=(_,_)=>_search.Focus();Refresh();
    }

    /// <summary>Plot the two real trajectories with one common world scale; blue is target, amber camera center, amber outline current viewport.</summary>
    private void PaintBoth((Point Target,Point Center)[]? before,(Point Target,Point Center)[] after,Size viewport,double zoom,int step)
    {
        var all=(before??[]).Concat(after).ToArray();
        double hw=viewport.Width/(2*zoom),hh=viewport.Height/(2*zoom);
        double l=all.Min(s=>Math.Min(s.Target.X,s.Center.X-hw)),r=all.Max(s=>Math.Max(s.Target.X,s.Center.X+hw));
        double t=all.Min(s=>Math.Min(s.Target.Y,s.Center.Y-hh)),b=all.Max(s=>Math.Max(s.Target.Y,s.Center.Y+hh));
        double scale=Math.Min(336/Math.Max(r-l,1),120/Math.Max(b-t,1));
        Point Convert(Point p)=>new(12+(p.X-l)*scale+(336-(r-l)*scale)/2,12+(p.Y-t)*scale+(120-(b-t)*scale)/2);
        void Paint(Canvas canvas,(Point Target,Point Center)[] data)
        {
            void Square(Point p,double size,IBrush brush)
            {var q=Convert(p);var dot=new Border{Width=size,Height=size,Background=brush};Canvas.SetLeft(dot,q.X-size/2);Canvas.SetTop(dot,q.Y-size/2);canvas.Children.Add(dot);}
            var current=data[Math.Clamp(step,0,data.Length-1)];var frame=Convert(new Point(current.Center.X-hw,current.Center.Y-hh));
            var outline=new Border{Width=2*hw*scale,Height=2*hh*scale,BorderThickness=new Thickness(1.5),BorderBrush=Brushes.Orange};
            Canvas.SetLeft(outline,frame.X);Canvas.SetTop(outline,frame.Y);canvas.Children.Add(outline);
            for(int i=0;i<data.Length;i+=2){Square(data[i].Target,2,Brushes.DeepSkyBlue);Square(data[i].Center,2,Brushes.Orange);}
            Square(current.Target,7,Brushes.DeepSkyBlue);Square(current.Center,5,Brushes.Orange);
        }
        if(before is not null)Paint(_before,before);Paint(_after,after);
    }
}
