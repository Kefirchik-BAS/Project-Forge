using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Single undoable authoring edit; the dialog never changes the scene or starts the solver.</summary>
internal sealed class DistanceJointWindow : Window
{
    internal sealed record Result(SceneDistanceJoint2D? Value);
    private sealed record Choice(Guid Id, string Name) { public override string ToString() => Name; }

    /// <summary>Edits one joint, selecting only compatible scene-local bodies. Catalog presets fix the joint kind and require an explicit new target.</summary>
    internal DistanceJointWindow(ForgeSceneEntity source, ForgeSceneEntity[] entities, bool? presetSpring = null)
    {
        Title = T("JointHeader") + " · " + source.Name;
        Width = 470; Height = 670; MinWidth = 390; MinHeight = 440;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var current = SceneDistanceJoint2D.Read(source);
        var targets = entities.Where(e => SceneDistanceJoint2D.Compatible(source,e))
            .Select(e => new Choice(e.Id,e.Name + " (" + e.Id.ToString("N")[..8] + ")" + (e.Enabled ? "" : " · " + T("JointDisabled")))).ToArray();
        var selected = current?.Target;
        var selector = new ComboBox { Name = "JointTarget", ItemsSource = targets, HorizontalAlignment = HorizontalAlignment.Stretch,
            SelectedIndex = selected.HasValue ? Array.FindIndex(targets, c => c.Id == selected) :
                presetSpring is null && targets.Length > 0 ? 0 : -1 };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        body.Children.Add(Label(T("JointTargetLabel"))); body.Children.Add(selector);
        var ax = Input("JointAnchorX",current?.AnchorX ?? 0); var ay = Input("JointAnchorY",current?.AnchorY ?? 0);
        var bx = Input("JointTargetX",current?.TargetAnchorX ?? 0); var by = Input("JointTargetY",current?.TargetAnchorY ?? 0);
        body.Children.Add(Label(T("JointAnchor"))); body.Children.Add(Pair(ax,ay));
        body.Children.Add(Label(T("JointTargetAnchor"))); body.Children.Add(Pair(bx,by));
        var length = Input("JointLength",current?.Length ?? InitialLength());
        body.Children.Add(Label(T("JointLengthLabel"))); body.Children.Add(length);
        var fit = new Button { Content = T("JointUseDistance"), Name = "JointUseDistance", IsEnabled = selector.SelectedItem is Choice };
        fit.Click += (_, _) =>
        {
            if (selector.SelectedItem is Choice choice && Read(ax,out var x) && Read(ay,out var y) &&
                Read(bx,out var tx) && Read(by,out var ty))
            {
                var a = Anchor(ForgeSceneTransform2D.Read(source),x,y);
                var b = Anchor(ForgeSceneTransform2D.Read(entities.Single(e => e.Id == choice.Id)),tx,ty);
                length.Text = Math.Clamp(Math.Sqrt(Math.Pow(b.X-a.X,2)+Math.Pow(b.Y-a.Y,2)),1,50000)
                    .ToString("0.###",CultureInfo.InvariantCulture);
            }
        };
        body.Children.Add(fit);
        var spring = new CheckBox { Content = T("JointSpring"), Name = "JointSpring",
            IsChecked = presetSpring ?? current?.Spring ?? false, IsEnabled = presetSpring is null };
        var hertz = Input("JointHertz",current?.Hertz ?? 4); var damping = Input("JointDamping",current?.Damping ?? .7);
        body.Children.Add(spring);
        // Rigid presets cannot change dormant spring tuning; retain it exactly for future inspector use.
        if (presetSpring != false)
        { body.Children.Add(Label(T("JointSpringSettings"))); body.Children.Add(Pair(hertz,damping)); }
        var collision = new CheckBox { Content = T("JointCollide"), Name = "JointCollide", IsChecked = current?.CollideConnected ?? false };
        body.Children.Add(collision); body.Children.Add(Label(T("JointHelp")));
        var status = Label(targets.Length == 0 ? T("JointNoTargets") :
            selector.SelectedItem is null ? T("PresetJointSelectTarget") : ""); status.Foreground = Brushes.Gold; body.Children.Add(status);
        var buttons = new WrapPanel { Orientation = Orientation.Horizontal };
        var apply = new Button { Name = "JointApply", Content = T("JointApply"), IsEnabled = selector.SelectedItem is Choice, Margin = new Thickness(0,0,6,6) };
        /// <summary>Clear obsolete validation feedback when the author corrects a draft or chooses another target.</summary>
        void RefreshStatus()
        {
            apply.IsEnabled = fit.IsEnabled = selector.SelectedItem is Choice;
            status.Text = selector.SelectedItem is not null ? "" : T(targets.Length == 0 ? "JointNoTargets" : "PresetJointSelectTarget");
        }
        selector.SelectionChanged += (_, _) => RefreshStatus();
        foreach (var field in new[] { ax, ay, bx, by, length, hertz, damping })
            field.TextChanged += (_, _) => RefreshStatus();
        spring.IsCheckedChanged += (_, _) => RefreshStatus();
        collision.IsCheckedChanged += (_, _) => RefreshStatus();
        apply.Click += (_, _) =>
        {
            if (selector.SelectedItem is not Choice target || !Read(ax,out var x) || !Read(ay,out var y) ||
                !Read(bx,out var tx) || !Read(by,out var ty) || !Read(length,out var l))
            { status.Text = T("JointInvalid"); return; }
            double hz = current?.Hertz ?? 4, damp = current?.Damping ?? .7;
            if (presetSpring != false && (!Read(hertz,out hz) || !Read(damping,out damp)))
            { status.Text = T("JointInvalid"); return; }
            var value = new SceneDistanceJoint2D(target.Id,x,y,tx,ty,l,presetSpring ?? (spring.IsChecked == true),hz,damp,collision.IsChecked == true);
            if (!value.IsValid) { status.Text = T("JointInvalid"); return; }
            Close(new Result(value));
        };
        var remove = new Button { Content = T("JointRemove"), Name = "JointRemove", IsEnabled = presetSpring is null && current.HasValue, IsVisible = presetSpring is null, Margin = new Thickness(0,0,6,6) };
        remove.Click += (_, _) => { if (presetSpring is null && current.HasValue) Close(new Result(null)); };
        var cancel = new Button { Content = T("JointCancel"), Name = "JointCancel" };
        cancel.Click += (_, _) => Close(null);
        buttons.Children.Add(apply); buttons.Children.Add(remove); buttons.Children.Add(cancel); body.Children.Add(buttons);
        Content = new ScrollViewer { Content = body, VerticalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Auto };

        /// <summary>Uses the currently selected pair's origin distance for a sensible initial rest length.</summary>
        double InitialLength()
        {
            if (selector.SelectedItem is not Choice choice) return 100;
            var a = ForgeSceneTransform2D.Read(source); var b = ForgeSceneTransform2D.Read(entities.Single(e => e.Id == choice.Id));
            return Math.Clamp(Math.Sqrt(Math.Pow(b.PositionX-a.PositionX,2)+Math.Pow(b.PositionY-a.PositionY,2)),1,50000);
        }
    }

