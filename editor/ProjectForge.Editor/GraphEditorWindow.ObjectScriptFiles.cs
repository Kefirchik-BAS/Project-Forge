using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
#if FORGE_EDITOR_TEST
    // Actual dialogs and package IO run in smoke; only the native file chooser is substituted.
    internal string? ObjectScriptPackagePathForSmoke { get; set; }
    internal GraphDocument ObjectScriptDocumentForSmoke => _draft.Document;
    internal Task<Guid?> ReviewObjectScriptAttachmentForSmoke(ForgeSceneEntity entity)=>AttachObjectScriptFileAsync(this,entity);
#endif
    private sealed record ChoiceKey(string Code,string Caption)
    {
        public override string ToString() => Caption;
    }

    private static FilePickerFileType ObjectScriptFileType()=>new(T("ObjScriptFileType"))
        {Patterns=["*"+GraphObjectScriptPackageFile.Extension]};

    private async Task<string?> ChooseObjectScriptPathAsync(Window owner,bool save)
    {
#if FORGE_EDITOR_TEST
        if(ObjectScriptPackagePathForSmoke is {} smoke)return smoke;
#endif
        if(save)
        {
            if(!owner.StorageProvider.CanSave)return null;
            var file=await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title=T("ObjScriptSave"), SuggestedFileName="object-script"+GraphObjectScriptPackageFile.Extension,
                DefaultExtension=GraphObjectScriptPackageFile.Extension.TrimStart('.'),FileTypeChoices=[ObjectScriptFileType()]
            });
            return file is null?null:file.TryGetLocalPath()??throw new InvalidDataException(T("ObjScriptLocalOnly"));
        }
        if(!owner.StorageProvider.CanOpen)return null;
        var files=await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {Title=T("ObjScriptAttach"),AllowMultiple=false,FileTypeFilter=[ObjectScriptFileType()]});
        return files.FirstOrDefault() is {} selected
            ?selected.TryGetLocalPath()??throw new InvalidDataException(T("ObjScriptLocalOnly")):null;
    }

    /// <summary>Show an actual parameter watcher as a change/threshold event rather than as an elapsed timer.</summary>
    private static string ScriptEventCaption(GraphDocument document,GraphNode node,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,string>? animationCaptions=null)
    {
        if(GraphObjectScriptAnimationBindings.Reference(node) is {} slot)
            return NodeLabel(node.NodeTypeId)+" · "+(animationCaptions?.GetValueOrDefault(slot)??"")+" ["+slot.Source.ToString("N")[..8]+"]";
        if(!GraphObjectScriptPackageFile.IsParameterWatch(node)||SceneGraphDraft.ReadId(node,"variable_id") is not Guid id)
            return NodeLabel(node.NodeTypeId)+(node.NodeTypeId==GraphNodeTypes.Timer?" · "+
                EditorLocalization.Format("GraphTimerSummary",SceneGraphDraft.ReadValue(node,"interval_ticks"),
                    T(node.Properties["repeat"].GetBoolean()?"GraphTimerRepeat":"GraphTimerOnce")):"");
        string direction=SceneGraphDraft.ReadValue(node,"change_direction") switch
        { "1"=>"ParamIncreased","-1"=>"ParamDecreased","2"=>"ParamMax","-2"=>"ParamMin","3"=>"ParamAbove","-3"=>"ParamBelow",_=>"ParamChanged" };
        string value=node.Properties.TryGetValue("watch_threshold",out var bound)?" ("+bound.GetInt32()+")":"";
        return document.Variables.Single(v=>v.Id==id).Name+" · "+T(direction)+value;
    }

    /// <summary>Show actual detached data, never execute a package during review.</summary>
    private static string ObjectScriptSummary(GraphDocument package)
    {
        var animationCaptions=GraphObjectScriptAnimationBindings.Read(package).ToDictionary(s=>s.Key,s=>s.Caption);
        var pairSlots=GraphObjectScriptPairBindings.Read(package);
        var required=GraphObjectScriptPackageFile.RequiredComponents(package);
        var components=required==GraphObjectScriptPackageFile.Components.None?Array.Empty<string>():
            new[]{EditorLocalization.Format("ObjScriptRequiredComponents",GraphObjectScriptPackageFile.ComponentNames(required))};
        return string.Join("\n",new[]{package.Name,string.Join(" · ", package.Events.Select(e=>NodeLabel(e.EventTypeId))),
            EditorLocalization.Format("ObjScriptCounts",package.Nodes.Length,package.Connections.Length,package.Variables.Length,package.Functions.Length)}
            .Concat(components)
            .Concat(pairSlots.Select(slot=>T("RulePairOther")+": "+slot.Caption+" ["+slot.Source.ToString("N")[..8]+"] · "+
                string.Join(" / ",slot.Uses.Select(u=>NodeLabel(u.Type)))))
            .Concat(package.Functions.Select(raw=>GraphFunction.TryRead(raw,out var function)?function!.Name:""))
            .Concat(package.Variables.Select(v=>v.Name+" = "+(v.DefaultValue?.ToString()??"0")))
            .Concat(package.Nodes.Select(n=>ScriptEventCaption(package,n,animationCaptions)+" · "+n.Id.ToString("D"))));
    }

    private static Window ObjectScriptReviewWindow(string name,string title,out StackPanel body,out WrapPanel actions)
    {
        body=new StackPanel{Margin=new Thickness(14),Spacing=8};
        var grid=new Grid { RowDefinitions=new RowDefinitions("*,Auto") };
        grid.Children.Add(new ScrollViewer{Content=body,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled});
        actions=new WrapPanel { Margin=new Thickness(14,6,14,10), HorizontalAlignment=HorizontalAlignment.Right };
        Grid.SetRow(actions,1);
        grid.Children.Add(actions);
        return new Window{Name=name,Title=title,Width=520,Height=550,MinWidth=360,MinHeight=310,
            WindowStartupLocation=WindowStartupLocation.CenterOwner,
            Content=grid};
    }

    /// <summary>Review the exact selected event and object before publishing a new independent local file.</summary>
    private async Task<string?> ExportObjectScriptFileAsync(Window owner,Guid entry,ForgeSceneEntity entity)
    {
        var source=_draft.Document;
        var animationCaptions=ScriptAnimationCaptions(entity);
        var pairCaptions=ScriptPairCaptions();
        var dialog=ObjectScriptReviewWindow("ObjectScriptExportReview",T("ObjScriptSave"),out var body,out var actions);
        body.Children.Add(Label(entity.Name+" · "+entity.Id.ToString("D"),true));
        body.Children.Add(ObjectCard(entity));
        body.Children.Add(Label(T("ObjScriptIndependent")));
        var name=new TextBox{Name="ObjectScriptExportName",MaxLength=72,
            Text=GraphNodeNotes.Preview(_draft.NodeNote(entry)??NodeLabel(_draft.Find(entry)!.NodeTypeId),60)};
        body.Children.Add(name);
        // Keep the initiating event fixed and make every extra branch an explicit choice.
        var extras = new Dictionary<Guid, CheckBox>();
        var eventList = new StackPanel { Spacing = 3 };
        foreach (var ev in source.Events.Where(e => GraphObjectScriptPackageFile.PortableEvent(source.Nodes.Single(n=>n.Id==e.EntryNodeId))))
        {
            if (ev.EntryNodeId != entry && SceneGraphDraft.ObjectRuleBranchOwner(source,ev.EntryNodeId)!=entity.Id) continue;
            var node = source.Nodes.Single(n => n.Id == ev.EntryNodeId);
            var caption = ScriptEventCaption(source,node,animationCaptions) + " " + SceneGraphDraft.ReadValue(node,"key") +
                " · " + (_draft.NodeNote(node.Id) ?? node.Id.ToString("N")[..8]);
            var box = new CheckBox { Content = caption, IsChecked = node.Id == entry,
                IsEnabled = node.Id != entry, Name = "ExportEvent" + node.Id.ToString("N") };
            eventList.Children.Add(box);
            if (node.Id != entry) extras.Add(node.Id, box);
        }
        body.Children.Add(Label(T("ObjScriptEvents"), true));
        body.Children.Add(eventList);
        var details=Label("");details.Name="ObjectScriptExportSummary";body.Children.Add(details);
        var status=Label("");body.Children.Add(status);
        GraphDocument? reviewed=null;
        string? reviewedName=null;
        var confirm=MakeButton("ObjScriptSave",()=>{});
        confirm.Name="ObjectScriptExportConfirm";actions.Children.Add(confirm);
        var libraryConfirm=MakeButton("ObjScriptLibrarySave",()=>{});
        libraryConfirm.Name="ObjectScriptLibrarySave";actions.Children.Add(libraryConfirm);
        var cancel=MakeButton("Cancel",()=>dialog.Close());actions.Children.Add(cancel);
        bool busy=false;
        string? published=null;
        void Review()
        {
            reviewed=null;reviewedName=null;confirm.IsEnabled=libraryConfirm.IsEnabled=false;details.Text="";
            if(busy||!ReferenceEquals(source,_draft.Document))return;
            try
            {
                var value=(name.Text??"").Trim();
                reviewed=_draft.ExportObjectScript(entry,entity.Id,value, extras.Where(p=>p.Value.IsChecked==true).Select(p=>p.Key).ToArray(),animationCaptions,pairCaptions);
                reviewedName=value;details.Text=ObjectScriptSummary(reviewed);
                status.Text=T("ObjScriptExportReview");confirm.IsEnabled=libraryConfirm.IsEnabled=true;
            }
            catch(Exception error){status.Text=error is GraphDiagnosticException diagnostic?DiagnosticText(diagnostic):error.Message;}
        }
        name.TextChanged+=(_,_)=>Review();
        foreach (var box in extras.Values) box.IsCheckedChanged += (_,_) => Review();
        async Task Publish(bool library)
        {
            if(busy||reviewed is not {} package||reviewedName!=(name.Text??"").Trim()||
                !ReferenceEquals(source,_draft.Document))return;
            busy=true;eventList.IsEnabled=false;confirm.IsEnabled=libraryConfirm.IsEnabled=false;name.IsEnabled=false;cancel.IsEnabled=false;
            try
            {
                if(!dialog.IsVisible||!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return;
                string result;
                if(library)result=await ProjectObjectScriptLibrary.SaveNewAsync(_project,package);
                else
                {
                    var path=await ChooseObjectScriptPathAsync(dialog,true);
                    if(path is null||!dialog.IsVisible||!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return;
                    await GraphObjectScriptPackageFile.SaveNewAsync(path,package);
                    result=Path.GetFileName(path);
                }
                if(dialog.IsVisible){published=result;busy=false;dialog.Close();}
            }
            catch(Exception error){if(dialog.IsVisible)status.Text=error.Message;}
            finally{busy=false;eventList.IsEnabled=true;name.IsEnabled=true;cancel.IsEnabled=true;
                if(dialog.IsVisible)confirm.IsEnabled=libraryConfirm.IsEnabled=reviewed is not null;}
        }
        confirm.Click+=async(_,_)=>await Publish(false);
        libraryConfirm.Click+=async(_,_)=>await Publish(true);
        dialog.Closing+=(_,args)=>{if(busy)args.Cancel=true;};
        // Permit the successful close while retaining cancellation safety during the picker/IO.
        Review();
        await dialog.ShowDialog(owner);
        return published;
    }

    /// <summary>Read one chosen local package, present exact target and event/key, and attach one validated copy.</summary>
    private async Task<Guid?> AttachObjectScriptFileAsync(Window owner,ForgeSceneEntity entity,ProjectObjectScriptLibrary.Entry? libraryEntry=null)
    {
        var source=_draft.Document;
        var path=libraryEntry is null?await ChooseObjectScriptPathAsync(owner,false):
            libraryEntry.IsBuiltIn?T("ObjScriptLibraryBuiltIn"):ProjectObjectScriptLibrary.RelativeFolder+"/"+libraryEntry.File;
        if(path is null||!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return null;
        var package=libraryEntry is null?await GraphObjectScriptPackageFile.ReadAsync(path):
            await ProjectObjectScriptLibrary.ReadSelectedAsync(_project,libraryEntry);
        if(!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return null;

        var dialog=ObjectScriptReviewWindow("ObjectScriptAttachReview",T("ObjScriptAttach"),out var body,out var actions);
        dialog.Width=680;dialog.MinWidth=460;
        body.Children.Add(Label(entity.Name+" · "+entity.Id.ToString("D"),true));
        body.Children.Add(ObjectCard(entity));
        body.Children.Add(Label(libraryEntry is null?Path.GetFileName(path):path));
        body.Children.Add(Label(T("ObjScriptIndependent")));
        var summary=Label(ObjectScriptSummary(package));summary.Name="ObjectScriptAttachSummary";
        bool builtIn=libraryEntry?.IsBuiltIn==true;
        var track = new CheckBox { Name="ObjectScriptTrack", Content=Label(T("ObjTrack")), IsChecked=!builtIn,IsVisible=!builtIn };
        body.Children.Add(track);
        if(builtIn)
        {
            body.Children.Add(Label(ReadyObjectScriptGuide.Description(libraryEntry!)));
            body.Children.Add(Label(T("ObjScriptBuiltInCopy")));
        }
        var pairSlots=GraphObjectScriptPairBindings.Read(package);
        if(pairSlots.Length>0)body.Children.Add(Label(T("ObjPairTrackingHelp")));
        // All editors share the same typed field construction and exact range validation.
        Action? animationChanged=null;
        var parameterTemplates=GraphObjectScriptPackageFile.PortableParameters(package);
        List<(Guid Id,Func<int?> Read,Action Reset,Action<Action> Subscribe,string Error)> ValueRows(
            StackPanel panel,string prefix,Func<Guid,int?>? initial=null)
        {
            var editors=new List<(Guid Id,Func<int?> Read,Action Reset,Action<Action> Subscribe,string Error)>();
            if (package.Variables.Length > 0)
            {
                panel.Children.Add(Label(T("ObjScriptValues"), true));
                foreach (var variable in package.Variables)
                {
                    var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,145"), ColumnSpacing = 8 };
                    string caption=variable.Name;
                    string name=prefix+editors.Count;
                    string defaultText=initial?.Invoke(variable.Id)?.ToString(System.Globalization.CultureInfo.InvariantCulture)??variable.DefaultValue?.ToString()??"0";
                    parameterTemplates.TryGetValue(variable.Id,out var template);
                    // Recognize a color only from exact typed operand references, not from captions or UUID coincidences.
                    bool color=SceneGraphDraft.IsColorParameter(package,variable.Id,template);
                    if(template is not null)caption+=" · "+(template.Toggle?T("OwnToggle"):color?T("ObjScriptColorValue"):
                        template.Minimum is int minimum?minimum+"–"+template.Maximum:T("RuleLiteral"));
                    row.Children.Add(Label(caption));
                    Control input;
                    if(template?.Toggle==true)
                    {
                        bool initialToggle=defaultText=="1";
                        var toggle=new CheckBox{Name=name,Content=T("ObjScriptToggleOn"),IsChecked=initialToggle};
                        Avalonia.Automation.AutomationProperties.SetName(toggle,variable.Name);
                        input=toggle;
                        editors.Add((variable.Id,()=>toggle.IsChecked==true?1:0,()=>toggle.IsChecked=initialToggle,
                            callback=>toggle.IsCheckedChanged+=(_,_)=>callback(),EditorLocalization.Format("ObjScriptInvalidValue",variable.Name)));
                    }
                    else
                    {
                        string initialText=color&&int.TryParse(defaultText,System.Globalization.NumberStyles.Integer,
                            System.Globalization.CultureInfo.InvariantCulture,out int rgb)?"#"+rgb.ToString("X6"):defaultText;
                        var field=new TextBox{Name=name,Text=initialText,MaxLength=32};
                        Avalonia.Automation.AutomationProperties.SetName(field,variable.Name);
                        int? Read()
                        {
                            string text=field.Text?.Trim()??"";
                            if(color&&text.StartsWith('#'))return SceneSpritePresentation.TryParseTint(text,out int tint)?tint:null;
                            return int.TryParse(text,System.Globalization.NumberStyles.Integer,
                                System.Globalization.CultureInfo.InvariantCulture,out int number)?number:null;
                        }
                        editors.Add((variable.Id,Read,()=>field.Text=initialText,callback=>field.TextChanged+=(_,_)=>callback(),
                            EditorLocalization.Format(color?"ObjScriptInvalidColor":"ObjScriptInvalidValue",variable.Name)));
                        input=field;
                        if(color)input=ParameterColorPanel(field,Read,name+"Preview");
                    }
                    Grid.SetColumn(input,1);row.Children.Add(input);panel.Children.Add(row);
                }
                panel.Children.Add(MakeButton("ObjScriptDefaults",()=>
                {
                    foreach(var field in editors)field.Reset();
                }));
            }

            foreach(var field in editors)field.Subscribe(()=>animationChanged?.Invoke());
            return editors;
        }
        Dictionary<Guid,int> ReadValues(List<(Guid Id,Func<int?> Read,Action Reset,Action<Action> Subscribe,string Error)> editors)=>
            editors.ToDictionary(field=>field.Id,field=>field.Read()??throw new InvalidOperationException(field.Error));
        var fields=ValueRows(body,"ObjectScriptValue");
        var animationSlots=GraphObjectScriptAnimationBindings.Read(package);
        var animationCaptions=animationSlots.ToDictionary(s=>s.Key,s=>s.Caption);
        var animationFields=AnimationBindingRows(body,animationSlots,entity,()=>animationChanged?.Invoke());
        var pairFields=PairBindingRows(body,pairSlots,entity,()=>animationChanged?.Invoke());
        // Allocate free keys per target and event type; keep original press/release pairs together where possible.
        Dictionary<Guid,ComboBox> KeyRows(StackPanel panel,ForgeSceneEntity target,string prefix,bool allEvents,
            IReadOnlyDictionary<Guid,ComboBox>? primary=null)
        {
            var result=new Dictionary<Guid,ComboBox>();
            var claimed=new HashSet<(string Type,string Key)>();
            var preferred=new Dictionary<string,string>();
            foreach(var ev in package.Events)
            {
                var node=package.Nodes.Single(n=>n.Id==ev.EntryNodeId);
                bool keyboard=SceneGraphDraft.IsKeyEvent(ev.EventTypeId);
                if(allEvents||keyboard)panel.Children.Add(Label(ScriptEventCaption(package,node,animationCaptions)+" · "+
                    (GraphNodeNotes.Read(package)?.GetValueOrDefault(node.Id)??node.Id.ToString("N")[..8]),true));
                if(!keyboard)continue;
                string original=SceneGraphDraft.ReadValue(node,"key")??"";
                var free=_draft.FreeInputKeys(target.Id,ev.EventTypeId);
                string fallback=primary?.GetValueOrDefault(node.Id)?.SelectedItem is ChoiceKey chosen?chosen.Code:original;
                string wanted=preferred.GetValueOrDefault(original,fallback);
                bool Available(string k)=>!claimed.Contains((ev.EventTypeId,k));
                var selected=free.FirstOrDefault(k=>k==wanted&&Available(k))??
                    free.FirstOrDefault(k=>k==original&&Available(k))??
                    free.FirstOrDefault(k=>Available(k)&&!preferred.ContainsValue(k))??free.FirstOrDefault(Available);
                if(selected is not null)
                {
                    claimed.Add((ev.EventTypeId,selected));
                    preferred.TryAdd(original,selected);
                }
                var keys=new ComboBox{Name=result.Count==0?prefix:prefix+result.Count,
                    ItemsSource=free.Select(k=>new ChoiceKey(k,KeyLabel(k))).ToArray(),
                    SelectedIndex=selected is null?-1:Array.IndexOf(free,selected)};
                panel.Children.Add(Label(EditorLocalization.Format("ObjOriginalKey",KeyLabel(original))));
                panel.Children.Add(keys);
                keys.SelectionChanged+=(_,_)=>animationChanged?.Invoke();
                result.Add(node.Id,keys);
            }
            return result;
        }
        // Every key is read from the exact selected entry; the draft validates duplicate or unsupported choices.
        Dictionary<Guid,string> ReadKeys(IReadOnlyDictionary<Guid,ComboBox> fields)=>fields.ToDictionary(p=>p.Key,
            p=>p.Value.SelectedItem is ChoiceKey selected?selected.Code:throw new InvalidOperationException(T("GraphKeyInvalid")));
        var bindings=KeyRows(body,entity,"ObjectScriptAttachKey",true);
        // Additional objects each have their own explicit resource and participant selectors.
        var groupSelection=new HashSet<Guid>();
        var groupFields=new Dictionary<Guid,(Control Panel,
            Dictionary<GraphObjectScriptAnimationBindings.Key,ComboBox> Animations,Dictionary<Guid,ComboBox> Partners,Dictionary<Guid,ComboBox> Keys,Func<IReadOnlyDictionary<Guid,int>?> Values)>();
        var required=GraphObjectScriptPackageFile.RequiredComponents(package);
        var eventTypes=package.Events.Select(e=>e.EventTypeId).Distinct().ToArray();
        // Precompute package-wide requirements once, rather than reparsing its slots for every scene object.
        var candidates=_scene.Entities.Where(other=>other.Id!=entity.Id&&
                _draft.MissingObjectScriptComponents(required,other.Id)==GraphObjectScriptPackageFile.Components.None&&
                eventTypes.All(type=>_draft.ObjectEventAvailable(other.Id,type))&&
                animationSlots.All(slot=>_draft.ObjectAnimationBindingChoices(other.Id,slot).Length>0)&&
                pairSlots.All(slot=>_draft.ObjectPairBindingChoices(other.Id,slot).Length>0))
            .OrderBy(other=>other.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(other=>other.Id)
            .Select(other=>new Choice(other.Id,other.Name+" ["+other.Id.ToString("D")+"]")).ToArray();
        if(candidates.Length>0)
        {
            var groupPicker=new ListBox{Name="ObjectScriptAttachGroup",Height=168,ItemsSource=candidates,SelectionMode=SelectionMode.Multiple};
            var groupBody=new StackPanel{Spacing=5};
            groupBody.Children.Add(Label(T("ObjScriptGroupHelp")));
            if(animationSlots.Length>0||pairSlots.Length>0)groupBody.Children.Add(Label(T("ObjScriptGroupBindings")));
            var search=new TextBox{Name="ObjectScriptAttachGroupSearch",PlaceholderText=T("ObjScriptGroupSearch"),MaxLength=120};
            groupBody.Children.Add(search);
            groupBody.Children.Add(groupPicker);
            var count=Label("");count.Name="ObjectScriptAttachGroupCount";
            var clear=MakeButton("ObjScriptGroupClear",()=>{});clear.Name="ObjectScriptAttachGroupClear";
            groupBody.Children.Add(new WrapPanel{Children={count,clear}});
            var previews=new StackPanel{Spacing=8};
            groupBody.Children.Add(previews);
            Choice[] visible=candidates;
            bool filtering=false;
            // Keep the exact selection independent of the visible search results. Changing the query is read-only.
            void Filter()
            {
                string query=(search.Text??"").Trim();
                visible=candidates.Where(choice=>choice.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)||
                    choice.Id.ToString("D").Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
                filtering=true;
                try
                {
                    groupPicker.ItemsSource=visible;
                    if(groupPicker.SelectedItems is {} chosen)
                    {
                        chosen.Clear();
                        foreach(var choice in visible.Where(c=>groupSelection.Contains(c.Id)))chosen.Add(choice);
                    }
                }
                finally{filtering=false;}
                count.Text=EditorLocalization.Format("ObjScriptGroupCount",groupSelection.Count+1,visible.Length);
            }
            void RenderGroup()
            {
                previews.Children.Clear();
                var selected=groupSelection.Order().ToArray();
                count.Text=EditorLocalization.Format("ObjScriptGroupCount",selected.Length+1,visible.Length);
                clear.IsEnabled=selected.Length>0;
                foreach(var removed in groupFields.Keys.Except(selected).ToArray())groupFields.Remove(removed);
                if(selected.Length>=SceneGraphDraft.MaxObjectScriptGroup){animationChanged?.Invoke();return;}
                foreach(var id in selected)
                {
                    if(!groupFields.TryGetValue(id,out var review))
                    {
                        var target=_scene.Entities.Single(other=>other.Id==id);
                        var panel=new StackPanel{Spacing=5};
                        var header=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=6};
                        header.Children.Add(Label(target.Name+" · "+id.ToString("D"),true));
                        var remove=MakeButton("ObjScriptGroupRemove",()=>
                        {
                            groupSelection.Remove(id);Filter();RenderGroup();
                        });
                        remove.Name="ObjectScriptGroupRemove"+id.ToString("N");Grid.SetColumn(remove,1);header.Children.Add(remove);
                        panel.Children.Add(header);
                        panel.Children.Add(ObjectCard(target));
                        string prefix="ObjectScriptGroup"+id.ToString("N");
                        var animations=AnimationBindingRows(panel,animationSlots,target,()=>animationChanged?.Invoke(),prefix);
                        var partners=PairBindingRows(panel,pairSlots,target,()=>animationChanged?.Invoke(),prefix);
                        var keys=KeyRows(panel,target,prefix+"Key",false,bindings);
                        Func<IReadOnlyDictionary<Guid,int>?> values=()=>null;
                        if(package.Variables.Length>0)
                        {
                            var overrideValues=new CheckBox{Name=prefix+"OverrideValues",Content=Label(T("ObjScriptGroupOverrideValues"))};
                            var customPanel=new StackPanel{Spacing=5,IsVisible=false};
                            panel.Children.Add(overrideValues);panel.Children.Add(customPanel);
                            List<(Guid Id,Func<int?> Read,Action Reset,Action<Action> Subscribe,string Error)>? custom=null;
                            overrideValues.IsCheckedChanged+=(_,_)=>
                            {
                                if(overrideValues.IsChecked==true&&custom is null)
                                    custom=ValueRows(customPanel,prefix+"Value",id=>fields.Single(f=>f.Id==id).Read());
                                customPanel.IsVisible=overrideValues.IsChecked==true;
                                animationChanged?.Invoke();
                            };
                            // Disabling overrides restores common defaults without destroying the separate reviewed values.
                            values=()=>overrideValues.IsChecked==true&&custom is not null?ReadValues(custom):null;
                        }
                        review=(StudioSurface(panel),animations,partners,keys,values);
                        groupFields.Add(id,review);
                    }
                    previews.Children.Add(review.Panel);
                }
                animationChanged?.Invoke();
            }
            groupPicker.SelectionChanged+=(_,_)=>
            {
                if(filtering)return;
                groupSelection.ExceptWith(visible.Select(choice=>choice.Id));
                groupSelection.UnionWith(groupPicker.SelectedItems?.OfType<Choice>().Select(choice=>choice.Id)??Enumerable.Empty<Guid>());
                RenderGroup();
            };
            search.TextChanged+=(_,_)=>Filter();
            clear.Click+=(_,_)=>{groupSelection.Clear();Filter();RenderGroup();};
            Filter();RenderGroup();
            body.Children.Add(new Expander{Name="ObjectScriptAttachGroupExpander",Header=T("ObjScriptGroup"),Content=groupBody,
                HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch});
        }
        Guid[] SelectedTargets()=>new[]{entity.Id}.Concat(groupSelection.Order()).ToArray();
        body.Children.Add(new Expander { Header = T("ObjScriptContents"), Content = summary,
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch });
        // Keep the reason for a disabled Apply button visible even while the user scrolls a long group review.
        var status=Label("");status.Name="ObjectScriptAttachStatus";
        if(dialog.Content is Grid reviewLayout)
        {
            reviewLayout.RowDefinitions=new RowDefinitions("*,Auto,Auto");
            var statusSurface=StudioSurface(status);statusSurface.Margin=new Thickness(14,3,14,0);
            Grid.SetRow(statusSurface,1);reviewLayout.Children.Add(statusSurface);Grid.SetRow(actions,2);
        }
        else body.Children.Add(status);
        var confirm=MakeButton("ObjScriptAttach",()=>{});confirm.Name="ObjectScriptAttachConfirm";confirm.Classes.Add("primary");actions.Children.Add(confirm);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(null)));
        GraphDocument reviewed = package;
        SceneGraphDraft.ObjectScriptGroupTarget[] reviewedTargets=[];
        string ReviewError(Exception error)=>error is SceneGraphDraft.ObjectScriptGroupTargetException targetError?
            _scene.Entities.Single(other=>other.Id==targetError.Target).Name+" · "+
            (targetError.InnerException is GraphDiagnosticException inner?DiagnosticText(inner):targetError.Message):
            error is GraphDiagnosticException diagnostic?DiagnosticText(diagnostic):error.Message;
        // Parse the entire form again on confirmation, even before queued TextChanged events fire.
        bool Validate()
        {
            try
            {
                var values=SceneGraphDraft.ReviewObjectScriptValues(package,ReadValues(fields));
                reviewed=SceneGraphDraft.ReviewObjectScriptKeys(values,ReadKeys(bindings));
                if(!ReferenceEquals(source,_draft.Document)||!owner.IsVisible)
                    throw new InvalidOperationException(T("ObjUnavailable"));
                var selected=SelectedTargets();
                if(selected.Length>SceneGraphDraft.MaxObjectScriptGroup)
                    throw new InvalidOperationException(T("ObjScriptGroupLimit"));
                // Reread every selected target. Missing slots are never inferred from names or the first object.
                reviewedTargets=selected.Select(id=>
                {
                    try
                    {
                        if(id==entity.Id)return new SceneGraphDraft.ObjectScriptGroupTarget(id,
                            ReadAnimationBindingRows(animationFields),ReadPairBindingRows(pairFields));
                        var review=groupFields[id];
                        return new SceneGraphDraft.ObjectScriptGroupTarget(id,ReadAnimationBindingRows(review.Animations),ReadPairBindingRows(review.Partners),ReadKeys(review.Keys),review.Values());
                    }
                    catch(InvalidOperationException error){throw new SceneGraphDraft.ObjectScriptGroupTargetException(id,error);}
                }).ToArray();
                if(reviewedTargets.Length==1)
                    _draft.ValidateObjectScriptAttachment(reviewed,entity.Id,animationBindings:reviewedTargets[0].Animations,pairBindings:reviewedTargets[0].Partners);
                else
                    _draft.ValidateReviewedObjectScriptGroup(reviewed,reviewedTargets);
                status.Text=reviewedTargets.Length==1?T("ObjScriptAttachReview"):
                    EditorLocalization.Format("ObjScriptGroupReview",reviewedTargets.Length);
                status.Foreground=Brush.Parse("#A4D7B3");
                return true;
            }
            catch(Exception error){status.Text=ReviewError(error);status.Foreground=Brush.Parse("#FFA78F");return false;}
        }
        animationChanged=()=>confirm.IsEnabled=Validate();
        confirm.Click+=(_,_)=>
        {
            if(!confirm.IsEnabled||!Validate())return;
            try
            {
                Guid entry=reviewedTargets.Length==1?
                    _draft.AttachObjectScript(reviewed,entity.Id,track:track.IsChecked==true,sourceFile:package,animationBindings:reviewedTargets[0].Animations,pairBindings:reviewedTargets[0].Partners):
                    _draft.AttachReviewedObjectScriptGroup(reviewed,reviewedTargets,track:track.IsChecked==true,sourceFile:package)[0];
                dialog.Close(entry);
            }
            catch(Exception error){status.Text=ReviewError(error);status.Foreground=Brush.Parse("#FFA78F");}
        };
        confirm.IsEnabled=Validate();
        return await dialog.ShowDialog<Guid?>(owner);
    }

    /// <summary>Preview the chosen revision across tracked instances in this scene. Never resolve paths from metadata.</summary>
    private async Task<bool> ReviewScriptFileAsync(Window owner,ProjectObjectScriptLibrary.Entry? libraryEntry=null)
    {
        var source = _draft.Document;
        var path = libraryEntry is null?await ChooseObjectScriptPathAsync(owner,false):
            ProjectObjectScriptLibrary.RelativeFolder+"/"+libraryEntry.File;
        if (path is null || !owner.IsVisible||!ReferenceEquals(source,_draft.Document)) return false;
        var package = libraryEntry is null?await GraphObjectScriptPackageFile.ReadAsync(path):
            await ProjectObjectScriptLibrary.ReadSelectedAsync(_project,libraryEntry);
        if (!owner.IsVisible || !ReferenceEquals(source,_draft.Document)) return false;
        var review = _draft.CompareScriptFile(package);
        var dialog = ObjectScriptReviewWindow("ObjectScriptUpdateReview",T("ObjUpdateFile"),out var body,out var actions);
        dialog.Width=680;
        body.Children.Add(Label(package.Name+" · "+Path.GetFileName(path),true));
        body.Children.Add(Label(EditorLocalization.Format("ObjUpdateStats",review.Matched,review.Skipped,
            review.Edits.Count,review.Edits.Count(e=>e.Conflict))));
        body.Children.Add(Label(T(review.Matched==0 ? "ObjNoLinks" : review.Edits.Count==0 ? "ObjCurrent" : "ObjUpdateHelp")));
        var flags = new Dictionary<CheckBox,SceneGraphDraft.FileEdit>();
        var status = Label("");
        var apply = MakeButton("ObjSyncApply",()=>
        {
            try
            {
                var selected=flags.Where(p=>p.Key.IsChecked==true).Select(p=>p.Value).ToArray();
                _draft.ApplyScriptFile(review,selected);
                dialog.Close(true);
            }
            catch(GraphDiagnosticException error) { status.Text=DiagnosticText(error); }
            catch(Exception error) { status.Text=error.Message; }
        });
        void Count()
        {
            int n=flags.Keys.Count(c=>c.IsChecked==true);
            apply.Content=T("ObjSyncApply")+" ("+n+")";
            apply.IsEnabled=n>0;
        }
        string Value(string field,System.Text.Json.JsonElement v) =>
            field=="rgb" && v.ValueKind==System.Text.Json.JsonValueKind.Number && v.TryGetInt32(out int rgb)
                ? $"#{rgb:X6}" : v.ToString();
        // Show only removed and added connections, using the scene's node names.
        string WiringDiff(SceneGraphDraft.FileEdit edit)
        {
            var additions=edit.Added ?? new Dictionary<Guid,Guid>();
            var removed=edit.Removed ?? Array.Empty<Guid>();
            string Name(Guid id)=>NodeLabel(review.Source.Nodes.SingleOrDefault(n=>n.Id==id)?.NodeTypeId ??
                review.Package.Nodes.Single(n=>additions.GetValueOrDefault(n.Id)==id).NodeTypeId)+" ["+id.ToString("N")[..8]+"]";
            string Describe(Guid id)
            {
                bool added=additions.ContainsValue(id);
                var node=added ? review.Package.Nodes.Single(n=>additions.GetValueOrDefault(n.Id)==id)
                    : review.Source.Nodes.Single(n=>n.Id==id);
                var names=new List<string>();
                foreach (var key in node.Properties.Keys.Where(GraphObjectScriptPackageFile.VariableProperty))
                {
                    if (SceneGraphDraft.ReadId(node,key) is not Guid variable) continue;
                    if (added && edit.Bindings?.TryGetValue(variable,out var local)==true) variable=local;
                    names.Add(review.Source.Variables.FirstOrDefault(v=>v.Id==variable)?.Name ??
                        edit.AddedVariables?.Values.FirstOrDefault(v=>v.Id==variable)?.Name ?? variable.ToString("N")[..8]);
                }
                if (SceneGraphDraft.ReadValue(node,"value") is {} literal) names.Add(literal);
                if (added && edit.EventKeys?.TryGetValue(node.Id,out var eventKey)==true) names.Add(KeyLabel(eventKey));
                if(added&&edit.EventPairs?.TryGetValue(node.Id,out var pair)==true)
                    names.Add(T("RulePairOther")+": "+_scene.Entities.Single(e=>e.Id==pair.Other).Name+" ["+pair.Other.ToString("N")[..8]+"]");
                if (added && edit.AddedEvents?.ContainsKey(node.Id)==true &&
                    GraphNodeNotes.Read(review.Package)?.GetValueOrDefault(node.Id) is {} note) names.Add(note);
                return Name(id)+(names.Count==0 ? "" : " · "+string.Join(" · ",names));
            }
            string Line(SceneGraphDraft.ScriptWire wire)=>Name(wire.From)+"."+wire.Output+" → "+Name(wire.To)+"."+wire.Input;
            var old=edit.Local.Deserialize<SceneGraphDraft.ScriptWire[]>()!;
            var updated=edit.Incoming.Deserialize<SceneGraphDraft.ScriptWire[]>()!;
            var lines=(edit.AddedVariables?.Values.Select(v=>"+ "+T("ObjNewVariable")+" "+v.Name+
                " = "+(v.DefaultValue?.ToString()??"0")) ?? Enumerable.Empty<string>())
                .Concat(removed.Select(id=>"− "+T("ObjActionNode")+" "+Describe(id)))
                .Concat(additions.Select(pair=>"+ "+T(edit.AddedEvents?.ContainsKey(pair.Key)==true
                    ? "ObjNewEvent" : "ObjActionNode")+" "+Describe(pair.Value)))
                .Concat(old.Except(updated).Select(w=>"− "+Line(w)).Concat(updated.Except(old).Select(w=>"+ "+Line(w))));
            return string.Join("\n",lines.DefaultIfEmpty(T("ObjCurrent")));
        }
        foreach(var group in review.Edits.GroupBy(e=>e.Owner))
        {
            var entity=_scene.Entities.Single(e=>e.Id==group.Key);
            body.Children.Add(Label(entity.Name+" · "+group.Key.ToString("N")[..8],true));
            foreach(var change in group)
            {
                var caption=change.IsWiring ? T("ObjWiring") : change.IsVariable ? T("ObjVariableDefault")+" · "+change.Type : NodeLabel(change.Type)+" · "+change.Field+" ["+change.Node.ToString("N")[..8]+"]";
                string participants=change.PairParticipants is {Length:>0} peers?"\n"+T("ObjPairTrackingParticipants")+": "+
                    string.Join(", ",peers.Select(id=>_scene.Entities.Single(e=>e.Id==id).Name+" ["+id.ToString("N")[..8]+"]")):"";
                var label=Label((change.Conflict ? "⚠ "+T("ObjLocalEdit")+" · " : "")+caption+participants+"\n"+
                    (change.IsWiring ? WiringDiff(change) : EditorLocalization.Format("ObjFileValues",Value(change.Field,change.Baseline),
                        Value(change.Field,change.Local),Value(change.Field,change.Incoming))));
                if(change.Conflict) label.Foreground=Brushes.Orange;
                var box=new CheckBox { Content=label, IsChecked=false, HorizontalContentAlignment=HorizontalAlignment.Stretch };
                flags.Add(box,change);
                box.IsCheckedChanged+=(_,_)=>Count();
                body.Children.Add(box);
            }
        }
        body.Children.Add(status);
        if(flags.Count>0)
        {
            actions.Children.Add(MakeButton("ObjSafeOnly",()=>
            {
                foreach(var pair in flags) pair.Key.IsChecked=!pair.Value.Conflict && pair.Value.Removed is not {Length:>0} &&
                    pair.Value.AddedEvents is not {Count:>0};
            }));
            actions.Children.Add(MakeButton("ObjSyncClear",()=>{ foreach(var box in flags.Keys) box.IsChecked=false; }));
            actions.Children.Add(apply);
        }
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(false)));
        Count();
        return await dialog.ShowDialog<bool>(owner);
    }
}
