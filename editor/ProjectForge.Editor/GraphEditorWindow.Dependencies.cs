using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record DependencyDisplay(GraphDependencyIndex.Row Link,string Route,string Caption,string Search);

    private sealed record DependencyDecision(Guid Node,GraphDependencyIndex.Row? Repair=null,Guid? Replacement=null);
    private sealed record DependencyCandidate(Guid Id,string Label)
    {
        public override string ToString()=>Label;
    }

    /// <summary>Open the dependency map and navigate or explicitly repair one exact 2D target.</summary>
    private async Task ShowGraphDependenciesAsync()
    {
        if(_saving)return;
        var source=_draft.Document;
        var entities=_scene.Entities.ToDictionary(e=>e.Id);
        var dependencyRows=GraphDependencyIndex.Read(_draft,_scene);
        string ObjectName(Guid id)=>entities.TryGetValue(id,out var entity)?entity.Name:T("GraphMissing");
        string FullId(Guid id)=>" ["+id.ToString("D")+"]";
        string Status(GraphDependencyIndex.LinkStatus status)=>T("GraphDependencyStatus"+status);
        string Role(string role)=>role.StartsWith("GraphUse",StringComparison.Ordinal)?T(role):T("GraphDependencyRole"+role);
        bool Warning(GraphDependencyIndex.Row r)=>r.Status!=GraphDependencyIndex.LinkStatus.Present||r.OwnerStatus!=GraphDependencyIndex.LinkStatus.Present;
        bool CrossObject(GraphDependencyIndex.Row r)=>r.Owner is Guid owner&&
            (r.Kind==GraphDependencyIndex.TargetKind.Object2D&&r.Target!=owner||
             r.Kind==GraphDependencyIndex.TargetKind.Object3D||
             r.ParameterOwner is Guid other&&other!=owner);
        var rows=dependencyRows.Select(r=>{
            string origin=r.Owner is Guid owner?ObjectName(owner)+FullId(owner):
                r.Root.HasValue?T("GraphDependencyRuleSource"):T("GraphDependencyDisconnected");
            string target=(r.TargetName??T("GraphMissing"))+FullId(r.Target);
            if(r.ParameterOwner is Guid parameterOwner)target=ObjectName(parameterOwner)+FullId(parameterOwner)+" · "+target;
            string route=origin+"  →  "+target;
            string node=_draft.Find(r.Node) is {} n?NodeLabel(n.NodeTypeId):T("GraphMissing");
            string caption=T("GraphDependencyKind"+r.Kind)+" · "+Role(r.Role)+(r.Slot is not null?" ["+r.Slot+"]":"")+" · "+node+
                (r.Root is not null?" · "+r.RootName:"")+" · "+Status(r.Status)+
                (r.OwnerStatus!=GraphDependencyIndex.LinkStatus.Present?" · "+T("GraphDependencyOwnerWarning")+" "+Status(r.OwnerStatus):"");
            return new DependencyDisplay(r,route,caption,route+" "+caption+" "+r.Node+" "+r.Root);
        }).ToArray();
        var window=new Window{Name="GraphDependenciesWindow",Title=T("GraphDependencies"),Width=920,Height=690,
            MinWidth=560,MinHeight=400,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var grid=new Grid{Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        var search=new TextBox{Name="GraphDependencySearch",PlaceholderText=T("GraphDependencySearch"),MaxLength=150};
        var kinds=Enum.GetValues<GraphDependencyIndex.TargetKind>();
        var category=new ComboBox{Name="GraphDependencyKind",ItemsSource=kinds.Select(k=>T("GraphDependencyKind"+k))
            .Prepend(T("RuleLookupAll")).ToArray(),SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var broken=new CheckBox{Name="GraphDependencyWarnings",Content=T("GraphDependencyWarnings")};
        var cross=new CheckBox{Name="GraphDependencyCross",Content=T("GraphDependencyCross")};
        // Use the same ID list on both sides so reversing a route also works for missing objects.
        static Guid? Target2D(GraphDependencyIndex.Row row)=>row.ParameterOwner??
            (row.Kind==GraphDependencyIndex.TargetKind.Object2D?row.Target:null);
        var endpoints=dependencyRows.SelectMany(row=>new Guid?[]{row.Owner,Target2D(row)})
            .OfType<Guid>().Distinct().OrderBy(ObjectName,StringComparer.CurrentCultureIgnoreCase).ThenBy(id=>id).ToArray();
        ComboBox Endpoint(string key)
        {
            var labels=endpoints.Select(id=>ObjectName(id)+" ["+id.ToString("N")[..8]+"]").Prepend(T(key)).ToArray();
            var box=new ComboBox{Name=key,ItemsSource=labels,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
            ToolTip.SetTip(box,T(key));
            return box;
        }
        var fromBox=Endpoint("GraphDependencyFrom");
        var toBox=Endpoint("GraphDependencyTo");
        bool swapping=false;
        var count=Label("");count.Name="GraphDependencyCount";
        var filters=new WrapPanel{Children={broken,cross}};

        var list=new ListBox{Name="GraphDependencyRows"};
        list.ItemTemplate=new FuncDataTemplate<DependencyDisplay>((row,_)=>{
            if(row is null)return new Border();
            var route=Label(row.Route);route.Foreground=Brush.Parse(Warning(row.Link)?"#FFA08C":"#FFC070");
            return new StackPanel{Spacing=3,Margin=new Thickness(4),Children={route,Label(row.Caption)}};
        });
        var preview=new StackPanel{Name="GraphDependencyPreview",Spacing=6};
        var body=new Grid{ColumnDefinitions=new("3*,2*"),ColumnSpacing=12};
        body.Children.Add(list);var scroll=new ScrollViewer{Content=preview};Grid.SetColumn(scroll,1);body.Children.Add(scroll);
        Grid.SetRow(body,1);grid.Children.Add(body);
        var open=MakeButton("RuleOpenGraph",()=>{if(list.SelectedItem is DependencyDisplay row)window.Close(new DependencyDecision(row.Link.Node));});
        open.Name="GraphDependencyOpen";
        var repair=MakeButton("GraphDependencyRepair",()=>{});repair.Name="GraphDependencyRepair";repair.IsEnabled=false;
        var cancel=MakeButton("Cancel",()=>window.Close());
        var bottom=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right,Children={open,repair,cancel}};Grid.SetRow(bottom,2);grid.Children.Add(bottom);
        var reverse=MakeButton("GraphDependencyReverse",SwapEndpoints);
        void SwapEndpoints()
        {
            swapping=true;
            try { (fromBox.SelectedIndex,toBox.SelectedIndex)=(toBox.SelectedIndex,fromBox.SelectedIndex); }
            finally { swapping=false; }
            Refresh();
        }

        reverse.Name="GraphDependencyReverse";
        var routeBar=new Grid{ColumnDefinitions=new("*,Auto,*"),ColumnSpacing=6,IsVisible=endpoints.Length>0};
        Grid.SetColumn(reverse,1);Grid.SetColumn(toBox,2);
        routeBar.Children.Add(fromBox);routeBar.Children.Add(reverse);routeBar.Children.Add(toBox);
        grid.Children.Add(new StackPanel{Spacing=6,Children={Label(T("GraphDependencyHelp")),search,category,routeBar,filters,count}});
        window.Content=grid;
        void Selection()
        {
            preview.Children.Clear();open.IsEnabled=repair.IsEnabled=false;repair.Tag=null;
            if(list.SelectedItem is not DependencyDisplay selected)return;
            var r=selected.Link;open.IsEnabled=_draft.Find(r.Node) is not null;
            preview.Children.Add(Label(selected.Route,true));preview.Children.Add(Label(selected.Caption));
            preview.Children.Add(Label(T("GraphDependencyNode")+FullId(r.Node)));
            if(r.Owner is Guid owner&&entities.TryGetValue(owner,out var sourceEntity))
            {preview.Children.Add(Label(T("GraphDependencyKindOwner"),true));preview.Children.Add(ObjectCard(sourceEntity));}
            Guid? target=r.ParameterOwner??(r.Kind is GraphDependencyIndex.TargetKind.Object2D or GraphDependencyIndex.TargetKind.Owner?r.Target:null);
            if(target is Guid id&&id!=r.Owner&&entities.TryGetValue(id,out var entity))
            {preview.Children.Add(Label(T("GraphDependencyTarget"),true));preview.Children.Add(ObjectCard(entity));}
            if(Warning(r))preview.Children.Add(Label(T("GraphDependencyWarningHelp")));
            // Only a missing or disabled direct 2D target is offered for replacement. An owner, clip, parameter and 3D field remain read-only.
            if(r.Kind!=GraphDependencyIndex.TargetKind.Object2D||r.Status==GraphDependencyIndex.LinkStatus.Present||
                r.OwnerStatus!=GraphDependencyIndex.LinkStatus.Present||r.Owner==r.Target||_draft.Find(r.Node) is not {} expected)return;
            var choices=entities.Values.Where(e=>e.Enabled&&_draft.CanRepairDependencyTarget(expected,r.Role,r.Target,e.Id))
                .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                .Select(e=>new DependencyCandidate(e.Id,e.Name+FullId(e.Id))).ToArray();
            if(choices.Length==0){preview.Children.Add(Label(T("GraphDependencyRepairUnavailable")));return;}
            preview.Children.Add(Label(T("GraphDependencyRepairTitle"),true));
            preview.Children.Add(Label(T("GraphDependencyRepairHelp")));
            var find=new TextBox{Name="GraphDependencyRepairSearch",PlaceholderText=T("GraphDependencyRepairSearch"),MaxLength=150};
            var targets=new ListBox{Name="GraphDependencyRepairTargets",MaxHeight=145};
            var proposed=new StackPanel{Spacing=4};
            preview.Children.Add(find);preview.Children.Add(targets);preview.Children.Add(proposed);
            void CandidateSelection()
            {
                proposed.Children.Clear();
                repair.IsEnabled=targets.SelectedItem is DependencyCandidate candidate&&ReferenceEquals(source,_draft.Document)&&
                    _draft.CanRepairDependencyTarget(expected,r.Role,r.Target,candidate.Id);
                if(repair.IsEnabled&&targets.SelectedItem is DependencyCandidate chosen&&entities.TryGetValue(chosen.Id,out var replacement))
                    proposed.Children.Add(ObjectCard(replacement));
            }
            void CandidateFilter()
            {
                string query=find.Text?.Trim()??"";
                var old=targets.SelectedItem as DependencyCandidate;
                var matches=choices.Where(c=>Guid.TryParse(query,out var id)?c.Id==id:
                    query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries).All(word=>c.Label.Contains(word,StringComparison.OrdinalIgnoreCase))).ToArray();
                targets.ItemsSource=matches;
                targets.SelectedItem=old is not null&&matches.Contains(old)?old:null;
                CandidateSelection();
            }
            find.TextChanged+=(_,_)=>CandidateFilter();targets.SelectionChanged+=(_,_)=>CandidateSelection();
            repair.Tag=new Func<DependencyDecision?>(()=>repair.IsEnabled&&targets.SelectedItem is DependencyCandidate choice
                ?new DependencyDecision(r.Node,r,choice.Id):null);
            CandidateFilter();
        }
        void Refresh()
        {
            var selected=(list.SelectedItem as DependencyDisplay)?.Link;
            string query=search.Text?.Trim()??"";bool exact=Guid.TryParse(query,out var id);
            var words=query.Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            if(swapping)return;
            var matches=rows.Where(r=>(fromBox.SelectedIndex<=0||r.Link.Owner==endpoints[fromBox.SelectedIndex-1])&&
                (toBox.SelectedIndex<=0||Target2D(r.Link)==endpoints[toBox.SelectedIndex-1])&&
                (category.SelectedIndex<=0||r.Link.Kind==kinds[category.SelectedIndex-1])&&
                (broken.IsChecked!=true||Warning(r.Link))&&(cross.IsChecked!=true||CrossObject(r.Link))&&
                (exact?r.Link.Root==id||r.Link.Node==id||r.Link.Owner==id||r.Link.Target==id||r.Link.ParameterOwner==id:
                 words.All(w=>r.Search.Contains(w,StringComparison.OrdinalIgnoreCase)))).ToArray();
            list.ItemsSource=matches;list.SelectedItem=matches.FirstOrDefault(r=>r.Link==selected)??matches.FirstOrDefault();
            count.Text=EditorLocalization.Format("GraphDependencyCount",matches.Length,rows.Length,rows.Count(r=>Warning(r.Link)));
            Selection();
        }
        void RouteChanged() { reverse.IsEnabled=fromBox.SelectedIndex!=toBox.SelectedIndex; Refresh(); }
        reverse.IsEnabled=false;
        fromBox.SelectionChanged+=(_,_)=>RouteChanged();toBox.SelectionChanged+=(_,_)=>RouteChanged();
        search.TextChanged+=(_,_)=>Refresh();category.SelectionChanged+=(_,_)=>Refresh();
        broken.IsCheckedChanged+=(_,_)=>Refresh();cross.IsCheckedChanged+=(_,_)=>Refresh();
        list.SelectionChanged+=(_,_)=>Selection();
        list.DoubleTapped+=(_,_)=>{if(open.IsEnabled&&list.SelectedItem is DependencyDisplay row)window.Close(new DependencyDecision(row.Link.Node));};
        repair.Click+=(_,_)=>{if(repair.Tag is Func<DependencyDecision?> choose&&choose() is {} decision)window.Close(decision);};
        Refresh();
        var decision=await window.ShowDialog<DependencyDecision?>(this);
        if(decision is null||!ReferenceEquals(source,_draft.Document)||_draft.Find(decision.Node) is not {} node)return;
        if(decision.Repair is {} link&&decision.Replacement is Guid replacement)
        {
            // Modal selection is only a proposal; verify the exact revision and active object before recording one edit.
            if(!entities.TryGetValue(replacement,out var active)||!active.Enabled||!_draft.CanRepairDependencyTarget(node,link.Role,link.Target,replacement))
            {_status.Text=T("GraphDependencyRepairInvalid");return;}
            TryEdit(()=>{_draft.RepairDependencyTarget(node,link.Role,link.Target,replacement);Refresh();});
        }
        _armed=null;ShowRules(false);FocusNode(node.Id);ShowGraphSidebar(GraphSidebarSection.Properties);
    }
}
