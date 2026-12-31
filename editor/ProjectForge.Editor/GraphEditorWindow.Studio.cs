using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Controls.Primitives;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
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
        var scene = Label(_scene.Name, true);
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
        ToolTip.SetTip(scene,_scene.Name);
        Grid.SetColumn(commands,1); bar.Children.Add(commands);
        bar.Children.Add(scene); Grid.SetColumn(modes, 2); bar.Children.Add(modes);
        return StudioSurface(bar);
    }
}
