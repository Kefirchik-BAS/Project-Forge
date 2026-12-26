using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Edits one persistent scene-local 3D link without changing the draft until Apply.</summary>
internal sealed class SceneDistanceJoint3DWindow : Window
{
    internal sealed record Result(SceneDistanceJoint3D? Joint);
    private sealed record Choice(ScenePrimitive3D Item)
    {
        public override string ToString()=>Item.Name+" ("+Item.Id.ToString("N")[..8]+")"+(Item.Enabled?"":" · "+T("JointDisabled"));
    }

    internal SceneDistanceJoint3DWindow(ScenePrimitive3D owner,ScenePrimitive3D[] items)
    {
        Title=T("Scene3DJointEdit")+" · "+owner.Name;
        Width=510;Height=620;MinWidth=400;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var current=owner.Joint;
        var targets=items.Where(p=>new SceneDistanceJoint3D(p.Id,1).CanConnect(owner,p)).Select(p=>new Choice(p)).ToArray();
        var selector=new ComboBox{Name="Scene3DJointTarget",ItemsSource=targets,HorizontalAlignment=HorizontalAlignment.Stretch,
            SelectedIndex=current is { } j?Array.FindIndex(targets,c=>c.Item.Id==j.Target):targets.Length>0?0:-1};
        var a=VectorInputs("Scene3DJointOwner",current?.AnchorOwner??Vector3.Zero);
        var b=VectorInputs("Scene3DJointOther",current?.AnchorTarget??Vector3.Zero);
        var initial=selector.SelectedItem is Choice first?Vector3.Distance(owner.Position,first.Item.Position):1;
        var length=Input("Scene3DJointLength",current?.RestLength??Math.Clamp(initial,.025f,200));
        var spring=new CheckBox{Name="Scene3DJointSpring",Content=T("JointSpring"),IsChecked=current is {Hertz:>0}};
        var hz=Input("Scene3DJointHertz",current is {Hertz:>0} c?c.Hertz:3);
        var damping=Input("Scene3DJointDamping",current is {Hertz:>0} d?d.DampingRatio:.7f);
        var springFields=new StackPanel{Spacing=5,Children={Label(T("Scene3DJointHertzLabel")),hz,Label(T("Scene3DJointDampingLabel")),damping}};
        springFields.IsVisible=spring.IsChecked==true;
        spring.IsCheckedChanged+=(_,_)=>springFields.IsVisible=spring.IsChecked==true;
        var fit=new Button{Name="Scene3DJointFit",Content=T("JointUseDistance")};
        var status=Label(targets.Length==0?T("Scene3DJointNoTargets"):"");status.Foreground=Brushes.Gold;
        fit.Click+=(_,_) =>
        {
            if(selector.SelectedItem is not Choice target||!ReadVector(a,out var firstAnchor)||!ReadVector(b,out var secondAnchor))
            {status.Text=T("Scene3DJointInvalid");return;}
            var distance=Vector3.Distance(SceneDistanceJoint3D.WorldAnchor(owner,firstAnchor),SceneDistanceJoint3D.WorldAnchor(target.Item,secondAnchor));
            if(!float.IsFinite(distance)||distance<.025f||distance>200){status.Text=T("Scene3DJointInvalid");return;}
            length.Text=distance.ToString("G9",CultureInfo.InvariantCulture);status.Text="";
        };
        var apply=new Button{Name="Scene3DJointApply",Content=T("JointApply"),IsEnabled=targets.Length>0};
        apply.Click+=(_,_) =>
        {
            float frequency=0,ratio=0;
            if(selector.SelectedItem is not Choice target||!ReadVector(a,out var firstAnchor)||!ReadVector(b,out var secondAnchor)||
                !Read(length,out var rest)||(spring.IsChecked==true&&(!Read(hz,out frequency)||!Read(damping,out ratio))))
            {status.Text=T("Scene3DJointInvalid");return;}
            var joint=new SceneDistanceJoint3D(target.Item.Id,rest,firstAnchor,secondAnchor,frequency,ratio);
            if(!joint.IsValid(owner.Id)||!joint.CanConnect(owner,target.Item)){status.Text=T("Scene3DJointInvalid");return;}
            Close(new Result(joint));
        };
        var remove=new Button{Name="Scene3DJointRemove",Content=T("JointRemove"),IsEnabled=current.HasValue};
        remove.Click+=(_,_)=>Close(new Result(null));
        var cancel=new Button{Name="Scene3DJointCancel",Content=T("JointCancel")};cancel.Click+=(_,_)=>Close(null);
        var body=new StackPanel{Margin=new Thickness(14),Spacing=8,Children={
            Label(T("JointTargetLabel")),selector,Label(T("Scene3DJointOwnerAnchor")),Triple(a),Label(T("Scene3DJointTargetAnchor")),Triple(b),
            Label(T("Scene3DJointLengthLabel")),length,fit,spring,springFields,Label(T("Scene3DJointHelp")),status,
            new WrapPanel{Children={apply,remove,cancel}}}};
        Content=new ScrollViewer{Content=body,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto};
    }

    /// <summary>Read finite numeric fields using either decimal separator.</summary>
    private static bool Read(TextBox box,out float value)=>float.TryParse(box.Text?.Trim().Replace(',','.'),NumberStyles.Float,CultureInfo.InvariantCulture,out value)&&float.IsFinite(value);
    private static bool ReadVector(TextBox[] fields,out Vector3 value)
    {
        bool valid=Read(fields[0],out float x)&Read(fields[1],out float y)&Read(fields[2],out float z);
        value=new(x,y,z);return valid;
    }
    private static TextBox Input(string name,float value)=>new(){Name=name,Text=value.ToString("G9",CultureInfo.InvariantCulture),MaxLength=24};
    private static TextBox[] VectorInputs(string prefix,Vector3 value)=>[Input(prefix+"X",value.X),Input(prefix+"Y",value.Y),Input(prefix+"Z",value.Z)];
    private static Grid Triple(TextBox[] values)
    {
        var grid=new Grid{ColumnDefinitions=new("*,*,*"),ColumnSpacing=6};
        for(int i=0;i<3;i++){var cell=new StackPanel{Children={Label("XYZ"[i].ToString()),values[i]}};Grid.SetColumn(cell,i);grid.Children.Add(cell);}
        return grid;
    }
    private static TextBlock Label(string text)=>new(){Text=text,TextWrapping=TextWrapping.Wrap};
    private static string T(string key)=>EditorLocalization.Get(key);
}