    /// <summary>Converts a body-origin-local unscaled anchor to the authored world coordinates.</summary>
    internal static Point Anchor(ForgeTransform2D pose, double x, double y)
    {
        double angle = (pose.RotationDegrees % 360) * Math.PI / 180;
        return new Point(pose.PositionX + x*Math.Cos(angle)-y*Math.Sin(angle),pose.PositionY + x*Math.Sin(angle)+y*Math.Cos(angle));
    }

    /// <summary>Parses either common decimal separator without accepting arbitrary text.</summary>
    private static bool Read(TextBox box,out double value) => double.TryParse(box.Text?.Trim().Replace(',','.'),NumberStyles.Float,
        CultureInfo.InvariantCulture,out value) && double.IsFinite(value);
    /// <summary>Sets a compact editable number field.</summary>
    private static TextBox Input(string name,double value) => new() { Name = name, Text = value.ToString("R",CultureInfo.InvariantCulture), MaxLength = 32 };
    /// <summary>Places two fields on an equal-width row.</summary>
    private static Grid Pair(Control first,Control second)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,*"), ColumnSpacing = 8 };
        grid.Children.Add(first); grid.Children.Add(second); Grid.SetColumn(second,1); return grid;
    }
    /// <summary>Wraps explanatory text in the property dialog.</summary>
    private static TextBlock Label(string text) => new() { Text = text, TextWrapping = TextWrapping.Wrap };
    /// <summary>Resolves the current editor language.</summary>
    private static string T(string key) => EditorLocalization.Get(key);
}
