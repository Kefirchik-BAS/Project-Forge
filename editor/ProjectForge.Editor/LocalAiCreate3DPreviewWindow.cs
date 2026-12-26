using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated perspective preview of a validated primitive or small group. No project, model client or authoring callback is available here.</summary>
internal sealed class LocalAiCreate3DPreviewWindow:Window
{
    private const float InitialAngle=30;
    private readonly Scene3DCanvas _canvas;

    /// <summary>Render the exact draft through the existing 3D geometry path and fit it independently of the scene camera.</summary>
    internal LocalAiCreate3DPreviewWindow(LocalAiCreate3DDraft draft):this([draft]){}

    /// <summary>Render the checked group with common perspective and full spatial extent; no existing scene.</summary>
    internal LocalAiCreate3DPreviewWindow(LocalAiLayout3DDraft group):this(group.Objects){}

    private LocalAiCreate3DPreviewWindow(IReadOnlyList<LocalAiCreate3DDraft> drafts)
    {
        if(drafts.Count is <1 or >LocalAiLayout3DDraft.MaxObjects||drafts.Any(d=>!d.Valid))throw new ArgumentException("Invalid 3D preview",nameof(drafts));
        Title=T("LocalAiCreate3DVisual");Width=700;Height=570;MinWidth=480;MinHeight=520;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(OperatingSystem.IsWindows())FontFamily=new FontFamily("Segoe UI");
        // IDs belong only to transient meshes, not a scene object or model response.
        var items=drafts.Select((d,i)=>d.Primitive(new Guid(i+1,0,0,new byte[8]))).ToArray();
        _canvas=new Scene3DCanvas{Name="LocalAi3DCanvas",MinHeight=180,Items=items,Selected=items.Length==1?items[0].Id:null,Angle=InitialAngle,IsHitTestVisible=false};
        ResetView();
        var left=Button("LocalAi3DLeft", "LocalAi3DLeft",()=>Orbit(-45));
        var right=Button("LocalAi3DRight", "LocalAi3DRight",()=>Orbit(45));
        var reset=Button("LocalAi3DReset", "LocalAi3DReset",ResetView);
        var close=Button("LocalAi3DClose", "InspectClose",Close);
        var caption=new TextBlock{Text=T(items.Length==1?"LocalAiCreate3DVisualHelp":"LocalAiLayout3DVisualHelp"),TextWrapping=TextWrapping.Wrap};
        var details=new TextBlock{Name="LocalAi3DDetails",Text=items.Length==1?Describe(drafts[0]):string.Join("\n",drafts.Select(DescribeRow)),TextWrapping=TextWrapping.Wrap};
        var layout=new DockPanel{Margin=new Thickness(14),LastChildFill=true};
        var top=new StackPanel{Spacing=5,Children={caption,new ScrollViewer{MaxHeight=130,Content=details,VerticalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Auto}}};
        var bottom=new WrapPanel{Margin=new Thickness(0,8,0,0),Children={left,right,reset,close}};
        DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        layout.Children.Add(_canvas);Content=layout;
    }

    /// <summary>Render exact checked text independently of localized model output.</summary>
    internal static string Describe(LocalAiCreate3DDraft draft)
    {
        string shape=Shape(draft);
        return EditorLocalization.Format("LocalAiCreate3DPreview",draft.Name,shape,draft.Position.X,draft.Position.Y,draft.Position.Z,
            draft.Scale.X,draft.Scale.Y,draft.Scale.Z,draft.Rgb.ToString("X6",CultureInfo.InvariantCulture));
    }

    /// <summary>Compact exact group row, without repeating the single-object confirmation message.</summary>
    internal static string DescribeRow(LocalAiCreate3DDraft draft)=>EditorLocalization.Format("LocalAiLayout3DRow",draft.Name,Shape(draft),
        draft.Position.X,draft.Position.Y,draft.Position.Z,draft.Scale.X,draft.Scale.Y,draft.Scale.Z,draft.Rgb.ToString("X6",CultureInfo.InvariantCulture));

    private static string Shape(LocalAiCreate3DDraft draft)=>T(draft.Kind switch{"cube"=>"Scene3DCube","plane"=>"Scene3DPlane","sphere"=>"Scene3DSphere",_=>"Scene3DCylinder"});

    /// <summary>Fit all transient geometry without changing any position, scale or gameplay camera.</summary>
    private void ResetView()
    {
        _canvas.Angle=InitialAngle;_canvas.Zoom=1;_canvas.Pan=Vector3.Zero;
        if(_canvas.FocusSelected())return;
        var faces=_canvas.PreparedMesh!.Faces;
        var min=new Vector3(float.MaxValue);var max=new Vector3(float.MinValue);
        foreach(var face in faces)
        {
            min=Vector3.Min(min,Vector3.Min(face.A,Vector3.Min(face.B,face.C)));
            max=Vector3.Max(max,Vector3.Max(face.A,Vector3.Max(face.B,face.C)));
        }
        _canvas.FocusCenter=(min+max)/2;_canvas.FocusRadius=Math.Max(.1f,Vector3.Distance(min,max)/2);_canvas.InvalidateVisual();
    }

    /// <summary>Change only the isolated viewing angle; the immutable draft and prepared mesh are retained.</summary>
    private void Orbit(float delta)
    {
        _canvas.Angle=(_canvas.Angle+delta+360)%360;_canvas.InvalidateVisual();
    }

    /// <summary>Create one view-only command button.</summary>
    private static Button Button(string name,string key,Action action)
    {
        var button=new Button{Name=name,Content=T(key)};button.Click+=(_,_)=>action();return button;
    }
    private static string T(string key)=>EditorLocalization.Get(key);
}
