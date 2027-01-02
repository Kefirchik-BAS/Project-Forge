using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _quickAddPending;
    private Action? _refreshPaletteAfterFavorite;

    /// <summary>Both palettes share the same exact node/function catalogue, category visibility and search rules.</summary>
    private PaletteChoice[] PaletteChoices(int categoryIndex, string? search)
    {
        bool Visible(string type) => !_workspace.HiddenCategories.Contains(PaletteCategory(type)) &&
            (categoryIndex <= 0 || (categoryIndex == PaletteCategories.Length - 1
                ? _workspace.Favorites.Contains(type) : PaletteCategory(type) == categoryIndex));
        var standard = SceneGraphDraft.Types.Where(Visible).Select(type => new PaletteChoice(type, NodeLabel(type)));
        var custom = Visible(GraphNodeTypes.CallFunction) ? _draft.LocalFunctions().OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
            .Select(f => new PaletteChoice(GraphNodeTypes.CallFunction, EditorLocalization.Format("GraphNamedCall", f.Name), f))
            : Enumerable.Empty<PaletteChoice>();
        return SearchPalette(standard.Concat(custom),search);
    }

    /// <summary>Show real compiler flow ports in ordinary language instead of guessing execution routes.</summary>
    private static string FlowPurpose(string type)
    {
        var ports=GraphNodeTypes.Ports(type);
        var inputs=ports.Where(p=>p.Direction=="input").Select(p=>PortLabel(p.Id)).ToArray();
        var outputs=ports.Where(p=>p.Direction!="input").Select(p=>PortLabel(p.Id)).ToArray();
        return T("GraphPassportInput")+": "+(inputs.Length==0?"—":string.Join(", ",inputs))+" · "+
            T("GraphPassportOutput")+": "+(outputs.Length==0?"—":string.Join(", ",outputs));
    }

    /// <summary>Use the shared insertion and function-skeleton transaction at a reviewed document position.</summary>
    private void AddPaletteChoice(PaletteChoice selected, double x, double y, bool focus = false)
    {
        if (selected.Type == GraphNodeTypes.FunctionEntry) { AddLocalFunction(x, y); return; }
        var position=PalettePosition(selected,x,y);
        _selected = _draft.AddNode(selected.Type, position.X, position.Y, selected.Function?.Id);
        _armed = null; Refresh();
        if (focus && _selected is Guid id) FocusNode(id);
    }

    /// <summary>Measure the same exact card footprint for independent and connected insertion.</summary>
    private GraphPosition PalettePosition(PaletteChoice selected,double x,double y)
    {
        double width = NodeWidth(selected.Type), height = Math.Max(260, NodeHeight(selected.Type));
        if (selected.Function is { } function)
        {
            var preview = new GraphNode { Id = Guid.Empty, NodeTypeId = GraphNodeTypes.CallFunction, NodeVersion = 1,
                Position = new GraphPosition { X = 0, Y = 0 },
                Properties = new() { ["function_id"] = System.Text.Json.JsonSerializer.SerializeToElement(function.Id) },
                Ports = GraphNodeTypes.Ports(GraphNodeTypes.CallFunction) };
            height = MeasureCard(preview, width, height).Height;
        }
        return FindFreePosition(x,y,width,height);
    }

    private sealed record QuickPaletteRow(PaletteChoice Choice, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Start a connected edit from the exact output without first arming the canvas.</summary>
    private Control InstallOutputMenu(Button button,GraphNode node,string port,Border card)
    {
        var document=_draft.Document;
        var edge=document.Connections.FirstOrDefault(e=>e.FromNodeId==node.Id&&e.FromPortId==port);
        var menu=new ContextMenu();
        string operation=T(edge is null?"GraphQuickConnectFree":"GraphQuickInsertLinked");
        async Task Open(StudioGraphCardRole? role)
        {
            if(!ReferenceEquals(document,_draft.Document)||_groupDisconnectPending||_variablePastePending)
            {_status.Text=T("GraphQuickConnectStale");return;}
            await ShowQuickAddAsync(node.Position.X+card.Width+60,node.Position.Y+(port=="false"?200:0),
                (node.Id,port),edge,portRole:role,fromCard:true);
        }
        void Offer(StudioGraphCardRole role)
        {
            string caption=StudioCardGlyph(role)+"  "+T("StudioGraphCard"+role);
            var item=new MenuItem{Name="GraphPortAdd"+role,Header=caption};
            ToolTip.SetTip(item,operation+" · "+PortLabel(port));
            item.Click+=async (_,_)=>await Open(role);
            menu.Items.Add(item);
        }
        Offer(StudioGraphCardRole.Action);
        if(edge is null)Offer(StudioGraphCardRole.Condition);
        Offer(StudioGraphCardRole.Function);
        if(edge is null&&_draft.CanAppendOnOutput(node.Id,port,GraphNodeTypes.End))Offer(StudioGraphCardRole.End);
        button.ContextMenu=menu;
        ToolTip.SetTip(button,ToolTip.GetTip(button)+"\n"+operation+" · "+PortLabel(port));
        var plus=new Button { Name="GraphContinueOutput", Tag=port, Content="+", FontSize=16,
            FontWeight=FontWeight.Bold, Foreground=Brush.Parse("#FFC474"), Background=Brush.Parse("#403426"),
            BorderBrush=Brush.Parse("#916637"), Padding=new Thickness(0), MinWidth=0, MinHeight=0,
            HorizontalAlignment=HorizontalAlignment.Stretch, VerticalAlignment=VerticalAlignment.Stretch,
            HorizontalContentAlignment=HorizontalAlignment.Center, VerticalContentAlignment=VerticalAlignment.Center };
        string hint=operation+" · "+CardPortLabel(node,port,true);
        ToolTip.SetTip(plus,hint);
        Avalonia.Automation.AutomationProperties.SetName(plus,hint);
        plus.Click+=async (_,_)=>await Open(null);
        button.HorizontalAlignment=HorizontalAlignment.Stretch;
        button.VerticalAlignment=VerticalAlignment.Stretch;
        return new Grid { Children={button,plus} };
    }

    /// <summary>Search without writing, then insert exactly the chosen type or named function near the clicked point.
    /// A delayed input event cannot insert an unreviewed result, and cancel leaves the graph untouched.</summary>
    private async Task ShowQuickAddAsync(double x, double y, (Guid Id, string Port)? dragOutput = null, GraphConnection? wireEdge = null, bool fromRule = false, bool eventsOnly = false, StudioGraphCardRole? portRole = null, bool fromCard = false)
    {
        if (_quickAddPending || _saving || _groupDeletePending || _canvasPointerBusy || !IsVisible ||
            !double.IsFinite(x) || !double.IsFinite(y)) return;
        _quickAddPending = true;
        try
        {
            var original = _draft.Document;
            if (wireEdge is not null && !original.Connections.Any(edge => ReferenceEquals(edge, wireEdge)))
            { _status.Text = T("GraphQuickConnectStale"); return; }
            (Guid Id, string Port)? output=eventsOnly ? null : wireEdge is not null ? (wireEdge.FromNodeId, wireEdge.FromPortId) : dragOutput??_armed;
            bool linked=output is { } armed&&original.Connections.Any(e=>e.FromNodeId==armed.Id&&e.FromPortId==armed.Port);
            bool Connectable(PaletteChoice item)=>output is { } source&&
                (!fromCard||item.Type!=GraphNodeTypes.CallFunction||item.Function is { } function&&
                    (item.Ready is { } package?_draft.CanInsertReadyFunction(package,source.Id,source.Port):
                        _draft.CanInsertLocalFunction(function.Id,source.Id,source.Port)))&&(linked?
                _draft.CanInsertOnConnection(source.Id,source.Port,item.Type):_draft.CanAppendOnOutput(source.Id,source.Port,item.Type));
            bool offer=output is { } available&&(linked?
                _draft.CanInsertOnConnection(available.Id,available.Port,GraphNodeTypes.Message):_draft.CanAppendOnOutput(available.Id,available.Port,GraphNodeTypes.Message));
            if ((dragOutput is not null || fromRule) && !offer) { _status.Text = T("GraphConnectionInvalid"); return; }
            bool routed=fromRule||fromCard;
            var ready=routed&&output is { } route?ReadyFunctionChoices(route.Id,route.Port):[];
            int readyCategory=PaletteCategories.Length;
            string[] categories=eventsOnly ? [T("GraphPaletteEvents")] : PaletteCategories.Select(T).Concat(ready.Length>0?[T("GraphFunctionLibraryBuiltIn")]:Array.Empty<string>()).ToArray();
            PaletteChoice[] Choices(int index,string? query)
            {
                if (eventsOnly) return PaletteChoices(1,query);
                var standard=index==readyCategory?Array.Empty<PaletteChoice>():PaletteChoices(index,null);
                bool favorites=index==PaletteCategories.Length-1;
                if(index!=0&&index!=PaletteCategory(GraphNodeTypes.CallFunction)&&index!=readyCategory&&!favorites)
                    return SearchPalette(standard,query);
                return SearchPalette(standard.Concat(ready.Where(item=>!favorites||ReadyFunctionFavorite(item.ReadyKey))),query);
            }
            var dialog = new Window { Name = "GraphQuickAddWindow", Title = T(eventsOnly?"GraphStructureNewEvent":"GraphQuickAddTitle"), Width = 760, Height = 550,
                MinWidth = 570, MinHeight = 380, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            var search = new TextBox { Name = "GraphQuickAddSearch", PlaceholderText = T(eventsOnly?"GraphSearchEvent":"GraphSearchIntent"), MaxLength = 100 };
            var category = new ComboBox { Name = "GraphQuickAddCategory", ItemsSource = categories,
                SelectedIndex = 0, IsEnabled=!eventsOnly, HorizontalAlignment = HorizontalAlignment.Stretch };
            var connect=new CheckBox{Name="GraphQuickAddConnect",IsVisible=offer,IsChecked=offer,Content=offer&&output is { } from?
                T(linked?"GraphQuickInsertLinked":"GraphQuickConnectFree")+" · "+NodeLabel(_draft.Find(from.Id)!.NodeTypeId)+" / "+PortLabel(from.Port):""};
            connect.IsEnabled = !routed;
            if (wireEdge is not null && _draft.Find(wireEdge.ToNodeId) is { } destination)
            {
                connect.Content += " → " + NodeLabel(destination.NodeTypeId) + " / " + PortLabel(wireEdge.ToPortId);
                ToolTip.SetTip(connect, wireEdge.FromNodeId.ToString("D") + " → " + wireEdge.ToNodeId.ToString("D"));
            }
            var roles = Enum.GetValues<StudioGraphCardRole>();
            if(fromCard)
                roles=roles.Where(role=>role!=StudioGraphCardRole.Event&&
                    (!linked||role is StudioGraphCardRole.Action or StudioGraphCardRole.Function)).ToArray();
            var roleFilter = new ComboBox { Name="StudioQuickRole", SelectedIndex=0, HorizontalAlignment=HorizontalAlignment.Stretch,
                ItemsSource=new[]{T("StudioEveryRole")}.Concat(roles.Select(role=>StudioCardGlyph(role)+"  "+T("StudioGraphCard"+role))).ToArray(),
                IsVisible=!eventsOnly };
            roleFilter.SelectedIndex=portRole is { } requested?Array.IndexOf(roles,requested)+1:0;
            var portPreview = new WrapPanel { Name="StudioQuickPorts", Orientation=Orientation.Horizontal };
            var list = new ListBox { Name = "GraphQuickAddResults" };
            bool IsFavorite(PaletteChoice choice)=>choice.Ready is not null?ReadyFunctionFavorite(choice.ReadyKey):
                choice.Function is null&&_workspace.Favorites.Contains(choice.Type);
            bool CanFavorite(PaletteChoice? choice)=>choice is {Ready:not null,ReadyKey:not null}||
                choice is {Function:null}&&SceneGraphDraft.Types.Contains(choice.Type);
            list.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<QuickPaletteRow>((row,_)=>{
                if(row is null)return null;
                var kind=StudioCardRole(row.Choice.Type,GraphNodeTypes.Ports(row.Choice.Type).Any(port=>port.Id=="false"));
                var colors=StudioRoleColors(kind);
                var card=new Grid{Name="StudioQuickAddRow",Tag=row.Choice.Type,Margin=new Thickness(3),
                    ColumnDefinitions=new("20,*"),ColumnSpacing=6};
                card.Children.Add(new TextBlock{Text=StudioCardGlyph(kind),Foreground=Brush.Parse(colors.Item2),FontWeight=FontWeight.SemiBold});
                var title=new StackPanel{Spacing=2};
                title.Children.Add(new TextBlock{Text=(IsFavorite(row.Choice)?"★  ":"")+row.Choice.Label,FontWeight=FontWeight.SemiBold,
                    TextWrapping=TextWrapping.Wrap,MaxLines=2,TextTrimming=TextTrimming.CharacterEllipsis});
                title.Children.Add(new TextBlock{Text=row.Choice.Ready is not null?T("GraphFunctionLibraryBuiltIn"):T(PaletteCategories[PaletteCategory(row.Choice.Type)]),
                    FontSize=11,Foreground=Brush.Parse("#B4C1D3")});
                Grid.SetColumn(title,1);card.Children.Add(title);
                ToolTip.SetTip(card,row.Caption+"\n"+row.Choice.Type);
                return card;
            });
            var resetSearch=new Button{Name="GraphQuickClearSearch",Content=T("GraphQuickClearSearch"),
                IsVisible=false,HorizontalAlignment=HorizontalAlignment.Stretch};
            var routeText=new TextBlock{Name="GraphQuickRoute",TextWrapping=TextWrapping.Wrap,
                Foreground=Brush.Parse("#FFD390"),FontWeight=FontWeight.SemiBold};
            var routeSurface=StudioSurface(routeText);
            // Preview the actual source and old destination. Never infer a new branch or execute it.
            string RoutePreview(PaletteChoice? selected)
            {
                if(selected is null||!fromCard||output is not {} origin||_draft.Find(origin.Id) is not {} source)return "";
                string Caption(GraphNode node)
                {
                    var detail=CardDetails(node);
                    return string.IsNullOrWhiteSpace(detail)?CardTitle(node):CardTitle(node)+" · "+detail;
                }
                string result=Caption(source)+" / "+PortLabel(origin.Port)+" "+selected.Label;
                if(wireEdge is not null&&_draft.Find(wireEdge.ToNodeId) is {} next)result+=" → "+Caption(next);
                return T("GraphQuickRoute")+"\n"+result;
            }
            var count=Label("");count.Name="StudioQuickAddCount";
            var selectedTitle=new TextBlock{Name="StudioQuickAddTitle",TextWrapping=TextWrapping.Wrap,FontSize=16,FontWeight=FontWeight.SemiBold};
            var selectedRole=new TextBlock{Name="StudioQuickAddRole",MinHeight=18,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
            var details = new TextBlock { Name = "GraphQuickAddDetails", MinHeight=65, TextWrapping = TextWrapping.Wrap };
            var favorite=new Button{Name="StudioQuickAddFavorite",HorizontalAlignment=HorizontalAlignment.Left,IsEnabled=false};
            var favoriteStatus=new TextBlock{Name="StudioQuickFavoriteStatus",TextWrapping=TextWrapping.Wrap,FontSize=11};
            ToolTip.SetTip(favorite,T("StudioQuickFavoriteHelp"));
            var add = new Button { Name = "GraphQuickAddConfirm", Content = T("GraphAddNode"), IsEnabled = false };add.Classes.Add("primary");
            var cancel = new Button { Name = "GraphQuickAddCancel", Content = T("GraphClose"), IsCancel = true };
            // Direct wire editing has an explicit, reversible removal action even if the graph is at node capacity.
            var disconnect = new Button { Name = "GraphQuickWireDisconnect", Content = T("GraphDisconnect"), IsVisible = wireEdge is not null && !routed,
                IsEnabled = wireEdge is not null && original.Connections.Count(e => e.FromNodeId == wireEdge.FromNodeId && e.FromPortId == wireEdge.FromPortId) == 1 };
            bool disconnectRequested = false;
            disconnect.Click += (_, _) => { if (disconnect.IsVisible && disconnect.IsEnabled) { disconnectRequested = true; dialog.Close(null); } };
            ToolTip.SetTip(disconnect,T("GraphQuickWireDisconnectHint"));
            string shownQuery = ""; int shownCategory = 0,shownRole=0;bool shownConnect=false;
            bool CurrentResults() => shownQuery == (search.Text ?? "") && shownCategory == category.SelectedIndex&&shownRole==roleFilter.SelectedIndex&&shownConnect==(connect.IsChecked==true);
            // The preview uses the same port contract and localized labels as the actual card.
            void PreviewPorts(PaletteChoice? selected)
            {
                portPreview.Children.Clear();
                if(selected is null)return;
                foreach(var port in GraphNodeTypes.Ports(selected.Type))
                {
                    bool input = port.Direction=="input";
                    var chip = new Border { CornerRadius=new CornerRadius(4), Padding=new Thickness(7,4),
                        Background=Brush.Parse(port.Id switch { "true"=>"#25473F", "false"=>"#54313F", _=>"#303B4C" }),
                        Margin=new Thickness(0,0,4,4),
                        Child=Label((input?"→  ":"")+PortLabel(port.Id)+(input?"":"  →")) };
                    ToolTip.SetTip(chip,T(input?"StudioInputPort":"StudioOutputPort")+" · "+port.Id);
                    portPreview.Children.Add(chip);
                }
            }
            var forms=new Dictionary<(string Type,bool Connected),StepForm?>();
            var targets=new Dictionary<string,StepTarget>();
            var fieldHost=new StackPanel{Spacing=5};
            var fieldError=new TextBlock{Name="GraphStepError",Foreground=Brushes.Salmon,TextWrapping=TextWrapping.Wrap};
            var fieldSurface=StudioSurface(new StackPanel{Spacing=4,Children={fieldHost,fieldError}});
            StepForm? activeForm=null;
            SceneGraphDraft.PreparedStep? prepared=null;
            void ValidateFields()
            {
                fieldError.IsVisible=false;
                add.IsEnabled=list.SelectedItem is QuickPaletteRow&&CurrentResults();
                if(activeForm is null||!add.IsEnabled)return;
                try { activeForm.Read(); }
                catch(InvalidOperationException error)
                {
                    fieldError.Text=error.Message;fieldError.IsVisible=true;add.IsEnabled=false;
                }
            }
            void UpdateDetails()
            {
                var selected = (list.SelectedItem as QuickPaletteRow)?.Choice;
                StepForm? form=null;
                StepTarget? visualTarget=null;
                if(selected is not null)
                {
                    var key=(selected.Type,shownConnect);
                    if(StepTargetKind(selected.Type) is {} kind)
                    {
                        if(!targets.TryGetValue(kind,out visualTarget))
                            targets[kind]=visualTarget=BuildStepTarget(selected.Type,kind,ValidateFields);
                    }
                    if(!forms.TryGetValue(key,out form))
                        forms[key]=form=visualTarget is null
                            ?CreateStepForm(selected.Type,shownConnect?output?.Id:null,ValidateFields)
                            :CreateVisualStep(dialog,selected.Type,visualTarget,ValidateFields);
                }
                if(!ReferenceEquals(activeForm,form))
                {
                    activeForm=form;
                    fieldHost.Children.Clear();
                    if(visualTarget is not null)fieldHost.Children.Add(visualTarget.Panel);
                    if(form is not null)fieldHost.Children.Add(form.Panel);
                }
                fieldSurface.IsVisible=activeForm is not null;
                ValidateFields();
                add.Content = selected?.Ready is not null || routed&&selected?.Function is not null
                    ? T("GraphReadyConfigure") : T(fromCard?(linked?"GraphQuickInsertStep":"GraphQuickAddStep"):"GraphAddNode");
                routeText.Text=RoutePreview(selected);
                routeSurface.IsVisible=!string.IsNullOrEmpty(routeText.Text);
                favorite.IsEnabled=CurrentResults()&&CanFavorite(selected);
                bool isFavorite=selected is not null&&IsFavorite(selected);
                favorite.Content=T(isFavorite?"StudioQuickFavoriteRemove":"StudioQuickFavoriteAdd");
                ToolTip.SetTip(favorite,T(selected?.Ready is not null?(isFavorite?"GraphReadyFavoriteRemoveHelp":"GraphReadyFavoriteAddHelp"):
                    isFavorite?"StudioQuickFavoriteRemoveHelp":"StudioQuickFavoriteHelp"));
                favorite.InvalidateMeasure();favorite.InvalidateVisual();
                selectedTitle.Text=selected?.Label??T("GraphQuickAddEmpty");
                PreviewPorts(selected);
                selectedRole.Text="—";
                if(selected is not null)
                {
                    var kind=StudioCardRole(selected.Type,GraphNodeTypes.Ports(selected.Type).Any(port=>port.Id=="false"));
                    selectedRole.Text=StudioCardGlyph(kind)+" "+T("StudioGraphCard"+kind);
                    selectedRole.Foreground=Brush.Parse(StudioRoleColors(kind).Item2);
                }
                // Keep detail surfaces measured during empty-result searches; the next selection must not inherit a collapsed height.
                details.Text = selected is null ? "—" : selected.Function is { } function
                    ? function.Description??selected.Label
                    : GraphNodePurposeCatalog.Describe(selected.Type);
                ToolTip.SetTip(details,selected is null?null:selected.Function?.Id.ToString("D")??selected.Type);
                selectedRole.InvalidateMeasure();details.InvalidateMeasure();
            }
            void Rebuild()
            {
                var prior = shownQuery==(search.Text??"") ? (list.SelectedItem as QuickPaletteRow)?.Choice : null;
                shownQuery = search.Text ?? ""; shownCategory = category.SelectedIndex;shownRole=roleFilter.SelectedIndex;shownConnect=connect.IsChecked==true;
                var rows = Choices(shownCategory, shownQuery).Where(item=>!shownConnect||Connectable(item))
                    .Where(item=>shownRole<=0 || shownRole<=roles.Length&&StudioCardRole(item.Type,GraphNodeTypes.Ports(item.Type).Any(p=>p.Id=="false"))==roles[shownRole-1])
                    .Select(item => new QuickPaletteRow(item,
                    (item.Ready is not null?T("GraphFunctionLibraryBuiltIn"):T(PaletteCategories[PaletteCategory(item.Type)])) + " · " + item.Label)).ToArray();
                resetSearch.IsVisible=rows.Length==0&&(shownQuery.Length>0||shownCategory>0||shownRole>0);
                list.ItemsSource = rows;
                count.Text=EditorLocalization.Format("StudioQuickAddCount",rows.Length);
                list.SelectedIndex = rows.Length == 0 ? -1 : Math.Max(0, Array.FindIndex(rows,
                    row => prior is not null && row.Choice.Type == prior.Type && row.Choice.Function?.Id == prior.Function?.Id));
                UpdateDetails();
            }
            void Confirm()
            {
                if (!CurrentResults()) { Rebuild(); return; }
                if(!add.IsEnabled||list.SelectedItem is not QuickPaletteRow row)return;
                if(activeForm is not null)
                {
                    try
                    {
                        if(!ReferenceEquals(original,_draft.Document))throw new InvalidOperationException(T("GraphQuickAddStale"));
                        prepared=_draft.PrepareStep(row.Choice.Type,PalettePosition(row.Choice,x,y),
                            shownConnect?output:null,activeForm.Read());
                    }
                    catch(InvalidOperationException error)
                    {
                        fieldError.Text=error.Message;fieldError.IsVisible=true;return;
                    }
                }
                dialog.Close(row.Choice);
            }
            // Use the synchronous text property notification; a fast confirmation must not observe the previous result set.
            search.PropertyChanged += (_, change) => { if(change.Property==TextBox.TextProperty)Rebuild(); };
            roleFilter.PropertyChanged+=(_,change)=>{if(change.Property==SelectingItemsControl.SelectedIndexProperty)Rebuild();};
            category.SelectionChanged += (_, _) => Rebuild();
            connect.IsCheckedChanged += (_,_)=>Rebuild();
            list.SelectionChanged += (_, _) => UpdateDetails();
            favorite.Click+=(_,_)=>{
                if(!CurrentResults()){Rebuild();return;}
                if(list.SelectedItem is not QuickPaletteRow row||!favorite.IsEnabled||!CanFavorite(row.Choice))return;
                try
                {
                    if(row.Choice.Ready is not null&&row.Choice.ReadyKey is { } key)ToggleReadyFunctionFavorite(key);
                    else
                    {
                        var updatedFavorites=_workspace.Favorites.ToHashSet(StringComparer.Ordinal);
                        if(!updatedFavorites.Add(row.Choice.Type))updatedFavorites.Remove(row.Choice.Type);
                        var updated=_workspace with{Favorites=updatedFavorites.Order(StringComparer.Ordinal).ToArray()};
                        updated.Save();_workspace=updated;_refreshPaletteAfterFavorite?.Invoke();
                    }
                    Rebuild();favoriteStatus.Text=T("StudioQuickFavoriteSaved");
                }
                catch(Exception error){favoriteStatus.Text=error.Message;}
            };
            resetSearch.Click+=(_,_)=>{
                category.SelectedIndex=0;
                roleFilter.SelectedIndex=0;
                search.Text="";
                search.Focus();
            };
            add.Click += (_, _) => Confirm();
            cancel.Click += (_, _) => dialog.Close(null);
            dialog.KeyDown += (_, e) =>
            {
                if(e.Key==Key.F&&e.KeyModifiers==KeyModifiers.Control)
                {search.Focus();search.SelectAll();e.Handled=true;return;}
                if (e.KeyModifiers != KeyModifiers.None) return;
                if (e.Key == Key.Escape) { e.Handled = true; dialog.Close(null); }
                else if (e.Key == Key.Enter && (search.IsFocused || list.IsKeyboardFocusWithin))
                { e.Handled = true; Confirm(); }
                else if (search.IsFocused && (e.Key == Key.Up || e.Key == Key.Down) && list.ItemCount > 0)
                {
                    e.Handled = true;
                    list.SelectedIndex = Math.Clamp(list.SelectedIndex + (e.Key == Key.Down ? 1 : -1), 0, list.ItemCount - 1);
                    if (list.SelectedItem is object selected) list.ScrollIntoView(selected);
                }
            };
            var body=new Grid{Margin=new Thickness(12),ColumnDefinitions=new("290,6,*"),RowDefinitions=new("*,Auto"),ColumnSpacing=5,RowSpacing=8};
            body.ColumnDefinitions[0].MinWidth=185;body.ColumnDefinitions[2].MinWidth=240;
            StudioDialog.Divider(body,1,0,"StudioQuickAddDivider");
            var left=new Grid{RowDefinitions=new("Auto,Auto,*,Auto,Auto"),RowSpacing=6};
            left.Children.Add(search);var filters=new StackPanel{Spacing=4,Children={category,roleFilter}};
            Grid.SetRow(filters,1);left.Children.Add(filters);
            Grid.SetRow(list,2);left.Children.Add(list);Grid.SetRow(count,3);left.Children.Add(count);
            Grid.SetRow(resetSearch,4);left.Children.Add(resetSearch);
            body.Children.Add(StudioDialog.Section(T(eventsOnly?"GraphStructureNewEvent":"GraphQuickAddTitle"),left));
            var right=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6};
            right.Children.Add(StudioSurface(new StackPanel{Spacing=5,Children={selectedTitle,selectedRole,favorite,favoriteStatus}}));
            connect.Content=new TextBlock{Text=fromCard?T(linked?"GraphQuickInsertLinked":"GraphQuickConnectFree"):connect.Content?.ToString(),TextWrapping=TextWrapping.Wrap};
            var connectSurface=StudioSurface(connect);connectSurface.IsVisible=offer;
            var scroll=new ScrollViewer{HorizontalScrollBarVisibility=Avalonia.Controls.Primitives.ScrollBarVisibility.Disabled,
                Content=new StackPanel{Spacing=6,Children={routeSurface,fieldSurface,connectSurface,StudioSurface(details),portPreview}}};
            Grid.SetRow(scroll,1);right.Children.Add(scroll);Grid.SetColumn(right,2);body.Children.Add(right);
            var actions=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={disconnect,cancel,add}};
            Grid.SetRow(actions,1);Grid.SetColumnSpan(actions,3);body.Children.Add(actions);
            dialog.Content=body;
            dialog.Opened += (_, _) => search.Focus();
            Rebuild();
            var chosen = await dialog.ShowDialog<PaletteChoice?>(this);
            if (!IsVisible || _saving) return;
            if (disconnectRequested)
            {
                if (wireEdge is null || !ReferenceEquals(original,_draft.Document) ||
                    !original.Connections.Any(edge=>ReferenceEquals(edge,wireEdge)) ||
                    original.Connections.Count(edge=>edge.FromNodeId==wireEdge.FromNodeId&&edge.FromPortId==wireEdge.FromPortId)!=1)
                { _status.Text=T("GraphQuickConnectStale"); return; }
                TryEdit(()=>
                {
                    _draft.Disconnect(wireEdge.FromNodeId,wireEdge.FromPortId);
                    _armed=null;_groupNodes.Clear();_selected=wireEdge.FromNodeId;Refresh();
                    _status.Text=T("GraphQuickWireDisconnected");
                });
                _scroll.Focus();return;
            }
            if (chosen is null) return;
            if (!ReferenceEquals(original, _draft.Document) || !Choices(shownCategory, shownQuery).Any(item =>
                item.Type == chosen.Type && item.Function?.Id == chosen.Function?.Id))
            { _status.Text = T("GraphQuickAddStale"); return; }
            if(shownConnect || routed)
            {
                if(output is not { } target||(dragOutput is null&&wireEdge is null&&_armed!=output)||!Connectable(chosen))
                {_status.Text=T("GraphQuickConnectStale");return;}
                if(chosen.Function is { } function&&(chosen.Ready is not null||routed))
                {
                    var package=chosen.Ready;
                    bool CanInsert()=>package is not null?_draft.CanInsertReadyFunction(package,target.Id,target.Port):
                        _draft.CanInsertLocalFunction(function.Id,target.Id,target.Port);
                    var bindings=await ConfigureFunctionAsync(function,target.Id,original,CanInsert,package is not null);
                    if(bindings is null)return;
                    if(!IsVisible||_saving||!ReferenceEquals(original,_draft.Document)||!CanInsert())
                    {_status.Text=T("GraphQuickConnectStale");return;}
                    TryEdit(()=>
                    {
                        Guid call;
                        if(package is not null)
                        {
                            var position=ReadyFunctionPositions(package,x,y);
                            call=_draft.InsertReadyFunction(package,target.Id,target.Port,position.Body,position.Call,bindings);
                        }
                        else call=_draft.InsertLocalFunction(function.Id,target.Id,target.Port,PalettePosition(chosen,x,y),bindings);
                        if(fromCard)ShowGraphSidebar(GraphSidebarSection.Properties);
                        _armed=null;_selected=call;_ruleFilter.Text="";Refresh();FocusNode(call);
                        _status.Text=T(package is not null?"GraphReadyOneUndo":"GraphExistingFunctionOneUndo");
                    });
                    if(!fromCard)_ruleRows.Focus();
                    return;
                }
                TryEdit(()=>
                {
                    Guid id;
                    if(prepared is not null)id=_draft.ApplyStep(prepared);
                    else
                    {
                        var position=PalettePosition(chosen,x,y);
                        id=linked?_draft.InsertOnConnection(target.Id,target.Port,chosen.Type,position.X,position.Y,chosen.Function?.Id):
                            _draft.AppendOnOutput(target.Id,target.Port,chosen.Type,position.X,position.Y,chosen.Function?.Id);
                    }
                    _armed=null;
                    if(fromCard)ShowGraphSidebar(GraphSidebarSection.Properties);
                    if (fromRule) { _selected = id; _ruleFilter.Text = ""; }
                    Refresh();FocusNode(id);_status.Text=T(linked?"GraphInsertConnectionDone":"GraphQuickConnectDone");
                });
            }
            else TryEdit(() =>
            {
                if (eventsOnly) { ShowRules(false); ShowGraphSidebar(GraphSidebarSection.Properties); }
                if(prepared is not null)
                {
                    var newId=_draft.ApplyStep(prepared);
                    _armed=null;Refresh();FocusNode(newId);
                }
                else AddPaletteChoice(chosen, x, y, focus: true);
                if (eventsOnly && _selected is Guid created) RevealCreatedStructureNode(created, "GraphStructureEvents");
            });
            if (fromRule) _ruleRows.Focus(); else _scroll.Focus();
        }
        catch (Exception error) { if (IsVisible) _status.Text = error.Message; }
        finally { _quickAddPending = false; }
    }
}
