using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Configure both event paths together, then install the exact reviewed graph in one edit.</summary>
    private async Task<SceneGraphDraft.PreparedMechanic?> ChooseMechanicAsync(Window owner,ForgeSceneEntity entity)
    {
        var source=_draft.Document;
        var available=GraphMechanicRecipeCatalog.Compatible(_draft,entity.Id);
        var dialog=new Window{Name="MechanicRecipesWindow",Title=T("MechanicRecipes"),Width=830,Height=590,
            MinWidth=570,MinHeight=410,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var search=new TextBox{Name="MechanicSearch",PlaceholderText=T("RuleRecipeSearch"),MaxLength=128};
        GraphRuleRecipeCatalog.EventCategory[] categories=[GraphRuleRecipeCatalog.EventCategory.All,
            GraphRuleRecipeCatalog.EventCategory.Keyboard,GraphRuleRecipeCatalog.EventCategory.Area,
            GraphRuleRecipeCatalog.EventCategory.Movement,GraphRuleRecipeCatalog.EventCategory.Contact,
            GraphRuleRecipeCatalog.EventCategory.Sensor];
        var eventFilter=new ComboBox{Name="MechanicEventCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(c=>GraphRuleRecipeCatalog.EventCategoryLabel(c)+" ("+available.Count(m=>GraphMechanicRecipeCatalog.Matches(m,c))+")").ToArray(),SelectedIndex=0};
        var filters=new StackPanel{Spacing=6,Children={search,eventFilter}};
        ConfigureStudioRecipeSearch(dialog,search);
        var list=new ListBox{Name="MechanicList"};
        list.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<GraphMechanicRecipeCatalog.Mechanic>((mechanic,_)=>mechanic is null?new Border():
            StudioRecipeRow(mechanic.Id,mechanic.Title,"⚡ "+NodeLabel(mechanic.First)+" ↔ "+NodeLabel(mechanic.Second),mechanic.Description));
        var count=Label("");count.Name="MechanicRecipeCount";
        var right=new StackPanel{Spacing=8};
        var title=Label("",true);title.Name="StudioRecipeTitle";title.FontSize=16;
        var description=Label("");
        right.Children.Add(StudioSurface(new StackPanel{Spacing=4,Children={title,description}}));
        var fields=new StackPanel{Spacing=5};
        var keyLabel=Label(T("ObjKey"));
        var keys=new ComboBox{Name="MechanicKey",HorizontalAlignment=HorizontalAlignment.Stretch};
        fields.Children.Add(keyLabel);fields.Children.Add(keys);
        var pairLabel=Label(T("RulePairOther"));
        var pair=new ComboBox{Name="MechanicPair",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("RulePairChoose")};
        var pairPreview=new StackPanel{Spacing=3};
        fields.Children.Add(pairLabel);fields.Children.Add(pair);fields.Children.Add(pairPreview);
        var xLabel=Label("");var x=new TextBox{Name="MechanicX",MaxLength=11};
        var yLabel=Label("");var y=new TextBox{Name="MechanicY",MaxLength=11};
        var xSwatch=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(4),IsVisible=false};
        var ySwatch=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(4),IsVisible=false};
        static Grid InputRow(TextBox input,Border swatch)
        {
            var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};row.Children.Add(input);Grid.SetColumn(swatch,1);row.Children.Add(swatch);return row;
        }
        var xRow=InputRow(x,xSwatch);var yRow=InputRow(y,ySwatch);
        string[] mirrorLabels=[T("RuleMirrorNone"),T("RuleMirrorX"),T("RuleMirrorY"),T("RuleMirrorBoth")];
        var mirrorX=new ComboBox{Name="MechanicMirrorX",ItemsSource=mirrorLabels,HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        var mirrorY=new ComboBox{Name="MechanicMirrorY",ItemsSource=mirrorLabels,HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        fields.Children.Add(xLabel);fields.Children.Add(xRow);fields.Children.Add(mirrorX);
        fields.Children.Add(yLabel);fields.Children.Add(yRow);fields.Children.Add(mirrorY);
        var parameterSurface=StudioDialog.Section(T("StudioMechanicParameters"),fields);right.Children.Add(parameterSurface);
        var preview=Label("");preview.Name="MechanicPreview";
        right.Children.Add(StudioDialog.Section(T("StudioRecipeReview"),preview));
        var libraryName=new TextBox{Name="MechanicLibraryName",MaxLength=72,PlaceholderText=T("ObjName")};
        var libraryStatus=Label("");libraryStatus.Name="MechanicLibraryStatus";
        right.Children.Add(StudioSurface(new StackPanel{Spacing=4,Children={Label(T("RecipeLibraryName")),libraryName,libraryStatus}}));
        right.Children.Add(Label(T("MechanicHelp")));
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var add=MakeButton("MechanicCreate",()=>{});add.Name="MechanicCreate";add.Classes.Add("primary");buttons.Children.Add(add);
        var save=MakeButton("ObjScriptLibrarySave",()=>{});save.Name="MechanicLibrarySave";buttons.Children.Add(save);
        var cancel=MakeButton("Cancel",()=>dialog.Close(null));buttons.Children.Add(cancel);
        BuildStudioRecipeCatalog(dialog,entity,filters,list,count,right,buttons);
        SceneGraphDraft.PreparedMechanic? prepared=null;bool changing=false,busy=false;
        string? configured=null;
        string[]? publishedInputs=null;
        // A delayed field notification after async disk publication must not erase a valid result.
        string[] LibraryInputs()=>[
            configured??"",libraryName.Text??"",x.Text??"",y.Text??"",
            (keys.SelectedItem as ChoiceKey)?.Code??"",(pair.SelectedItem as Choice)?.Id.ToString("D")??"",
            mirrorX.SelectedIndex.ToString(),mirrorY.SelectedIndex.ToString()
        ];
        void ClearLibraryStatusIfChanged()
        {
            if(busy)return;
            if(publishedInputs is null||!publishedInputs.SequenceEqual(LibraryInputs(),StringComparer.Ordinal))
            {publishedInputs=null;libraryStatus.Text="";}
        }
        void EnableSave()=>save.IsEnabled=!busy&&prepared is not null&&ReferenceEquals(source,_draft.Document)&&
            !string.IsNullOrWhiteSpace(libraryName.Text)&&GraphNodeNotes.Valid(libraryName.Text.Trim());
        string Step(SceneGraphDraft.RuleAction step)=>step.Type==GraphNodeTypes.SetVisible?T(step.Visible?"ObjShow":"ObjHide"):
            NodeLabel(step.Type)+(step.Type==GraphNodeTypes.ControlAnimation?" · "+AnimationActionLabel(step.Text!):
                GraphNodeTypes.IsPairPhysics2DCommand(step.Type)?$" · X: {step.Amount}, Y: {step.SecondaryAmount}":
                step.Type==GraphNodeTypes.SetMirror?$" · {mirrorLabels[step.Amount]}":
                step.Type==GraphNodeTypes.SetScale2D?$" · {step.Amount}%":
                step.Type==GraphNodeTypes.SetAngularVelocity2D?" · "+EditorLocalization.Format("MechanicAngularValue",step.Amount):
                step.Type==GraphNodeTypes.SetTint?$" · #{step.Amount:X6}":
                SceneGraphDraft.RuleVisualNumber(step.Type)?" · "+step.Amount:"");
        void Review()
        {
            prepared=null;add.IsEnabled=save.IsEnabled=false;preview.Text="";pairPreview.Children.Clear();
            if(busy)return;
            if(list.SelectedItem is not GraphMechanicRecipeCatalog.Mechanic mechanic||!ReferenceEquals(source,_draft.Document))return;
            try
            {
                int first=0,second=0;
                bool tint=mechanic.Values==GraphMechanicRecipeCatalog.Settings.Tint;
                if(tint)
                {
                    bool okX=SceneSpritePresentation.TryParseTint(x.Text,out first),okY=SceneSpritePresentation.TryParseTint(y.Text,out second);
                    xSwatch.Background=okX?new SolidColorBrush(Color.FromUInt32(0xff000000u|(uint)first)):null;
                    ySwatch.Background=okY?new SolidColorBrush(Color.FromUInt32(0xff000000u|(uint)second)):null;
                    if(!okX||!okY)throw new InvalidOperationException(T("MechanicTintInvalid"));
                }
                else if(mechanic.Values==GraphMechanicRecipeCatalog.Settings.Mirror)
                {
                    first=mirrorX.SelectedIndex;second=mirrorY.SelectedIndex;
                    if(first is <0 or >3||second is <0 or >3)throw new InvalidOperationException(T("GraphMirrorInvalid"));
                }
                else if((mechanic.Values!=GraphMechanicRecipeCatalog.Settings.None&&!int.TryParse(x.Text,out first))||
                    (mechanic.Values is GraphMechanicRecipeCatalog.Settings.Light or GraphMechanicRecipeCatalog.Settings.Velocity or GraphMechanicRecipeCatalog.Settings.Opacity or GraphMechanicRecipeCatalog.Settings.Scale or GraphMechanicRecipeCatalog.Settings.AngularSpeed)&&!int.TryParse(y.Text,out second))
                    throw new InvalidOperationException(T("ObjInvalid"));
                string key=(keys.SelectedItem as ChoiceKey)?.Code??"";
                Guid? other=pair.IsVisible?(pair.SelectedItem as Choice)?.Id:null;
                if(pair.IsVisible)
                {
                    if(other is not Guid id){preview.Text=T("RulePairChoose");return;}
                    pairPreview.Children.Add(ObjectCard(_scene.Entities.Single(e=>e.Id==id)));
                    pairPreview.Children.Add(Label(T(GraphNodeTypes.IsSensorEvent(mechanic.First)?"RulePairSensorHelp":"RulePairContactHelp")));
                }
                prepared=_draft.PrepareMechanic(entity.Id,mechanic.Id,key,first,second,other);
                var actions=GraphMechanicRecipeCatalog.Actions(mechanic,first,second);
                preview.Text=NodeLabel(mechanic.First)+(keys.IsVisible?" · "+keys.SelectedItem:"")+(pair.IsVisible?" · "+pair.SelectedItem:"")+"\n"+
                    string.Join("\n",actions.First.Select((step,i)=>(i+1)+". "+Step(step)))+"\n\n"+
                    NodeLabel(mechanic.Second)+(keys.IsVisible?" · "+keys.SelectedItem:"")+(pair.IsVisible?" · "+pair.SelectedItem:"")+"\n"+
                    string.Join("\n",actions.Second.Select((step,i)=>(i+1)+". "+Step(step)));
                add.IsEnabled=true;EnableSave();
            }
            catch(GraphDiagnosticException error){preview.Text=DiagnosticText(error);}
            catch(InvalidOperationException error){preview.Text=error.Message;}
        }
        void Select()
        {
            // Repeated or deferred selection notifications for the same recipe must not overwrite edits.
            if(list.SelectedItem is GraphMechanicRecipeCatalog.Mechanic current&&configured==current.Id){Review();return;}
            changing=true;
            try
            {
                var mechanic=list.SelectedItem as GraphMechanicRecipeCatalog.Mechanic;
                title.Text=mechanic?.Title??T("ObjScriptLibrarySelect");
                description.Text=mechanic?.Description??"";
                if(configured!=mechanic?.Id)
                {
                    configured=mechanic?.Id;libraryName.Text=GraphNodeNotes.Preview(mechanic?.Title??"",72);publishedInputs=null;libraryStatus.Text="";
                }
                keyLabel.IsVisible=keys.IsVisible=mechanic is not null&&SceneGraphDraft.IsKeyEvent(mechanic.First);
                var free=mechanic is null?[]:GraphMechanicRecipeCatalog.FreeKeys(_draft,entity.Id,mechanic);
                keys.ItemsSource=free.Select(k=>new ChoiceKey(k,KeyLabel(k))).ToArray();keys.SelectedIndex=free.Length>0?0:-1;
                pairLabel.IsVisible=pair.IsVisible=pairPreview.IsVisible=mechanic is not null&&SceneGraphDraft.IsContactEvent(mechanic.First);
                var otherIds=mechanic is null?[]:GraphMechanicRecipeCatalog.FreePairs(_draft,entity.Id,mechanic);
                var others=otherIds.Select(id=>_scene.Entities.Single(e=>e.Id==id)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                    .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")+"]")).ToArray();
                pair.ItemsSource=others;pair.SelectedIndex=others.Length==1?0:-1;
                bool mirror=mechanic?.Values==GraphMechanicRecipeCatalog.Settings.Mirror;
                xLabel.IsVisible=mechanic is not null&&mechanic.Values!=GraphMechanicRecipeCatalog.Settings.None;
                yLabel.IsVisible=mechanic?.Values is GraphMechanicRecipeCatalog.Settings.Light or GraphMechanicRecipeCatalog.Settings.Velocity or GraphMechanicRecipeCatalog.Settings.Tint or GraphMechanicRecipeCatalog.Settings.Opacity or GraphMechanicRecipeCatalog.Settings.Mirror or GraphMechanicRecipeCatalog.Settings.Scale or GraphMechanicRecipeCatalog.Settings.AngularSpeed;
                xRow.IsVisible=x.IsVisible=xLabel.IsVisible&&!mirror;
                yRow.IsVisible=y.IsVisible=yLabel.IsVisible&&!mirror;
                mirrorX.IsVisible=mirrorY.IsVisible=mirror;
                mirrorX.SelectedIndex=mirror?mechanic!.DefaultX:-1;mirrorY.SelectedIndex=mirror?mechanic!.DefaultY:-1;
                parameterSurface.IsVisible=keys.IsVisible||pair.IsVisible||xLabel.IsVisible||yLabel.IsVisible;
                xLabel.Text=T(mechanic?.Values switch{GraphMechanicRecipeCatalog.Settings.Light=>"MechanicRadius",GraphMechanicRecipeCatalog.Settings.Velocity=>"MechanicVelocityX",GraphMechanicRecipeCatalog.Settings.Tint=>"MechanicTintStart",GraphMechanicRecipeCatalog.Settings.Opacity=>"MechanicOpacityStart",GraphMechanicRecipeCatalog.Settings.Mirror=>"MechanicMirrorStart",GraphMechanicRecipeCatalog.Settings.Scale=>"MechanicScaleStart",GraphMechanicRecipeCatalog.Settings.AngularSpeed=>"MechanicSpinStart",_=>"MechanicOpacity"});
                yLabel.Text=T(mechanic?.Values switch{GraphMechanicRecipeCatalog.Settings.Light=>"MechanicIntensity",GraphMechanicRecipeCatalog.Settings.Tint=>"MechanicTintEnd",GraphMechanicRecipeCatalog.Settings.Opacity=>"MechanicOpacityEnd",GraphMechanicRecipeCatalog.Settings.Mirror=>"MechanicMirrorEnd",GraphMechanicRecipeCatalog.Settings.Scale=>"MechanicScaleEnd",GraphMechanicRecipeCatalog.Settings.AngularSpeed=>"MechanicSpinEnd",_=>"MechanicVelocityY"});
                bool tint=mechanic?.Values==GraphMechanicRecipeCatalog.Settings.Tint;
                xSwatch.IsVisible=ySwatch.IsVisible=tint;
                x.Text=tint?$"#{mechanic!.DefaultX:X6}":(mechanic?.DefaultX??0).ToString();
                y.Text=tint?$"#{mechanic!.DefaultY:X6}":(mechanic?.DefaultY??0).ToString();
            }
            finally{changing=false;}
            Review();
        }
        void Filter()
        {
            var selected=list.SelectedItem as GraphMechanicRecipeCatalog.Mechanic;
            string[] words=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var category=categories[Math.Max(0,eventFilter.SelectedIndex)];
            var results=available.Where(m=>GraphMechanicRecipeCatalog.Matches(m,category)&&words.All(word=>(m.Title+" "+m.Description+" "+NodeLabel(m.First)+" "+NodeLabel(m.Second)).Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
            changing=true;
            try{list.ItemsSource=results;list.SelectedItem=results.FirstOrDefault(m=>m.Id==selected?.Id)??results.FirstOrDefault();}
            finally{changing=false;}
            count.Text=EditorLocalization.Format("StudioMechanicRecipeCount",results.Length);
            Select();
        }
        search.TextChanged+=(_,_)=>Filter();eventFilter.SelectionChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>{if(!changing)Select();};
        keys.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};pair.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};
        x.TextChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};y.TextChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};
        mirrorX.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};mirrorY.SelectionChanged+=(_,_)=>{if(!changing){ClearLibraryStatusIfChanged();Review();}};
        libraryName.TextChanged+=(_,_)=>{ClearLibraryStatusIfChanged();EnableSave();};
        add.Click+=(_,_)=>{if(busy||!ReferenceEquals(source,_draft.Document))return;Review();if(prepared is not null&&add.IsEnabled)dialog.Close(prepared);};
        save.Click+=async(_,_)=>{
            if(busy||!ReferenceEquals(source,_draft.Document))return;
            Review();
            if(!save.IsEnabled||prepared is not {} reviewed)return;
            var published=LibraryInputs();
            busy=true;search.IsEnabled=eventFilter.IsEnabled=list.IsEnabled=right.IsEnabled=add.IsEnabled=save.IsEnabled=cancel.IsEnabled=false;
            try
            {
                var package=_draft.ExportPreparedMechanic(reviewed,(libraryName.Text??"").Trim(),ScriptAnimationCaptions(entity),ScriptPairCaptions());
                string file=await ProjectObjectScriptLibrary.SaveNewAsync(_project,package);
                publishedInputs=published;libraryStatus.Text=EditorLocalization.Format("ObjScriptSaved",file)+" · "+T("RecipeLibraryNoChange");
            }
            catch(Exception error){publishedInputs=published;libraryStatus.Text=error is GraphDiagnosticException diagnostic?DiagnosticText(diagnostic):error.Message;}
            finally{busy=false;search.IsEnabled=eventFilter.IsEnabled=list.IsEnabled=right.IsEnabled=cancel.IsEnabled=true;Review();}
        };
        dialog.Closing+=(_,args)=>{if(busy)args.Cancel=true;};
        Filter();return await dialog.ShowDialog<SceneGraphDraft.PreparedMechanic?>(owner);
    }
}
