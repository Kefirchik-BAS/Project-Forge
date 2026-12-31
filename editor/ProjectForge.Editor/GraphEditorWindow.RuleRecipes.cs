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
        var available=GraphRuleRecipeCatalog.Compatible(_draft,entity.Id,allowNewParameter:true)
            .Where(r=>!r.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)||EventChoices(r).Length>0).ToArray();
        var dialog=new Window{Name="RuleRecipesWindow",Title=T("RuleRecipes"),Width=830,Height=590,
            MinWidth=570,MinHeight=410,WindowStartupLocation=WindowStartupLocation.CenterOwner};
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
        ConfigureStudioRecipeSearch(dialog,search);
        var list=new ListBox{Name="RuleRecipeList"};
        list.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<GraphRuleRecipeCatalog.Recipe>((recipe,_)=>recipe is null?new Border():
            StudioRecipeRow(recipe.Id,recipe.Title,"⚡ "+(GraphRuleRecipeCatalog.IsWatch(recipe)?T("ParamChanged"):NodeLabel(recipe.Event)),recipe.Description));
        var right=new StackPanel{Spacing=8};
        var recipeHeading=Label("",true);recipeHeading.Name="StudioRecipeTitle";recipeHeading.FontSize=16;
        var description=Label("");
        right.Children.Add(StudioSurface(new StackPanel{Spacing=4,Children={recipeHeading,description}}));
        var details=new StackPanel{Spacing=8};
        var bindingLabel=Label(T("RuleRecipeParameter"),true);
        var binding=new ComboBox{Name="RuleRecipeParameter",HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        var eventLabel=Label(T("RuleRecipeAnimationEvent"),true);
        var eventBinding=new ComboBox{Name="RuleRecipeAnimationEvent",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ObjAnimationBindingSelect")};
        var clipLabel=Label(T("RuleRecipeAnimationClip"),true);
        var clipBinding=new ComboBox{Name="RuleRecipeAnimationClip",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ObjAnimationBindingSelect")};
        right.Children.Add(bindingLabel);right.Children.Add(binding);
        var newFields=new StackPanel{Spacing=5,IsVisible=false};
        var newName=new TextBox{Name="RuleRecipeNewName",MaxLength=80};
        var initial=new TextBox{Name="RuleRecipeNewInitial",MaxLength=11};
        var minimum=new TextBox{Name="RuleRecipeNewMinimum",MaxLength=11};
        var maximum=new TextBox{Name="RuleRecipeNewMaximum",MaxLength=11};
        var bounds=new StackPanel{Spacing=4};
        bounds.Children.Add(Label(T("OwnMin")));bounds.Children.Add(minimum);
        bounds.Children.Add(Label(T("OwnMax")));bounds.Children.Add(maximum);
        var newKey=new ComboBox{Name="RuleRecipeNewKey",HorizontalAlignment=HorizontalAlignment.Stretch};
        var keyFields=new StackPanel{Spacing=4};
        keyFields.Children.Add(Label(T("ObjKey")));keyFields.Children.Add(newKey);
        var ticks=new TextBox{Name="RuleRecipeNewTicks",MaxLength=5};
        var repeat=new CheckBox{Name="RuleRecipeNewRepeat",Content=T("GraphTimerRepeat")};
        var timerFields=new StackPanel{Spacing=4};
        timerFields.Children.Add(Label(T("GraphTimerTicks")));timerFields.Children.Add(ticks);timerFields.Children.Add(repeat);
        newFields.Children.Add(Label(T("RuleRecipeNewParameterHelp"),true));
        newFields.Children.Add(Label(T("ObjInlineName")));newFields.Children.Add(newName);
        newFields.Children.Add(Label(T("ObjInlineInitial")));newFields.Children.Add(initial);
        newFields.Children.Add(bounds);newFields.Children.Add(keyFields);newFields.Children.Add(timerFields);
        var libraryName=new TextBox{Name="RuleRecipeLibraryName",MaxLength=72,PlaceholderText=T("ObjName")};
        var libraryStatus=Label("");libraryStatus.Name="RuleRecipeLibraryStatus";
        newFields.Children.Add(Label(T("RecipeLibraryName")));newFields.Children.Add(libraryName);newFields.Children.Add(libraryStatus);
        right.Children.Add(newFields);
        right.Children.Add(eventLabel);right.Children.Add(eventBinding);right.Children.Add(clipLabel);right.Children.Add(clipBinding);
        var pairPanel=new StackPanel{Spacing=5,IsVisible=false};
        var pairSearch=new TextBox{Name="RuleRecipePairSearch",PlaceholderText=T("RulePairSearch"),MaxLength=100};
        var pairBinding=new ComboBox{Name="RuleRecipePair",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("RulePairChoose")};
        var pairPreview=new StackPanel{Spacing=3};
        pairPanel.Children.Add(Label(T("RulePairOther"),true));pairPanel.Children.Add(pairSearch);pairPanel.Children.Add(pairBinding);pairPanel.Children.Add(pairPreview);
        right.Children.Add(pairPanel);right.Children.Add(StudioDialog.Section(T("StudioRecipeReview"),details));
        var count=Label("");count.Name="RuleRecipeCount";
        var note=Label(T("RuleRecipeReplace"));
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var fill=new Button{Name="RuleRecipeFill",Content=T("RuleRecipeFill")};fill.Classes.Add("primary");
        var cancel=MakeButton("GraphTraceClose",()=>dialog.Close());
        var save=MakeButton("ObjScriptLibrarySave",()=>{});save.Name="RuleRecipeLibrarySave";save.IsVisible=false;
        buttons.Children.Add(cancel);buttons.Children.Add(save);buttons.Children.Add(fill);
        BuildStudioRecipeCatalog(dialog,entity,filters,list,count,right,buttons,note);
        GraphRuleRecipeCatalog.Filled? filled=null;
        bool changing=false,busy=false;
        void EnableSave()=>save.IsEnabled=!busy&&filled?.Prepared is not null&&ReferenceEquals(snapshot,_draft.Document)&&
            !string.IsNullOrWhiteSpace(libraryName.Text)&&GraphNodeNotes.Valid(libraryName.Text.Trim());
        string? configuredRecipe=null;
        string[]? publishedInputs=null;
        // Deferred Avalonia change notifications may arrive after an asynchronous publication.
        // Preserve the actual result if the live fields still match the just-published recipe.
        string[] LibraryInputs()=>[
            configuredRecipe??"",newName.Text??"",initial.Text??"",minimum.Text??"",maximum.Text??"",ticks.Text??"",
            repeat.IsChecked==true?"1":"0",(newKey.SelectedItem as ChoiceKey)?.Code??"",libraryName.Text??"",
            (binding.SelectedItem as Choice)?.Id.ToString("D")??"",(eventBinding.SelectedItem as Choice)?.Id.ToString("D")??"",
            (clipBinding.SelectedItem as Choice)?.Id.ToString("D")??"",(pairBinding.SelectedItem as Choice)?.Id.ToString("D")??""
        ];
        void ClearLibraryStatusIfChanged()
        {
            if(busy)return;
            if(publishedInputs is null||!publishedInputs.SequenceEqual(LibraryInputs(),StringComparer.Ordinal))
            {publishedInputs=null;libraryStatus.Text="";}
        }
        string VariableName(Guid id)=>(filled?.Prepared?.Candidate??snapshot).Variables.Single(v=>v.Id==id).Name+" ["+id.ToString("N")[..8]+"]";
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
        void ShowDetails()
        {
            details.Children.Clear();pairPreview.Children.Clear();filled=null;fill.IsEnabled=save.IsEnabled=false;newFields.IsVisible=save.IsVisible=false;
            if(busy)return;
            fill.Content=T("RuleRecipeFill");note.Text=T("RuleRecipeReplace");
            if(list.SelectedItem is not GraphRuleRecipeCatalog.Recipe recipe||!ReferenceEquals(snapshot,_draft.Document))
            {recipeHeading.Text=T("ObjScriptLibrarySelect");description.Text="";return;}
            recipeHeading.Text=recipe.Title;description.Text=recipe.Description;
            Guid? parameter=(binding.SelectedItem as Choice)?.Id;
            Guid? pairOther=(pairBinding.SelectedItem as Choice)?.Id;
            if(SceneGraphDraft.IsContactEvent(recipe.Event))
            {
                if(pairOther is not Guid other){details.Children.Add(Label(T("RulePairChoose")));return;}
                pairPreview.Children.Add(ObjectCard(_scene.Entities.Single(e=>e.Id==other)));
                details.Children.Add(Label(T(GraphNodeTypes.IsSensorEvent(recipe.Event)?"RulePairSensorHelp":"RulePairContactHelp")));
            }
            else pairOther=null;
            bool automatic=recipe.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&parameter==Guid.Empty;
            newFields.IsVisible=save.IsVisible=automatic;
            bounds.IsVisible=recipe.Parameter==GraphRuleRecipeCatalog.ParameterUse.Number;
            keyFields.IsVisible=SceneGraphDraft.IsKeyEvent(recipe.Event);
            timerFields.IsVisible=recipe.Event==GraphNodeTypes.Timer&&!GraphRuleRecipeCatalog.IsWatch(recipe);
            if(automatic)
            {
                fill.Content=T("RuleRecipeCreateParameter");note.Text=T("RuleRecipeCreateParameterNote");
                try
                {
                    if(!int.TryParse(initial.Text,out int value))throw new InvalidOperationException(T("ObjInlineError"));
                    int lower=0,upper=1,interval=recipe.Ticks;
                    if(bounds.IsVisible&&(!int.TryParse(minimum.Text,out lower)||!int.TryParse(maximum.Text,out upper)))
                        throw new InvalidOperationException(T("OwnRangeInvalid"));
                    if(timerFields.IsVisible&&(!int.TryParse(ticks.Text,out interval)||interval is <1 or >GraphCompiler.MaxTimerTicks))
                        throw new InvalidOperationException(T("GraphTimerInvalid"));
                    string key=(newKey.SelectedItem as ChoiceKey)?.Code??"";
                    if(keyFields.IsVisible&&!GraphInputKeys.IsSupported(key))throw new InvalidOperationException(T("GraphKeyInvalid"));
                    filled=_draft.PrepareParameterRecipe(entity.Id,entity.Name,recipe,new((newName.Text??"").Trim(),value,lower,upper,key,interval,repeat.IsChecked==true));
                    details.Children.Add(Label(T("RuleRecipeNewParameterPreview")+" · "+newName.Text+" = "+value+" ["+lower+"–"+upper+"]"));
                }
                catch(GraphDiagnosticException error){details.Children.Add(Label(DiagnosticText(error)));return;}
                catch(InvalidOperationException error){details.Children.Add(Label(error.Message));return;}
            }
            if(recipe.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&!parameter.HasValue)return;
            Guid? animationEvent=(eventBinding.SelectedItem as Choice)?.Id,animationClip=(clipBinding.SelectedItem as Choice)?.Id;
            if(recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)&&!animationEvent.HasValue||
                recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)&&!animationClip.HasValue)return;
            if(!automatic)
            {
                try{filled=GraphRuleRecipeCatalog.Bind(_draft,entity.Id,recipe,parameter,animationEvent,animationClip,pairOther);}
                catch(InvalidOperationException error){details.Children.Add(Label(error.Message));return;}
            }
            if(filled is null)return;
            if(filled.WatchVariable is Guid watched)
            {
                details.Children.Add(Label(T("ObjEvent")+": "+VariableName(watched)+" · "+T("ParamChanged"),true));
                details.Children.Add(Label(T("RuleRecipeWatchHelp")));
            }
            else
            {
                details.Children.Add(Label(T("ObjEvent")+": "+NodeLabel(recipe.Event)+(filled.AnimationEvent.HasValue?" · "+eventBinding.SelectedItem:"")+(filled.PairOther.HasValue?" · "+pairBinding.SelectedItem:""),true));
                if(recipe.Event==GraphNodeTypes.Timer)details.Children.Add(Label(EditorLocalization.Format("GraphTimerSummary",
                    automatic?int.Parse(ticks.Text!):recipe.Ticks,T((automatic?repeat.IsChecked==true:recipe.Repeat)?"GraphTimerRepeat":"GraphTimerOnce"))));
                if(automatic&&SceneGraphDraft.IsKeyEvent(recipe.Event))details.Children.Add(Label(T("ObjKey")+": "+newKey.SelectedItem,true));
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
            fill.IsEnabled=true;EnableSave();
        }
        static Guid? Selected(ComboBox box)=>(box.SelectedItem as Choice)?.Id;
        static void SetChoices(ComboBox box,Choice[] choices,Guid? keep,bool defaultFirst)
        {
            box.ItemsSource=choices;
            box.SelectedItem=choices.FirstOrDefault(c=>c.Id==keep)??(defaultFirst||choices.Length==1?choices.FirstOrDefault():null);
        }
        Choice[] PairChoices(GraphRuleRecipeCatalog.Recipe? recipe)
        {
            string query=(pairSearch.Text??"").Trim();
            return recipe is not null&&SceneGraphDraft.IsContactEvent(recipe.Event)
                ?_draft.ObjectPairTargets(entity.Id,recipe.Event).Select(p=>_scene.Entities.Single(e=>e.Id==p.Other))
                    .Where(e=>e.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||e.Id.ToString().Contains(query,StringComparison.OrdinalIgnoreCase))
                    .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                    .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")[..8]+"]")).ToArray():[];
        }
        void Selection(Guid? keepParameter=null,Guid? keepEvent=null,Guid? keepClip=null,Guid? keepPair=null)
        {
            var recipe=list.SelectedItem as GraphRuleRecipeCatalog.Recipe;
            Choice[] parameters=recipe is null?[]:GraphRuleRecipeCatalog.Parameters(_draft,entity.Id,recipe)
                .Select(p=>new Choice(p.Key,p.Value.Label+" ["+p.Key.ToString("N")[..8]+"]")).ToArray();
            if(recipe is not null&&recipe.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&snapshot.Variables.Length<32)
                parameters=parameters.Append(new Choice(Guid.Empty,T("RuleRecipeNewParameter"))).ToArray();
            changing=true;
            try
            {
                if(recipe?.Id!=configuredRecipe)
                {
                    configuredRecipe=recipe?.Id;pairSearch.Text="";
                    libraryName.Text=GraphNodeNotes.Preview(recipe?.Title??"",72);publishedInputs=null;libraryStatus.Text="";
                    newName.Text=recipe is null?T("RuleRecipeNewResourceName"):GraphRuleRecipeCatalog.ParameterName(recipe);
                    var defaults=recipe is null?(Minimum:0,Maximum:100,Initial:0):GraphRuleRecipeCatalog.ParameterDefaults(recipe);
                    minimum.Text=defaults.Minimum.ToString();maximum.Text=defaults.Maximum.ToString();
                    initial.Text=defaults.Initial.ToString();
                    ticks.Text=(recipe?.Ticks??60).ToString();repeat.IsChecked=recipe?.Repeat??true;
                    var free=recipe is null?Array.Empty<string>():_draft.FreeInputKeys(entity.Id,recipe.Event);
                    newKey.ItemsSource=free.Select(k=>new ChoiceKey(k,KeyLabel(k))).ToArray();newKey.SelectedIndex=free.Length>0?0:-1;
                }
                bindingLabel.IsVisible=binding.IsVisible=recipe?.Parameter!=GraphRuleRecipeCatalog.ParameterUse.None&&recipe is not null;
                SetChoices(binding,parameters,keepParameter,true);
                eventLabel.IsVisible=eventBinding.IsVisible=recipe?.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)==true;
                SetChoices(eventBinding,recipe is null?[]:EventChoices(recipe),keepEvent,false);
                clipLabel.IsVisible=clipBinding.IsVisible=recipe?.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)==true;
                SetChoices(clipBinding,recipe is null?[]:ClipChoices(recipe,Selected(eventBinding)),keepClip,false);
                pairPanel.IsVisible=recipe is not null&&SceneGraphDraft.IsContactEvent(recipe.Event);
                SetChoices(pairBinding,PairChoices(recipe),keepPair,false);
            }
            finally{changing=false;}
            ShowDetails();
        }
        void Filter()
        {
            var selected=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id;
            var parameter=Selected(binding);var animEvent=Selected(eventBinding);var animClip=Selected(clipBinding);var pair=Selected(pairBinding);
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
            Selection(same?parameter:null,same?animEvent:null,same?animClip:null,same?pair:null);
        }
        search.TextChanged+=(_,_)=>Filter();
        categoryFilter.SelectionChanged+=(_,_)=>Filter();
        eventFilter.SelectionChanged+=(_,_)=>Filter();
        list.SelectionChanged+=(_,_)=>{if(!changing)Selection(Selected(binding));};
        binding.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();ShowDetails();}};
        foreach(var field in new[]{newName,initial,minimum,maximum,ticks})field.TextChanged+=(_,_)=>{if(!changing&&newFields.IsVisible){ClearLibraryStatusIfChanged();ShowDetails();}};
        newKey.SelectionChanged+=(_,_)=>{if(!changing&&newFields.IsVisible){ClearLibraryStatusIfChanged();ShowDetails();}};
        repeat.IsCheckedChanged+=(_,_)=>{if(!changing&&newFields.IsVisible){ClearLibraryStatusIfChanged();ShowDetails();}};
        pairBinding.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();ShowDetails();}};
        pairSearch.TextChanged+=(_,_)=>{
            if(changing)return;
            var keep=Selected(pairBinding);changing=true;
            try
            {
                var choices=PairChoices(list.SelectedItem as GraphRuleRecipeCatalog.Recipe);
                pairBinding.ItemsSource=choices;pairBinding.SelectedItem=choices.FirstOrDefault(c=>c.Id==keep);
            }
            finally{changing=false;}
            ShowDetails();
        };
        clipBinding.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();ShowDetails();}};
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
        libraryName.TextChanged+=(_,_)=>{ClearLibraryStatusIfChanged();EnableSave();};
        save.Click+=async(_,_)=>{
            if(busy||!ReferenceEquals(snapshot,_draft.Document))return;
            ShowDetails();
            if(!save.IsEnabled||filled?.Prepared is not {} reviewed)return;
            var published=LibraryInputs();
            busy=true;filters.IsEnabled=list.IsEnabled=right.IsEnabled=fill.IsEnabled=save.IsEnabled=cancel.IsEnabled=false;
            try
            {
                var package=_draft.ExportPreparedParameterRecipe(reviewed,(libraryName.Text??"").Trim());
                string file=await ProjectObjectScriptLibrary.SaveNewAsync(_project,package);
                publishedInputs=published;libraryStatus.Text=EditorLocalization.Format("ObjScriptSaved",file)+" · "+T("RecipeLibraryNoChange");
            }
            catch(Exception error){publishedInputs=published;libraryStatus.Text=error is GraphDiagnosticException diagnostic?DiagnosticText(diagnostic):error.Message;}
            finally{busy=false;filters.IsEnabled=list.IsEnabled=right.IsEnabled=cancel.IsEnabled=true;ShowDetails();}
        };
        dialog.Closing+=(_,args)=>{if(busy)args.Cancel=true;};
        fill.Click+=(_,_)=>{
            if(busy||!ReferenceEquals(snapshot,_draft.Document)){fill.IsEnabled=false;return;}
            ShowDetails();
            if(fill.IsEnabled&&filled is not null)dialog.Close(filled);
        };
        Filter();
        return await dialog.ShowDialog<GraphRuleRecipeCatalog.Filled?>(owner);
    }
}
