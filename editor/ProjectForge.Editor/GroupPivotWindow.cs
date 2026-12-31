using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Collects one geometric operation for a group; builds the full plan before returning it to the editor.</summary>
internal sealed class GroupPivotWindow : Window
{
    private readonly GroupTransformTarget[] _targets;
    private readonly (double X, double Y) _center;
    private readonly TextBox[] _inputs;
    private GroupPoseReviewPanel? _review;
    private bool _filling;
    private readonly TextBlock _error = new() { Name = "GroupPivotError", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Salmon };
    private readonly Button _apply = new() { Name = "GroupPivotApply", IsEnabled = false, IsDefault = true };
    private static readonly string[] Labels = ["GroupPivotMoveX", "GroupPivotMoveY", "GroupPivotAngle", "GroupPivotScale"];
    private static readonly string[] Names = ["ShiftX", "ShiftY", "Angle", "Scale"];

    /// <summary>Show the actual center and four optional delta/factor fields with neutral defaults.</summary>
    internal GroupPivotWindow(GroupTransformTarget[] targets, (double X, double Y)? center = null)
    {
        _targets = targets;
        _center = center ?? GroupPivotTransform.Center(targets.Select(t => t.Pose).ToArray());
        string T(string key) => EditorLocalization.Get(key);
        Title = T(center.HasValue ? "HierarchyTransformTitle" : "GroupPivotTitle"); Width=900;MinWidth=720;Height=620;MinHeight=450;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = EditorLocalization.Format("GroupTransformCount", targets.Length),
            FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Name = "GroupPivotCenter",
            Text = EditorLocalization.Format(center.HasValue ? "HierarchyTransformCenter" : "GroupPivotCenter", _center.X.ToString("R", CultureInfo.InvariantCulture),
                _center.Y.ToString("R", CultureInfo.InvariantCulture)), TextWrapping = TextWrapping.Wrap });
        panel.Children.Add(new TextBlock { Text = T(center.HasValue ? "HierarchyTransformHelp" : "GroupPivotHelp"), TextWrapping = TextWrapping.Wrap });
        _inputs = Names.Select((name, i) => new TextBox { Name = "GroupPivot" + name, PlaceholderText = i == 3 ? "1" : "0" }).ToArray();
        for (int i = 0; i < _inputs.Length; i++)
        {
            var input = _inputs[i];
            string label = T(Labels[i]);
            ToolTip.SetTip(input, T("InspectorNumericExpressionHelp"));
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            input.TextChanged += (_, _) => { if(!_filling)Refresh(); };
            var row = new Grid { ColumnDefinitions = new("170,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(input, 1); row.Children.Add(input); panel.Children.Add(row);
        }
        var presets=new WrapPanel();
        void Preset(string key,Action set)
        {
            var button=new Button{Name=key,Content=T(key),Margin=new Thickness(3)};
            button.Click+=(_,_)=>{_filling=true;try{foreach(var input in _inputs)input.Text="";set();}finally{_filling=false;Refresh();}};
            presets.Children.Add(button);
        }
        Preset("GroupPoseTurnRight",()=>_inputs[2].Text="90");
        Preset("GroupPoseTurnLeft",()=>_inputs[2].Text="-90");
        Preset("GroupPoseTurnHalf",()=>_inputs[2].Text="180");
        Preset("GroupPoseDouble",()=>_inputs[3].Text="2");
        Preset("GroupPoseHalf",()=>_inputs[3].Text="0.5");
        Preset("GroupPoseClear",()=>{});
        panel.Children.Insert(3,new TextBlock{Text=T("GroupAppearancePresets"),FontWeight=FontWeight.SemiBold});
        panel.Children.Insert(4,presets);
        panel.Children.Add(_error);
        _apply.Content = T("ButtonApplyTransform");
        _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupPivotCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        _apply.Classes.Add("primary");
        var buttons=new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } };
        var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("*,Auto"),RowSpacing=8};
        var split=new Grid{ColumnDefinitions=new("345,6,*"),ColumnSpacing=6};
        split.ColumnDefinitions[0].MinWidth=280;split.ColumnDefinitions[2].MinWidth=285;
        panel.Margin=new Thickness(5);
        split.Children.Add(StudioDialog.Section(T("GroupPivotTitle"),new ScrollViewer{Content=panel,
            HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        StudioDialog.Divider(split,1,0,"GroupPivotDivider");
        _review=new GroupPoseReviewPanel("GroupPivotPreview",_center);
        var reviewSection=StudioDialog.Section(T("GroupVariationPreview"),_review);Grid.SetColumn(reviewSection,2);split.Children.Add(reviewSection);
        root.Children.Add(split);Grid.SetRow(buttons,1);root.Children.Add(buttons);Content=root;
        Refresh();
        Opened += (_, _) => _inputs[0].Focus();
    }

    /// <summary>Parse a bounded expression for each parameter and reject the entire plan on the first invalid target.</summary>
    private bool TryPlan(out Dictionary<Guid,ForgeTransform2D> changes,out string error,out TextBox? focus)
    {
        changes=new();error="";focus=null;
        var values = new double[] { 0, 0, 0, 1 };
        for (int i = 0; i < values.Length; i++)
        {
            var text = _inputs[i].Text;
            if ((!string.IsNullOrWhiteSpace(text) && !InspectorNumberExpression.TryEvaluate(text, values[i], out values[i])) ||
                (i == 3 && values[i] <= 0))
            {
                error=EditorLocalization.Format("GroupPivotInvalidParameter",EditorLocalization.Get(Labels[i]));
                focus=_inputs[i];return false;
            }
        }
        var operation = new GroupPivotTransform(values[0], values[1], values[2], values[3]);
        foreach (var target in _targets)
        {
            if (!operation.TryApply(target.Pose, _center, out var pose))
            {
                error=EditorLocalization.Format("GroupPivotInvalidTarget",target.Name);return false;
            }
            if (pose != target.Pose) changes.Add(target.Id, pose);
        }
        return true;
    }

    /// <summary>Show the complete exact plan before any authored object or hierarchy is modified.</summary>
    private void Refresh()
    {
        _apply.IsEnabled=_inputs.Any(f=>!string.IsNullOrWhiteSpace(f.Text));
        if(_review is null)return;
        bool valid=TryPlan(out var changes,out var error,out _);
        _error.Text=error;_review.Update(_targets,valid?changes:null);
    }

    private void Apply()
    {
        if(!_apply.IsEnabled)return;
        if(!TryPlan(out var changes,out var error,out var focus)){_error.Text=error;focus?.Focus();return;}
        _apply.IsEnabled=false;Close(changes);
    }
}
