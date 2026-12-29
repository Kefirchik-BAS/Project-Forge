using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private ProjectBitmapCache? _objectImages;

    /// <summary>Show the authored sprite or atlas frame using the project asset policy.</summary>
    private Control ObjectCard(ForgeSceneEntity entity)
    {
        var row = new StackPanel { Spacing = 3 };
        row.Children.Add(Label(entity.Name + " · " + entity.Id.ToString("N")[..8], true));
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
                        row.Children.Add(new Image { Source = SceneSpriteRegion.Image(bitmap, region),
                            Height = 84, Stretch = Stretch.Uniform });
                }
            }
            catch (Exception error) { ToolTip.SetTip(row, error.Message); }
            row.Children.Add(Label(System.IO.Path.GetFileName(path)));
        }
        var pose = ForgeSceneTransform2D.Read(entity);
        row.Children.Add(Label($"X {pose.PositionX:0.##}   Y {pose.PositionY:0.##}   {pose.RotationDegrees:0.#}°"));
        return row;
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

    /// <summary>Browse direct references and owning events, including unsaved edits.</summary>
    private async Task ObjectScriptsAsync(Guid? initial)
    {
        if (_saving) return;
        var dialog = new Window { Name="ObjectScriptsWindow", Title = T("ObjScripts"), Width = 900, Height = 650,
            MinHeight = 440, MinWidth = 630, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new Grid { Margin = new Thickness(12), ColumnDefinitions = new ColumnDefinitions("2*,3*"), ColumnSpacing = 12 };
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 6 };
        var search = new TextBox { PlaceholderText = T("ObjFilter") };
        var objects = new ListBox { Name="ObjectScriptsObjects" };
        var preview = new StackPanel();
        left.Children.Add(search);
        Grid.SetRow(objects,1); left.Children.Add(objects);
        Grid.SetRow(preview,2); left.Children.Add(preview);
        body.Children.Add(left);
        var right = new StackPanel { Spacing = 6 };
        var scroll = new ScrollViewer { Content = right };
        Grid.SetColumn(scroll,1); body.Children.Add(scroll);
        dialog.Content = body;
        var nodes = _draft.Document.Nodes.ToDictionary(n => n.Id);
        var links = nodes.Values.SelectMany(n => LinkedEntities(n).Distinct().Select(id => (id,n))).ToLookup(x => x.id,x => x.n);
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
        var jump = MakeButton("GraphFindGo", () =>
        {
            if (refs.SelectedItem is Choice choice) dialog.Close(choice.Id);
        });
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
            jump.IsEnabled = refs.SelectedItem is Choice;
            copy.IsEnabled = refs.SelectedItem is Choice row && nodes.TryGetValue(row.Id, out var selectedNode) &&
                (SceneGraphDraft.IsKeyEvent(selectedNode.NodeTypeId) || SceneGraphDraft.IsTrigger(selectedNode.NodeTypeId));
        };
        right.Children.Add(Label(T("ObjLinks"), true));
        right.Children.Add(refs);
        right.Children.Add(jump);
        right.Children.Add(copy);
        var fileStatus=Label("");
        bool fileBusy=false;
        var saveFile=MakeButton("ObjScriptSave",()=>{});
        saveFile.Name="ObjectScriptSaveFile";
        var attachFile=MakeButton("ObjScriptAttach",()=>{});
        attachFile.Name="ObjectScriptAttachFile";
        var sync = MakeButton("ObjSync",()=>{});
        sync.Name = "ObjectScriptCompare";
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
        void UpdateFileActions()
        {
            saveFile.IsEnabled=!fileBusy&&objects.SelectedItem is Choice&&refs.SelectedItem is Choice row&&
                nodes.TryGetValue(row.Id,out var node)&&(SceneGraphDraft.IsKeyEvent(node.NodeTypeId)||SceneGraphDraft.IsTrigger(node.NodeTypeId));
            sync.IsEnabled=saveFile.IsEnabled;
            attachFile.IsEnabled=!fileBusy&&objects.SelectedItem is Choice;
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
        right.Children.Add(saveFile);right.Children.Add(attachFile);right.Children.Add(sync);right.Children.Add(fileStatus);
        right.Children.Add(Label(T("ObjScriptIndependent")));
        right.Children.Add(Label(T("ObjNew"),true));
        var title = new TextBox { PlaceholderText = T("ObjName"), MaxLength = 72 };
        right.Children.Add(title);
        ComboBox Pick(string label, string[] values)
        {
            right.Children.Add(Label(label));
            var box = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch, ItemsSource = values,
                SelectedIndex = values.Length > 0 ? 0 : -1 };
            right.Children.Add(box);
            return box;
        }
        var events = Pick(T("ObjEvent"), []);
        var keys = Pick(T("ObjKey"), []);
        var variables = _draft.Document.Variables;
        var variable = Pick(T("ObjIf"), new[] { T("ObjAlways") }.Concat(variables.Select(v => v.Name)).ToArray());
        var condition = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, IsVisible = false };
        var compare = new ComboBox { ItemsSource = new[] { "≥", "=", "<" }, SelectedIndex = 0 };
        var threshold = new TextBox { Text = "0", Width = 144, MaxLength = 11 };
        condition.Children.Add(compare); condition.Children.Add(threshold); right.Children.Add(condition);
        variable.SelectionChanged += (_,_) => condition.IsVisible = variable.SelectedIndex > 0;
        var action = Pick(T("ObjAction"), new[] { T("ObjShow"), T("ObjHide"), NodeLabel(GraphNodeTypes.SetOpacity),
            NodeLabel(GraphNodeTypes.SetTint), NodeLabel(GraphNodeTypes.FollowCamera) });
        var value = new TextBox { IsVisible = false, MaxLength = 7 };
        right.Children.Add(value);
        action.SelectionChanged += (_,_) =>
        {
            value.IsVisible = action.SelectedIndex is 2 or 3;
            value.Text = action.SelectedIndex == 2 ? "100" : "#FFFFFF";
            value.PlaceholderText = action.SelectedIndex == 2 ? "0–100" : "#RRGGBB";
        };
        var functions = _draft.LocalFunctions().ToArray();
        var function = Pick(T("ObjCall"), new[] { "—" }.Concat(functions.Select(f => f.Name)).ToArray());
        var status = Label(T("ObjHint"));
        right.Children.Add(status);
        string[] available = [];
        string[] freeKeys = [];
        string[] comparisons = [GraphNodeTypes.BranchIntGe, GraphNodeTypes.BranchIntEq, GraphNodeTypes.BranchIntLt];
        string[] actions = [GraphNodeTypes.SetVisible, GraphNodeTypes.SetVisible, GraphNodeTypes.SetOpacity, GraphNodeTypes.SetTint, GraphNodeTypes.FollowCamera];
        var create = MakeButton("ObjCreate", () =>
        {
            if (objects.SelectedItem is not Choice owner || events.SelectedIndex < 0 || action.SelectedIndex < 0) return;
            try
            {
                var type = available[events.SelectedIndex];
                int limit = 0, amount = 0;
                var hex = (value.Text ?? "").Trim().TrimStart('#');
                if (string.IsNullOrWhiteSpace(title.Text) ||
                    (variable.SelectedIndex > 0 && !int.TryParse(threshold.Text,out limit)) ||
                    (action.SelectedIndex == 2 && (!int.TryParse(value.Text,out amount) || amount is < 0 or > 100)) ||
                    (action.SelectedIndex == 3 && (hex.Length != 6 || !int.TryParse(hex,System.Globalization.NumberStyles.HexNumber,
                        System.Globalization.CultureInfo.InvariantCulture,out amount))))
                { status.Text = T("ObjInvalid"); return; }
                var entry = _draft.CreateObjectBranch(owner.Id, title.Text!.Trim(), type,
                    SceneGraphDraft.IsKeyEvent(type) ? freeKeys[keys.SelectedIndex] : "", actions[action.SelectedIndex],
                    amount, action.SelectedIndex == 0, variable.SelectedIndex > 0 ? variables[variable.SelectedIndex-1].Id : null,
                    comparisons[compare.SelectedIndex], limit, function.SelectedIndex > 0 ? functions[function.SelectedIndex-1].Id : null);
                dialog.Close(entry);
            }
            catch (GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch (Exception error) { status.Text = error.Message; }
        });
        right.Children.Add(create);
        right.Children.Add(MakeButton("GraphTraceClose", () => dialog.Close()));

        // Offer unoccupied keyboard bindings only. Trigger events do not need a key.
        void ShowKeys()
        {
            var type = events.SelectedIndex >= 0 && events.SelectedIndex < available.Length ? available[events.SelectedIndex] : "";
            keys.IsVisible = SceneGraphDraft.IsKeyEvent(type);
            right.Children[right.Children.IndexOf(keys) - 1].IsVisible = keys.IsVisible;
            var used = nodes.Values.Where(n => n.NodeTypeId == type).Select(n => SceneGraphDraft.ReadValue(n,"key")).ToHashSet();
            freeKeys = GraphInputKeys.All.Where(k => !used.Contains(k)).ToArray();
            keys.ItemsSource = freeKeys.Select(k => KeyLabel(k)).ToArray();
            keys.SelectedIndex = freeKeys.Length == 0 ? -1 : 0;
            create.IsEnabled = type.Length > 0 && (!keys.IsVisible || freeKeys.Length > 0);
        }
        void ShowObject()
        {
            preview.Children.Clear();
            if (objects.SelectedItem is not Choice owner)
            {
                refs.ItemsSource = null;
                events.ItemsSource = null;
                jump.IsEnabled = create.IsEnabled = false;
                return;
            }
            var entity = _scene.Entities.First(e => e.Id == owner.Id);
            preview.Children.Add(ObjectCard(entity));
            var matches = links[owner.Id].ToArray();
            var entries = matches.SelectMany(n => roots.GetValueOrDefault(n.Id) ?? new List<Guid>()).Distinct();
            var choices = entries.Concat(matches.Select(n => n.Id)).Distinct().Select(id =>
            {
                var node = nodes[id];
                return new Choice(id, NodeLabel(node.NodeTypeId) + " · " +
                    (_draft.NodeNote(id) ?? Summary(node)) + " [" + id.ToString("N")[..8] + "]");
            }).ToArray();
            refs.ItemsSource = choices;
            refs.SelectedIndex = choices.Length == 0 ? -1 : 0;
            jump.IsEnabled = choices.Length > 0;
            available = new[] { GraphNodeTypes.TriggerEnter, GraphNodeTypes.TriggerExit, GraphNodeTypes.KeyDown, GraphNodeTypes.KeyUp }
                .Where(type => _draft.ObjectEventAvailable(owner.Id, type)).ToArray();
            events.ItemsSource = available.Select(type => NodeLabel(type)).ToArray();
            events.SelectedIndex = available.Length == 0 ? -1 : 0;
            status.Text = T(available.Length == 0 ? "ObjUnavailable" : "ObjHint");
            ShowKeys();
        }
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
        if (await dialog.ShowDialog<Guid?>(this) is Guid selected)
        {
            _armed = null;
            if (!nodes.ContainsKey(selected)) Refresh();
            FocusNode(selected);
            if (!nodes.ContainsKey(selected)) SelectConnectedGroup(selected, true);
        }
    }

    /// <summary>Assign a new target and, for keyboard events, an unused scene key.</summary>
    private async Task<Guid?> CopyScriptDialogAsync(Window owner, GraphNode entry, Guid source)
    {
        var dialog = new Window { Title = T("ObjCopy"), Width = 480, Height = 470,
            MinHeight = 340, MinWidth = 360, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = new ScrollViewer { Content = body };
        var targets = _scene.Entities.Where(e => e.Id != source && _draft.ObjectEventAvailable(e.Id, entry.NodeTypeId)).ToArray();
        var pick = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch,
            ItemsSource = targets.Select(e => e.Name + " · " + e.Id.ToString("N")[..8]).ToArray(),
            SelectedIndex = targets.Length > 0 ? 0 : -1 };
        body.Children.Add(Label(T("ObjTarget"), true));
        body.Children.Add(pick);
        var preview = new StackPanel();
        body.Children.Add(preview);
        void ChangeTarget()
        {
            preview.Children.Clear();
            if (pick.SelectedIndex >= 0) preview.Children.Add(ObjectCard(targets[pick.SelectedIndex]));
        }
        pick.SelectionChanged += (_,_) => ChangeTarget();
        ChangeTarget();
        var name = new TextBox { MaxLength = 72, PlaceholderText = T("ObjName"),
            Text = GraphNodeNotes.Preview(_draft.NodeNote(entry.Id) ?? NodeLabel(entry.NodeTypeId), 60) };
        body.Children.Add(name);
        var used = _draft.Document.Nodes.Where(n => n.NodeTypeId == entry.NodeTypeId)
            .Select(n => SceneGraphDraft.ReadValue(n,"key")).ToHashSet();
        var free = GraphInputKeys.All.Where(k => !used.Contains(k)).ToArray();
        var keys = new ComboBox { ItemsSource = free.Select(k => KeyLabel(k)).ToArray(),
            SelectedIndex = free.Length > 0 ? 0 : -1, IsVisible = SceneGraphDraft.IsKeyEvent(entry.NodeTypeId) };
        if (keys.IsVisible) body.Children.Add(Label(T("ObjKey")));
        body.Children.Add(keys);
        var status = Label(T(targets.Length == 0 ? "ObjUnavailable" : "ObjCopyHint"));
        body.Children.Add(status);
        var confirm = MakeButton("ObjCopy", () =>
        {
            if (pick.SelectedIndex < 0 || (keys.IsVisible && keys.SelectedIndex < 0)) return;
            try
            {
                dialog.Close(_draft.CopyObjectBranch(entry.Id, source, targets[pick.SelectedIndex].Id,
                    keys.IsVisible ? free[keys.SelectedIndex] : "", name.Text ?? ""));
            }
            catch (GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch (Exception error) { status.Text = error.Message; }
        });
        confirm.IsEnabled = targets.Length > 0;
        body.Children.Add(confirm);
        return await dialog.ShowDialog<Guid?>(owner);
    }

    /// <summary>Present explicit opt-in edits grouped by target event. No file or scene changes on cancel.</summary>
    private async Task<bool> ReviewObjectChangesAsync(Window owner, Guid entry, Guid sourceId)
    {
        var review = _draft.CompareObjectBranches(entry,sourceId);
        var dialog = ObjectScriptReviewWindow("ObjectScriptCompareReview", T("ObjSync"), out var body, out var actions);
        dialog.Width = 650;
        var entities = _scene.Entities.ToDictionary(e => e.Id);
        body.Children.Add(Label(T("ObjSyncSource") + " · " + entities[sourceId].Name + " · " +
            (_draft.NodeNote(entry) ?? entry.ToString("N")[..8]),true));
        body.Children.Add(Label(T(review.Edits.Count == 0 ? "ObjSyncEmpty" : "ObjSyncHint")));
        var flags = new Dictionary<CheckBox,SceneGraphDraft.BranchEdit>();
        var status = Label("");
        var apply = MakeButton("ObjSyncApply", () =>
        {
            try
            {
                var selected = flags.Where(p => p.Key.IsChecked == true).Select(p => p.Value).ToArray();
                _draft.ApplyBranchReview(review,selected);
                dialog.Close(true);
            }
            catch(GraphDiagnosticException error) { status.Text = DiagnosticText(error); }
            catch(Exception error) { status.Text = error.Message; }
        });
        apply.IsEnabled = false;
        void Count()
        {
            int count = flags.Keys.Count(c => c.IsChecked == true);
            apply.IsEnabled = count > 0;
            apply.Content = T("ObjSyncApply") + " (" + count + ")";
        }
        // Display actual colours and complete string values rather than JSON escape sequences.
        string Display(string field, System.Text.Json.JsonElement value) =>
            field == "rgb" && value.TryGetInt32(out int rgb) ? $"#{rgb:X6}" :
            field == "visible" ? T(value.GetBoolean() ? "ObjShow" : "ObjHide") : value.ToString();
        foreach (var group in review.Edits.GroupBy(e => e.Entry))
        {
            var entity = entities[group.First().Owner];
            var node = _draft.Find(group.Key)!;
            var caption = entity.Name + " [" + entity.Id.ToString("N")[..8] + "] · " +
                NodeLabel(node.NodeTypeId) + " " + SceneGraphDraft.ReadValue(node,"key") + " · " +
                (_draft.NodeNote(node.Id) ?? node.Id.ToString("N")[..8]);
            body.Children.Add(Label(caption,true));
            var checks = new List<CheckBox>();
            var toggle = MakeButton("ObjSyncToggle", () =>
            {
                bool on = checks.Any(box => box.IsChecked != true);
                foreach (var box in checks) box.IsChecked = on;
            });
            body.Children.Add(toggle);
            foreach (var edit in group)
            {
                var field = edit.Field switch
                {
                    "x" or "x_percent" or "x_tenths" => " X",
                    "y" or "y_percent" or "y_tenths" => " Y",
                    _ => ""
                };
                var row = new CheckBox { Content = Label(NodeLabel(edit.Type) + field + " [" +
                    edit.Node.ToString("N")[..8] + "]  " + Display(edit.Field,edit.Before) + " → " +
                    Display(edit.Field,edit.After)) };
                checks.Add(row);
                flags.Add(row,edit);
                row.IsCheckedChanged += (_,_) => Count();
                body.Children.Add(row);
            }
        }
        body.Children.Add(status);
        actions.Children.Add(apply);
        actions.Children.Add(MakeButton("Cancel",()=>dialog.Close(false)));
        return await dialog.ShowDialog<bool>(owner);
    }
}
