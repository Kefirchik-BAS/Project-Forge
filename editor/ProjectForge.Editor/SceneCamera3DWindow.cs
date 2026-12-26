using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Edits optional fixed game camera independently of the 3D primitive draft.</summary>
internal sealed class SceneCamera3DWindow : Window
{
    internal sealed record Result(SceneCamera3D? Camera);
    private readonly CheckBox _auto=new() { Name="Scene3DAutoCamera" };
    private readonly TextBox[] _numbers=Enumerable.Range(0,9).Select(i=>new TextBox { Name="Scene3DCameraNumber"+i }).ToArray();
    private readonly ComboBox _follow=new() { Name="Scene3DCameraFollow" };
    private readonly Button _focus=new(){Name="Scene3DCameraFocusFollow"};
    private readonly CheckBox _horizontalFollow=new(){Name="Scene3DCameraHorizontalFollow"};
    private readonly TextBox _smooth=new(){Name="Scene3DCameraSmooth"};
    private readonly Guid?[] _followIds;
    private readonly StackPanel _fields=new() { Spacing=7 };
    private readonly TextBlock _error=new() { Foreground=Brushes.Orange,TextWrapping=TextWrapping.Wrap };
    private readonly Scene3DCanvas _preview=new() { ClipToBounds=true,Name="Scene3DCameraPreview" };
    private readonly Button _apply=new() { Name="Scene3DCameraApply" };
    private bool _refreshing;

    /// <summary>Display real framing at a configurable camera position and clip range; Apply returns a draft only.</summary>
    internal SceneCamera3DWindow(ScenePrimitive3D[] items,SceneCamera3D? current,float angle,IReadOnlyDictionary<string,ObjTriangle[]>? assets=null,SceneLighting3D? lighting=null)
    {
        _followIds=new Guid?[]{null}.Concat(items.Select(p=>(Guid?)p.Id)).ToArray();
        _follow.ItemsSource=new[]{T("Scene3DCameraNoFollow")}.Concat(items.Select(p=>(p.Enabled?"":"○ ")+p.Name+" · "+p.Id.ToString("N")[..8])).ToArray();
        Title=T("Scene3DCamera");Width=900;Height=570;MinWidth=650;MinHeight=440;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var fitted=SceneCamera3D.FromFit(new SceneMeshBatch(items,assets).Camera(16,9,angle));
        _preview.Assets=assets;_preview.Lighting=lighting;_preview.Items=items;_preview.Angle=angle;
        _auto.Content=T("Scene3DCameraAuto");_auto.IsChecked=current is null;
        for(int i=0;i<2;i++)
        {
            _fields.Children.Add(Label(T(i==0?"Scene3DCameraEye":"Scene3DCameraTarget")));
            var row=new Grid { ColumnDefinitions=new("*,*,*"),ColumnSpacing=6 };
            for(int j=0;j<3;j++)
            {
                var cell=new StackPanel { Children={Label("XYZ"[j].ToString()),_numbers[3*i+j]} };
                Grid.SetColumn(cell,j);row.Children.Add(cell);
            }
            _fields.Children.Add(row);
        }
        for(int i=6;i<9;i++)
        {
            _fields.Children.Add(Label(T(i switch {6=>"Scene3DCameraFov",7=>"Scene3DCameraNear",_=>"Scene3DCameraFar"})));
            _fields.Children.Add(_numbers[i]);
        }
        _fields.Children.Add(Label(T("Scene3DCameraFollow")));_fields.Children.Add(_follow);
        _focus.Content=T("Scene3DCameraFocusFollow");
        ToolTip.SetTip(_focus,T("Scene3DCameraFocusFollowHelp"));
        _focus.Click+=(_,_)=>FocusFollow(items);
        _fields.Children.Add(_focus);
        _horizontalFollow.Content=T("Scene3DCameraHorizontalFollow");_fields.Children.Add(_horizontalFollow);
        _fields.Children.Add(Label(T("Scene3DCameraSmooth")));_fields.Children.Add(_smooth);
        var fit=new Button { Name="Scene3DCameraFit",Content=T("Scene3DCameraFit") };
        fit.Click+=(_,_)=>{_refreshing=true;_auto.IsChecked=false;_refreshing=false;Load(fitted);};
        var presets=new WrapPanel();
        foreach(var preset in Enum.GetValues<SceneCameraPreset3D>())
        {
            var button=new Button{Name="Scene3DCameraPreset"+preset,Content=T("Scene3DCameraPreset"+preset),Margin=new Thickness(0,0,4,4)};
            button.Click+=(_,_)=>ApplyPreset(fitted,preset);
            presets.Children.Add(button);
        }
        var presetHelp=Label(T("Scene3DCameraPresetHelp"));
        var left=new StackPanel { Spacing=8,Children={_auto,fit,Label(T("Scene3DCameraPresets")),presets,presetHelp,_fields,_error} };
        var body=new Grid { ColumnDefinitions=new("280,*"),ColumnSpacing=12 };
        body.Children.Add(new ScrollViewer { Content=left });Grid.SetColumn(_preview,1);body.Children.Add(_preview);
        _apply.Content=T("GraphApply");_apply.Click+=(_,_)=>{if(TryRead(out var result))Close(new Result(result));};
        var cancel=new Button { Name="Scene3DCameraCancel",Content=T("Cancel") };cancel.Click+=(_,_)=>Close(null);
        var footer=new StackPanel { Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={_apply,cancel} };
        var layout=new Grid { RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(14),RowSpacing=8 };
        var help=Label(T("Scene3DCameraHelp"));layout.Children.Add(help);
        Grid.SetRow(body,1);layout.Children.Add(body);Grid.SetRow(footer,2);layout.Children.Add(footer);Content=layout;
        _auto.IsCheckedChanged+=(_,_)=>Refresh();
        _follow.SelectionChanged+=(_,_)=>Refresh();
        _horizontalFollow.IsCheckedChanged+=(_,_)=>Refresh();
        _smooth.TextChanged+=(_,_)=>Refresh();
        foreach(var number in _numbers)number.TextChanged+=(_,_)=>Refresh();
        Load(current??fitted);
    }

