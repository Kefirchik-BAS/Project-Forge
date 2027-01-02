using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Show the proposed binding and an isolated comparison. No graph execution or variable writes.</summary>
    private Control? BuildIntegerFields(GraphNode node,ComboBox left,ComboBox right,TextBox literal,bool compare)
    {
        left.Name="GraphIntegerLeft";
        right.Name="GraphIntegerRight";
        _inspector.Children.Add(Label(T(compare?"GraphIntCompareRight":"GraphIntSource")));
        _inspector.Children.Add(right);
        Avalonia.Automation.AutomationProperties.SetName(literal,T("GraphValue"));
        _inspector.Children.Add(literal);
        var formula=Label(IntegerBindingSummary(node),true);
        formula.Name="GraphIntegerBindingPreview";
        _inspector.Children.Add(formula);
        var result=Label("",true);
        result.Name="GraphTrialOutcome";
        var sampleA=new TextBox {Name="GraphTrialLeft",MinWidth=0};
        var sampleB=new TextBox {Name="GraphTrialRight",MinWidth=0};
        var nameA=Label("");
        var nameB=Label("");
        var trial=new StackPanel {Spacing=5,Children={Label(T("GraphTrialValues"),true),nameA,sampleA,nameB,sampleB,result}};
        Guid? previousA=null,previousB=null;
        bool updating=false;
        // A sample stays local to the current choice, even when both sides use one variable.
        void Sample(Choice choice,TextBlock caption,TextBox field,ref Guid? previous)
        {
            if(previous==choice.Id)return;
            previous=choice.Id;
            caption.Text=choice.Label;
            Avalonia.Automation.AutomationProperties.SetName(field,T("GraphTrialValues")+" · "+choice.Label);
            var variable=_draft.VariablesForNode(node.Id).FirstOrDefault(v=>v.Id==choice.Id);
            field.Text=variable?.DefaultValue?.ToString()??"0";
        }

        void Update()
        {
            if(updating)return;
            updating=true;
            try
            {
                var a=left.SelectedItem as Choice;
                var b=right.SelectedItem as Choice;
                bool constant=b?.Id==Guid.Empty;
                literal.IsVisible=literal.IsEnabled=constant;
                trial.IsVisible=false;
                formula.Foreground=Brushes.Salmon;
                if(a is null||b is null){formula.Text=T("GraphVariableInvalid");return;}
                int rhs=0;
                if(constant&&!int.TryParse(literal.Text,out rhs)){formula.Text=T("GraphIntInvalid");return;}
                if(constant&&rhs==0&&GraphNodeTypes.RequiresNonZero(node.NodeTypeId))
                {formula.Text=T("GraphDivisorInvalid");return;}
                formula.Text=IntegerExpression(node.NodeTypeId,FormulaName(a.Label),
                    constant?rhs.ToString(System.Globalization.CultureInfo.InvariantCulture):FormulaName(b.Label));
                formula.Foreground=Brushes.LightSteelBlue;
                if(!compare)return;
                trial.IsVisible=true;
                Sample(a,nameA,sampleA,ref previousA);
                bool second=!constant&&a.Id!=b.Id;
                nameB.IsVisible=sampleB.IsVisible=second;
                if(second)Sample(b,nameB,sampleB,ref previousB);
                if(!int.TryParse(sampleA.Text,out int lhs)||(second&&!int.TryParse(sampleB.Text,out rhs)))
                {result.Text=T("GraphIntInvalid");result.Foreground=Brushes.Salmon;return;}
                if(a.Id==b.Id)rhs=lhs;
                bool? pass=node.NodeTypeId switch
                {
                    GraphNodeTypes.BranchIntGe=>lhs>=rhs, GraphNodeTypes.BranchIntGt=>lhs>rhs,
                    GraphNodeTypes.BranchIntLe=>lhs<=rhs, GraphNodeTypes.BranchIntLt=>lhs<rhs,
                    GraphNodeTypes.BranchIntEq=>lhs==rhs, GraphNodeTypes.BranchIntNe=>lhs!=rhs,
                    _=>null
                };
                if(pass is null){trial.IsVisible=false;return;}
                result.Foreground=pass.Value?Brushes.MediumAquamarine:Brushes.Salmon;
                result.Text=CardPortLabel(node,pass.Value?"true":"false",true);
            }
            finally{updating=false;}
        }
        left.SelectionChanged+=(_,_)=>Update();
        right.SelectionChanged+=(_,_)=>Update();
        literal.TextChanged+=(_,_)=>Update();
        sampleA.TextChanged+=(_,_)=>Update();
        sampleB.TextChanged+=(_,_)=>Update();
        Update();
        if(!compare)return null;
        return new Border {Background=Brush.Parse("#18202D"),CornerRadius=new CornerRadius(5),
            Padding=new Thickness(9),Child=trial};
    }
}
