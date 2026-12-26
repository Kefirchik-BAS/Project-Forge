using System.Globalization;
using System.Numerics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Isolated perspective preview of one validated primitive. No project, model client or authoring callback is available here.</summary>
internal sealed class LocalAiCreate3DPreviewWindow:Window
{
    private const float InitialAngle=30;
    private readonly Scene3DCanvas _canvas;

    /// <summary>Render the exact draft through the existing 3D geometry path and fit it independently of the scene camera.</summary>
    internal LocalAiCreate3DPreviewWindow(LocalAiCreate3DDraft draft)
    {
        if(!draft.Valid)throw new ArgumentException("Invalid 3D preview draft",nameof(draft));
        Title=T("LocalAiCreate3DVisual");Width=700;Height=570;MinWidth=480;MinHeight=520;
        WindowStartupLocation=WindowStartupLocation.CenterOwner;
        if(OperatingSystem.IsWindows())FontFamily=new FontFamily("Segoe UI");
        // This ID belongs only to the transient mesh, not a scene object or a model response.
        var item=new ScenePrimitive3D(new Guid(1,0,0,new byte[8]),draft.Name,true,draft.Kind,draft.Position,Vector3.Zero,draft.Scale,draft.Rgb);
        _canvas=new Scene3DCanvas{Name="LocalAi3DCanvas",MinHeight=180,Items=[item],Selected=item.Id,Angle=InitialAngle,IsHitTestVisible=false};
        _canvas.FocusSelected();
        var left=Button("LocalAi3DLeft", "LocalAi3DLeft",()=>Orbit(-45));
        var right=Button("LocalAi3DRight", "LocalAi3DRight",()=>Orbit(45));
        var reset=Button("LocalAi3DReset", "LocalAi3DReset",()=>{_canvas.Angle=InitialAngle;_canvas.FocusSelected();});
        var close=Button("LocalAi3DClose", "InspectClose",Close);
        var caption=new TextBlock{Text=T("LocalAiCreate3DVisualHelp"),TextWrapping=TextWrapping.Wrap};
        string shape=T(draft.Kind switch{"cube"=>"Scene3DCube","plane"=>"Scene3DPlane","sphere"=>"Scene3DSphere",_=>"Scene3DCylinder"});
        var details=new TextBlock{Name="LocalAi3DDetails",Text=EditorLocalization.Format("LocalAiCreate3DPreview",draft.Name,shape,
            draft.Position.X,draft.Position.Y,draft.Position.Z,draft.Scale.X,draft.Scale.Y,draft.Scale.Z,draft.Rgb.ToString("X6",CultureInfo.InvariantCulture)),TextWrapping=TextWrapping.Wrap};
        var layout=new DockPanel{Margin=new Thickness(14),LastChildFill=true};
        var top=new StackPanel{Spacing=5,Children={caption,details}};
        var bottom=new WrapPanel{Margin=new Thickness(0,8,0,0),Children={left,right,reset,close}};
        DockPanel.SetDock(top,Dock.Top);layout.Children.Add(top);
        DockPanel.SetDock(bottom,Dock.Bottom);layout.Children.Add(bottom);
        layout.Children.Add(_canvas);Content=layout;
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
