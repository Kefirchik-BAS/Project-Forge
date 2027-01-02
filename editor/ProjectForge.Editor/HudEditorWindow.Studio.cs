using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly TextBlock _studioHudSelection = new() { Name = "HudStudioSelection", FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _studioHudVisibility = new() { Name = "HudStudioVisibility", TextWrapping = TextWrapping.Wrap, FontSize = 11 };
    private readonly TextBlock _studioHudEmpty = new() { TextWrapping = TextWrapping.Wrap, Opacity = .8 };
    private readonly StackPanel _studioHudFields = new() { Name = "HudStudioFields", Spacing = 6 };
    private readonly StackPanel _studioHudBinding = new() { Name = "HudStudioBindingGroup", Spacing = 3 };
    private readonly StackPanel _studioHudSession = new() { Spacing = 3 };
    private readonly StackPanel _studioHudMeter = new() { Name = "HudStudioMeterGroup", Spacing = 3 };
    private readonly StackPanel _studioHudImage = new() { Name = "HudStudioImageGroup", Spacing = 3 };
    private readonly StackPanel _studioHudBackground = new() { Spacing = 3 };
    private readonly CheckBox _studioHudGuides = new() { Name = "HudStudioAnchorGuides", IsChecked = true };
    private readonly ToggleButton _hudFocusToggle = new() {Name="HudStudioFocusToggle",Padding=new Thickness(9,3)};
    private bool _hudFocusMode;
    private Action<bool>? _setHudFocus;
    private readonly Button _hudReanchor = new() {Name="HudStudioReanchor",HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};

    /// <summary>Keep the workspace header compact; the complete original usage hint remains available in place.</summary>
    private Control BuildHudStudioHeader()
    {
        var title = new TextBlock { Text = T("HudEditor"), FontWeight = FontWeight.SemiBold, VerticalAlignment = VerticalAlignment.Center };
        var help = new TextBlock { Text = T("HudHelp"), TextWrapping = TextWrapping.Wrap, IsVisible = false };
        var toggle = new ToggleButton { Name = "HudStudioHelpToggle", Content = "?", Padding = new Thickness(7, 3) };
        ToolTip.SetTip(toggle, T("HudHelp"));
        Avalonia.Automation.AutomationProperties.SetName(toggle, T("HudStudioHelp"));
        toggle.IsCheckedChanged += (_, _) => help.IsVisible = toggle.IsChecked == true;
        _hudFocusToggle.Content=T("HudStudioFocus");
        _hudFocusToggle.Classes.Add("studio-mode");
        ToolTip.SetTip(_hudFocusToggle,T("HudStudioFocusHelp"));
        Avalonia.Automation.AutomationProperties.SetName(_hudFocusToggle,T("HudStudioFocus"));
        var line = new Grid { ColumnDefinitions = new("*,Auto,Auto"),ColumnSpacing=5, Children = { title, _hudFocusToggle, toggle } };
        Grid.SetColumn(_hudFocusToggle,1);Grid.SetColumn(toggle, 2);
        return new StackPanel { Spacing = 4, Children = { line, help } };
    }

    /// <summary>Temporarily widen the live HUD preview, keeping the same list, inspector, element data and input fields.</summary>
    private void ConfigureHudStudioFocus(Grid layout,Control elements,Control properties,Control listDivider,Control inspectorDivider)
    {
        int[] columns=[0,1,3,4];
        Control[] panels=[elements,listDivider,inspectorDivider,properties];
        var widths=new GridLength[columns.Length];
        var minimums=new double[columns.Length];
        double originalSpacing=layout.ColumnSpacing;
        void SetFocus(bool active)
        {
            if(active==_hudFocusMode||_manipulation.GestureActive)
            {_hudFocusToggle.IsChecked=_hudFocusMode;return;}
            _hudFocusMode=active;
            if(active)
            {
                originalSpacing=layout.ColumnSpacing;
                for(int i=0;i<columns.Length;i++)
                {
                    var column=layout.ColumnDefinitions[columns[i]];
                    widths[i]=column.Width;minimums[i]=column.MinWidth;
                    panels[i].IsVisible=false;column.MinWidth=0;column.Width=new GridLength(0);
                }
                layout.ColumnSpacing=0;
            }
            else
            {
                for(int i=0;i<columns.Length;i++)
                {
                    var column=layout.ColumnDefinitions[columns[i]];
                    column.Width=widths[i];column.MinWidth=minimums[i];panels[i].IsVisible=true;
                }
                layout.ColumnSpacing=originalSpacing;
            }
            _hudFocusToggle.IsChecked=active;
        }
        _setHudFocus=SetFocus;
        _hudFocusToggle.Click+=(_,_)=>SetFocus(!_hudFocusMode);
        KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F11||e.KeyModifiers!=KeyModifiers.None)return;
            SetFocus(!_hudFocusMode);e.Handled=true;
        };
    }

    /// <summary>Use the actual existing fields in compact responsive pairs, retaining their original validation and values.</summary>
    /// <summary>Keep the HUD schema's mandatory # prefix and the field's accessible label.</summary>
    private Control StudioHudColor(string key, TextBox input)
    {
        input.Name = key + "Hex";
        ToolTip.SetTip(input, T(key));
        Avalonia.Automation.AutomationProperties.SetName(input, T(key));
        return StudioHudField(key, ForgeColorPicker.Row(this, input, includeHash: true));
    }

    private static Control StudioHudField(string key, Control control, string? caption = null)
    {
        ToolTip.SetTip(control, T(key));
        Avalonia.Automation.AutomationProperties.SetName(control, T(key));
        return new StackPanel { Spacing = 2, Children = { new TextBlock { Text = caption ?? T(key), FontSize = 11,
            TextWrapping = TextWrapping.Wrap }, control } };
    }

    private static Control StudioHudPair(string leftKey, Control left, string rightKey, Control right, string? leftCaption = null, string? rightCaption = null)
    {
        var a = StudioHudField(leftKey, left, leftCaption);
        var b = StudioHudField(rightKey, right, rightCaption);
        var grid = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 5, Children = { a, b } };
        Grid.SetColumn(b, 1);
        return grid;
    }

    /// <summary>Anchor first, then the current element's own appearance and binding; hidden fields are not changed.</summary>
    private Control BuildHudStudioProperties()
    {
        _studioHudEmpty.Text = T("HudStudioEmpty");
        string[] names = ["HudStudioOffsetX", "HudStudioOffsetY", "HudStudioWidth", "HudStudioHeight", "HudStudioFontSize"];
        for (int i = 0; i < names.Length; i++) _numbers[i].Name = names[i];
        _rotation.Name = "HudStudioRotation";
        _anchor.Name = "HudStudioAnchor";
        _text.Name = "HudStudioText";
        _studioHudGuides.Content = T("HudStudioAnchorGuides");
        ToolTip.SetTip(_studioHudGuides, T("HudStudioAnchorGuidesHelp"));
        _studioHudGuides.IsCheckedChanged += (_, _) =>
        {
            _manipulation.ShowAnchorGuides = _studioHudGuides.IsChecked == true;
            _manipulation.InvalidateVisual();
        };
        _hudReanchor.Content=T("HudReanchor");ToolTip.SetTip(_hudReanchor,T("HudReanchorHelp"));
        _hudReanchor.Click+=(_,_)=>OpenHudReanchorMenu();
        var geometry = new StackPanel { Spacing = 4, Children =
        {
            StudioHudField("HudAnchor", _anchor),
            _hudReanchor,
            new TextBlock { Text = T("HudStudioInsets"), FontSize = 11 },
            StudioHudPair("HudX", _numbers[0], "HudY", _numbers[1], "X", "Y"),
            StudioHudPair("HudWidth", _numbers[2], "HudHeight", _numbers[3], T("HudStudioWidthShort"), T("HudStudioHeightShort")),
            StudioHudPair("HudRotation", _rotation, "HudFont", _numbers[4], T("HudStudioAngleShort"), T("HudStudioFontShort")),
            _studioHudGuides
        }};
        _studioHudFields.Children.Add(StudioDialog.Section(T("HudStudioPlacement"), geometry));
        var appearance = new StackPanel { Spacing = 4 };
        appearance.Children.Add(StudioHudField("HudText", _text));
        appearance.Children.Add(StudioHudColor("HudColor", _color));
        _studioHudBackground.Children.Add(StudioHudColor("HudBackground", _background));
        appearance.Children.Add(_studioHudBackground);
        _studioHudMeter.Children.Add(StudioHudColor("HudMeterFill", _fill));
        _studioHudMeter.Children.Add(StudioHudPair("HudMinimum", _minimum, "HudMaximum", _maximum));
        appearance.Children.Add(_studioHudMeter);
        _studioHudImage.Children.Add(StudioHudField("HudImageAsset", _asset));
        var replaceArt=Button("HudArtReplaceTitle",async()=>await ReplaceReadyArtAsync());
        replaceArt.Name="HudReplaceReadyArt";replaceArt.IsEnabled=_projectDirectory is not null;
        ToolTip.SetTip(replaceArt,T("HudArtReplaceHelp"));_studioHudImage.Children.Add(replaceArt);
        _stretch.Content = T("HudImageStretch");
        _studioHudImage.Children.Add(_stretch);
        _slice.Content = T("HudNineSlice"); ToolTip.SetTip(_slice, T("HudNineSliceHelp"));
        _studioHudImage.Children.Add(_slice);
        _marginFields.IsVisible = false;
        string[] marginLabels = ["HudNineSliceLeft", "HudNineSliceTop", "HudNineSliceRight", "HudNineSliceBottom"];
        for (int i = 0; i < 4; i++) _marginFields.Children.Add(StudioHudField(marginLabels[i], _margins[i]));
        _studioHudImage.Children.Add(_marginFields);
        _slice.IsCheckedChanged += (_, _) => RefreshSliceControls();
        appearance.Children.Add(_studioHudImage);
        _studioHudFields.Children.Add(StudioDialog.Section(T("HudStudioAppearance"), appearance));
        _studioHudBinding.Children.Add(StudioHudField("HudBinding", _binding));
        _studioHudSession.Children.Add(StudioHudField("GraphSessionKey", _sessionKey));
        _studioHudSession.Children.Add(_sessionSuggestions);
        _studioHudBinding.Children.Add(_studioHudSession);
        _studioHudFields.Children.Add(_studioHudBinding);
        _binding.SelectionChanged += (_, _) => UpdateSessionKeyField();
        _studioHudFields.Children.Add(_readyButtonGuide);
        _initialHidden.Content = T("HudInitiallyHidden"); _initialDisabled.Content = T("HudInitiallyDisabled");
        ToolTip.SetTip(_initialHidden, T("HudInitialStateHelp")); ToolTip.SetTip(_initialDisabled, T("HudInitialStateHelp"));
        _studioHudFields.Children.Add(_initialHidden); _studioHudFields.Children.Add(_initialDisabled);
        _studioHudFields.Children.Add(BuildFocusPolicyFields());
        _studioHudFields.Children.Add(_apply);
        _initialPreview.Content = T("HudInitialPreview"); ToolTip.SetTip(_initialPreview, T("HudInitialPreviewHelp"));
        _initialPreview.IsCheckedChanged += (_, _) => UpdateHudInitialPreview();
        var checkSizes = Button("HudStudioCheckSizes", async () => await CheckHudSizesAsync());
        checkSizes.Name = "HudStudioCheckSizes";
        checkSizes.HorizontalAlignment = HorizontalAlignment.Stretch;
        ToolTip.SetTip(checkSizes, T("HudStudioCheckSizesHelp"));
        // Show the existing condition and launch-state preview before geometry, not below the inspector fold.
        return new StackPanel { Spacing = 5, Children = { _studioHudSelection, _studioHudVisibility, _initialPreview, _studioHudEmpty, checkSizes, _studioHudFields } };
    }

    /// <summary>Offer an explicit anchor change without moving the element in the currently selected screen format.</summary>
    private void OpenHudReanchorMenu()
    {
        if(!_hudReanchor.IsEnabled||_manipulation.GestureActive||!Apply()||
            _list.SelectedIndex<0||_list.SelectedIndex>=Items.Length||_manipulation.LayoutSelection().Count>1)return;
        var source=_draft;var selected=Items[_list.SelectedIndex];var previewSize=_manipulation.Bounds.Size;var menu=new ContextMenu();
        string[] labels=["HudTopLeft","HudTopRight","HudBottomLeft","HudBottomRight","HudCenter"];
        foreach(var anchor in Enum.GetValues<HudAnchor>())
        {
            var item=new MenuItem {Name="HudStudioReanchor"+anchor,Tag=anchor,Header=T(labels[(int)anchor]),IsEnabled=anchor!=selected.Anchor};
            item.Click+=(_,_)=>{
                // The menu is bound to the exact draft, selection and current preview; no other element can be changed.
                if(_manipulation.GestureActive||!ReferenceEquals(source,_draft)||_list.SelectedIndex<0||
                    _list.SelectedIndex>=Items.Length||Items[_list.SelectedIndex].Id!=selected.Id||
                    _manipulation.LayoutSelection().Count>1||_manipulation.Bounds.Size!=previewSize)return;
                try
                {
                    var candidate=HudGroupLayout.Reanchor(_draft,selected.Id,anchor,previewSize.Width,previewSize.Height);
                    if(ReferenceEquals(candidate,_draft))return;
                    _layoutBefore=_draft;_layoutAfter=candidate;_draft=candidate;
                    Refresh(_list.SelectedIndex);
                    _status.Text=T("HudReanchorDone");
                }
                catch(InvalidOperationException issue){_status.Text=issue.Message;}
            };
            menu.Items.Add(item);
        }
        _hudReanchor.ContextMenu=menu;menu.Open(_hudReanchor);
    }

    /// <summary>Stable roles used by both the layer list and selected-item inspector.</summary>
    private static (string Glyph,string Color,string TypeKey) HudStudioRole(HudText item) => item switch
    {
        HudButton=>("▣","#B5C9FE","HudStudioTypeButton"),
        HudMeter=>("▰","#B1DECF","HudStudioTypeMeter"),
        HudImage=>("▧","#FFC678","HudStudioTypeImage"),
        _=>("T","#AEBED2","HudStudioTypeText")
    };

    /// <summary>Describe the actual saved condition without requiring graph terminology or a tooltip.</summary>
    private static string HudVisibilityCaption(HudText item)
    {
        string screen = item.Screen is { Length: > 0 } group ? ProjectItems.L("Экран: ", "Screen: ") + group
            : ProjectItems.L("Без группы экрана", "No screen group");
        string rule = item.ShowKey is { } key
            ? ProjectItems.L("Показ, когда ", "Shown when ") + key + " = " + item.ShowValue.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : ProjectItems.L("Без условия показа", "No show condition");
        return screen + "\n" + rule;
    }

    /// <summary>Present only the selected subtype; all fields retain their existing instance and draft semantics.</summary>
    private void RefreshHudStudioProperties(HudText? item)
    {
        _studioHudSelection.IsVisible = item is not null;
        _studioHudVisibility.Text = item is null ? "" : HudVisibilityCaption(item);
        _studioHudVisibility.IsVisible = item is not null;
        if(item is null)
        {
            _studioHudSelection.Text="";
            ToolTip.SetTip(_studioHudSelection,null);
        }
        else
        {
            string type=T(HudStudioRole(item).TypeKey);
            string caption=item.Text.Replace('\n',' ').Replace('\r',' ').Trim();
            _studioHudSelection.Text=caption.Length==0?type:type+" · "+caption;
            ToolTip.SetTip(_studioHudSelection,_studioHudSelection.Text+"\n"+item.Id.ToString("D"));
        }
        _studioHudEmpty.IsVisible = item is null;
        _studioHudFields.IsVisible = item is not null;
        _studioHudBinding.IsVisible = item is not null && item is not HudButton && item is not HudImage;
        _studioHudMeter.IsVisible = item is HudMeter;
        _studioHudImage.IsVisible = item is HudImage;
        _studioHudBackground.IsVisible = item is HudMeter or HudButton;
    }
}
