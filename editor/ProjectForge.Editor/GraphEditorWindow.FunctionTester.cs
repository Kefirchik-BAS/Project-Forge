using System.Globalization;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Test a portable function with explicit Int32 inputs; no game world or source graph changes.</summary>
    private static async Task ShowFunctionTestAsync(Window owner, Func<GraphFunctionPackage> capture)
    {
        var dialog=new Window {Name="GraphFunctionTestDialog",Title=T("GraphFunctionTest"),Width=540,Height=510,
            MinWidth=420,MinHeight=360,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var body=new StackPanel {Margin=new Thickness(14),Spacing=8};
        dialog.Content=new ScrollViewer {Content=body};
        var close=new Button {Name="GraphFunctionTestClose",Content=T("InspectClose"),HorizontalAlignment=HorizontalAlignment.Right};
        close.Click+=(_,_)=>dialog.Close();
        try
        {
            var package=capture();
            var root=package.Root;
            body.Children.Add(Label(root.Name,true));
            body.Children.Add(Label(T("GraphFunctionTestHelp")));
            if(!string.IsNullOrWhiteSpace(root.Description))body.Children.Add(Label(root.Description));
            var report=Label(T("GraphFunctionTestReady"));report.Name="GraphFunctionTestReport";
            var fields=new List<(GraphFunctionParameter Parameter,TextBox Field)>();
            for(int i=0;i<root.Inputs.Length;i++)
            {
                var parameter=root.Inputs[i];
                var field=new TextBox {Name="GraphFunctionTestInput"+i,Text=parameter.DefaultValue.ToString(CultureInfo.InvariantCulture),MaxLength=11};
                field.PropertyChanged+=(_,change)=>
                {if(change.Property==TextBox.TextProperty)report.Text=T("GraphFunctionTestReady");};
                fields.Add((parameter,field));
                body.Children.Add(Label(parameter.Name+" · Int32"));body.Children.Add(field);
            }
            var run=new Button {Name="GraphFunctionTestRun",Content=T("GraphFunctionTestRun")};
            run.Click+=(_,_)=>
            {
                try
                {
                    var inputs=new Dictionary<Guid,int>();
                    foreach(var (parameter,field) in fields)
                    {
                        if(!int.TryParse(field.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int value))
                        {report.Text=EditorLocalization.Format("GraphFunctionTestInvalid",parameter.Name);return;}
                        inputs.Add(parameter.Id,value);
                    }
                    var result=package.RunTest(inputs);
                    var invocation=result.FunctionCalls.FirstOrDefault(c=>c.FunctionId==root.Id&&c.Depth==1)
                        ??throw new InvalidDataException(T("GraphFunctionTestFailed"));
                    var text=new StringBuilder();
                    text.AppendLine(EditorLocalization.Format("GraphFunctionTestSuccess",result.Trace.Length));
                    if(invocation.Outputs.Length==0)text.AppendLine(T("GraphFunctionTestNoResults"));
                    foreach(var output in invocation.Outputs)
                        text.Append(output.Name).Append(" = ").AppendLine(output.Value.ToString(CultureInfo.InvariantCulture));
                    if(!string.IsNullOrEmpty(result.Message))text.AppendLine(result.Message);
                    text.AppendLine(EditorLocalization.Format("GraphFunctionTestCalls",result.FunctionCalls.Length,result.OmittedFunctionCalls));
                    report.Text=text.ToString();
                }
                catch(GraphDiagnosticException error){report.Text=T("GraphFunctionTestFailed")+" · "+error.Code;}
                catch(Exception error){report.Text=T("GraphFunctionTestFailed")+" · "+error.Message;}
            };
            body.Children.Add(run);body.Children.Add(report);
        }
        catch(GraphDiagnosticException error){body.Children.Add(Label(T("GraphFunctionPortableScope")+" · "+error.Code));}
        catch(Exception error){body.Children.Add(Label(error.Message));}
        body.Children.Add(close);
        await dialog.ShowDialog(owner);
    }
}
