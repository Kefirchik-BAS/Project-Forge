using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reflect persisted settings or a preset without changing the open scene.</summary>
    private void SetCameraDraft(CameraProfile value)
    {
        static string Number(double n) => n.ToString("0.############", CultureInfo.CurrentCulture);
        CamX.Text = Number(value.OffsetX);
        CamY.Text = Number(value.OffsetY);
        CamWidth.Text = Number(value.DeadWidth);
        CamHeight.Text = Number(value.DeadHeight);
        CamHalfLife.Text = Number(value.HalfLife);
        CamLimited.IsChecked = value.Limited;
        CamLeft.Text = Number(value.Limited ? value.Left : -960);
        CamTop.Text = Number(value.Limited ? value.Top : -540);
        CamRight.Text = Number(value.Limited ? value.Right : 960);
        CamBottom.Text = Number(value.Limited ? value.Bottom : 540);
    }

    /// <summary>Accept both decimal separators. Disabled limits never leak into a new assignment.</summary>
    private bool ReadCameraDraft(out CameraProfile value)
    {
        static double Number(TextBox input) =>
            double.TryParse(input.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
                CultureInfo.InvariantCulture, out var n) ? n : double.NaN;
        bool limited = CamLimited.IsChecked == true;
        value = new(Number(CamX), Number(CamY), Number(CamWidth), Number(CamHeight), Number(CamHalfLife),
            limited, limited ? Number(CamLeft) : 0, limited ? Number(CamTop) : 0,
            limited ? Number(CamRight) : 0, limited ? Number(CamBottom) : 0);
        return value.Valid;
    }

    /// <summary>Replace tracking fields only. Keep the draft level edges and zoom.</summary>
    private void OnCameraPreset(object? sender, RoutedEventArgs args)
    {
        var limited = CamLimited.IsChecked;
        var edges = (CamLeft.Text, CamTop.Text, CamRight.Text, CamBottom.Text);
        SetCameraDraft((sender as Button)?.Tag switch
        {
            "platform" => new CameraProfile(0, -48, 96, 64, 0.12),
            "soft" => new CameraProfile(0, 0, 24, 24, 0.16),
            _ => default
        });
        CamLimited.IsChecked = limited;
        (CamLeft.Text, CamTop.Text, CamRight.Text, CamBottom.Text) = edges;
        RenderScene();
    }

    /// <summary>Fit enabled object extents with a margin. Rotate local corners before measuring world limits.</summary>
    private void OnCameraBounds(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene) return;
        double left = double.PositiveInfinity, top = left, right = double.NegativeInfinity, bottom = right;
        foreach (var entity in scene.Entities.Where(e => e.Enabled))
        {
            var t = ForgeSceneTransform2D.Read(entity);
            var shape = SceneBox2D.Read(entity);
            // A conservative fallback covers the default marker when there is no authored collider.
            var bounds = shape ?? new SceneBox2D(64, 64);
            double angle = t.RotationDegrees * Math.PI / 180;
            double c = Math.Cos(angle), s = Math.Sin(angle);
            double cx = t.PositionX + c * t.ScaleX * bounds.OffsetX - s * t.ScaleY * bounds.OffsetY;
            double cy = t.PositionY + s * t.ScaleX * bounds.OffsetX + c * t.ScaleY * bounds.OffsetY;
            double rx = (Math.Abs(c * t.ScaleX) * bounds.Width + Math.Abs(s * t.ScaleY) * bounds.Height) / 2;
            double ry = (Math.Abs(s * t.ScaleX) * bounds.Width + Math.Abs(c * t.ScaleY) * bounds.Height) / 2;
            left = Math.Min(left, cx - rx + Math.Min(0, bounds.TravelX));
            right = Math.Max(right, cx + rx + Math.Max(0, bounds.TravelX));
            top = Math.Min(top, cy - ry + Math.Min(0, bounds.TravelY));
            bottom = Math.Max(bottom, cy + ry + Math.Max(0, bounds.TravelY));
        }
        if (!double.IsFinite(left)) return;
        CamLimited.IsChecked = true;
        CamLeft.Text = Math.Floor(left - 64).ToString(CultureInfo.CurrentCulture);
        CamRight.Text = Math.Ceiling(right + 64).ToString(CultureInfo.CurrentCulture);
        CamTop.Text = Math.Floor(top - 64).ToString(CultureInfo.CurrentCulture);
        CamBottom.Text = Math.Ceiling(bottom + 64).ToString(CultureInfo.CurrentCulture);
        CamGuide.IsChecked = true;
        DrawCameraGuide();
    }

    /// <summary>Toggle the framing overlay without adding to undo history.</summary>
    private void OnCameraGuide(object? sender, RoutedEventArgs args) => DrawCameraGuide();

    /// <summary>Draw the selected composition guide, movement zone and optional world edges behind scene objects.</summary>
    private void DrawCameraGuide()
    {
        CameraGuideCanvas.Children.Clear();
        if (CamGuide?.IsChecked != true || _currentScene is not { } scene) return;
        var camera = SceneCamera.Read(scene);
        if (_selectedEntityId is Guid selected && ReadCameraDraft(out var draft) &&
            double.TryParse(CameraZoomInput.Text?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out double zoom) && zoom is >= 0.15 and <= 4)
            camera = new(selected, zoom, draft);
        if (scene.Entities.FirstOrDefault(e => e.Id == camera.Target) is not { } entity) return;
        var t = ForgeSceneTransform2D.Read(entity);
        var p = camera.Profile;
        var viewport = CamAspect.SelectedIndex switch
        {
            1 => new Size(720, 540),
            2 => new Size(540, 540),
            3 => new Size(540, 960),
            4 => new Size(1260, 540),
            _ => new Size(960, 540)
        };
        var center = p.Track(new Point(t.PositionX, t.PositionY), null, viewport, camera.Zoom, 0);
        // All rectangles use editor world coordinates, independent of the runtime camera zoom.
        void Outline(double x, double y, double w, double h, IBrush color)
        {
            if (w <= 0 || h <= 0) return;
            var border = new Border
            {
                BorderBrush = color, BorderThickness = new Thickness(1.5), IsHitTestVisible = false,
                Width = w * _cameraZoom, Height = h * _cameraZoom
            };
            Canvas.SetLeft(border, SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + x * _cameraZoom);
            Canvas.SetTop(border, SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + y * _cameraZoom);
            CameraGuideCanvas.Children.Add(border);
        }
        if (p.Limited) Outline(p.Left, p.Top, p.Right - p.Left, p.Bottom - p.Top, Brushes.Orange);
        var frame = new Size(viewport.Width / camera.Zoom, viewport.Height / camera.Zoom);
        Outline(center.X - frame.Width / 2, center.Y - frame.Height / 2, frame.Width, frame.Height, Brushes.DeepSkyBlue);
        Outline(center.X - p.OffsetX - p.DeadWidth / 2, center.Y - p.OffsetY - p.DeadHeight / 2,
            p.DeadWidth, p.DeadHeight, Brushes.LimeGreen);
    }
}
