using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private ProjectBitmapCache? _objectImages;

    /// <summary>Show an exact authored object and sprite/atlas frame. The graph inspector uses a compact side-by-side preview;
    /// full-size object-script dialogs retain their larger preview. UUIDs disambiguate duplicate names and remain in the tooltip.</summary>
    private Control ObjectCard(ForgeSceneEntity entity, bool compact = false)
    {
        string caption=compact?StudioRuleOwnerCaption(entity.Id,entity):entity.Name+" · "+entity.Id.ToString("N")[..8];
        string identity=caption+"\n"+entity.Id.ToString("D");
        var row = new StackPanel { Spacing = 3, Tag=entity.Id };
        var title=Label(caption,true);
        ToolTip.SetTip(title,identity);
        row.Children.Add(title);
        Image? preview=null;
        if (ForgeSceneSprite2D.ReadAssetPath(entity) is string path)
        {
            try
            {
                _objectImages ??= new ProjectBitmapCache(System.IO.Path.GetDirectoryName(
                    System.IO.Path.GetFullPath(_project.ProjectFilePath))!, 33554432);
                if (_objectImages.Get(path) is { } bitmap)
                {
                    var region = SceneSpriteRegion.Displayed(entity);
                    if (SceneSpriteRegion.Pixels(bitmap, region) is not null)
                    {
                        preview=new Image { Source = SceneSpriteRegion.Image(bitmap, region), Tag=entity.Id,
                            Height=compact?54:84, Width=compact?54:double.NaN, Stretch = Stretch.Uniform };
                        if(compact)preview.Name="GraphInspectorObjectImage";
                    }
                }
            }
            catch (Exception error) { identity+="\n"+error.Message; }
            var asset=Label(System.IO.Path.GetFileName(path));
            if(compact){asset.TextWrapping=TextWrapping.NoWrap;asset.TextTrimming=TextTrimming.CharacterEllipsis;}
            ToolTip.SetTip(asset,path);
            if(!compact&&preview is not null)row.Children.Add(preview);
            row.Children.Add(asset);
        }
        var pose = ForgeSceneTransform2D.Read(entity);
        row.Children.Add(Label($"X {pose.PositionX:0.##}   Y {pose.PositionY:0.##}   {pose.RotationDegrees:0.#}°"));
        if(!compact){ToolTip.SetTip(row,identity);return row;}
        var card=new Grid { Name="GraphInspectorObjectCard", Tag=entity.Id, ColumnDefinitions=new(preview is null?"*":"Auto,*"),
            ColumnSpacing=6 };
        if(preview is not null){preview.VerticalAlignment=VerticalAlignment.Top;card.Children.Add(preview);Grid.SetColumn(row,1);}
        card.Children.Add(row);
        ToolTip.SetTip(card,identity);
        return card;
    }

    private GraphObjectContextIndex? _objectContextIndex;

    /// <summary>Show the exact two-dimensional object roles and their current authored state without guessing a single owner.
    /// Only the first four cards are realized until the additional links are requested.</summary>
    private void BuildLinkedObjectCards(GraphNode node)
    {
        if(_objectContextIndex is null||!ReferenceEquals(_objectContextIndex.Document,_draft.Document))
            _objectContextIndex=new GraphObjectContextIndex(_draft.Document);
        var review=_objectContextIndex.Describe(node.Id);
        if(review.Links.Length==0)return;
        _inspector.Children.Add(Label(EditorLocalization.Format("GraphInspectorLinksTitle",review.Links.Length),true));
        if(review.HasUnownedEventPath&&review.Links.Any(link=>link.Roles.HasFlag(GraphObjectLinkRole.ConnectedEventOwner)))
        {
            var note=Label(T("GraphInspectorSharedUnowned"));note.Name="GraphInspectorSharedUnowned";
            note.FontSize=11;note.Opacity=.85;_inspector.Children.Add(note);
        }
        Control LinkCard(GraphObjectContextLink link)
        {
            string caption=string.Join(" · ",Enum.GetValues<GraphObjectLinkRole>().Where(role=>link.Roles.HasFlag(role))
                .Select(role=>T("GraphInspectorLink"+role)));
            var roleLabel=Label(caption,true);roleLabel.Name="GraphInspectorObjectRole";roleLabel.Tag=link.Entity;
            roleLabel.FontSize=11;roleLabel.Foreground=Brush.Parse("#FFC678");
            var body=new StackPanel{Spacing=4,Children={roleLabel}};
            var entity=_scene.Entities.FirstOrDefault(e=>e.Id==link.Entity);
            if(entity is null)
            {
                var missing=Label(T("GraphInspectorLinkMissing")+" · "+link.Entity.ToString("D"));
                missing.Name="GraphInspectorMissingObject";missing.Foreground=Brush.Parse("#F28B82");
                missing.Tag=link.Entity;body.Children.Add(missing);
            }
            else
            {
                if(!entity.Enabled)
                {
                    var disabled=Label(T("GraphInspectorLinkDisabled"));disabled.Name="GraphInspectorObjectDisabled";
                    disabled.Foreground=Brush.Parse("#FFC678");disabled.Tag=link.Entity;body.Children.Add(disabled);
                }
                body.Children.Add(ObjectCard(entity,compact:true));
                var open=MakeButton("ObjScripts",async()=>
                {
                    if(_draft.Find(node.Id) is null||!_scene.Entities.Any(e=>e.Id==link.Entity))return;
                    try{await ObjectScriptsAsync(link.Entity);}catch(Exception error){_status.Text=error.Message;}
                });
                open.Name="GraphInspectorLinkedScripts";open.Tag=link.Entity;
                body.Children.Add(open);
            }
            return StudioSurface(body);
        }
        foreach(var link in review.Links.Take(4))_inspector.Children.Add(LinkCard(link));
        if(review.Links.Length>4)
        {
            var moreBody=new StackPanel{Spacing=6};
            var more=new Expander{Name="GraphInspectorMoreLinks",Header=EditorLocalization.Format("GraphInspectorMoreLinks",review.Links.Length-4),
                Content=moreBody,IsExpanded=false};
            more.PropertyChanged+=(_,change)=>{
                if(change.Property==Expander.IsExpandedProperty&&more.IsExpanded&&moreBody.Children.Count==0)
                    foreach(var link in review.Links.Skip(4))moreBody.Children.Add(LinkCard(link));
            };
            _inspector.Children.Add(more);
        }
    }

    /// <summary>Resolve explicit object references without treating names in comments as links.</summary>
    private static IEnumerable<Guid> LinkedEntities(GraphNode node)
    {
        foreach (var pair in node.Properties)
            // Only the two typed 2D entity fields are links. Other UUID domains may legitimately
            // use the same value (variables, functions, HUD, clips and scene identities).
            if (pair.Key is ("entity_id" or "other_entity_id") &&
                pair.Value.ValueKind == System.Text.Json.JsonValueKind.String &&
                pair.Value.TryGetGuid(out var id)) yield return id;
    }

    internal enum ObjectScriptStart { Browse, Recipes, Mechanics, Rule, Library, ReadyLibrary }

    /// <summary>Browse direct references and owning events, including unsaved edits, or enter a catalogue directly.</summary>
    private async Task ObjectScriptsAsync(Guid? initial,ObjectScriptStart start=ObjectScriptStart.Browse)
    {
        if (_saving || start!=ObjectScriptStart.Browse&&
            (initial is not Guid exact||!_scene.Entities.Any(e=>e.Id==exact))) return;
        ProjectScriptUsageNavigation? usageNavigation=null;
        var dialog = new Window { Name="ObjectScriptsWindow", Title = T("ObjScripts"), Width = 900, Height = 650,
            MinHeight = 440, MinWidth = 630, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(12), ColumnDefinitions = new ColumnDefinitions("264,6,*"), ColumnSpacing = 5 };
        body.ColumnDefinitions[0].MinWidth=185;body.ColumnDefinitions[2].MinWidth=300;
        StudioDialog.Divider(body,1,0,"StudioObjectNavigatorDivider");
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var search = new TextBox { Name = "ObjectScriptsSearch", PlaceholderText = T("ObjFilter") };
        ConfigureStudioRecipeSearch(dialog,search);
        var objects = new ListBox { Name="ObjectScriptsObjects" };
        var preview = new StackPanel();
        left.Children.Add(search);
        Grid.SetRow(objects,1); left.Children.Add(objects);
        var previewSurface=StudioSurface(preview);previewSurface.IsVisible=false;
        Grid.SetRow(previewSurface,2);left.Children.Add(previewSurface);
        var objectShelf=StudioDialog.Section(T("GraphStructureObjects"),left);objectShelf.Name="StudioObjectNavigatorList";
        body.Children.Add(objectShelf);
        var right = new StackPanel { Spacing = 6 };
        var scroll = new ScrollViewer { Content = right, Name = "ObjectScriptsDetailsScroll" };
        var detail = new Grid { RowDefinitions = new("Auto,*"), RowSpacing = 6 };
        var selectedTitle = new TextBlock { Name = "ObjectScriptsSelectedTitle", FontWeight = FontWeight.SemiBold,
            FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis };
        var selectedSummary = new TextBlock { Name = "ObjectScriptsSelectedSummary", FontSize = 12, Opacity = .8,
            TextTrimming = TextTrimming.CharacterEllipsis };
        var quick = new Grid { Name = "ObjectScriptsQuickActions", RowDefinitions = new("Auto,Auto"),
            ColumnDefinitions = new("*,*"), RowSpacing = 4, ColumnSpacing = 4 };
        detail.Children.Add(StudioSurface(new StackPanel { Spacing = 4, Children = { selectedTitle, selectedSummary, quick } }));
        Grid.SetRow(scroll,1); detail.Children.Add(scroll);
        Grid.SetColumn(detail,2); body.Children.Add(detail);
        dialog.Content = body;
        var nodes = _draft.Document.Nodes.ToDictionary(n => n.Id);
        var ownership=SceneGraphDraft.ParameterOwners(_draft.Document);
        var eventOwners=SceneGraphDraft.ObjectRuleOwners(_draft.Document);
        var links = nodes.Values.SelectMany(n => LinkedEntities(n).Concat(eventOwners.TryGetValue(n.Id,out var ownerId)?new[]{ownerId}:Array.Empty<Guid>()).Concat(SceneGraphDraft.VariableReferences(n)
            .Where(p=>ownership.ContainsKey(p.Id)).Select(p=>ownership[p.Id].Entity)).Distinct().Select(id => (id,n))).ToLookup(x => x.id,x => x.n);
        var entityById=_scene.Entities.ToDictionary(e=>e.Id);
        var duplicateNames=_scene.Entities.GroupBy(e=>e.Name,StringComparer.OrdinalIgnoreCase)
            .Where(g=>g.Count()>1).Select(g=>g.Key).ToHashSet(StringComparer.OrdinalIgnoreCase);
        // Keep the original UUID-bearing Choice value for all navigation; show readable names and actual link counts.
        objects.ItemTemplate=new FuncDataTemplate<Choice>((choice,_)=>{
            if(choice is null||!entityById.TryGetValue(choice.Id,out var entity))return new Border();
            string caption=StudioRuleOwnerCaption(choice.Id,entity,duplicateNames);
            int linkedCount=links[choice.Id].Count();
            var row=new Grid {Name="StudioObjectNavigatorRow",Tag=choice.Id,ColumnDefinitions=new("*,Auto"),ColumnSpacing=6};
            row.Children.Add(new TextBlock {Name="StudioObjectNavigatorName",Text=caption,TextTrimming=TextTrimming.CharacterEllipsis,
                VerticalAlignment=VerticalAlignment.Center});
            var countLabel=new TextBlock {Name="StudioObjectNavigatorCount",Text=linkedCount.ToString(),FontSize=11,
                Foreground=Brush.Parse(linkedCount>0?"#9BE2CA":"#B4C1D3"),VerticalAlignment=VerticalAlignment.Center};
            Grid.SetColumn(countLabel,1);row.Children.Add(countLabel);
            ToolTip.SetTip(row,entity.Name+" ["+entity.Id.ToString("D")+"]\n"+T("ObjLinks")+" · "+linkedCount);
            return row;
        });
        var children = _draft.Document.Connections.ToLookup(e => e.FromNodeId, e => e.ToNodeId);
        var roots = new Dictionary<Guid,List<Guid>>();
        foreach (var evt in _draft.Document.Events)
        {
            var pending = new Queue<Guid>();
            pending.Enqueue(evt.EntryNodeId);
            var seen = new HashSet<Guid>();
            while (pending.TryDequeue(out var current))
            {
                if (!seen.Add(current) || !nodes.ContainsKey(current)) continue;
                if (!roots.TryGetValue(current,out var owners)) roots[current] = owners = new List<Guid>();
                owners.Add(evt.EntryNodeId);
                foreach (var child in children[current]) pending.Enqueue(child);
            }
        }
        var refs = new ListBox { Name="ObjectScriptsReferences", Height = 130 };
        var refFilter = new ComboBox { Name="ObjectScriptsReferenceKind", HorizontalAlignment=HorizontalAlignment.Stretch };
        var refPreviewTitle = new TextBlock { Name="ObjectScriptsReferenceTitle", FontWeight=FontWeight.SemiBold, TextWrapping=TextWrapping.Wrap };
        var refPreview = new TextBlock { Name="ObjectScriptsReferencePreview", TextWrapping=TextWrapping.Wrap, FontSize=12 };
        var refSurface = StudioSurface(new StackPanel { Spacing=4, Children={refPreviewTitle,refPreview} });
        Choice[] referenceChoices=[];
        HashSet<Guid> attachedEntries=[], eventEntries=[];
        Guid? shownOwner=null;
        GraphDocument? shownDocument=null;
        bool updatingRefFilter=false;
        bool openExistingRule=false;

        // Explicit ownership is separate from events merely reaching a node that references this object.
        void ShowReferencePreview()
        {
            refPreview.Text="";
            if (!ReferenceEquals(shownDocument,_draft.Document) || refs.SelectedItem is not Choice row ||
                !referenceChoices.Any(choice=>choice.Id==row.Id) || !nodes.TryGetValue(row.Id,out var node))
            {
                refPreviewTitle.Text=T("ObjectScriptsReferenceEmpty");
                return;
            }
            refPreviewTitle.Text=T(attachedEntries.Contains(row.Id)?"ObjectScriptsAttachedReference":
                eventEntries.Contains(row.Id)?"ObjectScriptsLinkedEvent":"ObjectScriptsLinkedNode");
            if (!eventEntries.Contains(row.Id))
            {
                refPreview.Text=NodeLabel(node.NodeTypeId)+" · "+(_draft.NodeNote(row.Id)??Summary(node));
                return;
            }
            var steps=GraphRuleProjection.Read(shownDocument!,row.Id);
            string Caption(GraphRuleProjection.Step step)
            {
                string prefix=step.Port switch{"true"=>T("RuleThen")+" → ","false"=>T("RuleElse")+" → ",_=>""};
                string label=step.Kind switch
                {
                    GraphRuleProjection.StepKind.Reference=>T("RuleReference"),
                    GraphRuleProjection.StepKind.Missing=>T("RuleMissing"),
                    _=>nodes.TryGetValue(step.Node,out var value)?NodeLabel(value.NodeTypeId)+" · "+(_draft.NodeNote(value.Id)??Summary(value)):T("RuleMissing")
                };
                string line=prefix+label;
                return line.Length>140?line[..139]+"…":line;
            }
            var animationReads = new Dictionary<ForgeSceneEntity, SceneAnimationLibrary?>();
            refPreview.Text=string.Join("\n",steps.Take(5).SelectMany(step =>
                step.Kind == GraphRuleProjection.StepKind.Condition && nodes.TryGetValue(step.Node, out var condition)
                    ? new[] { Caption(step) }.Concat(RuleOutcomes(shownDocument!, condition, animationReads)
                        .Select(outcome => "    " + GraphNodeNotes.Preview(outcome.Caption, 140)))
                    : new[] { Caption(step) })) +
                (steps.Length>5?"\n"+EditorLocalization.Format("ObjectScriptsMoreSteps",steps.Length-5):"");
        }

        void RefreshReferenceRows()
        {
            var previous=(refs.SelectedItem as Choice)?.Id;
            var shown=referenceChoices.Where(row=>refFilter.SelectedIndex switch
            { 1=>attachedEntries.Contains(row.Id), 2=>!attachedEntries.Contains(row.Id), _=>true }).ToArray();
            refs.ItemsSource=shown;
            refs.SelectedIndex=shown.Length==0?-1:Math.Max(0,Array.FindIndex(shown,row=>row.Id==previous));
            ShowReferencePreview();
        }

        void UpdateReferenceFilter(bool active)
        {
            int previous=Math.Max(0,refFilter.SelectedIndex);
            updatingRefFilter=true;
            try
            {
                refFilter.ItemsSource=new[]{
                    EditorLocalization.Format("GraphStructureGroup",T("ObjectScriptsAllReferences"),referenceChoices.Length),
                    EditorLocalization.Format("GraphStructureGroup",T("ObjectScriptsAttachedReferences"),attachedEntries.Count),
                    EditorLocalization.Format("GraphStructureGroup",T("ObjectScriptsLinkedReferences"),referenceChoices.Length-attachedEntries.Count)};
                refFilter.SelectedIndex=previous;
                refFilter.IsEnabled=active;
            }
            finally { updatingRefFilter=false; }
            RefreshReferenceRows();
        }
        refFilter.SelectionChanged+=(_,_)=>{if(!updatingRefFilter)RefreshReferenceRows();};
        var jump = MakeButton("RuleOpenGraph", () =>
        {
            if (refs.SelectedItem is not Choice choice || !ReferenceEquals(shownDocument, _draft.Document)) return;
            openExistingRule = eventEntries.Contains(choice.Id);
            dialog.Close(choice.Id);
        });
        jump.Name="ObjectScriptsOpenGraph";
        var copy = MakeButton("ObjCopy", async () =>
        {
            if (refs.SelectedItem is not Choice row || objects.SelectedItem is not Choice owner) return;
            try
            {
                if (await CopyScriptDialogAsync(dialog, nodes[row.Id], owner.Id) is Guid result)
                    dialog.Close(result);
            }
            catch (Exception error) { _status.Text = error.Message; }
        });
        copy.IsEnabled = false;
        refs.SelectionChanged += (_,_) =>
        {
            ShowReferencePreview();
            jump.IsEnabled = refs.SelectedItem is Choice;
            jump.Content = T(refs.SelectedItem is Choice rowChoice && eventEntries.Contains(rowChoice.Id)
                ? "RuleLookupOpen" : "RuleOpenGraph");
            copy.IsEnabled = refs.SelectedItem is Choice row && nodes.TryGetValue(row.Id, out var selectedNode) &&
                GraphObjectScriptPackageFile.PortableEvent(selectedNode)&&
                (!SceneGraphDraft.IsContactEvent(selectedNode.NodeTypeId)||objects.SelectedItem is Choice selectedOwner&&
                    SceneGraphDraft.ObjectRuleBranchOwner(_draft.Document,selectedNode.Id)==selectedOwner.Id);
        };
        var ownedPanel=new StackPanel {Spacing=4};
        right.Children.Add(Label(T("ObjLinks"), true));
        right.Children.Add(refFilter);
        right.Children.Add(refs);
        right.Children.Add(refSurface);
        var refActions=new WrapPanel{Children={jump,copy}};
        right.Children.Add(refActions);
        right.Children.Add(ownedPanel);
        var fileStatus=Label("");
        bool fileBusy=false;
        var saveFile=MakeButton("ObjScriptSave",()=>{});
        saveFile.Name="ObjectScriptSaveFile";
        var attachFile=MakeButton("ObjScriptAttach",()=>{});
        attachFile.Name="ObjectScriptAttachFile";
        var attachLibrary=MakeButton("ObjScriptLibraryAttach",()=>{});
        attachLibrary.Name="ObjectScriptLibraryAttach";
        var attachReady=MakeButton("ObjScriptReadyDirect",()=>{});
        attachReady.Name="ObjectScriptReadyAttach";
        var sync = MakeButton("ObjSync",()=>{});
        sync.Name = "ObjectScriptCompare";
        var updateFile = MakeButton("ObjUpdateFile",()=>{});
        updateFile.Name = "ObjectScriptUpdateFile";
        var updateLibrary=MakeButton("ObjScriptLibraryUpdate",()=>{});
        updateLibrary.Name="ObjectScriptLibraryUpdate";
        var trackingManager=MakeButton("ObjTrackManager",()=>{});
        trackingManager.Name="ObjectScriptsTrackingManager";
        sync.Click += async (_,_) =>
        {
            if (fileBusy || objects.SelectedItem is not Choice owner || refs.SelectedItem is not Choice branch) return;
            fileBusy=true; UpdateFileActions();
            try
            {
                if (await ReviewObjectChangesAsync(dialog,branch.Id,owner.Id))
                {
                    Refresh();
                    dialog.Close(branch.Id);
                }
            }
            catch(Exception error) { fileStatus.Text=error.Message; }
            finally { fileBusy=false; UpdateFileActions(); }
        };
        updateFile.Click += async (_,_) =>
        {
            if (fileBusy) return;
            fileBusy=true; UpdateFileActions();
            try
            {
                if (await ReviewScriptFileAsync(dialog))
                {
                    _armed=null;
                    Refresh();
                    dialog.Close(null);
                }
            }
            catch(Exception error) { fileStatus.Text=error.Message; }
            finally { fileBusy=false;UpdateFileActions(); }
        };
        updateLibrary.Click+=async(_,_)=>
        {
            if(fileBusy)return;
            var source=_draft.Document;
            fileBusy=true;UpdateFileActions();
            try
            {
                var package=await PickObjectScriptLibraryAsync(dialog,null,navigate:navigation=>usageNavigation=navigation);
                if(usageNavigation is not null){if(dialog.IsVisible)dialog.Close(null);return;}
                if(package is not null&&dialog.IsVisible&&ReferenceEquals(source,_draft.Document)&&
                    await ReviewScriptFileAsync(dialog,package))
                {
                    _armed=null;Refresh();dialog.Close(null);
                }
            }
            catch(Exception error){fileStatus.Text=error.Message;}
            finally{fileBusy=false;UpdateFileActions();}
        };
        trackingManager.Click+=async(_,_)=>
        {
            if(fileBusy)return;
            var source=_draft.Document;
            fileBusy=true;UpdateFileActions();
            try
            {
                var entry=await ShowTrackedScriptsAsync(dialog,navigation=>usageNavigation=navigation);
                if(usageNavigation is not null){if(dialog.IsVisible)dialog.Close(null);return;}
                bool changed=!ReferenceEquals(source,_draft.Document);
                if(changed){_armed=null;Refresh();}
                if(entry.HasValue||changed)dialog.Close(entry);
            }
            catch(Exception failure){fileStatus.Text=failure.Message;}
            finally{fileBusy=false;UpdateFileActions();}
        };
        void UpdateFileActions()
        {
            saveFile.IsEnabled=!fileBusy&&objects.SelectedItem is Choice selectedOwner&&refs.SelectedItem is Choice row&&
                nodes.TryGetValue(row.Id,out var node)&&GraphObjectScriptPackageFile.PortableEvent(node)&&
                (!SceneGraphDraft.IsContactEvent(node.NodeTypeId)||SceneGraphDraft.ObjectRuleBranchOwner(_draft.Document,node.Id)==selectedOwner.Id);
            sync.IsEnabled=saveFile.IsEnabled&&refs.SelectedItem is Choice syncRow&&nodes.TryGetValue(syncRow.Id,out var syncNode)&&!SceneGraphDraft.IsContactEvent(syncNode.NodeTypeId);
            trackingManager.IsEnabled=updateLibrary.IsEnabled=updateFile.IsEnabled=!fileBusy;
            attachReady.IsEnabled=attachLibrary.IsEnabled=attachFile.IsEnabled=!fileBusy&&objects.SelectedItem is Choice;
        }
        refs.SelectionChanged+=(_,_)=>UpdateFileActions();
        objects.SelectionChanged+=(_,_)=>UpdateFileActions();
        saveFile.Click+=async(_,_)=>
        {
            if(fileBusy||!saveFile.IsEnabled||objects.SelectedItem is not Choice target||refs.SelectedItem is not Choice entry)return;
            fileBusy=true;UpdateFileActions();
            try
            {
                if(await ExportObjectScriptFileAsync(dialog,entry.Id,_scene.Entities.Single(e=>e.Id==target.Id)) is {} file)
                    fileStatus.Text=EditorLocalization.Format("ObjScriptSaved",file);
            }
            catch(Exception error){fileStatus.Text=error.Message;}
            finally{fileBusy=false;UpdateFileActions();}
        };
        attachFile.Click+=async(_,_)=>
        {
            if(fileBusy||!attachFile.IsEnabled||objects.SelectedItem is not Choice target)return;
            fileBusy=true;UpdateFileActions();
            try
            {
                if(await AttachObjectScriptFileAsync(dialog,_scene.Entities.Single(e=>e.Id==target.Id)) is Guid entry)
                    dialog.Close(entry);
            }
            catch(Exception error){fileStatus.Text=error.Message;}
            finally{fileBusy=false;UpdateFileActions();}
        };
        async Task AttachLibraryAsync(bool readyOnly=false)
        {
            if(fileBusy||!(readyOnly?attachReady:attachLibrary).IsEnabled||objects.SelectedItem is not Choice target)return;
            var source=_draft.Document;
            fileBusy=true;UpdateFileActions();
            try
            {
                var entity=_scene.Entities.Single(e=>e.Id==target.Id);
                var package=await PickObjectScriptLibraryAsync(dialog,entity,readyOnly,navigate:navigation=>usageNavigation=navigation);
                if(usageNavigation is not null){if(dialog.IsVisible)dialog.Close(null);return;}
                if(package is not null&&dialog.IsVisible&&ReferenceEquals(source,_draft.Document)&&
                    objects.SelectedItem is Choice selected&&selected.Id==target.Id&&
                    await AttachObjectScriptFileAsync(dialog,entity,package) is Guid entry)
                    dialog.Close(entry);
            }
            catch(Exception error){fileStatus.Text=error.Message;}
            finally{fileBusy=false;UpdateFileActions();}
        }
        attachLibrary.Click+=async(_,_)=>await AttachLibraryAsync();
        attachReady.Click+=async(_,_)=>await AttachLibraryAsync(true);
        right.Children.Add(Label(T("ObjectScriptsFiles"),true));
        var fileActions = new WrapPanel { Children = { saveFile, attachLibrary, attachFile, updateLibrary, updateFile, sync, trackingManager } };
        right.Children.Add(fileActions);right.Children.Add(fileStatus);
        right.Children.Add(Label(T("ObjScriptIndependent")));
        right.Children.Add(Label(T("ObjNew"),true));
        var recipes=new Button{Name="RuleRecipesButton",Content=T("RuleRecipes"),HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
        var mechanics=new Button{Name="MechanicRecipesButton",Content=T("MechanicRecipes"),HorizontalAlignment=HorizontalAlignment.Stretch,IsEnabled=false};
        var title = new TextBox { Name="RuleTitle",PlaceholderText = T("ObjName"), MaxLength = 72 };
        right.Children.Add(title);
        var newRule = MakeButton("ObjectScriptsNewRule", () => { title.BringIntoView(); title.Focus(); });
        newRule.Name = "ObjectScriptsNewRule";
        // Keep the four primary entry points visible even when the object has many parameters or links.
        void QuickAction(Button button, int row, int column, string caption)
        {
            ToolTip.SetTip(button, button.Content?.ToString());
            Avalonia.Automation.AutomationProperties.SetName(button, button.Content?.ToString() ?? T(caption));
            button.ContentTemplate = new FuncDataTemplate<string>((text, _) => new TextBlock
                { Text = text, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center });
            button.HorizontalAlignment = HorizontalAlignment.Stretch;
            button.HorizontalContentAlignment = HorizontalAlignment.Center;
            button.Padding = new Thickness(5, 6);
            Grid.SetRow(button,row); Grid.SetColumn(button,column); quick.Children.Add(button);
        }
        QuickAction(attachReady,0,0,"ObjScriptReadyDirect");
        QuickAction(mechanics,0,1,"MechanicRecipes");
        QuickAction(recipes,1,0,"RuleRecipes");
        QuickAction(newRule,1,1,"ObjectScriptsNewRule");
        attachReady.Classes.Add("primary");
        ComboBox Pick(string label, string[] values,string? name=null)
        {
            right.Children.Add(Label(label));
            var box = new ComboBox { Name=name,HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = values,
                SelectedIndex = values.Length > 0 ? 0 : -1 };
            right.Children.Add(box);
            return box;
        }
        var events = Pick(T("ObjEvent"), [],"RuleEvent");
        var movementHelp=Label(T("RulePlayerMovementHelp"));movementHelp.IsVisible=false;right.Children.Add(movementHelp);
        var keys = Pick(T("ObjKey"), []);
        var pairFields=new StackPanel{Spacing=5,IsVisible=false};
        var pairHelp=Label("");
        var pairSearch=new TextBox{Name="RulePairSearch",PlaceholderText=T("RulePairSearch"),MaxLength=100};
        var pairPick=new ComboBox{Name="RulePairOther",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("RulePairChoose")};
        var pairPreview=new StackPanel{Spacing=3};
        pairFields.Children.Add(Label(T("RulePairOther"),true));pairFields.Children.Add(pairHelp);
        pairFields.Children.Add(pairSearch);pairFields.Children.Add(pairPick);pairFields.Children.Add(pairPreview);
        right.Children.Add(pairFields);
        var boundaryInput=new TextBox { Name="ObjectEventThreshold",Text="0",MaxLength=11,IsVisible=false,
            PlaceholderText=T("ParamThreshold") };
        ToolTip.SetTip(boundaryInput,T("ParamThreshold"));
        right.Children.Add(boundaryInput);
        var timerFields=new StackPanel{Spacing=5,IsVisible=false};
        var timerTicks=new TextBox{Name="RuleTimerTicks",Text="60",MaxLength=5,PlaceholderText=T("GraphTimerTicks")};
        var timerRepeat=new CheckBox{Name="RuleTimerRepeat",Content=T("GraphTimerRepeat"),IsChecked=true};
        timerFields.Children.Add(Label(T("GraphTimerTicks")));timerFields.Children.Add(timerTicks);timerFields.Children.Add(timerRepeat);right.Children.Add(timerFields);
        var variables = _draft.Document.Variables;

        var variable = Pick(T("ObjIf"), new[] { T("ObjAlways") }.Concat(variables.Select(v => v.Name)).Append(T("ObjInlineNew")).ToArray(),"RuleCondition");
        var draftFields=new StackPanel {Spacing=5,IsVisible=false};
        var parameterName=new TextBox { Name="ObjectParameterName",PlaceholderText=T("ObjInlineName"),MaxLength=80 };
        var parameterInitial=new TextBox { Name="ObjectParameterInitial",Text="0",MaxLength=11 };
        draftFields.Children.Add(parameterName);
        draftFields.Children.Add(Label(T("ObjInlineInitial")));
        draftFields.Children.Add(parameterInitial);
        draftFields.Children.Add(Label(T("ObjInlineHelp")));
        right.Children.Add(draftFields);
        bool CreatingParameter()=>variable.SelectedIndex==variables.Length+1;
        var related=new WrapPanel();
        right.Children.Add(related);
        string[] compareLabels=["≥","=","<",">","≤","≠"];
        string[] comparisons=[GraphNodeTypes.BranchIntGe,GraphNodeTypes.BranchIntEq,GraphNodeTypes.BranchIntLt,
            GraphNodeTypes.BranchIntGt,GraphNodeTypes.BranchIntLe,GraphNodeTypes.BranchIntNe];
        var condition=new StackPanel{Spacing=5,IsVisible=false};
        var compare=new ComboBox{Name="RuleComparison",ItemsSource=compareLabels,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var conditionOperand=new ComboBox{Name="RuleConditionOperand",HorizontalAlignment=HorizontalAlignment.Stretch};
        var threshold=new TextBox{Name="RuleConditionThreshold",Text="0",MaxLength=11};
        condition.Children.Add(compare);condition.Children.Add(conditionOperand);condition.Children.Add(threshold);right.Children.Add(condition);
        var extraPanel=new StackPanel{Spacing=5};
        var conditionRows=new List<RuleConditionCard>();
        var join=new ComboBox{Name="RuleConditionJoin",ItemsSource=new[]{T("RuleConditionsAll"),T("RuleConditionsAny")},SelectedIndex=0,
            HorizontalAlignment=HorizontalAlignment.Stretch,IsVisible=false};
        var addCondition=MakeButton("RuleConditionAdd",()=>{});addCondition.Name="RuleAddCondition";
        right.Children.Add(join);right.Children.Add(extraPanel);right.Children.Add(addCondition);
        Choice[] ConditionVariables()=>variables.Select(v=>new Choice(v.Id,v.Name+" ["+v.Id.ToString("N")[..8]+"]")).ToArray();
        Choice[] ConditionOperands()=>new[]{new Choice(Guid.Empty,T("RuleLiteral"))}.Concat(ConditionVariables()).ToArray();
        bool LiteralCondition()=>conditionOperand.SelectedItem is Choice{Id:var id}&&id==Guid.Empty;
        variable.SelectionChanged += (_,_) => {
            condition.IsVisible=variable.SelectedIndex>0;
            draftFields.IsVisible=CreatingParameter();
        };
        conditionOperand.SelectionChanged+=(_,_)=>threshold.IsVisible=LiteralCondition();
        // A branch is an ordered list of independent, editable cards; both lists share the
        // existing typed effect picker and compile into the same graph.
        var thenActions=new StackPanel {Spacing=6};
        var elseActions=new StackPanel {Spacing=6};
        var thenRows=new List<RuleActionCard>();
        var elseRows=new List<RuleActionCard>();
        Choice[] writable=[];
        // Catalog packages are generated once per object-script dialog and reused across cards of the same draft.
        var catalog=BuiltInFunctionChoices();
        var sentence=Label("");
        sentence.Foreground=Brush.Parse("#FFC070");
        var addThen=MakeButton("RuleAddStep",()=>{});
        var addElse=MakeButton("RuleAddStep",()=>{});
        addThen.Name="RuleAddThen"; addElse.Name="RuleAddElse";
        var elseSection=new StackPanel {Spacing=6,IsVisible=false};
        right.Children.Add(Label(T("RuleThen"),true));
        right.Children.Add(thenActions);right.Children.Add(addThen);
        elseSection.Children.Add(Label(T("RuleElse"),true));
        elseSection.Children.Add(elseActions);elseSection.Children.Add(addElse);
        right.Children.Add(elseSection);right.Children.Add(sentence);

        void DescribeRule()
        {
            if(objects.SelectedItem is not Choice target || events.SelectedIndex<0) {sentence.Text="";return;}
            var subject=_scene.Entities.First(e=>e.Id==target.Id).Name;
            string first=(CreatingParameter()?parameterName.Text:variable.SelectedItem?.ToString())+" "+compare.SelectedItem+" "+
                (LiteralCondition()?threshold.Text:conditionOperand.SelectedItem?.ToString());
            string test=variable.SelectedIndex>0?" · "+T("ObjRuleIf")+" "+first:
                conditionRows.Count>0?" · "+T("RuleConditionsNeedFirst"):"";
            if(conditionRows.Count>0&&variable.SelectedIndex>0)
                test+=" "+T(join.SelectedIndex==1?"RuleConditionOr":"RuleConditionAnd")+" "+
                    string.Join(" "+T(join.SelectedIndex==1?"RuleConditionOr":"RuleConditionAnd")+" ",conditionRows.Select(r=>r.Describe()));
            string Chain(IEnumerable<RuleActionCard> rows)=>string.Join(" → ",rows.Select(row=>{row.RefreshContext();return row.Describe();}));
            sentence.Text=subject+" · "+events.SelectedItem+(keys.IsVisible?" "+keys.SelectedItem:"")+(pairFields.IsVisible?" · "+(pairPick.SelectedItem?.ToString()??T("RulePairChoose")):"")+
                (boundaryInput.IsVisible?" "+boundaryInput.Text:"")+(timerFields.IsVisible?" · "+EditorLocalization.Format("GraphTimerSummary",timerTicks.Text??"",T(timerRepeat.IsChecked==true?"GraphTimerRepeat":"GraphTimerOnce")):"")+test+
                "\n"+T("RuleThen")+": "+Chain(thenRows)+
                (elseRows.Count>0?"\n"+T("RuleElse")+": "+Chain(elseRows):"");
            elseSection.IsVisible=variable.SelectedIndex>0 || elseRows.Count>0;
            addElse.IsEnabled=variable.SelectedIndex>0 && elseRows.Count<SceneGraphDraft.MaxRuleActions;
            addCondition.IsEnabled=variable.SelectedIndex>0&&variables.Length>0&&conditionRows.Count+1<SceneGraphDraft.MaxRuleConditions;
            join.IsVisible=conditionRows.Count>0;
            addCondition.IsVisible=variable.SelectedIndex>0||conditionRows.Count>0;
        }
        void AddCondition()
        {
            if(conditionRows.Count+1>=SceneGraphDraft.MaxRuleConditions||variables.Length==0||variable.SelectedIndex<=0)return;
            var row=MakeRuleConditionCard(ConditionVariables(),ConditionOperands(),compareLabels,comparisons,DescribeRule);
            conditionRows.Add(row);extraPanel.Children.Add(row.View);
            row.Remove.Click+=(_,_)=>{conditionRows.Remove(row);extraPanel.Children.Remove(row.View);DescribeRule();};
            DescribeRule();
        }
        addCondition.Click+=(_,_)=>AddCondition();

        void RenderSteps(List<RuleActionCard> rows)
        {
            bool main=ReferenceEquals(rows,thenRows);
            var panel=main?thenActions:elseActions;
            panel.Children.Clear();
            for(int i=0;i<rows.Count;i++)
            {
                var card=rows[i];
                card.Number.Text=(i+1).ToString();
                card.Up.IsEnabled=i>0;
                card.Down.IsEnabled=i+1<rows.Count;
                card.Remove.IsEnabled=!main||rows.Count>1;
                panel.Children.Add(card.View);
            }
            addThen.IsEnabled=thenRows.Count<SceneGraphDraft.MaxRuleActions;
            DescribeRule();
        }

        void AddStep(List<RuleActionCard> rows,SceneGraphDraft.RuleAction? preset=null)
        {
            if(rows.Count>=SceneGraphDraft.MaxRuleActions)return;
            if(objects.SelectedItem is not Choice owner)return;
            RuleActionCard? card=null;
            card=MakeRuleActionCard(writable,ownership,DescribeRule,dialog,owner.Id,_draft.Document,catalog,
                ()=>thenRows.Concat(elseRows).Where(r=>!ReferenceEquals(r,card)).SelectMany(r=>r.ResultNames()).ToArray(),
                ()=>rows.TakeWhile(r=>!ReferenceEquals(r,card)).SelectMany((r,index)=>r.Results().Select(result=>
                    new Choice(result.Id,EditorLocalization.Format("RulePreviousResult",index+1,result.Name)+" ["+result.Id.ToString("N")[..8]+"]"))).ToArray());
            rows.Add(card);
            card.Up.Click+=(_,_)=>Move(-1);
            card.Down.Click+=(_,_)=>Move(1);
            card.Remove.Click+=(_,_)=>{
                if(ReferenceEquals(rows,thenRows)&&rows.Count==1)return;
                rows.Remove(card);RenderSteps(rows);
            };
            void Move(int direction)
            {
                int i=rows.IndexOf(card), j=i+direction;
                if(i<0||j<0||j>=rows.Count)return;
                (rows[i],rows[j])=(rows[j],rows[i]);RenderSteps(rows);
            }
            if(preset is not null)card.FillPreset(preset);
            RenderSteps(rows);
        }

        addThen.Click+=(_,_)=>AddStep(thenRows);
        addElse.Click+=(_,_)=>AddStep(elseRows);
        foreach(var picker in new[]{events,keys,variable,compare,conditionOperand,join})
            picker.SelectionChanged+=(_,_)=>DescribeRule();
        foreach(var fieldBox in new[]{threshold,parameterName,boundaryInput,timerTicks})
            fieldBox.TextChanged+=(_,_)=>DescribeRule();
        timerRepeat.IsCheckedChanged+=(_,_)=>DescribeRule();
        var status = Label(T("ObjHint"));
        right.Children.Add(status);
        string[] available = [];
        var watches=new Dictionary<int,(Guid Variable,int Direction)>();
        var animationEvents=new Dictionary<int,Guid>();
        string[] freeKeys = [];
        var create = MakeButton("ObjCreate", () =>
        {
            if (objects.SelectedItem is not Choice owner || events.SelectedIndex < 0 ||
                events.SelectedIndex>=available.Length || thenRows.Count==0) return;
            try
            {
                var type = available[events.SelectedIndex];
                Guid? watchedId=watches.TryGetValue(events.SelectedIndex,out var watch)?watch.Variable:null;
                int ticks=60;
                if(type==GraphNodeTypes.Timer&&!watchedId.HasValue&&(!int.TryParse(timerTicks.Text,out ticks)||ticks is <1 or >GraphCompiler.MaxTimerTicks))
                {status.Text=T("GraphTimerInvalid");return;}
                int boundary=0;
                if(watch.Direction is 3 or -3 && !int.TryParse(boundaryInput.Text,out boundary))
                {status.Text=T("ParamThreshold");return;}
                int starting=0;
                string? qualified=null;
                if (CreatingParameter())
                {
                    var field=(parameterName.Text??"").Trim();
                    if (field.Length==0 || !int.TryParse(parameterInitial.Text,out starting))
                    { status.Text=T("ObjInlineError");return; }
                    qualified=field;
                }
                int limit=0;
                if(string.IsNullOrWhiteSpace(title.Text) ||
                    variable.SelectedIndex>0&&LiteralCondition()&&!int.TryParse(threshold.Text,out limit) ||
                    variable.SelectedIndex<=0&&(elseRows.Count>0||conditionRows.Count>0))
                {status.Text=T(variable.SelectedIndex<=0&&conditionRows.Count>0?"RuleConditionsNeedFirst":
                    variable.SelectedIndex<=0&&elseRows.Count>0?"RuleElseNeedsCondition":"ObjInvalid");return;}
                Guid? rightId=null;
                if(variable.SelectedIndex>0)
                {
                    if(conditionOperand.SelectedItem is not Choice selectedOperand)throw new InvalidOperationException(T("GraphVariableInvalid"));
                    if(selectedOperand.Id!=Guid.Empty)rightId=selectedOperand.Id;
                }
                var entry=_draft.CreateObjectRule(owner.Id,title.Text!.Trim(),type,
                    SceneGraphDraft.IsKeyEvent(type)?freeKeys[keys.SelectedIndex]:"",
                    thenRows.Select(row=>row.Read()).ToArray(),elseRows.Select(row=>row.Read()).ToArray(),
                    variable.SelectedIndex>0&&!CreatingParameter()?variables[variable.SelectedIndex-1].Id:null,
                    comparisons[compare.SelectedIndex],limit,qualified,starting,
                    _scene.Entities.First(e=>e.Id==owner.Id).Name,watchedId,watch.Direction,boundary,ticks,timerRepeat.IsChecked==true,rightId,
                    conditionRows.Select(row=>row.Read()).ToArray(),conditionRows.Count>0&&join.SelectedIndex==1,
                    animationEvents.TryGetValue(events.SelectedIndex,out var animationId)?animationId:null,
                    pairFields.IsVisible?(pairPick.SelectedItem as Choice)?.Id:null);
                dialog.Close(entry);
            }
            catch (GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch (Exception error) { status.Text = error.Message; }
        });
        create.Name="RuleCreate";
        right.Children.Add(create);
        right.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));

        // Preserve the exact participant when filtering; a changed event starts a new review.
        string CurrentEvent()=>events.SelectedIndex>=0&&events.SelectedIndex<available.Length?available[events.SelectedIndex]:"";
        void RefreshPairChoices(bool keepSelection)
        {
            var previous=keepSelection?(pairPick.SelectedItem as Choice)?.Id:null;
            var query=(pairSearch.Text??"").Trim();
            var candidates=pairFields.IsVisible&&objects.SelectedItem is Choice owner
                ?_draft.ObjectPairTargets(owner.Id,CurrentEvent())
                :Array.Empty<SceneGraphDraft.ObjectPairBinding>();
            var matching=candidates.Select(p=>_scene.Entities.Single(e=>e.Id==p.Other))
                .Where(e=>e.Name.Contains(query,StringComparison.OrdinalIgnoreCase)||e.Id.ToString().Contains(query,StringComparison.OrdinalIgnoreCase))
                .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")[..8]+"]")).ToArray();
            pairPick.ItemsSource=matching;
            pairPick.SelectedIndex=previous.HasValue?Array.FindIndex(matching,p=>p.Id==previous):!keepSelection&&matching.Length==1?0:-1;
        }
        void ReviewPairChoice()
        {
            var type=CurrentEvent();
            pairPreview.Children.Clear();
            if(pairFields.IsVisible)
            {
                pairHelp.Text=T(GraphNodeTypes.IsSensorEvent(type)?"RulePairSensorHelp":"RulePairContactHelp");
                if(pairPick.SelectedItem is Choice other&&objects.SelectedItem is Choice owner&&
                    _draft.ObjectPairTargets(owner.Id,type).SingleOrDefault(p=>p.Other==other.Id) is {} binding)
                {
                    pairPreview.Children.Add(Label(T(GraphNodeTypes.IsSensorEvent(type)
                        ?binding.First==owner.Id?"RulePairOwnerSensor":"RulePairOwnerVisitor"
                        :"RulePairOwnerBody")));
                    pairPreview.Children.Add(ObjectCard(_scene.Entities.Single(e=>e.Id==other.Id)));
                }
            }
            create.IsEnabled=type.Length>0&&(!keys.IsVisible||freeKeys.Length>0)&&(!pairFields.IsVisible||pairPick.SelectedItem is Choice);
            DescribeRule();
        }
        pairSearch.TextChanged+=(_,_)=>{RefreshPairChoices(true);ReviewPairChoice();};
        pairPick.SelectionChanged+=(_,_)=>ReviewPairChoice();

        // Offer keys free for this owner; other explicit owners may share them. Trigger events do not need a key.
        void ShowKeys()
        {
            var type = events.SelectedIndex >= 0 && events.SelectedIndex < available.Length ? available[events.SelectedIndex] : "";
            bool watch=watches.ContainsKey(events.SelectedIndex);
            timerFields.IsVisible=type==GraphNodeTypes.Timer&&!watch;
            movementHelp.IsVisible=SceneGraphDraft.IsMovementEvent(type);
            ToolTip.SetTip(events,type==GraphNodeTypes.Timer?T(watch?"ParamTick":"GraphTimerTicks"):
                SceneGraphDraft.IsMovementEvent(type)?T("RulePlayerMovementHelp"):
                type==GraphNodeTypes.AnimationCompleted?T("GraphAnimationCompletedHelp"):
                type==GraphNodeTypes.AnimationMarker?T("GraphAnimationMarkerHelp"):T("ObjEvent"));
            boundaryInput.IsVisible=watches.TryGetValue(events.SelectedIndex,out var choice) && choice.Direction is 3 or -3;
            keys.IsVisible = SceneGraphDraft.IsKeyEvent(type);
            right.Children[right.Children.IndexOf(keys) - 1].IsVisible = keys.IsVisible;
            freeKeys = objects.SelectedItem is Choice selectedOwner?_draft.FreeInputKeys(selectedOwner.Id,type):[];
            keys.ItemsSource = freeKeys.Select(k => KeyLabel(k)).ToArray();
            keys.SelectedIndex = freeKeys.Length == 0 ? -1 : 0;
            pairFields.IsVisible=SceneGraphDraft.IsContactEvent(type);
            pairSearch.Text="";
            RefreshPairChoices(false);
            ReviewPairChoice();
            DescribeRule();
        }
        // Keep the variable picker and owner view in sync after a single draft edit.
        async Task EditOwned(ForgeSceneEntity entity,Guid? id)
        {
            if(fileBusy) return;
            try
            {
                var changed=await EditOwnedIntegerAsync(dialog,entity,id);
                if(changed is null || !dialog.IsVisible) return;
                Refresh();
                variables=_draft.Document.Variables;
                ownership=SceneGraphDraft.ParameterOwners(_draft.Document);
                ShowObject();
                variable.SelectedIndex=Array.FindIndex(variables,v=>v.Id==changed)+1;
            }
            catch(Exception e){status.Text=e.Message;}
        }
        void ShowObject()
        {
            var selected=(objects.SelectedItem as Choice)?.Id;
            if(selected.HasValue && selected==shownOwner && ReferenceEquals(shownDocument,_draft.Document))return;
            if(selected!=shownOwner)refs.SelectedIndex=-1;
            shownOwner=selected;shownDocument=_draft.Document;
            preview.Children.Clear();previewSurface.IsVisible=false;
            related.Children.Clear();
            ownedPanel.Children.Clear();
            sentence.Text="";
            if (objects.SelectedItem is not Choice owner)
            {
                selectedTitle.Text = T("PresetSelectObject");
                selectedSummary.Text = "";
                ToolTip.SetTip(selectedTitle, null);
                newRule.IsEnabled = false;
                referenceChoices=[]; attachedEntries.Clear(); eventEntries.Clear();
                UpdateReferenceFilter(false);
                events.ItemsSource = null;
                jump.IsEnabled = create.IsEnabled = addThen.IsEnabled = addElse.IsEnabled = recipes.IsEnabled = mechanics.IsEnabled = false;
                return;
            }
            var entity = _scene.Entities.First(e => e.Id == owner.Id);
            selectedTitle.Text = StudioRuleOwnerCaption(entity.Id, entity, duplicateNames);
            ToolTip.SetTip(selectedTitle, entity.Name + "\n" + entity.Id.ToString("D"));
            newRule.IsEnabled = true;
            var card=ObjectCard(entity,compact:true);card.Name="StudioObjectNavigatorOwner";
            preview.Children.Add(card);previewSurface.IsVisible=true;
            variables=_draft.Document.Variables.Where(v=>!ownership.TryGetValue(v.Id,out var binding)||binding.Entity==owner.Id).ToArray();
            writable=variables.Where(v=>ownership.ContainsKey(v.Id)).Select(v=>new Choice(v.Id,ownership[v.Id].Label)).ToArray();
            thenRows.Clear();elseRows.Clear();thenActions.Children.Clear();elseActions.Children.Clear();
            conditionRows.Clear();extraPanel.Children.Clear();join.SelectedIndex=0;
            conditionOperand.ItemsSource=ConditionOperands();conditionOperand.SelectedIndex=0;threshold.Text="0";
            variable.ItemsSource=new[]{T("ObjAlways")}.Concat(variables.Select(v=>v.Name)).Append(T("ObjInlineNew")).ToArray();
            variable.SelectedIndex=0;
            AddStep(thenRows);RenderSteps(elseRows);
            ownedPanel.Children.Add(Label(T("OwnParameters")+" · "+entity.Name,true));
            foreach(var item in variables.Where(v=>ownership.ContainsKey(v.Id)))
            {
                var row=new DockPanel();
                var edit=MakeButton("OwnEdit",async ()=>await EditOwned(entity,item.Id));
                DockPanel.SetDock(edit,Dock.Right);row.Children.Add(edit);
                var use=new Button { Content=ownership[item.Id].Label+" = "+(item.DefaultValue?.ToString()??"0"),
                    HorizontalAlignment=HorizontalAlignment.Stretch };
                ToolTip.SetTip(use,T("ObjRuleUse"));
                use.Click+=(_,_)=>variable.SelectedIndex=Array.FindIndex(variables,v=>v.Id==item.Id)+1;
                row.Children.Add(use);ownedPanel.Children.Add(row);
            }
            ownedPanel.Children.Add(MakeButton("OwnNew",async ()=>await EditOwned(entity,null)));
            var matches = links[owner.Id].ToArray();
            var entries = matches.SelectMany(n => roots.GetValueOrDefault(n.Id) ?? new List<Guid>()).Distinct().ToArray();
            selectedSummary.Text = EditorLocalization.Format("ObjectScriptsSummary", entries.Length, matches.Length);
            // Derive shortcuts from actual event reachability, including shared variables.
            var ownerEvents=entries.ToHashSet();
            var referenced=nodes.Values.Where(n=>roots.TryGetValue(n.Id,out var parents)&&parents.Any(ownerEvents.Contains))
                .SelectMany(n=>SceneGraphDraft.VariableReferences(n)).Select(pair=>pair.Id).ToHashSet();
            for(int i=0;i<variables.Length;i++)
            {
                var item=variables[i];
                if(ownership.ContainsKey(item.Id)||!referenced.Contains(item.Id)) continue;
                int index=i+1;
                var shortcut=new Button { Content=item.Name+" = "+(item.DefaultValue?.ToString()??"0"),Margin=new Thickness(2) };
                ToolTip.SetTip(shortcut,T("ObjRuleUse"));
                shortcut.Click+=(_,_)=>variable.SelectedIndex=index;
                related.Children.Add(shortcut);
            }
            var choices = entries.Concat(matches.Select(n => n.Id)).Distinct().Select(id =>
            {
                var node = nodes[id];
                return new Choice(id, NodeLabel(node.NodeTypeId) + " · " +
                    (_draft.NodeNote(id) ?? Summary(node)) + " [" + id.ToString("N")[..8] + "]");
            }).ToArray();
            referenceChoices=choices;
            eventEntries=entries.ToHashSet();
            attachedEntries=entries.Where(id=>eventOwners.TryGetValue(id,out var actual)&&actual==owner.Id).ToHashSet();
            UpdateReferenceFilter(true);
            jump.IsEnabled = refs.SelectedItem is Choice;
            available = new[] { GraphNodeTypes.TriggerEnter, GraphNodeTypes.TriggerExit, GraphNodeTypes.ContactEnter, GraphNodeTypes.ContactExit, GraphNodeTypes.SensorEnter, GraphNodeTypes.SensorExit, GraphNodeTypes.KeyDown, GraphNodeTypes.KeyUp, GraphNodeTypes.Timer, GraphNodeTypes.MovementStart, GraphNodeTypes.MovementStop }
                .Where(type => _draft.ObjectEventAvailable(owner.Id, type)).ToArray();
            watches.Clear();
            var eventNames=available.Select(type=>NodeLabel(type)).ToList();
            foreach(var parameter in variables.Where(v=>ownership.ContainsKey(v.Id)))
            {
                var info=ownership[parameter.Id];
                void AddEvent(int direction,string key,string extra="")
                {
                    watches[eventNames.Count]=(parameter.Id,direction);
                    eventNames.Add(info.Label+" · "+T(key)+extra);
                }
                AddEvent(0,"ParamChanged");
                AddEvent(1,"ParamIncreased");
                AddEvent(-1,"ParamDecreased");
                if(info.Maximum is int upper)AddEvent(2,info.Toggle?"ParamOn":"ParamMax"," ("+upper+")");
                if(info.Minimum is int lower)AddEvent(-2,info.Toggle?"ParamOff":"ParamMin"," ("+lower+")");
                if(!info.Toggle){AddEvent(3,"ParamAbove");AddEvent(-3,"ParamBelow");}
            }
            available=available.Concat(Enumerable.Repeat(GraphNodeTypes.Timer,watches.Count)).ToArray();
            animationEvents.Clear();
            if(SceneAnimationLibrary.Read(_scene.Entities.Single(e=>e.Id==owner.Id)) is {} animation)
            {
                var completions=_draft.ObjectAnimationEvents(owner.Id,GraphNodeTypes.AnimationCompleted).ToHashSet();
                var markers=_draft.ObjectAnimationEvents(owner.Id,GraphNodeTypes.AnimationMarker).ToHashSet();
                var eventTypes=available.ToList();
                void AnimationChoice(string type,Guid id,string caption)
                {
                    animationEvents[eventNames.Count]=id;
                    eventNames.Add(NodeLabel(type)+" · "+caption+" ["+id.ToString("N")[..8]+"]");
                    eventTypes.Add(type);
                }
                foreach(var clip in animation.Clips)
                {
                    if(!clip.Clip.Loop&&completions.Contains(clip.Id))AnimationChoice(GraphNodeTypes.AnimationCompleted,clip.Id,clip.Name);
                    foreach(var marker in clip.Clip.MarkerValues().OfType<AnimationFrameMarker>())
                        if(markers.Contains(marker.Id))AnimationChoice(GraphNodeTypes.AnimationMarker,marker.Id,clip.Name+" · "+marker.Name);
                }
                available=eventTypes.ToArray();
            }
            events.ItemsSource=eventNames.ToArray();
            events.SelectedIndex = available.Length == 0 ? -1 : 0;
            status.Text = T(available.Length == 0 ? "ObjUnavailable" : "ObjHint");
            recipes.IsEnabled=GraphRuleRecipeCatalog.Compatible(_draft,owner.Id,allowNewParameter:true).Length>0;
            mechanics.IsEnabled=GraphMechanicRecipeCatalog.Compatible(_draft,owner.Id).Length>0;
            ShowKeys();
            DescribeRule();
        }
        async Task OpenRecipesAsync()
        {
            if(objects.SelectedItem is not Choice target||!recipes.IsEnabled)return;
            var original=_draft.Document;
            recipes.IsEnabled=false;
            try
            {
                var entity=_scene.Entities.Single(e=>e.Id==target.Id);
                var filled=await ChooseRuleRecipeAsync(dialog,entity);
                if(filled is null||!dialog.IsVisible||!ReferenceEquals(original,_draft.Document)||
                    objects.SelectedItem is not Choice current||current.Id!=target.Id)return;
                if(filled.Prepared is {} prepared)
                {
                    if(prepared.Owner!=target.Id)return;
                    var created=_draft.ApplyPreparedParameterRecipe(prepared);
                    dialog.Close(created);
                    return;
                }
                var recipe=filled.Recipe;
                int index=filled.WatchVariable is Guid watched
                    ?watches.Where(p=>p.Value.Variable==watched&&p.Value.Direction==filled.WatchDirection).Select(p=>p.Key).DefaultIfEmpty(-1).First()
                    :filled.AnimationEvent is Guid animationEvent
                        ?animationEvents.Where(p=>p.Value==animationEvent&&available[p.Key]==recipe.Event).Select(p=>p.Key).DefaultIfEmpty(-1).First()
                        :Array.FindIndex(available,type=>type==recipe.Event);
                if(index<0||filled.WatchVariable is null&&watches.ContainsKey(index)||
                    !GraphRuleRecipeCatalog.Compatible(_draft,target.Id).Any(r=>r.Id==recipe.Id))return;
                // The explicit fill button replaces only the unsaved form, never the source graph.
                thenRows.Clear();elseRows.Clear();thenActions.Children.Clear();elseActions.Children.Clear();
                conditionRows.Clear();extraPanel.Children.Clear();join.SelectedIndex=0;
                variable.SelectedIndex=0;compare.SelectedIndex=0;conditionOperand.SelectedIndex=0;threshold.Text="0";
                parameterName.Text="";parameterInitial.Text="0";boundaryInput.Text="0";
                title.Text=recipe.Title;events.SelectedIndex=index;
                if(filled.PairOther is Guid other)
                {
                    pairSearch.Text="";RefreshPairChoices(false);
                    pairPick.SelectedItem=pairPick.Items.Cast<Choice>().Single(c=>c.Id==other);
                }
                timerTicks.Text=recipe.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture);
                timerRepeat.IsChecked=recipe.Repeat;
                if(filled.Condition is {} predicate)
                {
                    variable.SelectedIndex=Array.FindIndex(variables,v=>v.Id==predicate.Variable)+1;
                    compare.SelectedIndex=Array.IndexOf(comparisons,predicate.Comparison);threshold.Text=predicate.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
                }
                foreach(var step in filled.Actions)AddStep(thenRows,step);
                foreach(var step in filled.Otherwise)AddStep(elseRows,step);
                RenderSteps(elseRows);status.Text=T("RuleRecipeFilled");DescribeRule();
            }
            catch(Exception error){status.Text=error.Message;}
            finally{recipes.IsEnabled=objects.SelectedItem is Choice selected&&GraphRuleRecipeCatalog.Compatible(_draft,selected.Id,allowNewParameter:true).Length>0;}
        }
        recipes.Click+=async(_,_)=>await OpenRecipesAsync();
        async Task OpenMechanicsAsync()
        {
            if(!mechanics.IsEnabled||objects.SelectedItem is not Choice target)return;
            var original=_draft.Document;
            mechanics.IsEnabled=false;
            try
            {
                var entity=_scene.Entities.Single(e=>e.Id==target.Id);
                var prepared=await ChooseMechanicAsync(dialog,entity);
                if(prepared is not null&&dialog.IsVisible&&ReferenceEquals(original,_draft.Document)&&
                    objects.SelectedItem is Choice selected&&selected.Id==target.Id&&prepared.Owner==target.Id)
                    dialog.Close(_draft.ApplyMechanic(prepared));
            }
            catch(GraphDiagnosticException error){status.Text=DiagnosticText(error);}
            catch(Exception error){status.Text=error.Message;}
            finally{mechanics.IsEnabled=objects.SelectedItem is Choice selected&&GraphMechanicRecipeCatalog.Compatible(_draft,selected.Id).Length>0;}
        }
        mechanics.Click+=async(_,_)=>await OpenMechanicsAsync();
        void Filter()
        {
            Guid? keep = (objects.SelectedItem as Choice)?.Id ?? initial;
            var query = (search.Text ?? "").Trim();
            var rows = _scene.Entities.Where(e => e.Name.Contains(query,StringComparison.OrdinalIgnoreCase) ||
                e.Id.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)).Select(e =>
                new Choice(e.Id, $"{e.Name} · {links[e.Id].Count()} [{e.Id.ToString("N")[..8]}]")).ToArray();
            objects.ItemsSource = rows;
            objects.SelectedIndex = rows.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(rows,r => r.Id == keep));
            ShowObject();
        }
        events.SelectionChanged += (_,_) => ShowKeys();
        objects.SelectionChanged += (_,_) => ShowObject();
        search.TextChanged += (_,_) => Filter();
        Filter();UpdateFileActions();
        if(start!=ObjectScriptStart.Browse)
            dialog.Opened+=async(_,_) =>
            {
                if(objects.SelectedItem is not Choice target||target.Id!=initial)return;
                switch(start)
                {
                    case ObjectScriptStart.Recipes:await OpenRecipesAsync();break;
                    case ObjectScriptStart.Mechanics:await OpenMechanicsAsync();break;
                    case ObjectScriptStart.Library:await AttachLibraryAsync();break;
                    case ObjectScriptStart.ReadyLibrary:await AttachLibraryAsync(true);break;
                    case ObjectScriptStart.Rule:
                        // Bring the existing editable form into view, not a second rule authoring implementation.
                        Avalonia.Threading.Dispatcher.UIThread.Post(()=>
                        {
                            if(!dialog.IsVisible)return;
                            title.BringIntoView();title.Focus();
                        },Avalonia.Threading.DispatcherPriority.Loaded);
                        break;
                }
            };
        var dialogSelection=await dialog.ShowDialog<Guid?>(this);
        if(usageNavigation is not null){await NavigateProjectScriptUsageAsync(usageNavigation);return;}
        if (dialogSelection is Guid selected)
        {
            _armed = null;
            if (!nodes.ContainsKey(selected)) Refresh();
            if (openExistingRule) RevealRuleRoot(selected, scopeToOwner: true);
            FocusNode(selected);
            if (!nodes.ContainsKey(selected)) SelectConnectedGroup(selected, true);
            else ShowGraphSidebar(GraphSidebarSection.Properties);
        }
    }

    /// <summary>Assign a new target; retain the source key when the receiving object can share it.</summary>
    private async Task<Guid?> CopyScriptDialogAsync(Window owner, GraphNode entry, Guid source)
    {
        var dialog = new Window { Title = T("ObjCopy"), Width = 480, Height = 470,
            MinHeight = 340, MinWidth = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = new ScrollViewer { Content = body };
        var branch=GraphObjectScriptPackageFile.Reachable(_draft.Document,entry.Id);
        var sourceCaptions=ScriptAnimationCaptions(_scene.Entities.Single(e=>e.Id==source));
        var slots=GraphObjectScriptAnimationBindings.Slots(_draft.Document.Nodes.Where(n=>branch.Contains(n.Id)),sourceCaptions);
        var pairSlots=SceneGraphDraft.IsContactEvent(entry.NodeTypeId)
            ?GraphObjectScriptPairBindings.Read(_draft.ExportObjectScript(entry.Id,source,"Pair copy",animationCaptions:sourceCaptions,pairCaptions:ScriptPairCaptions()))
            :Array.Empty<GraphObjectScriptPairBindings.Slot>();
        var targets = _scene.Entities.Where(e => e.Id != source && (SceneGraphDraft.IsContactEvent(entry.NodeTypeId)||_draft.ObjectEventAvailable(e.Id, entry.NodeTypeId))&&
            slots.All(slot=>_draft.ObjectAnimationBindingChoices(e.Id,slot).Length>0)&&
            pairSlots.All(slot=>_draft.ObjectPairBindingChoices(e.Id,slot).Length>0)).ToArray();
        var pick = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = targets.Select(e => e.Name + " · " + e.Id.ToString("N")[..8]).ToArray(),
            SelectedIndex = targets.Length > 0 ? 0 : -1 };
        body.Children.Add(Label(T("ObjTarget"), true));
        body.Children.Add(pick);
        var preview = new StackPanel();
        body.Children.Add(preview);
        var animationPanel=new StackPanel{Spacing=5};body.Children.Add(animationPanel);
        Dictionary<GraphObjectScriptAnimationBindings.Key,ComboBox> animationFields=[];
        var pairPanel=new StackPanel{Spacing=5};body.Children.Add(pairPanel);
        Dictionary<Guid,ComboBox> pairFields=[];
        if(pairSlots.Length>0)body.Children.Add(Label(T("ObjScriptIndependent")));
        string[] free=[];
        var keys = new ComboBox { IsVisible = SceneGraphDraft.IsKeyEvent(entry.NodeTypeId) };
        if (keys.IsVisible) body.Children.Add(Label(T("ObjKey")));
        body.Children.Add(keys);
        Button? confirmButton=null;
        void BindingChanged()
        {
            if(confirmButton is not null)confirmButton.IsEnabled=pick.SelectedIndex>=0&&(!keys.IsVisible||keys.SelectedIndex>=0)&&
                animationFields.Values.All(f=>f.SelectedItem is Choice)&&pairFields.Values.All(f=>f.SelectedItem is Choice);
        }
        void ChangeTarget()
        {
            preview.Children.Clear();animationPanel.Children.Clear();animationFields=[];pairPanel.Children.Clear();pairFields=[];
            if (pick.SelectedIndex >= 0)
            {
                var target=targets[pick.SelectedIndex];
                free=_draft.FreeInputKeys(target.Id,entry.NodeTypeId);
                keys.ItemsSource=free.Select(KeyLabel).ToArray();
                var original=Array.IndexOf(free,SceneGraphDraft.ReadValue(entry,"key"));
                keys.SelectedIndex=original>=0?original:free.Length>0?0:-1;
                preview.Children.Add(ObjectCard(target));
                animationFields=AnimationBindingRows(animationPanel,slots,target,BindingChanged);
                pairFields=PairBindingRows(pairPanel,pairSlots,target,BindingChanged);
            }
            BindingChanged();
        }
        pick.SelectionChanged += (_,_) => ChangeTarget();
        keys.SelectionChanged+=(_,_)=>BindingChanged();
        var name = new TextBox { MaxLength = 72, PlaceholderText = T("ObjName"),
            Text = GraphNodeNotes.Preview(_draft.NodeNote(entry.Id) ?? NodeLabel(entry.NodeTypeId), 60) };
        body.Children.Add(name);
        var status = Label(T(targets.Length == 0 ? "ObjUnavailable" : "ObjCopyHint"));
        body.Children.Add(status);
        var confirm = MakeButton("ObjCopy", () =>
        {
            if (pick.SelectedIndex < 0 || (keys.IsVisible && keys.SelectedIndex < 0)) return;
            try
            {
                dialog.Close(_draft.CopyObjectBranch(entry.Id, source, targets[pick.SelectedIndex].Id,
                    keys.IsVisible ? free[keys.SelectedIndex] : "", name.Text ?? "",ReadAnimationBindingRows(animationFields),ReadPairBindingRows(pairFields)));
            }
            catch (GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch (Exception error) { status.Text = error.Message; }
        });
        confirmButton=confirm;body.Children.Add(confirm);ChangeTarget();
        return await dialog.ShowDialog<Guid?>(owner);
    }

    /// <summary>Present explicit opt-in edits grouped by target event. No file or scene changes on cancel.</summary>
    private async Task<bool> ReviewObjectChangesAsync(Window owner, Guid entry, Guid sourceId)
    {
        var source = _draft.Document;
        var dialog = ObjectScriptReviewWindow("ObjectScriptCompareReview", T("ObjSync"), out var body, out var actions);
        dialog.Width = 680;
        var entities = _scene.Entities.ToDictionary(e => e.Id);
        var nodes = source.Nodes.ToDictionary(n => n.Id);
        // Trace upstream once to list events affecting this object, independent of display names.
        var parents = source.Connections.ToLookup(e => e.ToNodeId, e => e.FromNodeId);
        var pending = new Queue<Guid>(source.Nodes.Where(n => SceneGraphDraft.ReadId(n,"entity_id") == sourceId).Select(n => n.Id));
        var related = new HashSet<Guid> { };
        while (pending.TryDequeue(out var current))
            if (related.Add(current)) foreach (var parent in parents[current]) pending.Enqueue(parent);
        related.Add(entry);
        string Caption(Guid id)
        {
            var n = nodes[id];
            return NodeLabel(n.NodeTypeId) + " " + SceneGraphDraft.ReadValue(n,"key") + " · " +
                GraphNodeNotes.Preview(_draft.NodeNote(id) ?? "", 48) + " [" + id.ToString("N")[..8] + "]";
        }
        var entries = source.Events.Where(e => related.Contains(e.EntryNodeId) && nodes.ContainsKey(e.EntryNodeId) &&
            GraphObjectScriptPackageFile.PortableEvent(nodes[e.EntryNodeId])&&!SceneGraphDraft.IsContactEvent(nodes[e.EntryNodeId].NodeTypeId)).Select(e => e.EntryNodeId).ToArray();
        if (!entries.Contains(entry)) return false;
        body.Children.Add(Label(T("ObjSyncSource") + " · " + entities[sourceId].Name + " [" + sourceId.ToString("N")[..8] + "]",true));
        var picker = new ComboBox { Name="ObjectSyncEvent", ItemsSource=entries.Select(Caption).ToArray(),
            SelectedIndex=Array.IndexOf(entries,entry), HorizontalAlignment=HorizontalAlignment.Stretch };
        var search = new TextBox { Name="ObjectSyncSearch", PlaceholderText=T("ObjSyncSearch"), MaxLength=100 };
        var summary = new CheckBox { Content=T("ObjSyncSummary"), Name="ObjectSyncSummary" };
        var count = Label("");
        var status = Label("");
        var list = new StackPanel { Spacing = 6 };
        body.Children.Add(picker);
        body.Children.Add(search);
        body.Children.Add(summary);
        body.Children.Add(count);
        body.Children.Add(Label(T("ObjSyncHint")));
        body.Children.Add(status);
        body.Children.Add(list);
        var reviews = new Dictionary<Guid,SceneGraphDraft.BranchReview>();
        var chosen = new HashSet<SceneGraphDraft.BranchEdit>();
        var apply = MakeButton("ObjSyncApply", () =>
        {
            try
            {
                _draft.ApplyObjectBatch(reviews.Values,chosen);
                dialog.Close(true);
            }
            catch(GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch(Exception error) { status.Text = error.Message; }
        });
        var clear = MakeButton("ObjSyncClear", () => { });
        clear.Click += (_,_) => { chosen.Clear(); RenderRows(); };
        actions.Children.Add(clear);
        actions.Children.Add(apply);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(false)));

        // Keep counts across event switches and filters, including currently hidden edits.
        void UpdateCount()
        {
            bool conflict = chosen.GroupBy(e => (e.Node,e.Field)).Any(g => g.Count() > 1);
            apply.IsEnabled = chosen.Count > 0 && !conflict;
            clear.IsEnabled = chosen.Count > 0;
            apply.Content = T("ObjSyncApply") + " (" + chosen.Count + ")";
            count.Text = EditorLocalization.Format("ObjSyncCount",chosen.Select(e=>e.Owner).Distinct().Count(),
                chosen.Select(e=>e.SourceEntry).Distinct().Count(), chosen.Count);
            status.Text = conflict ? T("ObjSyncConflict") : "";
        }
        string Display(string field, System.Text.Json.JsonElement value) =>
            field == "rgb" && value.TryGetInt32(out int rgb) ? $"#{rgb:X6}" :
            field == "visible" ? T(value.GetBoolean() ? "ObjShow" : "ObjHide") : value.ToString();

        // Lazy comparison limits the work to events actually visited by the developer.
        void RenderRows()
        {
            list.Children.Clear();
            if (picker.SelectedIndex < 0 || !ReferenceEquals(_draft.Document,source)) { apply.IsEnabled=false; return; }
            var key = entries[picker.SelectedIndex];
            bool all = summary.IsChecked == true;
            picker.IsEnabled = search.IsEnabled = !all;
            if (!reviews.ContainsKey(key)) reviews[key] = _draft.CompareObjectBranches(key,sourceId);
            var query = (search.Text ?? "").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            IEnumerable<SceneGraphDraft.BranchEdit> edits = all ? chosen.ToArray() : reviews[key].Edits;
            var conflicts = chosen.GroupBy(e => (e.Node,e.Field)).Where(g => g.Count()>1).Select(g=>g.Key).ToHashSet();
            foreach (var group in edits.GroupBy(e => (e.Owner,e.SourceEntry,e.Entry)).OrderBy(g=>entities[g.Key.Owner].Name))
            {
                var entity = entities[group.Key.Owner];
                var caption = entity.Name + " [" + entity.Id.ToString("N")[..8] + "] · " + Caption(group.Key.Entry);
                var rows = new StackPanel { Spacing = 3 };
                var matches = new List<SceneGraphDraft.BranchEdit>();
                foreach (var edit in group)
                {
                    var axis = edit.Field switch { "x" or "x_percent" or "x_tenths" => " X",
                        "y" or "y_percent" or "y_tenths" => " Y", _ => "" };
                    var text = NodeLabel(edit.Type) + axis + " [" + edit.Node.ToString("N")[..8] + "]  " +
                        Display(edit.Field,edit.Before) + " → " + Display(edit.Field,edit.After);
                    if (!all && !query.All(word => (caption+" "+text+" "+entity.Id).Contains(word,StringComparison.OrdinalIgnoreCase))) continue;
                    matches.Add(edit);
                    var box = new CheckBox { Content=Label((conflicts.Contains((edit.Node,edit.Field)) ? "⚠ " : "") + text),
                        IsChecked=chosen.Contains(edit) };
                    box.IsCheckedChanged += (_,_) =>
                    {
                        if (box.IsChecked == true) chosen.Add(edit); else chosen.Remove(edit);
                        if (all) RenderRows(); else UpdateCount();
                    };
                    rows.Children.Add(box);
                }
                if (matches.Count == 0) continue;
                list.Children.Add(Label(caption,true));
                if (all) list.Children.Add(Label(T("ObjSyncSource")+" · "+Caption(group.Key.SourceEntry)));
                list.Children.Add(MakeButton("ObjSyncToggleVisible", () =>
                {
                    if (matches.All(chosen.Contains)) chosen.ExceptWith(matches); else chosen.UnionWith(matches);
                    RenderRows();
                }));
                list.Children.Add(rows);
            }
            if (list.Children.Count == 0) list.Children.Add(Label(T(all ? "ObjSyncNone" : "ObjSyncEmpty")));
            UpdateCount();
        }
        picker.SelectionChanged += (_,_) => RenderRows();
        search.TextChanged += (_,_) => RenderRows();
        summary.IsCheckedChanged += (_,_) => RenderRows();
        RenderRows();
        return await dialog.ShowDialog<bool>(owner);
    }
}
