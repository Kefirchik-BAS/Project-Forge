using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Live scene lighting preview; only Apply returns a private draft to the parent editor.</summary>
internal sealed class SceneLighting3DWindow : Window
{
    internal sealed record Result(SceneLighting3D? Lighting);
    private readonly CheckBox _legacy=new(){Name="Scene3DLightLegacy"};
    private readonly Slider[] _values=[
        new(){Name="Scene3DLightAmbient",Minimum=0,Maximum=1,TickFrequency=.05,IsSnapToTickEnabled=true},
        new(){Name="Scene3DLightIntensity",Minimum=0,Maximum=1,TickFrequency=.05,IsSnapToTickEnabled=true},
        new(){Name="Scene3DLightAzimuth",Minimum=-180,Maximum=180,TickFrequency=1,IsSnapToTickEnabled=true},
        new(){Name="Scene3DLightElevation",Minimum=-90,Maximum=90,TickFrequency=1,IsSnapToTickEnabled=true}];
    private readonly TextBlock[] _labels=Enumerable.Range(0,4).Select(_=>new TextBlock()).ToArray();
    private readonly Scene3DCanvas _preview=new(){Name="Scene3DLightPreview",ClipToBounds=true};
    private readonly StackPanel _fields=new(){Spacing=8};

    internal SceneLighting3DWindow(ScenePrimitive3D[] items,IReadOnlyDictionary<string,ObjTriangle[]> assets,
        SceneCamera3D? camera,SceneLighting3D? current)
    {
        Title=T("Scene3DLighting");Width=800;Height=480;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        _preview.Assets=assets;_preview.Camera=camera;_preview.Items=items;
        _legacy.Content=T("Scene3DLightLegacy");_legacy.IsChecked=current is null;
        for(int i=0;i<4;i++){_fields.Children.Add(_labels[i]);_fields.Children.Add(_values[i]);}
        var left=new StackPanel {Spacing=8,Children={_legacy,_fields}};
        var body=new Grid {ColumnDefinitions=new("260,*"),ColumnSpacing=12};body.Children.Add(left);Grid.SetColumn(_preview,1);body.Children.Add(_preview);
        var apply=new Button{Name="Scene3DLightApply",Content=T("GraphApply")};apply.Click+=(_,_)=>Close(new Result(Read()));
        var cancel=new Button{Name="Scene3DLightCancel",Content=T("Cancel")};cancel.Click+=(_,_)=>Close(null);
        var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={apply,cancel}};
        var layout=new Grid{RowDefinitions=new("Auto,*,Auto"),Margin=new Thickness(14),RowSpacing=8};
        layout.Children.Add(new TextBlock{Text=T("Scene3DLightHelp"),TextWrapping=TextWrapping.Wrap});Grid.SetRow(body,1);layout.Children.Add(body);Grid.SetRow(footer,2);layout.Children.Add(footer);Content=layout;
        var l=current??SceneLighting3D.Default;
        _values[0].Value=l.Ambient;_values[1].Value=l.Intensity;_values[2].Value=l.Azimuth;_values[3].Value=l.Elevation;
        _legacy.IsCheckedChanged+=(_,_)=>Refresh();
        foreach(var value in _values)value.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)Refresh();};
        Refresh();
    }

    /// <summary>Return null for legacy face contrast, otherwise a bounded profile.</summary>
    private SceneLighting3D? Read()=>_legacy.IsChecked==true?null:new((float)_values[0].Value,(float)_values[1].Value,(float)_values[2].Value,(float)_values[3].Value);

    /// <summary>Update live labels and mesh only when changed.</summary>
    private void Refresh()
    {
        _fields.IsEnabled=_legacy.IsChecked!=true;
        string[] names=["Scene3DLightAmbient","Scene3DLightIntensity","Scene3DLightAzimuth","Scene3DLightElevation"];
        for(int i=0;i<4;i++)_labels[i].Text=T(names[i])+": "+(i<2?$"{_values[i].Value:P0}":$"{_values[i].Value:0}°");
        _preview.Lighting=Read();
    }
    private static string T(string key)=>EditorLocalization.Get(key);
}
