using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    // One small form per visited operation. Switching search results never writes to the graph.
    private sealed record StepForm(StackPanel Panel,Func<SceneGraphDraft.StepValues> Read);

    private StepForm? CreateStepForm(string type,Guid? source,Action changed)
    {
        bool integer=SceneGraphDraft.IsInteger(type);
        bool key=SceneGraphDraft.IsKeyEvent(type);
        bool message=type is GraphNodeTypes.Message or GraphNodeTypes.MessageInt;
        bool timer=type==GraphNodeTypes.Timer;
        bool visibility=type==GraphNodeTypes.SetVisible;
        if(!integer&&!key&&!message&&!timer&&!visibility&&
            type is not (GraphNodeTypes.ChangeHealth or GraphNodeTypes.PlayerSpeed or GraphNodeTypes.ZoomCamera))return null;

        var panel=new StackPanel{Spacing=5};
        void Field(string caption,Control control)
        {
            panel.Children.Add(Label(T(caption),true));
            Avalonia.Automation.AutomationProperties.SetName(control,T(caption));
            panel.Children.Add(control);
        }
        ComboBox Pick(string name,string caption,object[] options)
        {
            var box=new ComboBox{Name=name,ItemsSource=options,SelectedIndex=options.Length>0?0:-1,
                HorizontalAlignment=HorizontalAlignment.Stretch};
            Field(caption,box);
            box.SelectionChanged+=(_,_)=>changed();
            return box;
        }
        TextBox Input(string name,string caption,string initial,int limit)
        {
            var box=new TextBox{Name=name,Text=initial,MaxLength=limit,TextWrapping=TextWrapping.Wrap};
            Field(caption,box);
            box.PropertyChanged+=(_,e)=>{if(e.Property==TextBox.TextProperty)changed();};
            return box;
        }

        ComboBox? target=null,operand=null,keys=null;
        TextBox? text=null,number=null;
        CheckBox? flag=null;
        if(key)
            keys=Pick("GraphStepKey","GraphStepKey",_draft.QuickKeys(type).Select(k=>new KeyOption(k,KeyLabel(k))).ToArray());
        if(message)
            text=Input("GraphStepText",type==GraphNodeTypes.Message?"GraphMessage":"GraphMessagePrefix",
                T(type==GraphNodeTypes.Message?"GraphDefaultMessage":"GraphCountPrefix"),type==GraphNodeTypes.Message?300:280);
        if(integer||type==GraphNodeTypes.MessageInt)
        {
            IEnumerable<GraphVariable> variables=source is Guid id?_draft.VariablesForNode(id):_draft.Document.Variables;
            var choices=variables.Select(v=>new Choice(v.Id,v.Name)).ToArray();
            if(choices.Length==0)panel.Children.Add(Label(T("GraphStepNewCounter")));
            else
            {
                bool branch=GraphNodeTypes.Ports(type).Any(p=>p.Id=="false");
                target=Pick("GraphStepVariable",branch?"GraphIntCompareLeft":integer?"GraphIntUpdateTarget":"GraphStepVariable",choices);
                if(integer)
                    operand=Pick("GraphStepOperand",branch?"GraphIntCompareRight":"GraphValue",
                        new[]{new Choice(Guid.Empty,T("GraphNumberChoice"))}.Concat(choices).ToArray());
            }
        }
        if(visibility)
        {
            var objects=_scene.Entities.Where(e=>_draft.IsQuickTarget(e.Id)).ToArray();
            var duplicates=objects.GroupBy(e=>e.Name).Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet();
            target=Pick("GraphStepTarget","GraphVisualTarget",objects.Select(e=>new Choice(e.Id,
                duplicates.Contains(e.Name)?e.Name+" · "+e.Id.ToString("N")[..6]:e.Name)).ToArray());
        }
        if(integer||timer||type is GraphNodeTypes.ChangeHealth or GraphNodeTypes.ZoomCamera or GraphNodeTypes.PlayerSpeed)
        {
            var (caption,initial)=type switch
            {
                GraphNodeTypes.Timer=>("GraphTimerTicks","60"),
                GraphNodeTypes.ChangeHealth=>("GraphHealthRange","-10"),
                GraphNodeTypes.ZoomCamera=>("GraphZoomRange","150"),
                GraphNodeTypes.PlayerSpeed=>("GraphStepSpeed","100"),
                _=>("GraphValue","1")
            };
            number=Input("GraphStepNumber",caption,initial,32);
            if(operand is not null)
            {
                var numberLabel=panel.Children[panel.Children.Count-2];
                numberLabel.IsVisible=false;
                operand.SelectionChanged+=(_,_)=>number.IsVisible=operand.SelectedIndex==0;
            }
        }
        if(timer||visibility)
        {
            flag=new CheckBox{Name="GraphStepFlag",Content=T(timer?"GraphTimerRepeat":"GraphVisible"),IsChecked=timer};
            panel.Children.Add(flag);
        }

        SceneGraphDraft.StepValues Read()
        {
            var value=0;
            var right=operand?.SelectedItem is Choice choice&&choice.Id!=Guid.Empty?(Guid?)choice.Id:null;
            if(number is not null&&right is null&&!int.TryParse(number.Text,out value))
                throw new InvalidOperationException(T("GraphIntInvalid"));
            if(integer&&right is null&&value==0&&GraphNodeTypes.RequiresNonZero(type))
                throw new InvalidOperationException(T("GraphDivisorInvalid"));
            if(timer&&(value<1||value>GraphCompiler.MaxTimerTicks))throw new InvalidOperationException(T("GraphTimerInvalid"));
            if(type==GraphNodeTypes.ChangeHealth&&(value < -100||value>100))throw new InvalidOperationException(T("GraphHealthInvalid"));
            if(type==GraphNodeTypes.PlayerSpeed&&(value<0||value>400))throw new InvalidOperationException(T("GraphPlayerSpeedInvalid"));
            if(type==GraphNodeTypes.ZoomCamera&&(value<15||value>400))throw new InvalidOperationException(T("GraphZoomInvalid"));
            if(type==GraphNodeTypes.Message&&string.IsNullOrWhiteSpace(text?.Text))throw new InvalidOperationException(T("GraphMessageInvalid"));
            if(key&&keys?.SelectedItem is not KeyOption)throw new InvalidOperationException(T("GraphKeyInvalid"));
            if(target is not null&&target.SelectedItem is not Choice)
                throw new InvalidOperationException(T(visibility?"GraphVisualTargetInvalid":"GraphVariableInvalid"));
            return new SceneGraphDraft.StepValues((keys?.SelectedItem as KeyOption)?.Key??text?.Text??"",
                (target?.SelectedItem as Choice)?.Id,value,right,flag?.IsChecked==true,flag?.IsChecked==true);
        }
        return new StepForm(panel,Read);
    }
}
