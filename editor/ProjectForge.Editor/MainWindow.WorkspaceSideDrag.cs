using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private sealed class WorkspaceSideDrag(IPointer pointer, Border grip, Control target, Point origin,
        ForgeProjectManifest project, ForgeSceneManifest scene, PanelSizes layout, bool collapsed)
    {
        public IPointer Pointer { get; } = pointer;
        public Border Grip { get; } = grip;
        public Control Target { get; } = target;
        public Point Origin { get; } = origin;
        public ForgeProjectManifest Project { get; } = project;
        public ForgeSceneManifest Scene { get; } = scene;
        public PanelSizes Layout { get; } = layout;
        public bool Collapsed { get; } = collapsed;
        public Border? Cue { get; set; }
    }

    private WorkspaceSideDrag? _workspaceSideDrag;

    /// <summary>Start only from the dedicated pinned grip while both existing panels are visible and authoring is idle.</summary>
    private void OnWorkspaceSideGripPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_workspaceSideDrag is not null || !CanUseSceneSelectionSets() || _focusScene ||
            _bindingBusy || _importingSprites || _currentProject is not { } project || _currentScene is not { } scene ||
            sender is not Border grip || !grip.IsEnabled || !ProjectHierarchyPanel.IsEffectivelyVisible ||
            !ForgeInspectorDock.IsEffectivelyVisible ||
            e.KeyModifiers != KeyModifiers.None ||
            e.GetCurrentPoint(grip).Properties.PointerUpdateKind != PointerUpdateKind.LeftButtonPressed)
            return;
        Control target = ReferenceEquals(grip, HierarchyDockGrip) ? ForgeInspectorDock : ProjectHierarchyPanel;
        _workspaceSideDrag = new(e.Pointer, grip, target, e.GetPosition(this), project, scene, CapturePanels(), _bottomPanelCollapsed);
        e.Pointer.Capture(grip);
        e.Handled = true;
    }

    /// <summary>The other dock must actually be under the pointer; no approximate screen-half or behind-window target.</summary>
    private bool WorkspaceSideTarget(WorkspaceSideDrag drag, Point point)
    {
        var delta = point - drag.Origin;
        return drag.Target.IsEffectivelyVisible && drag.Grip.IsEffectivelyVisible &&
            this.InputHitTest(point) is Visual hit && hit.GetSelfAndVisualAncestors().Contains(drag.Target) &&
            delta.X * delta.X + delta.Y * delta.Y >= 64;
    }

    /// <summary>Provide a passive accent outline over the exact target dock. Nothing moves during preview.</summary>
    private void OnWorkspaceSideGripMoved(object? sender, PointerEventArgs e)
    {
        if (_workspaceSideDrag is not { } drag || e.Pointer != drag.Pointer) return;
        bool over = WorkspaceSideTarget(drag, e.GetPosition(this));
        if (over && drag.Cue is null)
        {
            var cue = new Border
            {
                Name = "WorkspaceSideDropCue", IsHitTestVisible = false, ZIndex = 100,
                Background = new SolidColorBrush(Color.Parse("#20FFC070")),
                BorderBrush = new SolidColorBrush(Color.Parse("#FFC070")), BorderThickness = new Thickness(2),
                Child = new Border { Background = new SolidColorBrush(Color.Parse("#E0293A45")),
                    Padding = new Thickness(6,4), HorizontalAlignment = HorizontalAlignment.Center,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(5),
                    Child = new TextBlock { Text = EditorLocalization.Get("WorkspaceSideDrop"),
                        FontSize = 11, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White } }
            };
            Grid.SetColumn(cue, Grid.GetColumn(drag.Target)); Grid.SetRow(cue, Grid.GetRow(drag.Target));
            Grid.SetRowSpan(cue, Grid.GetRowSpan(drag.Target));
            EditorLayoutGrid.Children.Add(cue); drag.Cue = cue;
        }
        else if (!over && drag.Cue is not null)
        {
            EditorLayoutGrid.Children.Remove(drag.Cue); drag.Cue = null;
        }
        e.Handled = true;
    }

    /// <summary>Release over the same visible opposite dock only while the project, scene, layout and transient state are exact.</summary>
    private void OnWorkspaceSideGripReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_workspaceSideDrag is not { } drag || e.Pointer != drag.Pointer ||
            e.InitialPressMouseButton != MouseButton.Left) return;
        bool commit = WorkspaceSideTarget(drag, e.GetPosition(this)) && CanUseSceneSelectionSets() &&
            !_bindingBusy && !_importingSprites && !_focusScene &&
            ReferenceEquals(drag.Project, _currentProject) && ReferenceEquals(drag.Scene, _currentScene) &&
            drag.Layout == CapturePanels() && drag.Collapsed == _bottomPanelCollapsed;
        CancelWorkspaceSideDrag();
        if (commit) SwapWorkspaceSides(drag.Layout);
        e.Handled = true;
    }

    private void OnWorkspaceSideGripCaptureLost(object? sender, PointerCaptureLostEventArgs e)
    {
        if (_workspaceSideDrag?.Pointer == e.Pointer) CancelWorkspaceSideDrag(release: false);
    }

    /// <summary>Cancel on Escape, capture loss or another layout change; remove only the passive indicator.</summary>
    private void CancelWorkspaceSideDrag(bool release = true)
    {
        if (_workspaceSideDrag is not { } drag) return;
        _workspaceSideDrag = null;
        if (drag.Cue is not null) EditorLayoutGrid.Children.Remove(drag.Cue);
        if (release && ReferenceEquals(drag.Pointer.Captured, drag.Grip)) drag.Pointer.Capture(null);
    }
}
