using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _studioFocusMode;
    private Action<bool>? _setStudioFocus;

    /// <summary>Temporarily use the entire graph workspace without rebuilding the inspector or altering the authored draft.</summary>
    private Control BuildStudioFocusToggle(Grid body,GridSplitter divider,Control sidebar)
    {
        var toggle=new ToggleButton {Name="GraphStudioFocusToggle",Content=T("GraphStudioFocus"),Padding=new Thickness(7,4)};
        toggle.Classes.Add("studio-mode");
        ToolTip.SetTip(toggle,T("GraphStudioFocusHelp"));
        Avalonia.Automation.AutomationProperties.SetName(toggle,T("GraphStudioFocus"));
        var inspectorColumn=body.ColumnDefinitions[2];var dividerColumn=body.ColumnDefinitions[1];
        GridLength inspectorWidth=inspectorColumn.Width,dividerWidth=dividerColumn.Width;
        double inspectorMin=inspectorColumn.MinWidth,spacing=body.ColumnSpacing;
        void SetFocus(bool active)
        {
            if(active==_studioFocusMode||_saving||_canvasPointerBusy||
                _groupDeletePending||_groupDisconnectPending||_variablePastePending)
            {toggle.IsChecked=_studioFocusMode;return;}
            _studioFocusMode=active;
            if(active)
            {
                inspectorWidth=inspectorColumn.Width;dividerWidth=dividerColumn.Width;
                inspectorMin=inspectorColumn.MinWidth;spacing=body.ColumnSpacing;
                sidebar.IsVisible=divider.IsVisible=false;
                inspectorColumn.MinWidth=0;inspectorColumn.Width=new GridLength(0);
                dividerColumn.Width=new GridLength(0);body.ColumnSpacing=0;
            }
            else
            {
                inspectorColumn.Width=inspectorWidth;inspectorColumn.MinWidth=inspectorMin;
                dividerColumn.Width=dividerWidth;body.ColumnSpacing=spacing;
                sidebar.IsVisible=divider.IsVisible=true;
            }
            toggle.IsChecked=active;
            UpdateStudioStructureDock();
        }
        _setStudioFocus=SetFocus;
        toggle.Click+=(_,_)=>SetFocus(!_studioFocusMode);
        KeyDown+=(_,e)=>{
            if(e.Handled||e.Key!=Key.F11||e.KeyModifiers!=KeyModifiers.None)return;
            SetFocus(!_studioFocusMode);e.Handled=true;
        };
        return toggle;
    }

    /// <summary>Graph paper is a single tiled drawing, not hundreds of hit-testable line controls.
    /// The grid is a visual aid only; existing alignment magnets and authored coordinates are unchanged.</summary>
    private static IBrush BuildStudioGraphGrid()
    {
        const double cell=32;
        var drawing=new DrawingGroup();
        void Rectangle(double x,double y,double width,double height,string color) =>
            drawing.Children.Add(new GeometryDrawing { Geometry=new RectangleGeometry(new Rect(x,y,width,height)),
                Brush=Brush.Parse(color) });
        Rectangle(0,0,cell,cell,"#141B26");
        Rectangle(0,0,cell,1,"#202B39");
        Rectangle(0,1,1,cell-1,"#202B39");
        return new DrawingBrush { Drawing=drawing,TileMode=TileMode.Tile,Stretch=Stretch.None,
            DestinationRect=new RelativeRect(0,0,cell,cell,RelativeUnit.Absolute) };
    }

    /// <summary>One quiet, bordered surface for the command bars, rule filters and shared inspector.</summary>
    private static Border StudioSurface(Control child) => new()
    {
        Child = child, Background = Brush.Parse("#1D2330"), BorderBrush = Brush.Parse("#303947"),
        BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5), Padding = new Thickness(6,4)
    };

    /// <summary>Show a tool group for this window. Only the settings dialog saves defaults.</summary>
    private ToggleButton StudioBarToggle(string key, Control group)
    {
        var toggle=new ToggleButton {Name=key+"Toggle",Content=T(key),IsChecked=group.IsVisible,
            Margin=new Thickness(0,0,4,0),Padding=new Thickness(7,4),FontSize=12};
        toggle.Classes.Add("studio-mode");
        ToolTip.SetTip(toggle,T(key+"Hint"));
        toggle.IsCheckedChanged+=(_,_)=>group.IsVisible=toggle.IsChecked==true;
        return toggle;
    }

    /// <summary>Show the exact selected node and its shared Studio role, never infer a role from a displayed name.</summary>
    private Control BuildStudioInspectorHeading(GraphNode node)
    {
        var role=StudioCardRole(node.NodeTypeId,GraphNodeTypes.Ports(node.NodeTypeId).Any(port=>port.Id=="false"));
        var colors=StudioRoleColors(role);
        var title=Label(NodeLabel(node.NodeTypeId),true);title.TextWrapping=TextWrapping.Wrap;
        var marker=new TextBlock {Name="GraphStudioSelectedRole",Tag=node.Id,
            Text=StudioCardGlyph(role)+" "+T("StudioGraphCard"+role),
            FontSize=11,Foreground=Brush.Parse(colors.Foreground),TextWrapping=TextWrapping.Wrap};
        var badge=new Border {Background=Brush.Parse(colors.Background),CornerRadius=new CornerRadius(4),
            Padding=new Thickness(5,3),VerticalAlignment=VerticalAlignment.Top,Child=marker};
        var row=new Grid {Name="GraphStudioSelectedNode",Tag=node.Id,ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,
            Children={title}};
        Grid.SetColumn(badge,1);row.Children.Add(badge);
        ToolTip.SetTip(row,NodeLabel(node.NodeTypeId)+" · "+node.Id.ToString("D"));
        return row;
    }

    /// <summary>The two views are always visible in a single mode selector; they share the same authored draft.</summary>
    private Control BuildStudioModeBar(WrapPanel commands)
    {
        _graphToggle.Content = T("GraphStudioGraph");
        _rulesToggle.Content = T("RuleView");
        foreach (var toggle in new[] { _graphToggle, _rulesToggle })
        {
            toggle.Classes.Add("studio-mode");
            toggle.Padding = new Thickness(12,5);
            toggle.MinWidth = 76;
        }
        ToolTip.SetTip(_graphToggle, T("RuleOpenGraph"));
        ToolTip.SetTip(_rulesToggle, T("RuleViewHelp"));
        _graphToggle.IsChecked = true;
        _graphToggle.Click += (_, _) => ShowRules(false);
        _rulesToggle.Click += (_, _) => ShowRules(_rulesToggle.IsChecked == true);
        var modes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 3,
            Children = { BuildStudioStructureToggle(), _graphToggle, _rulesToggle } };
        var scene = Label(_project.Name+" / "+_scene.Name,true);
        scene.Name="GraphStudioBreadcrumb";
        scene.VerticalAlignment = VerticalAlignment.Center;
        scene.TextTrimming = TextTrimming.CharacterEllipsis;
        scene.TextWrapping = TextWrapping.NoWrap;
        foreach(var button in commands.Children.OfType<Button>())
        {
            button.FontSize=12;
            button.Padding=new Thickness(7,4);
            button.Margin=new Thickness(0,1,4,1);
        }
        // Familiar history and settings icons leave room for the authored graph at desktop widths.
        // Keep the underlying localized content and exact command intact for assistive technology and automation.
        static void CompactIcon(Button button,string glyph,string tooltip)
        {
            button.ContentTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<string>((_,_)=>new TextBlock
                {Text=glyph,FontSize=15,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Center});
            button.MinWidth=28;button.Padding=new Thickness(5,3);
            Avalonia.Automation.AutomationProperties.SetName(button,button.Content?.ToString()??tooltip);
            ToolTip.SetTip(button,tooltip);
        }
        CompactIcon(_undo,"↶",T("GraphUndo"));
        CompactIcon(_redo,"↷",T("GraphRedo"));
        if(commands.Children.OfType<Button>().FirstOrDefault(b=>b.Name=="StudioConfigure") is {} configure)
            CompactIcon(configure,"⚙",T("GraphWorkspaceSettings"));
        var bar = new Grid { ColumnDefinitions = new("Auto,*,Auto"), ColumnSpacing = 6 };
        scene.MaxWidth=110;
        // A wide desktop can show the authored project and scene rather than a permanently ellipsized label.
        bar.SizeChanged+=(_,_)=>scene.MaxWidth=Math.Clamp(bar.Bounds.Width-840,110,300);
        ToolTip.SetTip(scene,scene.Text);
        Avalonia.Automation.AutomationProperties.SetName(scene,scene.Text??"");
        Grid.SetColumn(commands,1); bar.Children.Add(commands);
        bar.Children.Add(scene); Grid.SetColumn(modes, 2); bar.Children.Add(modes);
        return StudioSurface(bar);
    }
}
