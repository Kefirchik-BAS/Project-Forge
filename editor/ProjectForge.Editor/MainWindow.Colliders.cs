using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using System.Globalization;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private Guid? _portalTarget;
    /// <summary>Change only the draft material. Gravity and rotation are independent of presets.</summary>
    private void OnBodyPreset(object? sender, RoutedEventArgs args)
    {
        var (density, friction, bounce) = (sender as Button)?.Tag switch
        {
            "ice" => (0.9, 0.02, 0.05),
            "rubber" => (1.1, 0.9, 0.85),
            _ => (0.7, 0.5, 0.15)
        };
        BodyDensityInput.Text = density.ToString("G", CultureInfo.CurrentCulture);
        BodyFrictionInput.Text = friction.ToString("G", CultureInfo.CurrentCulture);
        BodyBounceInput.Text = bounce.ToString("G", CultureInfo.CurrentCulture);
    }

    /// <summary>Choose a ready motion profile for the current dynamic draft, leaving shape and scene history untouched.</summary>
    private async void OnBodyMotionPreset(object? sender,RoutedEventArgs args)
    {
        if(_currentScene is not {} scene||_dragEntityId.HasValue||_switching||_saving||_confirming||
            _groupSelection.Length>1||ProtectedSelection()||ColliderDynamic.IsChecked!=true||
            scene.Entities.FirstOrDefault(e=>e.Id==_selectedEntityId) is not {} entity)return;
        // Compare with the exact current inspector draft, including unresolved text; selecting a preset is still explicit.
        string Flag(bool value)=>EditorLocalization.Get(value?"BodyProfileYes":"BodyProfileNo");
        string[] current=[BodyDensityInput.Text??"",BodyFrictionInput.Text??"",BodyBounceInput.Text??"",BodyGravityInput.Text??"",
            BodyLinearDampingInput.Text??"",BodyAngularDampingInput.Text??"",Flag(BodyLockInput.IsChecked==true),
            Flag(BodyPlatformInput.IsChecked==true),BodyJumpInput.Text??"",BodyInitialVelocityXInput.Text??"",
            BodyInitialVelocityYInput.Text??"",BodyInitialAngularVelocityInput.Text??""];
        var selected=await new BodyMotionPresetWindow(entity.Name,current).ShowDialog<BodyMotionPresets.Entry?>(this);
        if(selected is not {} p||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=entity.Id||
            _dragEntityId.HasValue||_switching||_saving||_confirming||_groupSelection.Length>1||
            ProtectedSelection()||ColliderDynamic.IsChecked!=true)return;
        static string Number(double value)=>value.ToString("G",CultureInfo.CurrentCulture);
        BodyDensityInput.Text=Number(p.Density);BodyFrictionInput.Text=Number(p.Friction);
        BodyBounceInput.Text=Number(p.Bounce);BodyGravityInput.Text=Number(p.Gravity);
        BodyLinearDampingInput.Text=Number(p.LinearDamping);BodyAngularDampingInput.Text=Number(p.AngularDamping);
        BodyPlatformInput.IsChecked=p.Platformer;BodyLockInput.IsChecked=p.FixedRotation;BodyJumpInput.Text=Number(p.JumpSpeed);
        BodyInitialVelocityXInput.Text=BodyInitialVelocityYInput.Text=BodyInitialAngularVelocityInput.Text="0";
        SetStatus(EditorLocalization.Get("BodyProfileDraftReady"));
    }

    /// <summary>Returns the eight layer toggles in bit order.</summary>
    private CheckBox[] CollisionFilters() =>
        [ColliderFilter1, ColliderFilter2, ColliderFilter3, ColliderFilter4,
         ColliderFilter5, ColliderFilter6, ColliderFilter7, ColliderFilter8];

    /// <summary>Restores local size and reflects the saved mask, without creating components on selection.</summary>
    private void RefreshCollider(ForgeSceneEntity? entity)
    {
        ColliderPanel.IsEnabled = entity is not null && !_fixedObjects.Contains(entity.Id);
        var shape = entity is null ? null : SceneBox2D.Read(entity);
        var path = entity is null ? null : SceneSpriteAnimation.EditorSprite(entity);
        var image = path is null ? null : GetSpriteBitmap(path);
        var pixels=SceneSpriteRegion.Pixels(image,entity is null?null:SceneSpriteRegion.Displayed(entity));
        var basis = SpritePreviewGeometry.BaseSize(pixels);
        ColliderW.Text = (shape?.Width ?? basis.Width).ToString("G", CultureInfo.CurrentCulture);
        ColliderH.Text = (shape?.Height ?? basis.Height).ToString("G", CultureInfo.CurrentCulture);
        ColliderOffsetX.Text = (shape?.OffsetX ?? 0).ToString("G", CultureInfo.CurrentCulture);
        ColliderOffsetY.Text = (shape?.OffsetY ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyPlatformInput.IsChecked = shape?.Platformer ?? false;
        BodyJumpInput.Text = (shape?.JumpSpeed ?? 6).ToString("G", CultureInfo.CurrentCulture);
        BodyLockInput.IsChecked = shape?.FixedRotation ?? false;
        BodyDensityInput.Text = (shape?.Density ?? 1).ToString("G", CultureInfo.CurrentCulture);
        BodyFrictionInput.Text = (shape?.Friction ?? 0.4).ToString("G", CultureInfo.CurrentCulture);
        BodyBounceInput.Text = (shape?.Bounce ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyGravityInput.Text = (shape?.Gravity ?? 1).ToString("G", CultureInfo.CurrentCulture);
        BodyLinearDampingInput.Text = (shape?.LinearDamping ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyAngularDampingInput.Text = (shape?.AngularDamping ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyInitialVelocityXInput.Text = (shape?.InitialVelocityX ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyInitialVelocityYInput.Text = (shape?.InitialVelocityY ?? 0).ToString("G", CultureInfo.CurrentCulture);
        BodyInitialAngularVelocityInput.Text = (shape?.InitialAngularVelocity ?? 0).ToString("G", CultureInfo.CurrentCulture);
        TriggerActionChoice.SelectedIndex = shape?.TriggerAction ?? 0;
        CheckpointPreserveHealth.IsChecked = shape?.PreserveCheckpointHealth ?? false;
        TriggerAmountInput.Text = (shape?.TriggerAmount ?? 25).ToString(CultureInfo.InvariantCulture);
        _portalTarget = shape?.TargetScene;
        PortalTargetStatus.Text = EditorLocalization.Get(_portalTarget.HasValue ? "PortalTargetSet" : "PortalTargetMissing");
        OneWayInput.IsChecked = shape?.OneWay ?? false;
        MovingPlatform.IsChecked = shape?.Moving ?? false;
        TravelXInput.Text = (shape is { Moving: true } route ? route.TravelX : 100).ToString("G", CultureInfo.CurrentCulture);
        TravelYInput.Text = (shape?.TravelY ?? 0).ToString("G", CultureInfo.CurrentCulture);
        TravelTimeInput.Text = (shape?.TravelSeconds ?? 2).ToString("G", CultureInfo.CurrentCulture);
        ColliderDynamic.IsChecked = shape?.Dynamic ?? false;
        ColliderTrigger.IsChecked = shape?.IsTrigger ?? false;
        RefreshTriggerFields();
        ColliderLayerChoice.SelectedIndex = (shape?.Layer ?? 1) - 1;
        var toggles = CollisionFilters();
        for (int i = 0; i < toggles.Length; i++)
            toggles[i].IsChecked = ((shape?.CollidesWith ?? 255) & (1 << i)) != 0;
        MaskSizeChoice.SelectedIndex = shape?.Mask?.Length switch { 256 => 0, 4096 => 2, 16384 => 3, _ => 1 };
        ColliderState.Text = EditorLocalization.Get(shape is null ? "NoCollider" : shape.Value.Mask is null ? "BoxShape" : "MaskShape");
        ColliderRemove.IsEnabled = shape.HasValue;
        ColliderAuto.IsEnabled = pixels.HasValue;
        RefreshColliderFitSprite(entity, shape, pixels.HasValue);
    }

    /// <summary>Shows only the settings used by the selected gameplay action.</summary>
    private void OnTriggerActionChanged(object? sender, SelectionChangedEventArgs args) => RefreshTriggerFields();

    /// <summary>Hides gameplay fields when the collider trigger is turned off.</summary>
    private void OnTriggerModeChanged(object? sender, RoutedEventArgs args) => RefreshTriggerFields();

    /// <summary>Supports initialization and selection changes without modifying the authored collider.</summary>
    private void RefreshTriggerFields()
    {
        if (TriggerAmountPanel is null || PortalTargetPanel is null || CheckpointPreserveHealth is null || ColliderTrigger is null || TriggerActionChoice is null) return;
        bool active = ColliderTrigger.IsChecked == true;
        TriggerAmountPanel.IsVisible = active && TriggerActionChoice.SelectedIndex is 4 or 5;
        CheckpointPreserveHealth.IsVisible = active && TriggerActionChoice.SelectedIndex == 6;
        PortalTargetPanel.IsVisible = active && TriggerActionChoice.SelectedIndex == 7;
    }

    /// <summary>Parses both decimal separators, rejecting infinities and out-of-range values.</summary>
    private static bool BoxDimension(string? input, out double value) =>
        double.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint,
            CultureInfo.InvariantCulture, out value) && value is >= 0.1 and <= 20000;

    /// <summary>Allows signed local centers with either decimal separator.</summary>
    private static bool BoxOffset(string? input, out double value) =>
        double.TryParse(input?.Trim().Replace(',', '.'), NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign,
            CultureInfo.InvariantCulture, out value) && value is >= -10000 and <= 10000;

    /// <summary>Commits a shape only after the user applies the edit.</summary>
    private async void OnColliderClick(object? sender, RoutedEventArgs args)
    {
        if (_currentScene is not { } scene || _dragEntityId.HasValue || _selectedEntityId is not Guid id ||
            ProtectedSelection()) return;
        var entity = scene.Entities.FirstOrDefault(e => e.Id == id);
        if (entity is null) return;
        SceneBox2D? next = null;
        if (sender != ColliderRemove)
        {
            if (!BoxDimension(ColliderW.Text, out var width) || !BoxDimension(ColliderH.Text, out var height))
            {
                SetStatus(EditorLocalization.Get("BoxRange"));
                return;
            }
            if (!BoxOffset(ColliderOffsetX.Text, out var offsetX) || !BoxOffset(ColliderOffsetY.Text, out var offsetY) ||
                ColliderLayerChoice.SelectedIndex is < 0 or > 7)
            {
                SetStatus(EditorLocalization.Get("ColliderSettingsRange"));
                return;
            }
            int layer = ColliderLayerChoice.SelectedIndex + 1, filter = 0;
            var toggles = CollisionFilters();
            for (int i = 0; i < toggles.Length; i++)
                if (toggles[i].IsChecked == true) filter |= 1 << i;
            bool trigger = ColliderTrigger.IsChecked == true;
            bool dynamicBody = ColliderDynamic.IsChecked == true;
            int action = trigger ? Math.Max(0, TriggerActionChoice.SelectedIndex) : 0;
            bool preserveHealth = action == 6 && CheckpointPreserveHealth.IsChecked == true;
            int amount = 25;
            var target = action == 7 ? _portalTarget : null;
            if (action == 7 && (!target.HasValue || target == scene.SceneId))
            {
                SetStatus(EditorLocalization.Get("PortalTargetMissing"));
                return;
            }
            if (action is 4 or 5 && (!int.TryParse(TriggerAmountInput.Text, NumberStyles.None,
                    CultureInfo.InvariantCulture, out amount) || amount is < 1 or > 100))
            {
                SetStatus(EditorLocalization.Get("HealthAmountRange"));
                return;
            }
            double dx = 0, dy = 0, seconds = 2;
            if (MovingPlatform.IsChecked == true)
            {
                if (trigger || dynamicBody)
                {
                    SetStatus(EditorLocalization.Get("RouteConflict"));
                    return;
                }
                if (!BoxOffset(TravelXInput.Text, out dx) || !BoxOffset(TravelYInput.Text, out dy) ||
                    !BoxOffset(TravelTimeInput.Text, out seconds) || !SceneBox2D.ValidRoute(dx, dy, seconds))
                {
                    SetStatus(EditorLocalization.Get("RouteRange"));
                    return;
                }
            }
            if (trigger && dynamicBody)
            {
                SetStatus(EditorLocalization.Get("DynamicTriggerConflict"));
                return;
            }
            // Read the draft before opening a modal mask editor.
            double ReadBody(TextBox field, double fallback) => dynamicBody
                ? BoxOffset(field.Text, out var value) ? value : double.NaN
                : fallback;
            double density = ReadBody(BodyDensityInput, 1);
            double friction = ReadBody(BodyFrictionInput, 0.4);
            double bounce = ReadBody(BodyBounceInput, 0);
            double jumpSpeed = ReadBody(BodyJumpInput, 6);
            if (!(jumpSpeed is >= 0.1 and <= 30))
            {
                SetStatus(EditorLocalization.Get("JumpRange"));
                return;
            }
            double gravity = ReadBody(BodyGravityInput, 1);
            if (!(density is >= 0.01 and <= 1000 &&
                  friction is >= 0 and <= 10 &&
                  bounce is >= 0 and <= 1 &&
                  gravity is >= -100 and <= 100))
            {
                SetStatus(EditorLocalization.Get("BodyRange"));
                return;
            }
            double linearDamping = ReadBody(BodyLinearDampingInput, 0);
            double angularDamping = ReadBody(BodyAngularDampingInput, 0);
            double velocityX = ReadBody(BodyInitialVelocityXInput, 0);
            double velocityY = ReadBody(BodyInitialVelocityYInput, 0);
            double angularVelocity = ReadBody(BodyInitialAngularVelocityInput, 0);
            if (!(linearDamping is >= 0 and <= 100 && angularDamping is >= 0 and <= 100 &&
                velocityX is >= -10000 and <= 10000 && velocityY is >= -10000 and <= 10000 &&
                angularVelocity is >= -10000 and <= 10000) ||
                (dynamicBody && BodyLockInput.IsChecked == true && angularVelocity != 0))
            {
                SetStatus(EditorLocalization.Get("BodyMotionRange"));
                return;
            }
            var mask = SceneBox2D.Read(entity)?.Mask;
            bool oneWay = OneWayInput.IsChecked == true;
            if (oneWay && (trigger || dynamicBody || MovingPlatform.IsChecked == true ||
                sender == ColliderAuto || sender == ColliderPaint || (mask != null && sender != ColliderRect) ||
                ForgeSceneTransform2D.Read(entity).RotationDegrees % 360 != 0))
            {
                SetStatus(EditorLocalization.Get("OneWayHelp"));
                return;
            }
            int resolution = 16 << Math.Clamp(MaskSizeChoice.SelectedIndex, 0, 3);
            if (mask != null) mask = SceneBox2D.ResizeMask(mask, resolution);
            if (sender == ColliderAuto || sender == ColliderPaint)
            {
                var path = SceneSpriteAnimation.EditorSprite(entity);
                var bitmap = path is null ? null : GetSpriteBitmap(path);
                var region=SceneSpriteRegion.Displayed(entity);
                if(!SceneSpriteRegion.Pixels(bitmap,region).HasValue) bitmap=null;
                try { mask = await EditMask(bitmap, mask, sender == ColliderAuto, width / height, resolution, SceneAnimationLibrary.AllFrames(entity),region,SceneAnimationLibrary.AllVisualFrames(entity)); }
                catch (Exception ex) { ReportError(EditorLocalization.Get("MaskShape"), ex); return; }
                if (mask is null || !ReferenceEquals(scene, _currentScene) || id != _selectedEntityId) return;
            }
            if (sender == ColliderRect) mask = null;
            next = new SceneBox2D(width, height, mask, offsetX, offsetY, layer, filter, trigger, dynamicBody, density, friction, bounce, gravity, dynamicBody && BodyLockInput.IsChecked == true,
                dynamicBody && BodyPlatformInput.IsChecked == true, jumpSpeed, dx, dy, seconds, oneWay, action, amount, target, linearDamping, angularDamping, velocityX, velocityY, angularVelocity, preserveHealth);
        }
        if (ProtectedSelection() || SceneBox2D.Read(entity) == next) return;
        if(next is {IsTrigger:true}&&SceneTriggerZone2D.Read(entity).HasValue)
        {SetStatus(EditorLocalization.Get("TriggerZoneConflict"),warning:true);return;}
        RememberScene();
        var updated = SceneDistanceJoint2D.Prune(scene.Entities.Select(e => e.Id == id ? SceneBox2D.Write(e, next) : e).ToArray());
        var retired = scene.Entities.Count(e => SceneDistanceJoint2D.Read(e).HasValue) -
            updated.Count(e => SceneDistanceJoint2D.Read(e).HasValue);
        _currentScene = scene with { Entities = updated };
        RefreshHierarchy(id);
        SetStatus(retired > 0 ? EditorLocalization.Format("JointColliderRetired",retired) : EditorLocalization.Get("ShapeSaved"));
    }

#if FORGE_EDITOR_TEST
    private bool _previousColliderOverlayCopy;
#endif

    /// <summary>Draws the same oriented pieces used by the movement solver.</summary>
    private void DrawCollider(ForgeSceneEntity entity, ForgeTransform2D transform, bool selected)
    {
        // Scene admission and authored collider writes validate masks independently of editor overlays.
        // Do not decode a potentially large JSON mask when its outline is not being drawn.
        if (!selected && ShowBoxes.IsChecked != true) return;
        if (SceneBox2D.Read(entity) is not { } shape) return;
        var center = (shape with { Mask = null }).Parts(transform)[0];
        string mask=shape.Mask??"1";
#if FORGE_EDITOR_TEST
        var outline=_previousColliderOverlayCopy?new MaskSurface(mask.ToCharArray(),false,shape.IsTrigger):new MaskSurface(mask,shape.IsTrigger);
#else
        var outline=new MaskSurface(mask,shape.IsTrigger);
#endif
        outline.Width=2*center.HalfX*_cameraZoom;
        outline.Height=2*center.HalfY*_cameraZoom;
        outline.RenderTransform=new RotateTransform(transform.RotationDegrees);
        outline.RenderTransformOrigin=new RelativePoint(0.5,0.5,RelativeUnit.Relative);
        Canvas.SetLeft(outline, SceneCanvas.Bounds.Width / 2 + _cameraOffset.X + center.Center.X * _cameraZoom - outline.Width / 2);
        Canvas.SetTop(outline, SceneCanvas.Bounds.Height / 2 + _cameraOffset.Y + center.Center.Y * _cameraZoom - outline.Height / 2);
        SceneCanvas.Children.Add(outline);
    }

    /// <summary>Reports runtime trigger transitions in the localized output panel, without editing the scene.</summary>
    private void LogTriggerEvents(EngineRuntimeService runtime, uint steps)
    {
        var (events, dropped) = runtime.DrainTriggerEvents();
        _runtimePreview?.RecordTriggerTimeline(events, dropped, runtime.CompletedFixedTicks, steps);
        foreach (var transition in events)
        {
            var name = _currentScene?.Entities.FirstOrDefault(e => e.Id == transition.Other)?.Name
                ?? transition.Other.ToString();
            Log(EditorLocalization.Format(transition.Entered ? "TriggerEnter" : "TriggerExit", name));
        }
        if (dropped > 0) Log(EditorLocalization.Format("TriggerOverflow", dropped));
    }

    /// <summary>Changes only the visibility of unselected collider outlines.</summary>
    private void OnShowBoxes(object? sender, RoutedEventArgs args) => RenderScene();

    /// <summary>Fills only cells connected by an edge. Mark on enqueue to visit each cell once.</summary>
    internal static bool FloodMask(char[] cells, int x, int y, bool erase)
    {
        int n = (int)Math.Sqrt(cells.Length);
        int start = y * n + x;
        char value = erase ? '0' : '1';
        if (cells[start] == value) return false;
        var queue = new Queue<int>();
        // Schedule an unfilled neighbor.
        void Visit(int index)
        {
            if (cells[index] == value) return;
            cells[index] = value;
            queue.Enqueue(index);
        }
        Visit(start);
        while (queue.TryDequeue(out int i))
        {
            if (i % n > 0) Visit(i - 1);
            if (i % n < n - 1) Visit(i + 1);
            if (i >= n) Visit(i - n);
            if (i + n < cells.Length) Visit(i + n);
        }
        return true;
    }

    /// <summary>Stamps an inclusive drag box or an inscribed ellipse using cell centers.</summary>
    internal static void StampRegion(char[] cells, int ax, int ay, int bx, int by, bool ellipse, bool erase)
    {
        int n = (int)Math.Sqrt(cells.Length);
        double width = Math.Abs(ax - bx) + 1, height = Math.Abs(ay - by) + 1;
        for (int y = Math.Min(ay, by); y <= Math.Max(ay, by); y++)
        for (int x = Math.Min(ax, bx); x <= Math.Max(ax, bx); x++)
        {
            double dx = (2 * x - ax - bx) / width, dy = (2 * y - ay - by) / height;
            if (!ellipse || dx * dx + dy * dy <= 1)
                cells[y * n + x] = erase ? '0' : '1';
        }
    }

    /// <summary>Clips round strokes to the selected resolution without wrapping across rows.</summary>
    internal static void PaintDisk(char[] cells, int x, int y, int radius, bool erase)
    {
        int n = (int)Math.Sqrt(cells.Length);
        for (int j = Math.Max(0, y - radius); j <= Math.Min(n - 1, y + radius); j++)
        for (int i = Math.Max(0, x - radius); i <= Math.Min(n - 1, x + radius); i++)
            if ((i - x) * (i - x) + (j - y) * (j - y) <= radius * radius)
                cells[j * n + i] = erase ? '0' : '1';
    }

    /// <summary>Rasterizes a closed contour by even-odd crossings through cell centers.</summary>
    internal static void StampPolygon(char[] cells, IReadOnlyList<Point> vertices, bool erase)
    {
        int n = (int)Math.Sqrt(cells.Length);
        if (vertices.Count < 3) return;
        for (int y = 0; y < n; y++)
        for (int x = 0; x < n; x++)
        {
            bool inside = false;
            var a = vertices[^1];
            foreach (var b in vertices)
            {
                if ((a.Y > y + 0.5) != (b.Y > y + 0.5) &&
                    x + 0.5 < a.X + (b.X - a.X) * (y + 0.5 - a.Y) / (b.Y - a.Y))
                    inside = !inside;
                a = b;
            }
            if (inside) cells[y * n + x] = erase ? '0' : '1';
        }
    }

    /// <summary>Edits a private mask over the sprite. Closing or cancelling discards the draft.</summary>
    private async Task<string?> EditMask(Bitmap? bitmap, string? original, bool auto, double ratio, int n = SceneBox2D.Side, string[]? animationFrames = null,TileSourceRect? region=null,SpriteFrameReference[]? visualFrames=null)
    {
        var cells = (original ?? new string('0', n * n)).ToCharArray();
        var dialog = new Window
        {
            Title = EditorLocalization.Get("MaskShape") + $" · {n} × {n}", Width = 1000, Height = 720, MinWidth=680, MinHeight=430,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var status=new TextBlock{Name="StudioMaskCount",TextWrapping=TextWrapping.Wrap};
        var generation=new StackPanel{Spacing=5};
        var panel = new StackPanel { Spacing = 8 };
        bool painting = false, clearing = false;
        var board = new Canvas { Width = 448 * Math.Min(1, ratio), Height = 448 * Math.Min(1, 1 / ratio),
            Background = new SolidColorBrush(Color.Parse("#171B27")), HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center };
        double cw = board.Width / n, ch = board.Height / n;
        if (bitmap != null) board.Children.Add(new Image { Source = SceneSpriteRegion.Image(bitmap,region), Width = board.Width, Height = board.Height,
            Stretch = Stretch.Fill, IsHitTestVisible = false });
        var surface = new MaskSurface(cells, true) { Width = board.Width, Height = board.Height };
        board.Children.Add(surface);
        var brush = new ComboBox { ItemsSource = new[] { "1", "3", "5", "9", "15" }, SelectedIndex = 0, Width = 68 };
        var threshold = new Slider { Minimum = 1, Maximum = 255, Value = 64, Width = 125 };
        var tools = new WrapPanel();
        var generationTools=tools; var editTools=new WrapPanel(); var historyTools=new WrapPanel();
        var apply = new Button { Name = "CommitMask", Content = EditorLocalization.Get("MaskApply") };
        var erase = new CheckBox { Content = EditorLocalization.Get("Eraser") };
        var process = new Button { Content = EditorLocalization.Get("MaskProcess"), Name = "ProcessMask" };
        var readyPresets=new Button{Name="OpenReadyMaskShelf",Content=EditorLocalization.Get("ReadyMaskOpen"),Margin=new Thickness(2)};
        bool readyPresetBusy=false;
        var vertices = new List<Point>();
        var overlay = new Canvas { Width = board.Width, Height = board.Height, IsHitTestVisible = false };
        board.Children.Add(overlay);
        var mode = new ComboBox
        {
            Name = "MaskTool", Width = 165, Margin = new Thickness(0, 0, 8, 0),
            ItemsSource = new[] { "MaskBrush", "PolygonTool", "MaskBucket", "MaskRect", "MaskEllipse" }
                .Select(key => EditorLocalization.Get(key)).ToArray()
        };
        mode.SelectedIndex = 0;
        var finish = new Button { Margin = new Thickness(0, 0, 8, 0), Content = EditorLocalization.Get("CloseContour"), IsEnabled = false };
        var history = new List<char[]>();
        var redo = new Stack<char[]>();
        // Keep the draft undo stack bounded, with one snapshot per stroke.
        void SaveStroke()
        {
            redo.Clear();
            if (history.Count >= 64) history.RemoveAt(0);
            history.Add((char[])cells.Clone());
        }
        // Refresh the overlay after a bulk edit.
        void Refresh()
        {
            surface.Cells = cells;
            surface.InvalidateVisual();
            apply.IsEnabled = cells.Contains('1') && vertices.Count == 0;
            if(!painting)status.Text=EditorLocalization.Format("StudioMaskCount",cells.Count(cell=>cell=='1'),cells.Length);
            readyPresets.IsEnabled=!readyPresetBusy&&!painting&&vertices.Count==0;
        }
        // Show the pending contour above the mask without committing intermediate points.
        void RedrawContour()
        {
            overlay.Children.Clear();
            for (int i = 0; i < vertices.Count; i++)
            {
                var a = new Point(vertices[i].X * cw, vertices[i].Y * ch);
                var next = vertices[(i + 1) % vertices.Count];
                overlay.Children.Add(new Avalonia.Controls.Shapes.Line
                {
                    StartPoint = a, EndPoint = new Point(next.X * cw, next.Y * ch),
                    Stroke = Brushes.Orange, StrokeThickness = 2
                });
                var dot = new Border { Background = Brushes.White, Width = 6, Height = 6 };
                Canvas.SetLeft(dot, a.X - 3);
                Canvas.SetTop(dot, a.Y - 3);
                overlay.Children.Add(dot);
            }
            process.IsEnabled = vertices.Count == 0;
            finish.IsEnabled = vertices.Count >= 3;
            apply.IsEnabled = vertices.Count == 0 && cells.Contains('1');
            readyPresets.IsEnabled=!readyPresetBusy&&!painting&&vertices.Count==0;
        }
        mode.SelectionChanged += (_, _) =>
        {
            vertices.Clear();
            brush.IsEnabled = mode.SelectedIndex == 0;
            RedrawContour();
        };
        finish.Click += (_, _) =>
        {
            SaveStroke();
            StampPolygon(cells, vertices, erase.IsChecked == true);
            vertices.Clear();
            RedrawContour();
            Refresh();
        };
        // Add an action to the compact tools row.
        Button Tool(string key, Action action)
        {
            var button = new Button { Name = key, Content = EditorLocalization.Get(key), Margin = new Thickness(2) };
            button.Click += (_, _) => action();
            tools.Children.Add(button);
            return button;
        }
        Tool("AutoShape", () =>
        {
            if (bitmap is null) return;
            try { var mask = SceneBox2D.FromAlpha(bitmap, (int)threshold.Value, n,region); SaveStroke(); cells = mask.ToCharArray(); Refresh(); }
            catch (Exception ex) { ReportError(EditorLocalization.Get("MaskShape"), ex); }
        }).IsEnabled = bitmap is not null;
        // A static collider can enclose every authored pose, or retain only cells present in every pose.
        // Generate the complete draft before replacing it: a missing/oversized frame preserves undo history.
        visualFrames??=animationFrames?.Select(path=>new SpriteFrameReference(path)).ToArray();
        if (visualFrames is { Length: > 1 } && visualFrames.Distinct().Skip(1).Any())
        {
            void GenerateAnimationMask(bool intersection)
            {
                try
                {
                    var mask = SceneBox2D.FromAnimationAlpha(visualFrames, LoadSpriteBitmap, (int)threshold.Value, n, intersection);
                    SaveStroke(); cells = mask.ToCharArray(); Refresh();
                }
                catch (Exception ex) { ReportError(EditorLocalization.Get("MaskAnimationError"), ex); }
            }
            Tool("MaskAnimationUnion", () => GenerateAnimationMask(false));
            Tool("MaskAnimationIntersection", () => GenerateAnimationMask(true));
            generation.Children.Add(new TextBlock { Text = EditorLocalization.Get("MaskAnimationHelp"), TextWrapping = TextWrapping.Wrap, FontSize = 11 });
        }
        tools=editTools;
        Tool("ClearShape", () => { SaveStroke(); Array.Fill(cells, '0'); Refresh(); });
        Tool("FillShape", () => { SaveStroke(); Array.Fill(cells, '1'); Refresh(); });
        editTools.Children.Add(readyPresets);
        readyPresets.Click += async (_, _) =>
        {
            if(painting||vertices.Count!=0||readyPresetBusy||!dialog.IsVisible)return;
            var before=(char[])cells.Clone();readyPresetBusy=true;readyPresets.IsEnabled=false;
            try
            {
                var choice=await new ReadyMaskShelfWindow(before,ratio).ShowDialog<string?>(dialog);
                if(choice is null||!dialog.IsVisible||painting||vertices.Count!=0||
                    !cells.SequenceEqual(before)||choice.Length!=cells.Length||
                    choice.Any(c=>c is not ('0' or '1'))||choice.SequenceEqual(cells))return;
                SaveStroke();cells=choice.ToCharArray();Refresh();
            }
            catch(Exception ex){ReportError(EditorLocalization.Get("ReadyMaskTitle"),ex);}
            finally{readyPresetBusy=false;readyPresets.IsEnabled=dialog.IsVisible&&!painting&&vertices.Count==0;}
        };
        // Polygon points are provisional until the contour is closed.
        void UndoStroke()
        {
            if (vertices.Count > 0) { vertices.RemoveAt(vertices.Count - 1); RedrawContour(); return; }
            if (history.Count == 0) return;
            redo.Push(cells);
            cells = history[^1];
            history.RemoveAt(history.Count - 1);
            Refresh();
        }
        // Restore an entire operation without clearing the remaining redo stack.
        void RedoStroke()
        {
            if (vertices.Count > 0 || redo.Count == 0) return;
            history.Add(cells);
            cells = redo.Pop();
            Refresh();
        }
        tools=historyTools;
        Tool("UndoStroke", UndoStroke);
        Tool("RedoStroke", RedoStroke);
        var controls = new WrapPanel();
        controls.Children.Add(new TextBlock { Text = EditorLocalization.Get("AlphaThreshold"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        controls.Children.Add(threshold);
        generation.Children.Insert(0,controls);
        generation.Children.Add(generationTools);
        var shapeRow = new WrapPanel();
        shapeRow.Children.Add(mode);
        shapeRow.Children.Add(finish);
        shapeRow.Children.Add(new TextBlock { Text = EditorLocalization.Get("BrushWidth"), VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center });
        shapeRow.Children.Add(brush);
        shapeRow.Children.Add(erase);
        var operations = new ContextMenu();
        foreach (var operation in Enum.GetValues<MaskOperation>())
        {
            var item = new MenuItem { Header = EditorLocalization.Get(operation.ToString()) };
            item.Click += (_, _) =>
            {
                var next = MaskOperations.Apply(cells, operation);
                if (next.SequenceEqual(cells)) return;
                SaveStroke();
                cells = next;
                Refresh();
            };
            operations.Items.Add(item);
        }
        process.Click += (_, _) => operations.Open(process);
        editTools.Children.Add(process);
        panel.Children.Add(StudioDialog.Section(EditorLocalization.Get("StudioMaskShapeTools"),shapeRow));
        panel.Children.Add(StudioDialog.Section(EditorLocalization.Get("StudioMaskGeneration"),generation));
        panel.Children.Add(StudioDialog.Section(EditorLocalization.Get("MaskProcess"),editTools));
        panel.Children.Add(StudioDialog.Section(EditorLocalization.Get("StudioMaskHistory"),historyTools));
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        layout.Children.Add(StudioAssetCatalog.Surface(new TextBlock{
            Text=EditorLocalization.Get("StudioMaskPaintHelp"),TextWrapping=TextWrapping.Wrap}));
        var work=new Grid{ColumnDefinitions=new("*,6,320"),ColumnSpacing=6};
        work.ColumnDefinitions[0].MinWidth=215;work.ColumnDefinitions[2].MinWidth=260;
        // The logical canvas retains its original cell coordinates; only its display size adapts.
        var view=new Viewbox{Stretch=Stretch.Uniform,Child=board};
        work.Children.Add(StudioAssetCatalog.Surface(view));var divider=StudioDialog.Divider(work,1,0,"StudioMaskDivider");
        var inspector=new ScrollViewer{Name="StudioMaskInspector",Content=panel};
        Grid.SetColumn(inspector,2);work.Children.Add(inspector);Grid.SetRow(work,1);layout.Children.Add(work);
        var focus=StudioPaneFocus.Create(dialog,work,divider,inspector,"StudioMaskFocus",()=>!painting);
        apply.Classes.Add("primary");
        var cancel = new Button { Content = EditorLocalization.Get("CloseMask") };
        var actions=new StackPanel{Orientation=Avalonia.Layout.Orientation.Horizontal,Spacing=8,Children={focus,cancel,apply}};
        var footer=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=10,Children={status}};
        Grid.SetColumn(actions,1);footer.Children.Add(actions);Grid.SetRow(footer,2);layout.Children.Add(footer);
        dialog.Content=layout;
        string? result = null;
        cancel.Click += (_, _) => dialog.Close();
        apply.Click += (_, _) => { result = new string(cells); dialog.Close(); };
        char[]? baseline = null;
        int anchorX = 0, anchorY = 0;
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) dialog.Close();
            else if (painting) return;
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z) UndoStroke();
            else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Y) RedoStroke();
            else return;
            e.Handled = true;
        };
        int lastX = -1, lastY = -1;
        // Interpolate fast mouse motions to avoid gaps in a stroke.
        void Paint(Point at)
        {
            int x = Math.Clamp((int)(at.X / cw), 0, n - 1), y = Math.Clamp((int)(at.Y / ch), 0, n - 1);
            if (baseline != null)
            {
                baseline.CopyTo(cells, 0);
                StampRegion(cells, anchorX, anchorY, x, y, mode.SelectedIndex == 4, clearing);
                Refresh();
                return;
            }
            if (lastX < 0) { lastX = x; lastY = y; }
            int steps = Math.Max(1, Math.Max(Math.Abs(x - lastX), Math.Abs(y - lastY)));
            for (int j = 1; j <= steps; j++)
            {
                int cy = (int)Math.Round(lastY + (y - lastY) * (double)j / steps);
                int cx = (int)Math.Round(lastX + (x - lastX) * (double)j / steps);
                int radius = brush.SelectedIndex switch { 1 => 1, 2 => 2, 3 => 4, 4 => 7, _ => 0 };
                PaintDisk(cells, cx, cy, radius, clearing);
            }
            surface.InvalidateVisual();
            lastX = x; lastY = y;
            apply.IsEnabled = cells.Contains('1') && vertices.Count == 0;
        }
        board.PointerPressed += (_, e) =>
        {
            if (painting) return;
            if (mode.SelectedIndex == 1)
            {
                var at = e.GetPosition(board);
                if (e.GetCurrentPoint(board).Properties.IsRightButtonPressed)
                {
                    if (vertices.Count > 0) vertices.RemoveAt(vertices.Count - 1);
                }
                else if (vertices.Count < 256) vertices.Add(new Point(at.X / cw, at.Y / ch));
                RedrawContour();
                return;
            }
            var point = e.GetPosition(board);
            anchorX = Math.Clamp((int)(point.X / cw), 0, n - 1);
            anchorY = Math.Clamp((int)(point.Y / ch), 0, n - 1);
            clearing = erase.IsChecked == true || e.GetCurrentPoint(board).Properties.IsRightButtonPressed;
            if (mode.SelectedIndex == 2)
            {
                if (cells[anchorY * n + anchorX] == (clearing ? '0' : '1')) return;
                SaveStroke();
                FloodMask(cells, anchorX, anchorY, clearing);
                Refresh();
                return;
            }
            SaveStroke();
            baseline = mode.SelectedIndex >= 3 ? history[^1] : null;
            lastX = -1; painting = true;
            readyPresets.IsEnabled=false;
            e.Pointer.Capture(board);
            Paint(e.GetPosition(board));
        };
        board.PointerMoved += (_, e) => { if (painting) Paint(e.GetPosition(board)); };
        board.PointerReleased += (_, e) =>
        {
            if (!painting) return;
            Paint(e.GetPosition(board));
            painting = false;
            baseline = null;
            e.Pointer.Capture(null);
            Refresh();
        };
        board.PointerCaptureLost += (_, _) => { if(painting){painting=false;baseline=null;Refresh();} };
        if (auto && bitmap != null) { SaveStroke(); cells = SceneBox2D.FromAlpha(bitmap, 64, n).ToCharArray(); }
        Refresh();
        await dialog.ShowDialog(this);
        return result;
    }
}
