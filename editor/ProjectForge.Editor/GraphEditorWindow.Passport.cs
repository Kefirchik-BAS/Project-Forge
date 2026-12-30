using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Show the actual compiler flow ports and separately declared call parameters without editing the draft.</summary>
    private async Task ShowNodePassportAsync(PaletteChoice selected)
    {
        var window = new Window
        {
            Name = "GraphNodePassport", Title = EditorLocalization.Format("GraphPassportTitle", selected.Label),
            Width = 480, Height = 470, MinWidth = 340, MinHeight = 260,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var details = new StackPanel { Spacing = 6 };
        void Add(string name, string text, bool heading = false)
        {
            details.Children.Add(new TextBlock { Name = name, Text = text, TextWrapping = TextWrapping.Wrap,
                FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal });
        }
        Add("GraphPassportName", selected.Label, true);
        Add("GraphPassportCategory", T(PaletteCategories[PaletteCategory(selected.Type)]));
        Add("GraphPassportPurpose",GraphNodePurposeCatalog.Describe(selected.Type));
        Add("GraphPassportType", selected.Type);
        Add("GraphPassportFlowHeading", T("GraphPassportFlow"), true);
        foreach (var port in GraphNodeTypes.Ports(selected.Type))
        {
            string direction = T(port.Direction == "input" ? "GraphPassportInput" : "GraphPassportOutput");
            string cardinality = T(port.Cardinality == "multiple" ? "GraphPassportMultiple" : "GraphPassportSingle");
            Add("GraphPassportPort_" + port.Id,
                EditorLocalization.Format("GraphPassportPort", direction + " · " + PortLabel(port.Id), port.DataType, cardinality));
        }
        if (selected.Function is { } function)
        {
            Add("GraphPassportFunctionId", function.Id.ToString("D"));
            if (!string.IsNullOrWhiteSpace(function.Description)) Add("GraphPassportDescription", function.Description);
            Add("GraphPassportParameters", T("GraphPassportNamedParameters"), true);
            foreach (var (parameters, direction) in new[] { (function.Inputs, "GraphFunctionInput"), (function.Outputs, "GraphFunctionOutput") })
                foreach (var parameter in parameters)
                    Add("GraphPassportParameter_" + parameter.Id.ToString("N"),
                        EditorLocalization.Format("GraphPassportParameter", T(direction), parameter.Name, parameter.DefaultValue));
            if (function.Inputs.Length + function.Outputs.Length == 0) Add("GraphPassportEmpty", T("GraphPassportNoParameters"));
        }
        else if (selected.Type == GraphNodeTypes.FunctionEntry) Add("GraphPassportHint", T("GraphPassportEntryHint"));
        else if (selected.Type == GraphNodeTypes.CallFunction) Add("GraphPassportHint", T("GraphPassportCallHint"));
        Add("GraphPassportReadOnly", T("GraphPassportReadOnly"));

        var close = MakeButton("GraphClose", () => window.Close());
        close.Name = "GraphPassportClose";
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.IsDefault = true;
        close.IsCancel = true;
        var body = new Grid { RowDefinitions = new("*,Auto"), Margin = new Thickness(14), RowSpacing = 8 };
        body.Children.Add(new ScrollViewer { Content = details, HorizontalScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled });
        Grid.SetRow(close, 1);
        body.Children.Add(close);
        window.Content = body;
        await window.ShowDialog(this);
    }
}