    /// <summary>Apply a preset only to a valid draft; auto-fit mode starts from the actual fitted perspective.</summary>
    private void ApplyPreset(SceneCamera3D fitted,SceneCameraPreset3D preset)
    {
        if(!TryRead(out var current))return;
        if((current??fitted).WithPreset(preset) is not { } camera)
        {
            _error.Text=T("Scene3DCameraPresetBounds");return;
        }
        _refreshing=true;_auto.IsChecked=false;_refreshing=false;Load(camera);
    }

    /// <summary>Center a valid camera on its selected follow object's authored origin without changing distance or heading.</summary>
    private void FocusFollow(ScenePrimitive3D[] items)
    {
        if(!TryRead(out var current)||current is not { } camera||_follow.SelectedIndex<=0)return;
        if(camera.CenterOn(items[_follow.SelectedIndex-1].Position) is not { } centered)
        {
            _error.Text=T("Scene3DCameraPresetBounds");return;
        }
        Load(centered);
    }

    /// <summary>Load all camera fields without exposing partial values to the renderer.</summary>
    private void Load(SceneCamera3D c)
    {
        _refreshing=true;
        float[] values=[c.Eye.X,c.Eye.Y,c.Eye.Z,c.Target.X,c.Target.Y,c.Target.Z,c.Fov,c.Near,c.Far];
        for(int i=0;i<values.Length;i++)_numbers[i].Text=values[i].ToString("G9",CultureInfo.InvariantCulture);
        _follow.SelectedIndex=Math.Max(0,Array.IndexOf(_followIds,c.FollowId));
        _horizontalFollow.IsChecked=c.HorizontalFollow;
        _smooth.Text=c.SmoothSeconds.ToString("G9",CultureInfo.InvariantCulture);
        _refreshing=false;Refresh();
    }

    /// <summary>Auto-fit omits the camera; fixed mode rejects invalid or degenerate look directions.</summary>
    private bool TryRead(out SceneCamera3D? camera)
    {
        camera=null;if(_auto.IsChecked==true)return true;
        var values=new float[9];bool valid=true;
        for(int i=0;i<values.Length;i++)valid&=float.TryParse((_numbers[i].Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out values[i]);
        Guid? follow=_follow.SelectedIndex>=0?_followIds[_follow.SelectedIndex]:null;
        float smoothing=0;
        if(follow.HasValue)valid&=float.TryParse((_smooth.Text??"").Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out smoothing);
        var candidate=new SceneCamera3D(new(values[0],values[1],values[2]),new(values[3],values[4],values[5]),values[6],values[7],values[8],follow,follow.HasValue&&_horizontalFollow.IsChecked==true,smoothing);
        if(!valid||!candidate.IsValid)return false;
        camera=candidate;return true;
    }

    /// <summary>Update live preview only for valid complete input, leaving the last good camera otherwise.</summary>
    private void Refresh()
    {
        if(_refreshing)return;_fields.IsEnabled=_auto.IsChecked!=true;
        _horizontalFollow.IsEnabled=_smooth.IsEnabled=_follow.SelectedIndex>0;
        bool valid=TryRead(out var value);_focus.IsEnabled=valid&&value.HasValue&&_follow.SelectedIndex>0;_apply.IsEnabled=valid;_error.Text=valid?"":T("Scene3DCameraInvalid");
        if(valid){_preview.Camera=value;_preview.InvalidateVisual();}
    }

    private static string T(string key)=>EditorLocalization.Get(key);
    private static TextBlock Label(string value)=>new() { Text=value,TextWrapping=TextWrapping.Wrap,Foreground=new SolidColorBrush(Color.Parse("#B3BAC9")) };
}
