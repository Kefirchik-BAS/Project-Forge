using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Search ready rules and review the exact object, event and ordered defaults before filling the form.</summary>
    private async Task<GraphRuleRecipeCatalog.Recipe?> ChooseRuleRecipeAsync(Window owner,ForgeSceneEntity entity)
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
        var details=new StackPanel{Spacing=8};
        var scroll=new ScrollViewer{Content=details};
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
        string StepCaption(SceneGraphDraft.RuleAction step)
        {
            if(step.Type==GraphNodeTypes.SetVisible)return T(step.Visible?"ObjShow":"ObjHide");
            var label=NodeLabel(step.Type);
            if(step.Type==GraphNodeTypes.ControlAnimation)return label+" · "+AnimationActionLabel(step.Text!);
            if(GraphNodeTypes.IsPairTransformCommand(step.Type)||GraphNodeTypes.IsPairPhysics2DCommand(step.Type))
                return label+" · X: "+step.Amount+" · Y: "+step.SecondaryAmount;
            if(SceneGraphDraft.RuleVisualNumber(step.Type)||GraphNodeTypes.IsTransformCommand(step.Type)||GraphNodeTypes.IsPhysics2DCommand(step.Type))
                return label+" · "+step.Amount;
            return label;
        }
        void ShowDetails()
        {
            details.Children.Clear();
            details.Children.Add(ObjectCard(entity));
            fill.IsEnabled=list.SelectedItem is GraphRuleRecipeCatalog.Recipe&&ReferenceEquals(snapshot,_draft.Document);
            if(list.SelectedItem is not GraphRuleRecipeCatalog.Recipe recipe)return;
            details.Children.Add(Label(recipe.Title,true));details.Children.Add(Label(recipe.Description));
            details.Children.Add(Label(T("ObjEvent")+": "+NodeLabel(recipe.Event),true));
            if(recipe.Event==GraphNodeTypes.Timer)details.Children.Add(Label(EditorLocalization.Format("GraphTimerSummary",recipe.Ticks,
                T(recipe.Repeat?"GraphTimerRepeat":"GraphTimerOnce"))));
            if(SceneGraphDraft.IsMovementEvent(recipe.Event))details.Children.Add(Label(T("RulePlayerMovementHelp")));
            if(SceneGraphDraft.IsKeyEvent(recipe.Event))details.Children.Add(Label(T("RuleRecipeKeyHelp")));
            details.Children.Add(Label(T("RuleThen"),true));
            for(int i=0;i<recipe.Actions.Count;i++)details.Children.Add(Label((i+1)+". "+StepCaption(recipe.Actions[i])));
        }
        void Filter()
        {
            var selected=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id;
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var results=available.Where(r=>{
                var haystack=r.Title+" "+r.Description+" "+NodeLabel(r.Event)+" "+string.Join(" ",r.Actions.Select(StepCaption));
                return words.All(word=>haystack.Contains(word,StringComparison.OrdinalIgnoreCase));
            }).ToArray();
            list.ItemsSource=results;
            list.SelectedItem=results.FirstOrDefault(r=>r.Id==selected)??results.FirstOrDefault();
            count.Text=EditorLocalization.Format("RuleRecipeCount",results.Length);
            ShowDetails();
        }
        search.TextChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>ShowDetails();
        fill.Click+=(_,_)=>{
            if(ReferenceEquals(snapshot,_draft.Document)&&list.SelectedItem is GraphRuleRecipeCatalog.Recipe selected&&
                GraphRuleRecipeCatalog.Compatible(_draft,entity.Id).Any(r=>r.Id==selected.Id))
                dialog.Close(selected);
            else fill.IsEnabled=false;
        };
        Filter();
        return await dialog.ShowDialog<GraphRuleRecipeCatalog.Recipe?>(owner);
    }
}
