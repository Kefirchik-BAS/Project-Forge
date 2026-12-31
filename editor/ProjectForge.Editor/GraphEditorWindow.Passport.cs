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
            Width = 820, Height = 540, MinWidth = 570, MinHeight = 360,
            WindowStartupLocation = WindowStartupLocation.CenterOwner
        };
        var details = new StackPanel { Spacing = 8 };
        var identity=new StackPanel{Spacing=5};
        void Add(string name, string text, bool heading = false,Panel? target=null)
        {
            (target??details).Children.Add(new TextBlock { Name = name, Text = text, TextWrapping = TextWrapping.Wrap,
                FontWeight = heading ? FontWeight.SemiBold : FontWeight.Normal });
        }
        Add("GraphPassportName", selected.Label, true,identity);
        Add("GraphPassportCategory", T(PaletteCategories[PaletteCategory(selected.Type)]),target:identity);
        Add("GraphPassportPurpose",GraphNodePurposeCatalog.Describe(selected.Type),target:identity);
        Add("GraphPassportType", selected.Type,target:identity);
        details.Children.Add(StudioAssetCatalog.Surface(identity));

        // Render the compiler's declared flow, not a guessed preview or executable node.
        var ports=GraphNodeTypes.Ports(selected.Type);
        var incoming=new StackPanel{Spacing=5};
        var outgoing=new StackPanel{Spacing=5};
        foreach (var port in ports)
        {
            bool input=port.Direction=="input";
            string direction = T(input ? "GraphPassportInput" : "GraphPassportOutput");
            string cardinality = T(port.Cardinality == "multiple" ? "GraphPassportMultiple" : "GraphPassportSingle");
            var card=new StackPanel{Spacing=3};
            Add("GraphPassportPort_"+port.Id,
                EditorLocalization.Format("GraphPassportPort", direction + " · " + PortLabel(port.Id), port.DataType, cardinality),target:card);
            var border=StudioAssetCatalog.Surface(card);
            border.BorderBrush=Brush.Parse(input?"#6EA7C1":"#CDA25E");
            (input?incoming:outgoing).Children.Add(border);
        }
        if(incoming.Children.Count==0)Add("GraphPassportNoInputs",T("GraphPassportNoPorts"),target:incoming);
        if(outgoing.Children.Count==0)Add("GraphPassportNoOutputs",T("GraphPassportNoPorts"),target:outgoing);
        var flow=new Grid{ColumnDefinitions=new("*,Auto,*,Auto,*"),ColumnSpacing=7};
        flow.Children.Add(StudioDialog.Section(T("GraphPassportInput"),incoming));
        var arrowIn=new TextBlock{Text="→",FontSize=21,VerticalAlignment=VerticalAlignment.Center,Opacity=.8,IsVisible=ports.Any(port=>port.Direction=="input")};
        Grid.SetColumn(arrowIn,1);flow.Children.Add(arrowIn);
        var nodeCard=StudioAssetCatalog.Surface(new StackPanel{Spacing=6,Children={
            new TextBlock{Text=selected.Label,FontWeight=FontWeight.Bold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=T(PaletteCategories[PaletteCategory(selected.Type)]),TextWrapping=TextWrapping.Wrap,FontSize=11}
        }});
        nodeCard.BorderBrush=Brush.Parse("#D9AA62");nodeCard.VerticalAlignment=VerticalAlignment.Center;
        Grid.SetColumn(nodeCard,2);flow.Children.Add(nodeCard);
        var arrowOut=new TextBlock{Text="→",FontSize=21,VerticalAlignment=VerticalAlignment.Center,Opacity=.8,IsVisible=ports.Any(port=>port.Direction=="output")};
        Grid.SetColumn(arrowOut,3);flow.Children.Add(arrowOut);
        var outPanel=StudioDialog.Section(T("GraphPassportOutput"),outgoing);
        Grid.SetColumn(outPanel,4);flow.Children.Add(outPanel);
        var flowBody=new StackPanel{Spacing=5};
        Add("GraphPassportFlowHeading",T("GraphPassportFlow"),true,flowBody);
        flowBody.Children.Add(flow);details.Children.Add(StudioAssetCatalog.Surface(flowBody));
        if (selected.Function is { } function)
        {
            var parametersPanel=new StackPanel{Spacing=5};
            Add("GraphPassportFunctionId", function.Id.ToString("D"),target:parametersPanel);
            if (!string.IsNullOrWhiteSpace(function.Description)) Add("GraphPassportDescription", function.Description,target:parametersPanel);
            Add("GraphPassportParameters", T("GraphPassportNamedParameters"), true,parametersPanel);
            foreach (var (parameters, direction) in new[] { (function.Inputs, "GraphFunctionInput"), (function.Outputs, "GraphFunctionOutput") })
                foreach (var parameter in parameters)
                    Add("GraphPassportParameter_" + parameter.Id.ToString("N"),
                        EditorLocalization.Format("GraphPassportParameter", T(direction), parameter.Name, parameter.DefaultValue),target:parametersPanel);
            if (function.Inputs.Length + function.Outputs.Length == 0) Add("GraphPassportEmpty", T("GraphPassportNoParameters"),target:parametersPanel);
            details.Children.Add(StudioAssetCatalog.Surface(parametersPanel));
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
