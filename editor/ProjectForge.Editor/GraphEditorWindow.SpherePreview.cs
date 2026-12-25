using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Show two orthographic authoring projections; origin markers are deliberately not physics results.</summary>
    private void RenderSphereGeometry(Canvas canvas,Guid? centerId,string? radiusText,int filter)
    {
        canvas.Children.Clear();
        var objects=ScenePrimitives3D.Read(_scene);
        var center=objects.FirstOrDefault(p=>p.Id==centerId&&p.Enabled);
        if(center.Id==Guid.Empty||!int.TryParse(radiusText,out int tenths)||
            !GraphNodeTypes.ValidSphere3DRadius(tenths)||filter is <1 or >3)return;
        double radius=tenths/10d;
        double scale=36/Math.Max(radius,1.8);
        var eligible=objects.Where(p=>p.Enabled&&p.Id!=center.Id&&p.Body is {IsValid:true} body&&
            (filter&(body.Motion=="dynamic"?2:1))!=0).ToArray();
        // Keep both orthographic views at the same scale; distant origins are clipped per view.
        void View(string name,double x,bool xy)
        {
            const double y=61;
            var label=new TextBlock{Text=name,FontSize=11,Foreground=Brushes.LightGray};
            Canvas.SetLeft(label,x-8);Canvas.SetTop(label,3);canvas.Children.Add(label);
            var circle=new Ellipse{Name="SphereFootprint"+name,Width=2*radius*scale,Height=2*radius*scale,
                Fill=new SolidColorBrush(Color.FromArgb(38,81,239,209)),Stroke=new SolidColorBrush(Color.Parse("#51EFD1")),StrokeThickness=1.5};
            Canvas.SetLeft(circle,x-radius*scale);Canvas.SetTop(circle,y-radius*scale);canvas.Children.Add(circle);
            void Dot(double a,double b,IBrush brush,double size,string? marker=null,Guid? id=null)
            {
                var dot=new Ellipse{Width=size,Height=size,Fill=brush,Tag=id};
                if(marker is not null)dot.Name=marker;
                Canvas.SetLeft(dot,a-size/2);Canvas.SetTop(dot,b-size/2);canvas.Children.Add(dot);
            }
            foreach(var body in eligible)
            {
                var delta=body.Position-center.Position;
                double px=x+delta.X*scale,py=y+(xy?-delta.Y:delta.Z)*scale;
                if(Math.Abs(px-x)>49||Math.Abs(py-y)>48)continue;
                Dot(px,py,body.Body!.Value.Motion=="dynamic"?Brushes.LightSkyBlue:Brushes.Orange,5,"SphereBodyOrigin",body.Id);
            }
            Dot(x,y,Brushes.Gold,7,"SphereCenterOrigin");
        }
        View("XZ",56,false);View("XY",169,true);
    }
}
