using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Field = ProjectForge.Editor.InspectorTransformRules.Field;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Reuse the launcher selection and validation so a suggestion never creates files by itself.</summary>
    private void OnPickStarter(object? sender, RoutedEventArgs e)
    {
        if (_currentProject is not null || sender is not Button { Tag: string key }) return;
        var item = ProjectTemplateChoice.Items.OfType<ComboBoxItem>().FirstOrDefault(i => i.Name == key && i.IsEnabled);
        if (item is null) return;
        ProjectTemplateChoice.SelectedItem = item;
        RefreshTemplateSummary();
        ProjectNameInput.Focus();
        ProjectNameInput.SelectAll();
    }

    /// <summary>Keep typed formulas and drag edits on the same validated undo path.</summary>
    private void InstallTransformEditing()
    {
        BindTransformField(ScrubX, TransformXInput, Field.PositionX, 1);
        BindTransformField(ScrubY, TransformYInput, Field.PositionY, 1);
        BindTransformField(ScrubRotation, TransformRotationInput, Field.Rotation, 0.5);
        BindTransformField(ScrubScaleX, TransformScaleXInput, Field.ScaleX, 0.01);
        BindTransformField(ScrubScaleY, TransformScaleYInput, Field.ScaleY, 0.01);
    }

    /// <summary>Preview the numeric value while captured. Release commits once, capture loss discards the preview.</summary>
    private void BindTransformField(TextBlock label, TextBox input, Field field, double step)
    {
        InspectorObjectKey identity = default;
        bool active = false;
        string? before = null;
        double start = 0, initial = 0, rate = 0;
        ForgeTransform2D baseline = ForgeTransform2D.Default;
        ForgeTransform2D candidate = ForgeTransform2D.Default;

        bool SameTarget() => TryInspectorTransformTarget(true, out _, out var current, out var key)
            && key == identity && ForgeSceneTransform2D.Read(current) == baseline;

        void Cancel()
        {
            if (active && SameTarget()) input.Text = before;
            active = false;
        }
        input.KeyDown += (sender, e) =>
        {
            if (e.Key == Key.Enter && !active)
            {
                e.Handled = true;
                OnApplyTransformClick(input, e);
            }
            else if (e.Key == Key.Escape && !active && TryInspectorTransformTarget(false, out _, out var entity, out _))
            {
                e.Handled = true;
                UpdateTransformInspector(ForgeSceneTransform2D.Read(entity));
            }
        };
        label.PointerPressed += (sender, e) =>
        {
            if (!input.IsEnabled || !e.GetCurrentPoint(label).Properties.IsLeftButtonPressed ||
                !TryInspectorTransformTarget(true, out _, out var entity, out identity)) return;
            baseline = ForgeSceneTransform2D.Read(entity);
            if (!TryReadTransformInputs(baseline, out candidate) || !InspectorTransformRules.IsValid(candidate))
            {
                SetStatus(EditorLocalization.Get("InspectorTransformInvalid"));
                return;
            }
            before = input.Text;
            initial = InspectorTransformRules.Read(candidate, field);
            start = e.GetPosition(this).X;
            rate = step * (e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.1 : e.KeyModifiers.HasFlag(KeyModifiers.Control) ? 10 : 1);
            active = true;
            e.Pointer.Capture(label);
            e.Handled = true;
        };
        label.PointerMoved += (sender, e) =>
        {
            if (!active) return;
            var value = initial + Math.Round(e.GetPosition(this).X - start) * rate;
            value = field switch
            {
                Field.ScaleX or Field.ScaleY => Math.Clamp(value, 0.001, 10),
                Field.PositionX or Field.PositionY => Math.Clamp(value, -10000, 10000),
                _ => value
            };
            candidate = InspectorTransformRules.With(candidate, field, Math.Round(value, 6));
            input.Text = InspectorTransformRules.Read(candidate, field).ToString("R", CultureInfo.InvariantCulture);
            e.Handled = true;
        };
        label.PointerReleased += (sender, e) =>
        {
            if (!active) return;
            active = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            if (!SameTarget()) return;
            if (Math.Abs(e.GetPosition(this).X - start) < 1) { input.Text = before; input.Focus(); return; }
            ApplyInspectorTransform(identity, candidate, InspectorTransformPart.All);
        };
        label.PointerCaptureLost += (_, _) => Cancel();
    }
}
