using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using static ProjectForge.Editor.InspectorTransformRules;

namespace ProjectForge.Editor;

/// <summary>Collects group transform expressions and returns an atomic, validated plan; never writes the scene.</summary>
internal sealed class GroupTransformWindow : Window
{
    private readonly GroupTransformTarget[] _targets;
    private readonly bool _trial;
    private GroupPoseReviewPanel? _review;
    private bool _filling;
    private readonly Dictionary<Field, TextBox> _fields = new();
    private readonly TextBlock _error = new() { Name = "GroupTransformError", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Salmon };
    private readonly Button _apply = new() { Name = "GroupTransformApply", IsEnabled = false, IsDefault = true };

    /// <summary>Display the group's shared or mixed values and independent optional arithmetic fields.</summary>
    internal GroupTransformWindow(GroupTransformTarget[] targets, bool pinned = false, bool trial = false)
    {
        _targets = targets;_trial=trial;
        string T(string key) => EditorLocalization.Get(key);
        Title = T(trial ? "RuntimePoseTrialTitle" : pinned ? "PinnedTransformTitle" : "GroupTransformTitle"); Width = pinned||trial?480:900; MinWidth = pinned||trial?460:720;
        if(pinned||trial){SizeToContent=SizeToContent.Height;CanResize=false;}else{Height=620;MinHeight=450;}
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var panel = new StackPanel { Margin = new Thickness(18), Spacing = 10 };
        panel.Children.Add(new TextBlock { Text = pinned || trial ? targets.Single().Name : EditorLocalization.Format("GroupTransformCount", targets.Length),
            FontWeight = FontWeight.SemiBold });
        panel.Children.Add(new TextBlock { Text = T(trial ? "RuntimePoseTrialHelp" : pinned ? "PinnedTransformHelp" : "GroupTransformHelp"), TextWrapping = TextWrapping.Wrap });
        foreach (Field field in Enum.GetValues<Field>())
        {
            string label = T(LabelKey(field));
            var values = _targets.Select(t => Read(t.Pose, field)).Distinct().Take(2).ToArray();
            string hint = values.Length == 1
                ? EditorLocalization.Format("GroupTransformCurrent", values[0].ToString("R", CultureInfo.InvariantCulture))
                : T("GroupTransformMixed");
            var input = new TextBox { Name = "GroupTransform" + field, PlaceholderText = hint };
            ToolTip.SetTip(input, T("InspectorNumericExpressionHelp"));
            Avalonia.Automation.AutomationProperties.SetName(input, label);
            _fields.Add(field, input);
            input.TextChanged += (_, _) => { if(!_filling)Refresh(); };
            var row = new Grid { ColumnDefinitions = new("140,*"), ColumnSpacing = 8 };
            row.Children.Add(new TextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
            Grid.SetColumn(input, 1); row.Children.Add(input); panel.Children.Add(row);
        }
        if(!pinned&&!trial)
        {
            var presets=new WrapPanel();
            void Preset(string key,Action set)
            {
                var button=new Button{Name=key,Content=T(key),Margin=new Thickness(3)};
                button.Click+=(_,_)=>{_filling=true;try{foreach(var input in _fields.Values)input.Text="";set();}finally{_filling=false;Refresh();}};
                presets.Children.Add(button);
            }
            Preset("GroupPoseAlignX",()=>_fields[Field.PositionX].Text="0");
            Preset("GroupPoseAlignY",()=>_fields[Field.PositionY].Text="0");
            Preset("GroupPoseResetRotation",()=>_fields[Field.Rotation].Text="0");
            Preset("GroupPoseResetScale",()=>_fields[Field.ScaleX].Text=_fields[Field.ScaleY].Text="1");
            Preset("GroupPoseClear",()=>{});
            panel.Children.Insert(2,new TextBlock{Text=T("GroupAppearancePresets"),FontWeight=FontWeight.SemiBold});
            panel.Children.Insert(3,presets);
        }
        panel.Children.Add(_error);
        _apply.Content = T(trial ? "RuntimePoseTrialApply" : "ButtonApplyTransform");
        _apply.Click += (_, _) => Apply();
        var cancel = new Button { Name = "GroupTransformCancel", Content = T("Cancel"), IsCancel = true };
        cancel.Click += (_, _) => Close();
        var buttons=new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { _apply, cancel } };
        if(pinned||trial){panel.Children.Add(buttons);Content=panel;}
        else
        {
            _apply.Classes.Add("primary");
            var root=new Grid{Margin=new Thickness(12),RowDefinitions=new("*,Auto"),RowSpacing=8};
            var split=new Grid{ColumnDefinitions=new("345,6,*"),ColumnSpacing=6};
            split.ColumnDefinitions[0].MinWidth=280;split.ColumnDefinitions[2].MinWidth=285;
            panel.Margin=new Thickness(5);
            split.Children.Add(StudioDialog.Section(T("GroupTransformTitle"),new ScrollViewer{Content=panel,
                HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
            StudioDialog.Divider(split,1,0,"GroupTransformDivider");
            _review=new GroupPoseReviewPanel("GroupTransformPreview");
            var reviewSection=StudioDialog.Section(T("GroupVariationPreview"),_review);Grid.SetColumn(reviewSection,2);split.Children.Add(reviewSection);
            root.Children.Add(split);Grid.SetRow(buttons,1);root.Children.Add(buttons);Content=root;
        }
        Refresh();
        Opened += (_, _) => _fields[Field.PositionX].Focus();
    }

    /// <summary>Use the same translated property names as the single-object inspector.</summary>
    private static string LabelKey(Field field) => field switch
    {
        Field.PositionX => "LabelX",
        Field.PositionY => "LabelY",
        Field.Rotation => "LabelRotation",
        Field.ScaleX => "LabelScaleX",
        Field.ScaleY => "LabelScaleY",
        _ => throw new ArgumentOutOfRangeException(nameof(field))
    };

    /// <summary>Evaluate every field for every target first; a single failure discards the whole proposed edit.</summary>
    private bool TryPlan(out Dictionary<Guid,ForgeTransform2D> changes,out string error,out TextBox? focus)
    {
        changes=new();error="";focus=null;
        foreach (var target in _targets)
        {
            var next = target.Pose;
            foreach (var (field, input) in _fields)
            {
                double current = Read(target.Pose, field);
                double value = current;
                if ((!string.IsNullOrWhiteSpace(input.Text) && !InspectorNumberExpression.TryEvaluate(input.Text, current, out value)) ||
                    !IsValid(field, value))
                {
                    error=EditorLocalization.Format("GroupTransformInvalid",target.Name,EditorLocalization.Get(LabelKey(field)));
                    focus=input;return false;
                }
                next = With(next, field, value);
            }
            if(_trial&&!EngineRuntimeService.ValidTrialPose(next))
            {
                error=EditorLocalization.Get("RuntimePoseTrialInvalid");return false;
            }
            if (next != target.Pose) changes.Add(target.Id, next);
        }
        return true;
    }

    /// <summary>Re-evaluate against immutable original poses; invalid inputs cannot display a partial plan.</summary>
    private void Refresh()
    {
        _error.Text="";_apply.IsEnabled=_fields.Values.Any(f=>!string.IsNullOrWhiteSpace(f.Text));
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
