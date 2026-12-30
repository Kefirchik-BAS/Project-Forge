using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Search ready rules and review the exact object, event, parameters and ordered defaults before filling the form.</summary>
    private async Task<GraphRuleRecipeCatalog.Filled?> ChooseRuleRecipeAsync(Window owner,ForgeSceneEntity entity)
    {
        var snapshot=_draft.Document;
        var available=GraphRuleRecipeCatalog.Compatible(_draft,entity.Id);
        var dialog=new Window{Name="RuleRecipesWindow",Title=T("RuleRecipes"),Width=750,Height=510,
            MinWidth=460,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),
            ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12,RowSpacing=8};
        var search=new TextBox{Name="RuleRecipeSearch",PlaceholderText=T("RuleRecipeSearch"),MaxLength=128};
        layout.Children.Add(search);
        var list=new ListBox{Name="RuleRecipeList"};
        Grid.SetRow(list,1);layout.Children.Add(list);
        var right=new StackPanel{Spacing=8};
        var details=new StackPanel{Spacing=8};
        var bindingLabel=Label(T("RuleRecipeParameter"),true);
        var binding=new ComboBox{Name="RuleRecipeParameter",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        right.Children.Add(ObjectCard(entity));right.Children.Add(bindingLabel);right.Children.Add(binding);right.Children.Add(details);
        var scroll=new ScrollViewer{Content=right};
        Grid.SetRow(scroll,0);Grid.SetColumn(scroll,1);Grid.SetRowSpan(scroll,2);layout.Children.Add(scroll);
        var count=Label("");count.Name="RuleRecipeCount";
        Grid.SetRow(count,2);layout.Children.Add(count);
        var note=Label(T("RuleRecipeReplace"));Grid.SetColumn(note,1);Grid.SetRow(note,2);layout.Children.Add(note);
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8};
        var fill=new Button{Name="RuleRecipeFill",Content=T("RuleRecipeFill")};
        var cancel=MakeButton("GraphTraceClose",()=>dialog.Close());
        buttons.Children.Add(cancel);buttons.Children.Add(fill);
        Grid.SetRow(buttons,3);Grid.SetColumnSpan(buttons,2);layout.Children.Add(buttons);
        dialog.Content=layout;
        string VariableName(Guid id)=>snapshot.Variables.Single(v=>v.Id==id).Name+" ["+id.ToString("N")[..8]+"]";
        string StepCaption(SceneGraphDraft.RuleAction step)
        {
            if(step.Type==GraphNodeTypes.SetVisible)return T(step.Visible?"ObjShow":"ObjHide");
            var label=NodeLabel(step.Type);
            if(step.Destination is Guid dest)return label+" · "+VariableName(dest)+" · "+step.Amount;
            if(step.Operand is Guid operand)return label+" · "+VariableName(operand);
            if(step.Type==GraphNodeTypes.ControlAnimation)return label+" · "+AnimationActionLabel(step.Text!);
            if(GraphNodeTypes.IsPairTransformCommand(step.Type)||GraphNodeTypes.IsPairPhysics2DCommand(step.Type))
                return label+" · X: "+step.Amount+" · Y: "+step.SecondaryAmount;
            if(SceneGraphDraft.RuleVisualNumber(step.Type)||GraphNodeTypes.IsTransformCommand(step.Type)||GraphNodeTypes.IsPhysics2DCommand(step.Type))
                return label+" · "+step.Amount;
            return label;
        }
        GraphRuleRecipeCatalog.Filled? filled=null;
        void ShowDetails()
        {
            details.Children.Clear();filled=null;fill.IsEnabled=false;
            if(list.SelectedItem is not GraphRuleRecipeCatalog.Recipe recipe||!ReferenceEquals(snapshot,_draft.Document))return;
            details.Children.Add(Label(recipe.Title,true));details.Children.Add(Label(recipe.Description));
            Guid? parameter=(binding.SelectedItem as Choice)?.Id;
            if(recipe.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&!parameter.HasValue)return;
            try{filled=GraphRuleRecipeCatalog.Bind(_draft,entity.Id,recipe,parameter);}
            catch(InvalidOperationException error){details.Children.Add(Label(error.Message));return;}
            if(filled.WatchVariable is Guid watched)
            {
                details.Children.Add(Label(T("ObjEvent")+": "+VariableName(watched)+" · "+T("ParamChanged"),true));
                details.Children.Add(Label(T("RuleRecipeWatchHelp")));
            }
            else
            {
                if(recipe.Id is "Recharge" or "Countdown" or "Spend")details.Children.Add(Label(T("RuleRecipeLocalParameterHelp")));
                details.Children.Add(Label(T("ObjEvent")+": "+NodeLabel(recipe.Event),true));
                if(recipe.Event==GraphNodeTypes.Timer)details.Children.Add(Label(EditorLocalization.Format("GraphTimerSummary",recipe.Ticks,
                    T(recipe.Repeat?"GraphTimerRepeat":"GraphTimerOnce"))));
            }
            if(SceneGraphDraft.IsMovementEvent(recipe.Event))details.Children.Add(Label(T("RulePlayerMovementHelp")));
            if(SceneGraphDraft.IsKeyEvent(recipe.Event))details.Children.Add(Label(T("RuleRecipeKeyHelp")));
            if(filled.Condition is {} condition)
            {
                string comparison=condition.Comparison switch {GraphNodeTypes.BranchIntEq=>"=",GraphNodeTypes.BranchIntLt=>"<",GraphNodeTypes.BranchIntGt=>">",_=>"?"};
                details.Children.Add(Label(T("ObjRuleIf")+" "+VariableName(condition.Variable)+" "+comparison+" "+condition.Value));
            }
            void Path(string title,IReadOnlyList<SceneGraphDraft.RuleAction> steps)
            {
                if(steps.Count==0)return;
                details.Children.Add(Label(T(title),true));
                for(int i=0;i<steps.Count;i++)details.Children.Add(Label((i+1)+". "+StepCaption(steps[i])));
            }
            Path("RuleThen",filled.Actions);Path("RuleElse",filled.Otherwise);
            fill.IsEnabled=true;
        }
        bool changing=false;
        void Selection(Guid? keep=null)
        {
            var selected=keep??(binding.SelectedItem as Choice)?.Id;
            var parameters=list.SelectedItem is GraphRuleRecipeCatalog.Recipe recipe
                ?GraphRuleRecipeCatalog.Parameters(_draft,entity.Id,recipe).Select(p=>new Choice(p.Key,p.Value.Label+" ["+p.Key.ToString("N")[..8]+"]")).ToArray():[];
            changing=true;
            try
            {
                bindingLabel.IsVisible=binding.IsVisible=parameters.Length>0;binding.ItemsSource=parameters;
                binding.SelectedItem=parameters.FirstOrDefault(p=>p.Id==selected)??parameters.FirstOrDefault();
            }
            finally{changing=false;}
            ShowDetails();
        }
        void Filter()
        {
            var selected=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id;
            var parameter=(binding.SelectedItem as Choice)?.Id;
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var results=available.Where(r=>{
                var haystack=r.Title+" "+r.Description+" "+(GraphRuleRecipeCatalog.IsWatch(r)?T("ParamChanged"):NodeLabel(r.Event))+" "+string.Join(" ",r.Actions.Select(StepCaption));
                return words.All(word=>haystack.Contains(word,StringComparison.OrdinalIgnoreCase));
            }).ToArray();
            changing=true;
            try
            {
                list.ItemsSource=results;
                list.SelectedItem=results.FirstOrDefault(r=>r.Id==selected)??results.FirstOrDefault();
            }
            finally{changing=false;}
            count.Text=EditorLocalization.Format("RuleRecipeCount",results.Length);
            Selection((list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id==selected?parameter:null);
        }
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>{if(!changing)Selection();};
        binding.SelectionChanged+=(_,_)=>{if(!changing)ShowDetails();};
        fill.Click+=(_,_)=>{
            if(ReferenceEquals(snapshot,_draft.Document)&&filled is not null)dialog.Close(filled);
            else fill.IsEnabled=false;
        };
        Filter();
        return await dialog.ShowDialog<GraphRuleRecipeCatalog.Filled?>(owner);
    }
}
