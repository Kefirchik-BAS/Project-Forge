using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record FileSyncRow(CheckBox Flag,SceneGraphDraft.FileEdit Edit,string Search);
    private sealed record FileSyncGroup(Border Surface,TextBlock Summary,FileSyncRow[] Rows);

    /// <summary>Review the selected local file against tracked instances; filters never modify the graph or clear selections.</summary>
    private async Task<bool> ReviewScriptFileAsync(Window owner,ProjectObjectScriptLibrary.Entry? libraryEntry=null,Guid? instanceAnchor=null)
    {
        var source=_draft.Document;
        var path=libraryEntry is null?await ChooseObjectScriptPathAsync(owner,false):
            ProjectObjectScriptLibrary.RelativeFolder+"/"+libraryEntry.File;
        if(path is null||!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return false;
        var package=libraryEntry is null?await GraphObjectScriptPackageFile.ReadAsync(path):
            await ProjectObjectScriptLibrary.ReadSelectedAsync(_project,libraryEntry);
        if(!owner.IsVisible||!ReferenceEquals(source,_draft.Document))return false;
        var review=_draft.CompareScriptFile(package,instanceAnchor);
        var dialog=new Window{Name="ObjectScriptUpdateReview",Title=T("ObjUpdateFile"),Width=830,Height=620,
            MinWidth=560,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new RowDefinitions("Auto,Auto,*,Auto"),RowSpacing=7};
        var heading=new StackPanel{Spacing=4};
        heading.Children.Add(Label(package.Name+" · "+Path.GetFileName(path),true));
        if(instanceAnchor is Guid exact)
            heading.Children.Add(Label(EditorLocalization.Format("ObjFileExactScope",exact.ToString("D")),true));
        heading.Children.Add(Label(EditorLocalization.Format("ObjUpdateStats",review.Matched,review.Skipped,
            review.Edits.Count,review.Edits.Count(e=>e.Conflict))));
        heading.Children.Add(Label(T(review.Matched==0?"ObjNoLinks":review.Edits.Count==0?"ObjCurrent":"ObjUpdateHelp")));
        layout.Children.Add(StudioSurface(heading));

        var groups=new List<FileSyncGroup>();
        var search=new TextBox{Name="ObjectScriptUpdateSearch",PlaceholderText=T("ObjSyncSearch"),MaxLength=180};
        var ownerChoices=new[]{new Choice(Guid.Empty,T("ObjFileAllOwners"))}.Concat(review.Edits.Select(e=>e.Owner).Distinct()
            .Select(id=>_scene.Entities.Single(e=>e.Id==id))
            .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
            .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("D")+"]"))).ToArray();
        var ownerFilter=new ComboBox{Name="ObjectScriptUpdateOwner",ItemsSource=ownerChoices,SelectedIndex=0,MaxWidth=260};
        var instanceChoices=new[]{new Choice(Guid.Empty,T("ObjFileAllInstances"))}.Concat(review.Edits.GroupBy(change=>(change.Owner,change.InstanceAnchor))
            .OrderBy(group=>_scene.Entities.Single(e=>e.Id==group.Key.Owner).Name,StringComparer.CurrentCultureIgnoreCase)
            .ThenBy(group=>group.Key.InstanceAnchor).Select(group=>new Choice(group.Key.InstanceAnchor,
                _scene.Entities.Single(e=>e.Id==group.Key.Owner).Name+" ["+group.Key.InstanceAnchor.ToString("D")+"]"))).ToArray();
        var instanceFilter=new ComboBox{Name="ObjectScriptUpdateInstance",ItemsSource=instanceChoices,SelectedIndex=0,MaxWidth=350,
            IsVisible=instanceAnchor is null&&instanceChoices.Length>2};
        var categories=new[]{T("ObjFileAllChanges"),T("ObjFileSafeChanges"),T("ObjFileManualChanges"),
            T("ObjFileStructureChanges"),T("ObjFileDefaultChanges"),T("ObjFileLiteralChanges")};
        var categoryFilter=new ComboBox{Name="ObjectScriptUpdateCategory",ItemsSource=categories,SelectedIndex=0};
        var selectedOnly=new CheckBox{Name="ObjectScriptUpdateSelectedOnly",Content=T("ObjFileSelectedOnly")};
        var showSelected=MakeButton("ObjFileShowSelected",()=>{});showSelected.Name="ObjectScriptUpdateShowSelected";
        var reset=MakeButton("ObjFileResetFilters",()=>{});reset.Name="ObjectScriptUpdateResetFilters";
        var row=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto,Auto"),ColumnSpacing=7};
        row.Children.Add(search);Grid.SetColumn(ownerFilter,1);row.Children.Add(ownerFilter);
        Grid.SetColumn(categoryFilter,2);row.Children.Add(categoryFilter);
        var filterBody=new StackPanel{Spacing=5,Children={row,new WrapPanel{Children={instanceFilter,selectedOnly,showSelected,reset}}}};
        var filters=StudioSurface(filterBody);filters.IsVisible=review.Edits.Count>0;
        Grid.SetRow(filters,1);layout.Children.Add(filters);

        var changes=new StackPanel{Spacing=7};
        var empty=Label(T("ObjFileNoResults"));empty.Name="ObjectScriptUpdateEmpty";
        changes.Children.Add(empty);
        var scroll=new ScrollViewer{Content=changes,HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled};
        Grid.SetRow(scroll,2);layout.Children.Add(scroll);
        var status=Label("");status.Name="ObjectScriptUpdateStatus";
        var error=Label("");error.Foreground=Brush.Parse("#FFA78F");error.Name="ObjectScriptUpdateError";error.IsVisible=false;
        var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        var apply=MakeButton("ObjSyncApply",()=>{});apply.Name="ObjectScriptUpdateApply";apply.Classes.Add("primary");
        var safeVisible=MakeButton("ObjFileSelectSafeVisible",()=>{});safeVisible.Name="ObjectScriptUpdateSafeVisible";
        var clear=MakeButton("ObjSyncClear",()=>{});clear.Name="ObjectScriptUpdateClear";
        if(review.Edits.Count>0){actions.Children.Add(safeVisible);actions.Children.Add(clear);actions.Children.Add(apply);}
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(false)));
        var footer=StudioSurface(new StackPanel{Spacing=5,Children={status,error,actions}});
        Grid.SetRow(footer,3);layout.Children.Add(footer);
        dialog.Content=layout;

        bool batching=false;
        IEnumerable<FileSyncRow> AllRows()=>groups.SelectMany(group=>group.Rows);
        bool Included(FileSyncRow item,string[] terms,Guid selectedOwner,Guid selectedInstance)
        {
            if(selectedOwner!=Guid.Empty&&item.Edit.Owner!=selectedOwner||
                selectedInstance!=Guid.Empty&&item.Edit.InstanceAnchor!=selectedInstance||
                selectedOnly.IsChecked==true&&item.Flag.IsChecked!=true||
                terms.Any(term=>!item.Search.Contains(term,StringComparison.OrdinalIgnoreCase)))return false;
            return categoryFilter.SelectedIndex switch
            {
                1=>item.Edit.SafeForAutomaticSelection,
                2=>!item.Edit.SafeForAutomaticSelection,
                3=>item.Edit.IsWiring,
                4=>item.Edit.IsVariable,
                5=>!item.Edit.IsVariable&&!item.Edit.IsWiring,
                _=>true
            };
        }
        // Filtering only changes visibility. Checked rows retain their identity and are included in the exact final review.
        void Refresh()
        {
            if(batching)return;
            var terms=(search.Text??"").Trim().Split(' ',StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries);
            var selectedOwner=(ownerFilter.SelectedItem as Choice)?.Id??Guid.Empty;
            var selectedInstance=(instanceFilter.SelectedItem as Choice)?.Id??Guid.Empty;
            int visible=0,selected=0,hiddenSelected=0,safe=0;
            foreach(var group in groups)
            {
                int shown=0,marked=0;
                foreach(var item in group.Rows)
                {
                    bool include=Included(item,terms,selectedOwner,selectedInstance);
                    item.Flag.IsVisible=include;
                    if(include){shown++;visible++;if(item.Edit.SafeForAutomaticSelection)safe++;}
                    if(item.Flag.IsChecked==true){marked++;selected++;if(!include)hiddenSelected++;}
                }
                group.Surface.IsVisible=shown>0;
                group.Summary.Text=EditorLocalization.Format("ObjFileGroupStats",shown,group.Rows.Length,marked);
            }
            empty.IsVisible=visible==0;
            empty.Text=review.Matched==0?T("ObjNoLinks"):review.Edits.Count==0?T("ObjCurrent"):T("ObjFileNoResults");
            status.Text=EditorLocalization.Format("ObjFileSelectionStats",visible,review.Edits.Count,selected,hiddenSelected);
            apply.Content=T("ObjSyncApply")+" ("+selected+")";
            apply.IsEnabled=selected>0&&ReferenceEquals(source,_draft.Document);
            safeVisible.IsEnabled=safe>0;
            clear.IsEnabled=selected>0;
            showSelected.IsEnabled=selected>0;
        }
        // Apply a multi-selection command once; hidden rows remain unchanged unless explicitly clearing all.
        void Mark(IEnumerable<FileSyncRow> rows,bool safeOnly,bool visibleOnly)
        {
            var scope=rows.Where(item=>!visibleOnly||item.Flag.IsVisible).ToArray();
            batching=true;
            try{foreach(var item in scope)item.Flag.IsChecked=safeOnly&&item.Edit.SafeForAutomaticSelection;}
            finally{batching=false;}
            error.IsVisible=false;Refresh();
        }
        void ResetFilters(bool onlySelected)
        {
            batching=true;
            try{search.Text="";ownerFilter.SelectedIndex=0;instanceFilter.SelectedIndex=0;categoryFilter.SelectedIndex=0;selectedOnly.IsChecked=onlySelected;}
            finally{batching=false;}
            Refresh();
        }
        search.TextChanged+=(_,_)=>Refresh();
        ownerFilter.SelectionChanged+=(_,_)=>Refresh();
        instanceFilter.SelectionChanged+=(_,_)=>Refresh();
        categoryFilter.SelectionChanged+=(_,_)=>Refresh();
        selectedOnly.IsCheckedChanged+=(_,_)=>Refresh();
        showSelected.Click+=(_,_)=>ResetFilters(true);
        reset.Click+=(_,_)=>ResetFilters(false);
        safeVisible.Click+=(_,_)=>Mark(AllRows(),true,true);
        clear.Click+=(_,_)=>Mark(AllRows(),false,false);
        apply.Click+=(_,_)=>
        {
            try
            {
                var selected=AllRows().Where(item=>item.Flag.IsChecked==true).Select(item=>item.Edit).ToArray();
                _draft.ApplyScriptFile(review,selected);
                dialog.Close(true);
            }
            catch(GraphDiagnosticException failure){error.Text=DiagnosticText(failure);error.IsVisible=true;}
            catch(Exception failure){error.Text=failure.Message;error.IsVisible=true;}
        };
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

        foreach(var group in review.Edits.GroupBy(e=>(e.Owner,e.InstanceAnchor)))
        {
            var entity=_scene.Entities.Single(e=>e.Id==group.Key.Owner);
            var rows=new List<FileSyncRow>();
            var groupBody=new StackPanel{Spacing=5};
            var header=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=7};
            var card=ObjectCard(entity,compact:true);header.Children.Add(card);
            var summary=Label("");summary.MaxWidth=180;Grid.SetColumn(summary,1);header.Children.Add(summary);
            groupBody.Children.Add(header);
            var instanceCaption=Label(EditorLocalization.Format("ObjFileInstanceCaption",group.Key.InstanceAnchor.ToString("N")[..8]));
            ToolTip.SetTip(instanceCaption,group.Key.InstanceAnchor.ToString("D"));groupBody.Children.Add(instanceCaption);
            var perGroupSafe=MakeButton("ObjFileSelectSafeVisible",()=>Mark(rows,true,true));
            var perGroupClear=MakeButton("ObjFileClearVisible",()=>Mark(rows,false,true));
            groupBody.Children.Add(new WrapPanel{Children={perGroupSafe,perGroupClear}});
            foreach(var change in group)
            {
                var caption=change.IsWiring?T("ObjWiring"):change.IsVariable?T("ObjVariableDefault")+" · "+change.Type:
                    NodeLabel(change.Type)+" · "+change.Field+" ["+change.Node.ToString("N")[..8]+"]";
                string participants=change.PairParticipants is {Length:>0} peers?"\n"+T("ObjPairTrackingParticipants")+": "+
                    string.Join(", ",peers.Select(id=>_scene.Entities.Single(e=>e.Id==id).Name+" ["+id.ToString("D")+"]")):"";
                var warning=new List<string>();
                if(change.Conflict)warning.Add(T("ObjLocalEdit"));
                if(change.Removed is {Length:>0})warning.Add(T("ObjFileRemovedNodes"));
                if(change.AddedEvents is {Count:>0})warning.Add(T("ObjFileAddedEvents"));
                var detail=(warning.Count>0?"⚠ "+string.Join(" · ",warning)+"\n":"")+caption+participants+"\n"+
                    (change.IsWiring?WiringDiff(change):EditorLocalization.Format("ObjFileValues",Value(change.Field,change.Baseline),
                        Value(change.Field,change.Local),Value(change.Field,change.Incoming)));
                var label=Label(detail);
                if(!change.SafeForAutomaticSelection)label.Foreground=Brush.Parse("#FFA78F");
                var box=new CheckBox{Content=label,IsChecked=false,HorizontalContentAlignment=HorizontalAlignment.Stretch};
                box.IsCheckedChanged+=(_,_)=>{error.IsVisible=false;Refresh();};
                rows.Add(new FileSyncRow(box,change,entity.Name+" "+group.Key.Owner.ToString("D")+" "+group.Key.InstanceAnchor.ToString("D")+" "+change.Node.ToString("D")+" "+detail));
                groupBody.Children.Add(box);
            }
            var surface=StudioSurface(groupBody);
            groups.Add(new FileSyncGroup(surface,summary,rows.ToArray()));
            changes.Children.Add(surface);
        }
        Refresh();
        return await dialog.ShowDialog<bool>(owner);
    }
}
