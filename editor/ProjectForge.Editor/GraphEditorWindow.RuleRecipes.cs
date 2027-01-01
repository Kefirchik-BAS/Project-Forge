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
        var dialog=new Window{Name="RuleRecipesWindow",Title=T("RuleRecipes"),Width=850,Height=635,
            MinWidth=570,MinHeight=450,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var search=new TextBox{Name="RuleRecipeSearch",PlaceholderText=T("RuleRecipeSearchId"),MaxLength=128};
        var filters=new StackPanel{Spacing=5};
        filters.Children.Add(search);
        var categories=Enum.GetValues<GraphRuleRecipeCatalog.Category>();
        var eventCategories=Enum.GetValues<GraphRuleRecipeCatalog.EventCategory>();
        var categoryFilter=new ComboBox{Name="RuleRecipeCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(c=>GraphRuleRecipeCatalog.CategoryLabel(c)+" ("+available.Count(r=>GraphRuleRecipeCatalog.Matches(r,c))+")").ToArray(),SelectedIndex=0};
        var eventFilter=new ComboBox{Name="RuleRecipeEventCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=eventCategories.Select(c=>GraphRuleRecipeCatalog.EventCategoryLabel(c)+" ("+available.Count(r=>GraphRuleRecipeCatalog.Matches(r,c))+")").ToArray(),SelectedIndex=0};
        var bindingCategories=Enum.GetValues<GraphRuleRecipeCatalog.BindingCategory>();
        var bindingFilter=new ComboBox{Name="RuleRecipeBindingFilter",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=bindingCategories.Select(c=>GraphRuleRecipeCatalog.BindingCategoryLabel(c)+" ("+available.Count(r=>GraphRuleRecipeCatalog.Matches(r,c))+")").ToArray(),SelectedIndex=0};
        var favoritesOnly=new CheckBox{Name="RuleRecipeFavoritesOnly",Content=Label(T("RuleRecipeFavoritesOnly"))};
        ToolTip.SetTip(bindingFilter,T("RuleRecipeBindingHelp"));
        filters.Children.Add(categoryFilter);filters.Children.Add(eventFilter);filters.Children.Add(bindingFilter);filters.Children.Add(favoritesOnly);
        ConfigureStudioRecipeSearch(dialog,search);
        bool Favorite(string id)=>_workspace.ReadyRuleFavorites.Contains(id,StringComparer.Ordinal);
        var list=new ListBox{Name="RuleRecipeList"};
        Avalonia.Controls.Templates.FuncDataTemplate<GraphRuleRecipeCatalog.Recipe> RowTemplate()=>new((recipe,_)=>recipe is null?new Border():
            StudioRecipeRow(recipe.Id,(Favorite(recipe.Id)?"★ ":"")+recipe.Title,"⚡ "+(GraphRuleRecipeCatalog.IsWatch(recipe)?T("ParamChanged"):NodeLabel(recipe.Event)),recipe.Description));
        list.ItemTemplate=RowTemplate();
        var right=new StackPanel{Spacing=8};
        var recipeHeading=Label("",true);recipeHeading.Name="StudioRecipeTitle";recipeHeading.FontSize=16;
        var description=Label("");
        var favorite=new Button{Name="RuleRecipeFavorite",Content=T("StudioQuickFavoriteAdd"),HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=false};
        var favoriteStatus=Label("");favoriteStatus.Name="RuleRecipeFavoriteStatus";
        ToolTip.SetTip(favorite,T("RuleRecipeFavoriteHelp"));
        right.Children.Add(StudioSurface(new StackPanel{Spacing=4,Children={recipeHeading,description,favorite,favoriteStatus}}));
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
            favorite.IsEnabled=false;
            if(busy)return;
            fill.Content=T("RuleRecipeFill");note.Text=T("RuleRecipeReplace");
            if(list.SelectedItem is not GraphRuleRecipeCatalog.Recipe recipe||!ReferenceEquals(snapshot,_draft.Document))
            {recipeHeading.Text=T("ObjScriptLibrarySelect");recipeHeading.Tag=null;description.Text="";favorite.Content=T("StudioQuickFavoriteAdd");return;}
            recipeHeading.Text=recipe.Title;recipeHeading.Tag=recipe.Id;description.Text=recipe.Description;
            favorite.IsEnabled=true;favorite.Content=T(Favorite(recipe.Id)?"StudioQuickFavoriteRemove":"StudioQuickFavoriteAdd");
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
                    configuredRecipe=recipe?.Id;pairSearch.Text="";favoriteStatus.Text="";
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
        // All actions re-read the raw filters instead of trusting a possibly deferred selection notification.
        GraphRuleRecipeCatalog.Recipe[] CurrentRows()
        {
            int c=categoryFilter.SelectedIndex,e=eventFilter.SelectedIndex,b=bindingFilter.SelectedIndex;
            if(c<0||c>=categories.Length||e<0||e>=eventCategories.Length||b<0||b>=bindingCategories.Length)return [];
            var words=(search.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var category=categories[c];var eventCategory=eventCategories[e];var bindingCategory=bindingCategories[b];
            return available.Where(r=>{
                if(favoritesOnly.IsChecked==true&&!Favorite(r.Id)||!GraphRuleRecipeCatalog.Matches(r,category)||
                    !GraphRuleRecipeCatalog.Matches(r,eventCategory)||!GraphRuleRecipeCatalog.Matches(r,bindingCategory))return false;
                var haystack=r.Id+" RuleRecipe"+r.Id+" "+r.Title+" "+r.Description+" "+(GraphRuleRecipeCatalog.IsWatch(r)?T("ParamChanged"):NodeLabel(r.Event))+" "+string.Join(" ",r.Actions.Select(StepCaption));
                return words.All(word=>haystack.Contains(word,StringComparison.OrdinalIgnoreCase));
            }).ToArray();
        }
        void Filter(string? preferredId=null)
        {
            if(busy)return;
            var selected=preferredId??(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id;
            var parameter=Selected(binding);var animEvent=Selected(eventBinding);var animClip=Selected(clipBinding);var pair=Selected(pairBinding);
            var results=CurrentRows();
            changing=true;
            try
            {
                list.ItemsSource=results;
                list.SelectedItem=results.FirstOrDefault(r=>r.Id==selected)??results.FirstOrDefault();
            }
            finally{changing=false;}
            count.Text=EditorLocalization.Format("RuleRecipeCount",results.Length);
            bool same=(list.SelectedItem as GraphRuleRecipeCatalog.Recipe)?.Id==selected;
            // Keep the entire configured form (including an unsubmitted parameter name/range) if the chosen recipe is still present.
            if(same&&selected is not null&&configuredRecipe==selected)ShowDetails();
            else Selection(same?parameter:null,same?animEvent:null,same?animClip:null,same?pair:null);
        }
        bool CurrentRecipe(out GraphRuleRecipeCatalog.Recipe recipe)
        {
            recipe=null!;
            if(busy||!ReferenceEquals(snapshot,_draft.Document)){fill.IsEnabled=save.IsEnabled=favorite.IsEnabled=false;return false;}
            if(list.SelectedItem is not GraphRuleRecipeCatalog.Recipe row||row.Id!=configuredRecipe||!CurrentRows().Any(r=>r.Id==row.Id))
            {Filter();return false;}
            recipe=row;return true;
        }
        // Check all currently selected IDs against the actual candidate lists, even if a raw pair/event selection changed before its UI notification.
        bool CurrentBindings()
        {
            if(!CurrentRecipe(out var recipe))return false;
            Guid? parameter=Selected(binding),evt=Selected(eventBinding),clip=Selected(clipBinding),pair=Selected(pairBinding);
            bool parameterValid=recipe.Parameter==GraphRuleRecipeCatalog.ParameterUse.None?parameter is null:
                parameter is Guid id&&(id==Guid.Empty?snapshot.Variables.Length<32:
                    GraphRuleRecipeCatalog.Parameters(_draft,entity.Id,recipe).Any(p=>p.Key==id));
            bool eventValid=recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Event)?
                evt is Guid ev&&EventChoices(recipe).Any(c=>c.Id==ev):evt is null;
            bool clipValid=recipe.Animation.HasFlag(GraphRuleRecipeCatalog.AnimationUse.Clip)?
                clip is Guid cp&&ClipChoices(recipe,evt).Any(c=>c.Id==cp):clip is null;
            bool pairValid=SceneGraphDraft.IsContactEvent(recipe.Event)?pair is Guid other&&PairChoices(recipe).Any(c=>c.Id==other):pair is null;
            if(parameterValid&&eventValid&&clipValid&&pairValid)return true;
            Selection(parameter,evt,clip,pair);return false;
        }
        search.TextChanged+=(_,_)=>Filter();
        categoryFilter.SelectionChanged+=(_,_)=>Filter();
        eventFilter.SelectionChanged+=(_,_)=>Filter();
        bindingFilter.SelectionChanged+=(_,_)=>Filter();
        favoritesOnly.IsCheckedChanged+=(_,_)=>Filter();
        favorite.Click+=(_,_)=>{
            if(!CurrentRecipe(out var recipe)||!GraphRuleRecipeCatalog.ValidStableId(recipe.Id))return;
            try
            {
                var ids=_workspace.ReadyRuleFavorites.ToHashSet(StringComparer.Ordinal);
                if(!ids.Remove(recipe.Id))
                {
                    if(ids.Count>=256)throw new InvalidOperationException(T("GraphReadyFavoriteLimit"));
                    ids.Add(recipe.Id);
                }
                var updated=_workspace with{ReadyRuleFavorites=ids.Order(StringComparer.Ordinal).ToArray()};
                updated.Save();_workspace=updated;
                changing=true;
                try{list.ItemTemplate=RowTemplate();}
                finally{changing=false;}
                Filter(recipe.Id);favoriteStatus.Text=T("StudioQuickFavoriteSaved");
            }
            catch(Exception error){favoriteStatus.Text=error.Message;}
        };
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
            if(!CurrentBindings())return;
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
            finally{busy=false;filters.IsEnabled=list.IsEnabled=right.IsEnabled=cancel.IsEnabled=true;Filter();}
        };
        dialog.Closing+=(_,args)=>{if(busy)args.Cancel=true;};
        fill.Click+=(_,_)=>{
            if(!CurrentBindings())return;
            ShowDetails();
            if(fill.IsEnabled&&filled is not null)dialog.Close(filled);
        };
        Filter();
        return await dialog.ShowDialog<GraphRuleRecipeCatalog.Filled?>(owner);
    }
}
