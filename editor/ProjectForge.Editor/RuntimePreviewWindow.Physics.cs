using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class RuntimePreviewWindow
{
    private readonly Button _physicsButton = new();
    private readonly TextBlock _physicsStats = new()
    {
        Margin = new Thickness(10, 2), IsVisible = false, TextWrapping = TextWrapping.Wrap, FontSize = 12
    };
    private PhysicsLayer? _physicsLayer;
    internal bool PhysicsVisible { get; private set; }
    internal int VisibleParts { get; private set; }
    internal int VisibleJoints { get; private set; }
    internal int VisibleMotionVectors { get; private set; }
    internal int VisibleBodies3D { get; private set; }
    internal int VisibleMotionVectors3D { get; private set; }
    internal string PhysicsDiagnosticText => _physicsStats.Text??"";


    /// <summary>Toggle diagnostics without advancing the simulation, including while paused.</summary>
    private void TogglePhysics()
    {
        if (_nativeHost?.IsVisible == true) return;
        PhysicsVisible = !PhysicsVisible;
        RefreshPhysicsButton();
        Render(_lastSnapshot);
    }

    /// <summary>Hide the 2D overlay while the native child surface owns the viewport.</summary>
    private void RefreshPhysicsButton()
    {
        _physicsButton.IsEnabled = _nativeHost?.IsVisible != true;
        _physicsButton.Content = EditorLocalization.Get(PhysicsVisible ? "HidePhysics" : "ShowPhysics") + "  F8";
        _physicsStats.IsVisible = PhysicsVisible && _physicsButton.IsEnabled;
        RefreshSegmentInspector();
        RefreshSphereInspector();
        RefreshContactInspector();
        RefreshJointInspector3D();
    }

    /// <summary>Batch all compound collider outlines into one non-interactive visual.</summary>
    private void DrawPhysics()
    {
        VisibleParts = 0;
        VisibleJoints = 0;
        VisibleMotionVectors = 0;
        VisibleBodies3D=0;VisibleMotionVectors3D=0;
        SceneBody3DDiagnostic[] bodies3D=[];
        var authoredBodies=PhysicsVisible ? _renderedScene3D.Where(p=>p.Enabled && p.Body.HasValue).ToArray() : [];
        if(_scene3DPreview is not null && (PhysicsVisible || _scene3DPreview.ShowBodies))
        {
            if(PhysicsVisible && authoredBodies.Length>0)bodies3D=_runtimeService.CapturePhysics3D();
            _scene3DPreview.ShowBodies=PhysicsVisible;
            _scene3DPreview.BodyDiagnostics=bodies3D;
            _scene3DPreview.InvalidateVisual();
            VisibleBodies3D=bodies3D.Length;
            VisibleMotionVectors3D=bodies3D.Count(b=>b.Dynamic&&b.Velocity.Length()>.02f);
        }
        RefreshSegmentInspector();
        RefreshSphereInspector();
        RefreshContactInspector();
        RefreshJointInspector3D();
        if (!PhysicsVisible) { _physicsLayer = null; return; }
        var layer = _physicsLayer ??= new PhysicsLayer { IsHitTestVisible = false };
        layer.Width = _canvas.Bounds.Width;
        layer.Height = _canvas.Bounds.Height;
        layer.Origin = new Point(_canvas.Bounds.Width / 2 + _cameraOffset.X, _canvas.Bounds.Height / 2 + _cameraOffset.Y);
        layer.Zoom = _cameraZoom;
        layer.Shapes.Clear(); layer.Routes.Clear(); layer.Joints.Clear(); layer.Motion.Clear();
        foreach (var item in _lastSnapshot)
        {
            if (_runtimeService.PreviewGeometry(item) is not { } entry) continue;
            layer.Shapes.Add(entry);
            if (_runtimeService.PlatformRoute(item.Id) is { } route) layer.Routes.Add(route);
            VisibleParts += entry.Parts.Length;
        }
        layer.Joints.AddRange(_runtimeService.PreviewJoints(_lastSnapshot));
        VisibleJoints = layer.Joints.Count;
        layer.Motion.AddRange(_runtimeService.PreviewMotion(_lastSnapshot));
        VisibleMotionVectors = layer.Motion.Count(m => m.Velocity.Length > .02);
        layer.InvalidateVisual();
        _visualFrame.Add(layer);
        _physicsStats.Text = EditorLocalization.Format("ShapeStats", (object)VisibleParts) + _runtimeService.BodyDiagnostics() + (VisibleJoints == 0 ? "" : EditorLocalization.Format("JointStats", (object)VisibleJoints) +
            "  " + string.Join(" · ", layer.Joints.Take(4).Select(j =>
                $"{(j.Spring ? "↔" : "○")} {j.Length:0.0}/{j.RestLength:0.0}")) +
            (VisibleJoints > 4 ? " …" : "")) +
            (layer.Motion.Count == 0 ? "" : EditorLocalization.Get("MotionStats") +
                string.Join(" · ",layer.Motion.Take(4).Select(m=>$"{(m.Name.Length>24 ? m.Name[..24]+"…" : m.Name)} {m.Velocity.Length:0.00}")) +
                (layer.Motion.Count > 4 ? " …" : ""));
        if(authoredBodies.Length>0)
        {
            _physicsStats.Text+=EditorLocalization.Format("Physics3DStats",bodies3D.Count(b=>!b.Dynamic),bodies3D.Count(b=>b.Dynamic));
            if(bodies3D.Length!=authoredBodies.Length)
                _physicsStats.Text+=EditorLocalization.Format("Physics3DMissing",authoredBodies.Length-bodies3D.Length);
            var moving=bodies3D.Where(b=>b.Dynamic).ToArray();
            if(moving.Length>0)
                _physicsStats.Text+=" · "+string.Join(" · ",moving.Take(4).Select(b=>
                    $"{(b.Name.Length>24?b.Name[..24]+"…":b.Name)} {b.Velocity.Length():0.00} "+EditorLocalization.Get("Physics3DSpeedUnit")+
                    $" / {b.AngularVelocity.Length():0.00} "+EditorLocalization.Get("Physics3DAngularSpeedUnit")))+
                    (moving.Length>4?" …":"");
        }
    }

    /// <summary>Draw the same oriented rectangles used by collisions and sensors.</summary>
    private sealed class PhysicsLayer : Control
    {
        internal readonly List<(SceneBox2D Shape, WorldBox[] Parts)> Shapes = new();
        internal readonly List<(Point Start, Point End)> Routes = new();
        internal readonly List<(Point Start, Point End, bool Spring, double RestLength, double Length)> Joints = new();
        internal readonly List<(Guid Id, string Name, Point Position, Vector Velocity, double Angular)> Motion = new();
        private static readonly Pen MotionPen = new(Brushes.Cyan, 2);
        private static readonly Pen RigidPen = new(Brushes.White, 2);
        private static readonly Pen SpringPen = new(Brushes.MediumPurple, 2);
        private static readonly Pen PlatformPen = new(Brushes.LimeGreen, 1.5);
        internal Point Origin;
        internal double Zoom;
        private static readonly Pen OneWayPen = new(Brushes.Yellow, 1.5);
        private static readonly Pen Solid = new(Brushes.DeepSkyBlue, 1.5);
        private static readonly Pen Dynamic = new(Brushes.Orange, 1.5);
        private static readonly Pen Sensor = new(Brushes.HotPink, 1.5);

        /// <summary>Transform local axes into screen coordinates and cull offscreen parts.</summary>
        public override void Render(DrawingContext context)
        {
            foreach (var (start, end) in Routes)
            {
                var a = Origin + new Vector(start.X, start.Y) * Zoom;
                var b = Origin + new Vector(end.X, end.Y) * Zoom;
                context.DrawLine(PlatformPen, a, b);
                context.DrawEllipse(null, PlatformPen, a, 4, 4);
                context.DrawEllipse(null, PlatformPen, b, 4, 4);
            }
            foreach (var (start, end, spring, _, _) in Joints)
            {
                var a = Origin + new Vector(start.X, start.Y) * Zoom;
                var b = Origin + new Vector(end.X, end.Y) * Zoom;
                var pen = spring ? SpringPen : RigidPen;
                context.DrawLine(pen, a, b);
                context.DrawEllipse(null, pen, a, 4, 4);
                context.DrawEllipse(null, pen, b, 4, 4);
            }
            // SI velocity → a quarter-second world displacement, capped in screen space for legibility.
            foreach (var motion in Motion)
            {
                double speed = motion.Velocity.Length;
                if (speed <= .02) continue;
                var start = Origin + new Vector(motion.Position.X,motion.Position.Y) * Zoom;
                if (start.X < -96 || start.Y < -96 || start.X > Width+96 || start.Y > Height+96) continue;
                var direction = motion.Velocity / speed;
                var side = new Vector(-direction.Y,direction.X);
                var end = start + direction * Math.Clamp(speed * 12.5 * Zoom, 8, 96);
                context.DrawLine(MotionPen,start,end);
                context.DrawLine(MotionPen,end,end-direction*7+side*4);
                context.DrawLine(MotionPen,end,end-direction*7-side*4);
            }
            foreach (var (shape, parts) in Shapes)
            {
                var pen = shape.OneWay ? OneWayPen : shape.Moving ? PlatformPen : shape.IsTrigger ? Sensor : shape.Dynamic ? Dynamic : Solid;
                foreach (var part in parts)
                {
                    var center = Origin + part.Center * Zoom;
                    double radius = (part.HalfX + part.HalfY) * Zoom;
                    if (center.X < -radius || center.Y < -radius ||
                        center.X > Width + radius || center.Y > Height + radius) continue;
                    var u = part.U * (part.HalfX * Zoom);
                    var v = part.V * (part.HalfY * Zoom);
                    var a = center - u - v;
                    var b = center + u - v;
                    var c = center + u + v;
                    var d = center - u + v;
                    context.DrawLine(pen, a, b);
                    context.DrawLine(pen, b, c);
                    context.DrawLine(pen, c, d);
                    context.DrawLine(pen, d, a);
                }
            }
        }
    }
}
