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
        var animation=SceneAnimationLibrary.Read(entity);
        var animationCaptions=ScriptAnimationCaptions(entity);
        Choice[] EventChoices(GraphRuleRecipeCatalog.Recipe recipe)
        {
            string field=recipe.Event==GraphNodeTypes.AnimationCompleted?"clip_id":"marker_id";
            return GraphRuleRecipeCatalog.AnimationEvents(_draft,entity.Id,recipe)
                .Where(id=>recipe.Event!=GraphNodeTypes.AnimationCompleted||animation?.Find(id) is {Clip.Loop:false})
                .Where(id=>animationCaptions.ContainsKey(new(field,id)))
                .Select(id=>new Choice(id,animationCaptions[new(field,id)]+" ["+id.ToString("N")[..8]+"]")).ToArray();
        }
        Choice[] ClipChoices(GraphRuleRecipeCatalog.Recipe recipe,Guid? animationEvent)=>
            GraphRuleRecipeCatalog.AnimationClips(_draft,entity.Id,recipe,animationEvent)
            .Where(id=>animationCaptions.ContainsKey(new("clip_id",id)))
            .Select(id=>new Choice(id,animationCaptions[new("clip_id",id)]+" ["+id.ToString("N")[..8]+"]")).ToArray();
        var available=GraphRuleRecipeCatalog.Compatible(_draft,entity.Id)
            .Where(r=>!r.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)||EventChoices(r).Length>0).ToArray();
        var dialog=new Window{Name="RuleRecipesWindow",Title=T("RuleRecipes"),Width=750,Height=510,
            MinWidth=460,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto,Auto"),
            ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12,RowSpacing=8};
        var search=new TextBox{Name="RuleRecipeSearch",PlaceholderText=T("RuleRecipeSearch"),MaxLength=128};
        var filters=new StackPanel{Spacing=5};
        filters.Children.Add(search);
        var categories=Enum.GetValues<GraphRuleRecipeCatalog.Category>();
        var eventCategories=Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>();
        var categoryFilter=new ComboBox{Name="RuleRecipeCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(c=>GraphRuleRecipeCatalog.CategoryLabel(c)+" ("+available.Count(r=>GraphRuleRecipeCatalog.Matches(r,c))+")").ToArray(),SelectedIndex=0};
        var eventFilter=new ComboBox{Name="RuleRecipeEventCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=eventCategories.Select(c=>GraphRuleRecipeCatalog.EventCategoryLabel(c)+" ("+available.Count(r=>GraphRuleRecipeCatalog.Matches(r,c))+")").ToArray(),SelectedIndex=0};
        filters.Children.Add(categoryFilter);filters.Children.Add(eventFilter);
        layout.Children.Add(filters);
        var list=new ListBox{Name="RuleRecipeList"};
        Grid.SetRow(list,1);layout.Children.Add(list);
        var right=new StackPanel{Spacing=8};
        var details=new StackPanel{Spacing=8};
        var bindingLabel=Label(T("RuleRecipeParameter"),true);
        var binding=new ComboBox{Name="RuleRecipeParameter",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        var eventLabel=Label(T("RuleRecipeAnimationEvent"),true);
        var eventBinding=new ComboBox{Name="RuleRecipeAnimationEvent",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ObjAnimationBindingSelect")};
        var clipLabel=Label(T("RuleRecipeAnimationClip"),true);
        var clipBinding=new ComboBox{Name="RuleRecipeAnimationClip",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ObjAnimationBindingSelect")};
        right.Children.Add(ObjectCard(entity));right.Children.Add(bindingLabel);right.Children.Add(binding);
        right.Children.Add(eventLabel);right.Children.Add(eventBinding);right.Children.Add(clipLabel);right.Children.Add(clipBinding);right.Children.Add(details);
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
            if(step.Type==GraphNodeTypes.SelectAnimation&&step.Clip is Guid clip)
                return label+" · "+animationCaptions.GetValueOrDefault(new("clip_id",clip))+" ["+clip.ToString("N")[..8]+"]";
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
            Guid? animationEvent=(eventBinding.SelectedItem as Choice)?.Id,animationClip=(clipBinding.SelectedItem as Choice)?.Id;
            if(recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)&&!animationEvent.HasValue||
                recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)&&!animationClip.HasValue)return;
            try{filled=GraphRuleRecipeCatalog.Bind(_draft,entity.Id,recipe,parameter,animationEvent,animationClip);}
            catch(InvalidOperationException error){details.Children.Add(Label(error.Message));return;}
            if(filled.WatchVariable is Guid watched)
            {
                details.Children.Add(Label(T("ObjEvent")+": "+VariableName(watched)+" · "+T("ParamChanged"),true));
                details.Children.Add(Label(T("RuleRecipeWatchHelp")));
            }
            else
            {
                details.Children.Add(Label(T("ObjEvent")+": "+NodeLabel(recipe.Event)+(filled.AnimationEvent.HasValue?" · "+eventBinding.SelectedItem:""),true));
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
        static Guid? Selected(ComboBox box)=>(box.SelectedItem as Choice)?.Id;
        static void SetChoices(ComboBox box,Choice[] choices,Guid? keep,bool defaultFirst)
        {
            box.ItemsSource=choices;
            box.SelectedItem=choices.FirstOrDefault(c=>c.Id==keep)??(defaultFirst||choices.Length==1?choices.FirstOrDefault():null);
        }
        void Selection(Guid? keepParameter=null,Guid? keepEvent=null,Guid? keepClip=null)
        {
            var recipe=list.SelectedItem as GraphRuleRecipeCatalog.Recipe;
            Choice[] parameters=recipe is null?[]:GraphRuleRecipeCatalog.Parameters(_draft,entity.Id,recipe)
                .Select(p=>new Choice(p.Key,p.Value.Label+" ["+p.Key.ToString("N")[..8]+"]")).ToArray();
            changing=true;
            try
            {
                bindingLabel.IsVisible=binding.IsVisible=recipe?.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&recipe is not null;
                SetChoices(binding,parameters,keepParameter,true);
                eventLabel.IsVisible=eventBinding.IsVisible=recipe?.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)==true;
                SetChoices(eventBinding,recipe is null?[]:EventChoices(recipe),keepEvent,false);
                clipLabel.IsVisible=clipBinding.IsVisible=recipe?.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)==true;
                SetChoices(clipBinding,recipe is null?[]:ClipChoices(recipe,Selected(eventBinding)),keepClip,false);
            }
            finally{changing=false;}
            ShowDetails();
        }
        void Filter()
        {
            var selected=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id;
            var parameter=Selected(binding);var animEvent=Selected(eventBinding);var animClip=Selected(clipBinding);
            var words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var category=categories[Math.Max(0,categoryFilter.SelectedIndex)];
            var eventCategory=eventCategories[Math.Max(0,eventFilter.SelectedIndex)];
            var results=available.Where(r=>{
                if(!GraphRuleRecipeCatalog.Matches(r,category)||!GraphRuleRecipeCatalog.Matches(r,eventCategory))return false;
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
            bool same=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id==selected;
            Selection(same?parameter:null,same?animEvent:null,same?animClip:null);
        }
        search.TextChanged+=(_,_)=>Filter();
        categoryFilter.SelectionChanged+=(_,_)=>Filter();
        eventFilter.SelectionChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>{if(!changing)Selection(Selected(binding));};
        binding.SelectionChanged+=(_,_)=>{if(!changing)ShowDetails();};
        clipBinding.SelectionChanged+=(_,_)=>{if(!changing)ShowDetails();};
        eventBinding.SelectionChanged+=(_,_)=>{
            if(changing)return;
            changing=true;
            try
            {
                var recipe=list.SelectedItem as GraphRuleRecipeCatalog.Recipe;
                SetChoices(clipBinding,recipe is null?[]:ClipChoices(recipe,Selected(eventBinding)),Selected(clipBinding),false);
            }
            finally{changing=false;}
            ShowDetails();
        };
        fill.Click+=(_,_)=>{
            if(ReferenceEquals(snapshot,_draft.Document)&&filled is not null)dialog.Close(filled);
            else fill.IsEnabled=false;
        };
        Filter();
        return await dialog.ShowDialog<GraphRuleRecipeCatalog.Filled?>(owner);
    }
}
