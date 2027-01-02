using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Open the caller's actual binding controls on its card, with a single commit and no inspector navigation.</summary>
    private void EditEventCard(Border card,GraphNode node,GraphFunction fn,GraphFunctionParameter? parameter=null)
    {
        if(!ReferenceEquals(_draft.Find(node.Id),node))return;
        var source=_draft.Document;
        var panel=new StackPanel{Spacing=6,Width=290};
        var fly=new Flyout{Content=new ScrollViewer{Content=panel,MaxHeight=390}};
        panel.Children.Add(Label(fn.Name+" · Int32",true));
        if(parameter is not null)
        {
            var name=new TextBox{Text=parameter.Name,MaxLength=80};
            var value=new TextBox{Text=parameter.DefaultValue.ToString()};
            panel.Children.Add(Label(T("GraphFunctionParameterName")));panel.Children.Add(name);
            panel.Children.Add(Label(T("GraphFunctionParameterValue")));panel.Children.Add(value);
            panel.Children.Add(MakeButton("GraphApply",()=>TryEdit(()=>{
                if(!ReferenceEquals(source,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));
                if(!int.TryParse(value.Text,out int number))throw new InvalidOperationException(T("GraphIntInvalid"));
                _draft.UpdateFunctionParameter(fn.Id,parameter.Id,name.Text??"",number);fly.Hide();Refresh();
            })));
        }
        else
        {
            var choice=new Choice(fn.Id,fn.Name);
            var fixedTarget=new ComboBox{ItemsSource=new[]{choice},SelectedIndex=0};
            BuildCallParameterEditor(node,fixedTarget,[fn],panel,()=>fly.Hide());
        }
        fly.ShowAt(card);
    }

    /// <summary>Insert another call referencing this declaration, with its own input and output bindings.</summary>
    private void InsertEventCall(Guid id)
    {
        var pos=FindFreePosition(_scroll.Offset.X/_zoom-_originX+30,_scroll.Offset.Y/_zoom-_originY+30,
            NodeWidth(GraphNodeTypes.CallFunction),Math.Max(260,NodeHeight(GraphNodeTypes.CallFunction)));
        _selected=_draft.AddNode(GraphNodeTypes.CallFunction,pos.X,pos.Y,id);
        _groupNodes.Clear();_armed=null;Refresh();FocusNode(_selected.Value);
    }

    private async Task SaveEventAsync(GraphFunction fn)
    {
        try
        {
            var source=_draft.Document;
            var review=GraphFunctionPackage.Review(source,fn.Id);
            var package=await ReviewEventPublicationAsync(this,source,fn,review,FocusNode);
            if(package is null)return;
            var path=await GraphEventCatalog.SaveAsync(_project,package);
            _status.Text="✓ "+fn.Name+" · "+path;
        }
        catch(Exception ex){_status.Text=ex.Message;}
    }

    /// <summary>Expose declaration edits on the entry and on every call. Used parameters retain the model's removal guard.</summary>
    private void InstallEventCommands(GraphNode node,Border card,TextBlock summary,ContextMenu menu)
    {
        var functions=_draft.LocalFunctions();
        if(functions.Length>0)
        {
            var routes=new MenuItem{Header=T("EventOnBranch")};
            foreach(var port in GraphNodeTypes.Ports(node.NodeTypeId).Where(p=>p.Direction=="output"&&p.DataType=="Flow"))
            {
                if(!_draft.CanInsertOnConnection(node.Id,port.Id,GraphNodeTypes.CallFunction))continue;
                var branch=new MenuItem{Header=PortLabel(port.Id)};
                foreach(var target in functions.OrderBy(f=>f.Name))
                {
                    var item=new MenuItem{Header=target.Name};
                    item.Click+=(_,_)=>TryEdit(()=>{
                        var edge=_draft.Document.Connections.Single(e=>e.FromNodeId==node.Id&&e.FromPortId==port.Id);
                        var to=_draft.Find(edge.ToNodeId)!;
                        var pos=FindFreePosition((node.Position.X+to.Position.X)/2,(node.Position.Y+to.Position.Y)/2,
                            NodeWidth(GraphNodeTypes.CallFunction),Math.Max(320,NodeHeight(GraphNodeTypes.CallFunction)));
                        _selected=_draft.InsertOnConnection(node.Id,port.Id,GraphNodeTypes.CallFunction,pos.X,pos.Y,target.Id);
                        _groupNodes.Clear();_armed=null;Refresh();FocusNode(_selected.Value);
                    });
                    branch.Items.Add(item);
                }
                routes.Items.Add(branch);
            }
            if(routes.Items.Count>0)menu.Items.Add(routes);
        }
        if(SceneGraphDraft.IsInteger(node.NodeTypeId)||GraphNodeTypes.IsSessionDirect(node.NodeTypeId))
        {
            var edit=new MenuItem{Header=T("EventEdit"),Name="EventValueEditor"};
            edit.Click+=(_,_)=>Dispatcher.UIThread.Post(()=>TryEdit(()=>EditActionFields(card,node)));
            menu.Items.Add(edit);
            return;
        }
        bool call=node.NodeTypeId==GraphNodeTypes.CallFunction;
        if(!call&&node.NodeTypeId!=GraphNodeTypes.FunctionEntry)return;
        var fn=_draft.LocalFunctions().FirstOrDefault(f=>call?f.Id==SceneGraphDraft.ReadId(node,"function_id"):f.EntryNodeId==node.Id);
        if(fn is null)return;
        MenuItem Command(string label,Action run)
        {
            var cmd=new MenuItem{Header=label};
            cmd.Click+=(_,_)=>Dispatcher.UIThread.Post(()=>TryEdit(run));return cmd;
        }
        if(call)
        {
            menu.Items.Add(Command(T("EventEdit"),()=>EditEventCard(card,node,fn)));
            if(fn.Inputs.Length!=1||fn.Outputs.Length!=0||SceneGraphDraft.ReadCallBinding(node,"inputs",fn.Inputs[0].Id).ValueKind==System.Text.Json.JsonValueKind.String)
                summary.DoubleTapped+=(_,e)=>{e.Handled=true;EditEventCard(card,node,fn);};
            ToolTip.SetTip(summary,T("EventEdit"));
        }
        var fields=new MenuItem{Header=T("GraphFunctionParameters")+" · "+fn.Name};
        foreach(bool output in new[]{false,true})
        {
            var parameters=output?fn.Outputs:fn.Inputs;
            var add=Command(T(output?"GraphFunctionAddOutput":"GraphFunctionAddInput"),()=>{
                int n=1;string name;
                do name=EditorLocalization.Format("GraphFunctionParameterDefault",n++);
                while(fn.Inputs.Concat(fn.Outputs).Any(p=>string.Equals(p.Name,name,StringComparison.OrdinalIgnoreCase)));
                _draft.AddFunctionParameter(fn.Id,output,name,0);Refresh();
            });
            add.IsEnabled=parameters.Length<GraphFunction.MaxParameters;fields.Items.Add(add);
            foreach(var p in parameters)
            {
                var field=new MenuItem{Header=(output?"↗ ":"↘ ")+p.Name+" · Int32 = "+p.DefaultValue};
                field.Items.Add(Command(T("EventEdit"),()=>EditEventCard(card,node,fn,p)));
                field.Items.Add(Command(T("GraphFunctionParameterRemove"),()=>{_draft.RemoveFunctionParameter(fn.Id,p.Id);Refresh();}));
                fields.Items.Add(field);
            }
        }
        menu.Items.Add(fields);
        menu.Items.Add(Command(T("EventCall"),()=>InsertEventCall(fn.Id)));
        menu.Items.Add(Command(T("EventPublish"),async()=>await SaveEventAsync(fn)));
    }

    /// <summary>Bind the destination and operand together. Opening the flyout never changes the graph.</summary>
    private void EditActionFields(Border card,GraphNode node)
    {
        if(!ReferenceEquals(_draft.Find(node.Id),node))return;
        var source=_draft.Document;
        var panel=new StackPanel{Spacing=6,Width=280};
        var popup=new Flyout{Content=new ScrollViewer{Content=panel,MaxHeight=390}};
        panel.Children.Add(Label(NodeLabel(node.NodeTypeId)+" · Int32",true));
        var variables=_draft.VariablesForNode(node.Id).Where(v=>v.DataType=="Int32").Select(v=>new Choice(v.Id,v.Name)).ToArray();
        var target=new ComboBox{ItemsSource=variables,SelectedIndex=Array.FindIndex(variables,v=>v.Id==SceneGraphDraft.ReadId(node,"variable_id"))};
        bool session=GraphNodeTypes.IsSessionDirect(node.NodeTypeId);
        var key=new TextBox{Text=SceneGraphDraft.ReadValue(node,"key"),MaxLength=GraphSessionState.MaxKeyLength};
        var operation=new ComboBox();
        if(session)
        {
            string[] ops=node.NodeTypeId==GraphNodeTypes.CommandSessionInt?["set","add","subtract"]:["eq","ne","lt","le","gt","ge"];
            operation.ItemsSource=ops.Select(op=>new KeyOption(op,SessionOperationLabel(node.NodeTypeId,op))).ToArray();
            operation.SelectedIndex=Array.IndexOf(ops,SceneGraphDraft.ReadValue(node,"operation"));
            panel.Children.Add(Label(T("GraphSessionKey")));panel.Children.Add(key);panel.Children.Add(operation);
        }
        else
        {
            panel.Children.Add(Label(T(GraphNodeTypes.IsBranch(node.NodeTypeId)?"GraphIntCompareLeft":"GraphIntTarget")));
            panel.Children.Add(target);
        }
        var values=variables.Prepend(new Choice(Guid.Empty,T("GraphOperandConstant"))).ToArray();
        var active=node.Properties.ContainsKey("operand_variable_id")?SceneGraphDraft.ReadId(node,"operand_variable_id"):Guid.Empty;
        var operand=new ComboBox{ItemsSource=values,SelectedIndex=Array.FindIndex(values,x=>x.Id==active)};
        var literal=new TextBox{Text=SceneGraphDraft.ReadValue(node,"value"),MaxLength=11,IsVisible=operand.SelectedIndex==0};
        operand.SelectionChanged+=(_,_)=>literal.IsVisible=operand.SelectedIndex==0;
        panel.Children.Add(Label(T("GraphIntSource")));panel.Children.Add(operand);panel.Children.Add(literal);
        var warning=Label("");panel.Children.Add(warning);
        panel.Children.Add(MakeButton("GraphApply",()=>{
            try
            {
                if(!ReferenceEquals(source,_draft.Document))throw new InvalidOperationException(T("GraphVariableDropStale"));
                if(operand.SelectedItem is not Choice selected||(!session&&target.SelectedItem is not Choice))
                    throw new InvalidOperationException(T("GraphVariableInvalid"));
                int number=0;
                if(selected.Id==Guid.Empty&&!int.TryParse(literal.Text,out number))throw new InvalidOperationException(T("GraphIntInvalid"));
                if(!session&&target.SelectedItem is Choice variable&&
                    !_draft.VariableDropSlots(node.Id,variable.Id).Any(s=>s.Field=="variable_id"))
                    throw new InvalidOperationException(T("GraphIntDropWatch"));
                _draft.SetProperties(node.Id,key.Text??"",(target.SelectedItem as Choice)?.Id,number,
                    operandVariable:selected.Id==Guid.Empty?null:selected.Id,sessionOperation:(operation.SelectedItem as KeyOption)?.Key);
                popup.Hide();_selected=node.Id;Refresh();
            }
            catch(Exception e){warning.Text=e.Message;}
        }));
        popup.ShowAt(card);
    }

    /// <summary>Browse saved scripts, live declarations and ready branches without changing the working graph.</summary>
    private async Task ShowEventShelfAsync()
    {
        if(_saving||_quickAddPending)return;
        var source=_draft.Document;
        _quickAddPending=true;
        try
        {
            var dialog=new Window{Name="EventShelfWindow",Title=T("EventShelf"),Width=800,Height=550,MinWidth=650,MinHeight=420,
                WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var rows=new List<GraphEventCatalog.Entry>();
            var status=Label("");
            try
            {
                var saved=await GraphEventCatalog.ReadAsync(_project);
                rows.AddRange(saved.Rows);
                if(saved.Skipped>0)status.Text=T("EventSkip")+" · "+saved.Skipped;
            }
            catch(Exception e){status.Text=e.Message;}
            rows.AddRange(_draft.LocalFunctions().Select(f=>new GraphEventCatalog.Entry(f.Name,T("EventLocal"),Local:f)));
            rows.Add(new(T("GraphUserEventNew"),T("GraphUserEventSection"),NewSignal:true));
            rows.AddRange(_draft.UserEvents().Select(e=>new GraphEventCatalog.Entry(e.Name,T("GraphUserEventSection"),Signal:e.EntryNodeId)));
            rows.Add(new(T("EventReward"),T("GraphRecipes"),Recipe:"add"));
            rows.Add(new(T("EventSpend"),T("GraphRecipes"),Recipe:"subtract"));
            rows.Add(new(T("EventSet"),T("GraphRecipes"),Recipe:"set"));
            var find=new TextBox{Name="EventSearch",PlaceholderText=T("GraphFindHint")};
            var sections=new ComboBox{ItemsSource=new[]{T("EventAll"),T("EventSaved"),T("EventLocal"),T("GraphRecipes"),T("GraphUserEventSection")},SelectedIndex=0,MinWidth=150};
            var sort=new ComboBox{ItemsSource=new[]{T("EventSort"),"A → Z","Z → A"},SelectedIndex=0,MinWidth=125};
            var list=new ListBox{Name="EventCatalogList"};
            var details=new StackPanel{Spacing=8};
            var grid=new Grid{Margin=new Thickness(14),ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,*,Auto"),ColumnSpacing=12,RowSpacing=10};
            var top=new Grid{ColumnDefinitions=new("*,Auto,Auto"),ColumnSpacing=6};
            top.Children.Add(find);Grid.SetColumn(sections,1);Grid.SetColumn(sort,2);top.Children.Add(sections);top.Children.Add(sort);
            Grid.SetColumnSpan(top,2);grid.Children.Add(top);
            Grid.SetRow(list,1);grid.Children.Add(list);
            var inspector=new ScrollViewer{Content=details};Grid.SetRow(inspector,1);Grid.SetColumn(inspector,1);grid.Children.Add(inspector);
            Grid.SetRow(status,2);Grid.SetColumnSpan(status,2);grid.Children.Add(status);dialog.Content=grid;
            void Detail()
            {
                details.Children.Clear();
                if(list.SelectedItem is not GraphEventCatalog.Entry row)return;
                details.Children.Add(Label(row.Name,true));
                if(row.NewSignal||row.Signal.HasValue)
                {
                    details.Children.Add(Label(T("GraphUserEventHelp")));
                    if(row.Signal is Guid receiver)
                    {
                        details.Children.Add(Label(EditorLocalization.Format("GraphUserEventReferences",_draft.UserEventReferences(receiver))));
                        details.Children.Add(MakeButton("GraphUserEventGoReceiver",()=>{dialog.Close(null);FocusNode(receiver);ShowGraphSidebar(GraphSidebarSection.Properties);}));
                    }
                    var signal=MakeButton(row.NewSignal?"GraphUserEventNew":"GraphUserEventMakeEmitter",()=>dialog.Close(row));signal.Name="GraphUserEventShelfApply";details.Children.Add(signal);return;
                }
                if(row.Recipe is {} recipe)
                {
                    var key=new TextBox{Text=recipe=="set"?"Quest.Stage":"Inventory.Count",MaxLength=48};
                    details.Children.Add(Label(T("EventHelp")));
                    details.Children.Add(Label(T("EventKey")));details.Children.Add(key);
                    details.Children.Add(MakeButton("EventCall",()=>{
                        try{var package=GraphEventCatalog.Build(source,row.Name,recipe,key.Text?.Trim()??"");
                            dialog.Close(row with{Package=package});}
                        catch(Exception ex){status.Text=ex.Message;}
                    }));
                    return;
                }
                var fn=row.Local??row.Package!.Root;
                if(!string.IsNullOrEmpty(fn.Description))details.Children.Add(Label(fn.Description));
                foreach(var p in fn.Inputs)details.Children.Add(Label("↘ "+p.Name+" · Int32 = "+p.DefaultValue));
                foreach(var p in fn.Outputs)details.Children.Add(Label("↗ "+p.Name+" · Int32"));
                if(row.Package is {} pack)
                {
                    foreach(var n in pack.Nodes.Where(n=>GraphNodeTypes.IsSessionDirect(n.NodeTypeId)))
                        details.Children.Add(Label(NodeLabel(n.NodeTypeId)+" · "+SceneGraphDraft.ReadValue(n,"key")));
                    details.Children.Add(MakeButton("GraphFunctionTest",async()=>await ShowFunctionTestAsync(dialog,()=>pack)));
                }
                else
                {
                    details.Children.Add(MakeButton("GraphFunctionGoDefinition",()=>{dialog.Close(null);FocusNode(fn.EntryNodeId);}));
                    var review=GraphFunctionPackage.Review(source,fn.Id);
                    var portability=Label(review.Allowed?T("EventReviewReady"):T("EventReviewBlocked"));
                    portability.Name="EventShelfPortability";portability.Foreground=Brush.Parse(review.Allowed?"#8BD7A5":"#FFA78F");
                    details.Children.Add(portability);
                    details.Children.Add(Label(EditorLocalization.Format("EventReviewCount",review.Rows.Count(r=>r.Category=="portable"),review.Issues.Length)));
                    var publish=MakeButton("EventReviewTitle",async()=>{
                        try
                        {
                            var pkg=await ReviewEventPublicationAsync(dialog,source,fn,review,id=>{dialog.Close(null);FocusNode(id);});
                            if(pkg is null)return;
                            await GraphEventCatalog.SaveAsync(_project,pkg);
                            var saved=await GraphEventCatalog.ReadAsync(_project);
                            rows.RemoveAll(r=>r.Section==T("EventSaved"));rows.AddRange(saved.Rows);Filter();status.Text="✓ "+fn.Name;
                        }
                        catch(Exception ex){status.Text=ex.Message;}
                    });
                    publish.Name="EventShelfReview";details.Children.Add(publish);
                }
                details.Children.Add(MakeButton("EventCall",()=>dialog.Close(row)));
            }
            void Filter()
            {
                var query=find.Text?.Trim()??"";
                var filtered=rows.Where(r=>(sections.SelectedIndex==0||r.Section==sections.SelectedItem as string)&&
                    r.Name.Contains(query,StringComparison.CurrentCultureIgnoreCase));
                list.ItemsSource=(sort.SelectedIndex switch{1=>filtered.OrderBy(x=>x.Name),2=>filtered.OrderByDescending(x=>x.Name),
                    _=>filtered.OrderBy(x=>x.Section).ThenBy(x=>x.Name)}).ToArray();
                list.SelectedIndex=list.ItemCount==0?-1:0;Detail();
            }
            find.TextChanged+=(_,_)=>Filter();sections.SelectionChanged+=(_,_)=>Filter();sort.SelectionChanged+=(_,_)=>Filter();
            list.SelectionChanged+=(_,_)=>Detail();Filter();
            if(await dialog.ShowDialog<GraphEventCatalog.Entry?>(this) is not {} picked||!ReferenceEquals(source,_draft.Document))return;
            if(picked.NewSignal||picked.Signal.HasValue)TryEdit(()=>InsertLocalSignal(picked.Signal));
            else if(picked.Local is {} local)TryEdit(()=>InsertEventCall(local.Id));
            else if(picked.Package is {} package)InsertCatalogPackage(package,true);
        }
        catch(Exception e){_status.Text=e.Message;}
        finally{_quickAddPending=false;}
    }
}
