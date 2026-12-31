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
        var dialog=new Window {Name="GraphFunctionTestDialog",Title=T("GraphFunctionTest"),Width=680,Height=490,
            MinWidth=570,MinHeight=380,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Name="StudioFunctionTest",Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
        var heading=new StackPanel{Spacing=5};
        layout.Children.Add(StudioSurface(heading));
        var workspace=new Grid{ColumnDefinitions=new("220,6,*"),ColumnSpacing=5};
        workspace.ColumnDefinitions[0].MinWidth=185;workspace.ColumnDefinitions[2].MinWidth=240;
        StudioDialog.Divider(workspace,1,0,"StudioFunctionTestDivider");
        var body=new StackPanel{Name="StudioFunctionTestInputs",Spacing=6};
        workspace.Children.Add(StudioDialog.Section(T("GraphFunctionLibraryInputs"),new ScrollViewer
            {Content=body,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled}));
        var report=Label(T("GraphFunctionTestReady"));report.Name="GraphFunctionTestReport";
        var results=StudioDialog.Section(T("GraphFunctionLibraryResults"),new ScrollViewer
            {Content=report,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        Grid.SetColumn(results,2);workspace.Children.Add(results);Grid.SetRow(workspace,1);layout.Children.Add(workspace);
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        Grid.SetRow(actions,2);layout.Children.Add(actions);
        dialog.Content=layout;
        var close=new Button {Name="GraphFunctionTestClose",Content=T("InspectClose")};
        close.Click+=(_,_)=>dialog.Close();
        try
        {
            var package=capture();
            var root=package.Root;
            var title=Label(root.Name,true);title.Name="StudioFunctionTestTitle";title.FontSize=16;
            heading.Children.Add(title);
            if(!string.IsNullOrWhiteSpace(root.Description))heading.Children.Add(Label(root.Description));
            heading.Children.Add(Label(T("GraphFunctionTestHelp")));
            if(root.Inputs.Length==0)body.Children.Add(Label("—"));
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
            var run=new Button {Name="GraphFunctionTestRun",Content=T("GraphFunctionTestRun")};run.Classes.Add("primary");
            var defaults=new Button{Name="StudioFunctionTestDefaults",Content=T("GraphFunctionTestDefaults"),IsEnabled=fields.Count>0};
            defaults.Click+=(_,_)=>{
                foreach(var (parameter,field) in fields)field.Text=parameter.DefaultValue.ToString(CultureInfo.InvariantCulture);
                report.Text=T("GraphFunctionTestReady");
            };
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
            actions.Children.Add(defaults);actions.Children.Add(run);
        }
        catch(GraphDiagnosticException error){report.Text=T("GraphFunctionPortableScope")+" · "+error.Code;}
        catch(Exception error){report.Text=error.Message;}
        actions.Children.Add(close);
        await dialog.ShowDialog(owner);
    }
}
