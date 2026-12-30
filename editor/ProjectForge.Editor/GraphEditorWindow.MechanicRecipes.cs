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
        var dialog=new Window{Name="MechanicRecipesWindow",Title=T("MechanicRecipes"),Width=720,Height=510,
            MinWidth=460,MinHeight=350,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,*,Auto"),ColumnDefinitions=new ColumnDefinitions("2*,3*"),ColumnSpacing=12,RowSpacing=8};
        var search=new TextBox{Name="MechanicSearch",PlaceholderText=T("RuleRecipeSearch"),MaxLength=128};
        GraphRuleRecipeCatalog.EventCategory[] categories=[GraphRuleRecipeCatalog.EventCategory.All,
            GraphRuleRecipeCatalog.EventCategory.Keyboard,GraphRuleRecipeCatalog.EventCategory.Area,
            GraphRuleRecipeCatalog.EventCategory.Movement,GraphRuleRecipeCatalog.EventCategory.Contact,
            GraphRuleRecipeCatalog.EventCategory.Sensor];
        var eventFilter=new ComboBox{Name="MechanicEventCategory",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=categories.Select(c=>GraphRuleRecipeCatalog.EventCategoryLabel(c)+" ("+available.Count(m=>GraphMechanicRecipeCatalog.Matches(m,c))+")").ToArray(),SelectedIndex=0};
        layout.Children.Add(new StackPanel{Spacing=6,Children={search,eventFilter}});
        var list=new ListBox{Name="MechanicList"};Grid.SetRow(list,1);layout.Children.Add(list);
        var right=new StackPanel{Spacing=6};
        right.Children.Add(ObjectCard(entity));
        var description=Label("");right.Children.Add(description);
        var keyLabel=Label(T("ObjKey"));
        var keys=new ComboBox{Name="MechanicKey",HorizontalAlignment=HorizontalAlignment.Stretch};
        right.Children.Add(keyLabel);right.Children.Add(keys);
        var pairLabel=Label(T("RulePairOther"));
        var pair=new ComboBox{Name="MechanicPair",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("RulePairChoose")};
        var pairPreview=new StackPanel{Spacing=3};
        right.Children.Add(pairLabel);right.Children.Add(pair);right.Children.Add(pairPreview);
        var xLabel=Label("");var x=new TextBox{Name="MechanicX",MaxLength=11};
        var yLabel=Label("");var y=new TextBox{Name="MechanicY",MaxLength=11};
        var xSwatch=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(4),IsVisible=false};
        var ySwatch=new Border{Width=28,Height=28,CornerRadius=new CornerRadius(4),IsVisible=false};
        static Grid InputRow(TextBox input,Border swatch)
        {
            var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};row.Children.Add(input);Grid.SetColumn(swatch,1);row.Children.Add(swatch);return row;
        }
        right.Children.Add(xLabel);right.Children.Add(InputRow(x,xSwatch));right.Children.Add(yLabel);right.Children.Add(InputRow(y,ySwatch));
        var preview=Label("");preview.Name="MechanicPreview";right.Children.Add(preview);
        var libraryName=new TextBox{Name="MechanicLibraryName",MaxLength=72,PlaceholderText=T("ObjName")};
        var libraryStatus=Label("");libraryStatus.Name="MechanicLibraryStatus";
        right.Children.Add(Label(T("RecipeLibraryName")));right.Children.Add(libraryName);right.Children.Add(libraryStatus);
        right.Children.Add(Label(T("MechanicHelp")));
        var scroll=new ScrollViewer{Content=right};Grid.SetColumn(scroll,1);Grid.SetRowSpan(scroll,2);layout.Children.Add(scroll);
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var add=MakeButton("MechanicCreate",()=>{});add.Name="MechanicCreate";buttons.Children.Add(add);
        var save=MakeButton("ObjScriptLibrarySave",()=>{});save.Name="MechanicLibrarySave";buttons.Children.Add(save);
        var cancel=MakeButton("Cancel",()=>dialog.Close(null));buttons.Children.Add(cancel);Grid.SetColumnSpan(buttons,2);Grid.SetRow(buttons,2);layout.Children.Add(buttons);
        dialog.Content=layout;
        SceneGraphDraft.PreparedMechanic? prepared=null;bool changing=false,busy=false;
        string? configured=null;
        void EnableSave()=>save.IsEnabled=!busy&&prepared is not null&&ReferenceEquals(source,_draft.Document)&&
            !string.IsNullOrWhiteSpace(libraryName.Text)&&GraphNodeNotes.Valid(libraryName.Text.Trim());
        string Step(SceneGraphDraft.RuleAction step)=>step.Type==GraphNodeTypes.SetVisible?T(step.Visible?"ObjShow":"ObjHide"):
            NodeLabel(step.Type)+(step.Type==GraphNodeTypes.ControlAnimation?" · "+AnimationActionLabel(step.Text!):
                GraphNodeTypes.IsPairPhysics2DCommand(step.Type)?$" · X: {step.Amount}, Y: {step.SecondaryAmount}":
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
                else if((mechanic.Values!=GraphMechanicRecipeCatalog.Settings.None&&!int.TryParse(x.Text,out first))||
                    (mechanic.Values is GraphMechanicRecipeCatalog.Settings.Light or GraphMechanicRecipeCatalog.Settings.Velocity or GraphMechanicRecipeCatalog.Settings.Opacity)&&!int.TryParse(y.Text,out second))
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
                description.Text=mechanic?.Description??T("ObjScriptLibrarySelect");
                if(configured!=mechanic?.Id)
                {
                    configured=mechanic?.Id;libraryName.Text=GraphNodeNotes.Preview(mechanic?.Title??"",72);libraryStatus.Text="";
                }
                keyLabel.IsVisible=keys.IsVisible=mechanic is not null&&SceneGraphDraft.IsKeyEvent(mechanic.First);
                var free=mechanic is null?[]:GraphMechanicRecipeCatalog.FreeKeys(_draft,entity.Id,mechanic);
                keys.ItemsSource=free.Select(k=>new ChoiceKey(k,KeyLabel(k))).ToArray();keys.SelectedIndex=free.Length>0?0:-1;
                pairLabel.IsVisible=pair.IsVisible=pairPreview.IsVisible=mechanic is not null&&SceneGraphDraft.IsContactEvent(mechanic.First);
                var otherIds=mechanic is null?[]:GraphMechanicRecipeCatalog.FreePairs(_draft,entity.Id,mechanic);
                var others=otherIds.Select(id=>_scene.Entities.Single(e=>e.Id==id)).OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                    .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")+"]")).ToArray();
                pair.ItemsSource=others;pair.SelectedIndex=others.Length==1?0:-1;
                xLabel.IsVisible=x.IsVisible=mechanic is not null&&mechanic.Values!=GraphMechanicRecipeCatalog.Settings.None;
                yLabel.IsVisible=y.IsVisible=mechanic?.Values is GraphMechanicRecipeCatalog.Settings.Light or GraphMechanicRecipeCatalog.Settings.Velocity or GraphMechanicRecipeCatalog.Settings.Tint or GraphMechanicRecipeCatalog.Settings.Opacity;
                xLabel.Text=T(mechanic?.Values switch{GraphMechanicRecipeCatalog.Settings.Light=>"MechanicRadius",GraphMechanicRecipeCatalog.Settings.Velocity=>"MechanicVelocityX",GraphMechanicRecipeCatalog.Settings.Tint=>"MechanicTintStart",GraphMechanicRecipeCatalog.Settings.Opacity=>"MechanicOpacityStart",_=>"MechanicOpacity"});
                yLabel.Text=T(mechanic?.Values switch{GraphMechanicRecipeCatalog.Settings.Light=>"MechanicIntensity",GraphMechanicRecipeCatalog.Settings.Tint=>"MechanicTintEnd",GraphMechanicRecipeCatalog.Settings.Opacity=>"MechanicOpacityEnd",_=>"MechanicVelocityY"});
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
            Select();
        }
        search.TextChanged+=(_,_)=>Filter();eventFilter.SelectionChanged+=(_,_)=>Filter();list.SelectionChanged+=(_,_)=>{if(!changing)Select();};
        keys.SelectionChanged+=(_,_)=>{if(!changing){libraryStatus.Text="";Review();}};pair.SelectionChanged+=(_,_)=>{if(!changing){libraryStatus.Text="";Review();}};x.TextChanged+=(_,_)=>{if(!changing){libraryStatus.Text="";Review();}};y.TextChanged+=(_,_)=>{if(!changing){libraryStatus.Text="";Review();}};
        libraryName.TextChanged+=(_,_)=>{if(!busy)libraryStatus.Text="";EnableSave();};
        add.Click+=(_,_)=>{if(busy||!ReferenceEquals(source,_draft.Document))return;Review();if(prepared is not null&&add.IsEnabled)dialog.Close(prepared);};
        save.Click+=async(_,_)=>{
            if(busy||!ReferenceEquals(source,_draft.Document))return;
            Review();
            if(!save.IsEnabled||prepared is not {} reviewed)return;
            busy=true;search.IsEnabled=eventFilter.IsEnabled=list.IsEnabled=right.IsEnabled=add.IsEnabled=save.IsEnabled=cancel.IsEnabled=false;
            try
            {
                var package=_draft.ExportPreparedMechanic(reviewed,(libraryName.Text??"").Trim(),ScriptAnimationCaptions(entity),ScriptPairCaptions());
                string file=await ProjectObjectScriptLibrary.SaveNewAsync(_project,package);
                libraryStatus.Text=EditorLocalization.Format("ObjScriptSaved",file)+" · "+T("RecipeLibraryNoChange");
            }
            catch(Exception error){libraryStatus.Text=error is GraphDiagnosticException diagnostic?DiagnosticText(diagnostic):error.Message;}
            finally{busy=false;search.IsEnabled=eventFilter.IsEnabled=list.IsEnabled=right.IsEnabled=cancel.IsEnabled=true;Review();}
        };
        dialog.Closing+=(_,args)=>{if(busy)args.Cancel=true;};
        Filter();return await dialog.ShowDialog<SceneGraphDraft.PreparedMechanic?>(owner);
    }
}
