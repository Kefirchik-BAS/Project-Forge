using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record RuleHit(Guid Root,Guid Node,string Path,string Caption,string Search,int Kind,Guid[] Objects);
    private string _lastRuleSearch="";

    /// <summary>Build a temporary index from the open draft, including unsaved edits and typed object links.</summary>
    private List<RuleHit> BuildRuleIndex(GraphDocument document)
    {
        var result=new List<RuleHit>();
        var entities=_scene.Entities.ToDictionary(e=>e.Id);
        var variables=document.Variables.ToDictionary(v=>v.Id);
        var owners=SceneGraphDraft.ParameterOwners(document);
        var ruleOwners=SceneGraphDraft.ObjectRuleOwners(document);
        var reads=new Dictionary<ForgeSceneEntity,SceneAnimationLibrary?>();
        var captions=new Dictionary<Guid,string>();
        string Caption(GraphNode node)
        {
            if(!captions.TryGetValue(node.Id,out var text)) captions[node.Id]=text=RuleCaption(node,reads);
            return text;
        }
        foreach(var entry in OutlineEntries())
        {
            if(_draft.Find(entry.EntryNodeId) is not {} root)continue;
            string title=Caption(root);
            var visited=new HashSet<Guid>();
            foreach(var step in GraphRuleProjection.Read(document,root.Id))
            {
                if(!visited.Add(step.Node)||_draft.Find(step.Node) is not {} node)continue;
                var ids=LinkedEntities(node).ToHashSet();
                if(ruleOwners.TryGetValue(root.Id,out var owner))ids.Add(owner);
                if(ruleOwners.TryGetValue(node.Id,out var target))ids.Add(target);
                var fields=new List<string>();
                foreach(var id in SceneGraphDraft.VariableReferences(node).Select(p=>p.Id).Distinct())
                {
                    if(owners.TryGetValue(id,out var property)){ids.Add(property.Entity);fields.Add(property.Label);}
                    if(variables.TryGetValue(id,out var variable))fields.Add(variable.Name);
                    fields.Add(id.ToString());
                }
                string objects=string.Join(", ",ids.Select(id=>
                    (entities.TryGetValue(id,out var entity)?entity.Name:T("GraphMissing"))+" ["+id.ToString("N")[..8]+"]"));
                string path=title+(objects.Length==0?"":"  ·  "+objects);
                string route=step.Port=="false"?T("RuleElse")+" → ":step.Port=="true"?T("RuleThen")+" → ":"";
                string caption=route+Caption(node);
                int kind=step.Kind switch {GraphRuleProjection.StepKind.Entry=>1,GraphRuleProjection.StepKind.Condition=>2,_=>3};
                string search=path+" "+caption+" "+root.Id+" "+node.Id+" "+node.Id.ToString("N")+" "+
                    string.Join(" ",ids)+" "+string.Join(" ",fields)+" "+_draft.NodeNote(node.Id);
                result.Add(new(root.Id,node.Id,path,caption,search,kind,ids.ToArray()));
            }
        }
        return result;
    }

    /// <summary>Search without editing or selecting nodes until the user chooses the destination.</summary>
    private async Task FindAcrossRulesAsync()
    {
        var document=_draft.Document;
        var index=BuildRuleIndex(document);
        var window=new Window {Name="RuleLookup",Title=T("RuleLookup"),Width=800,Height=570,
            MinHeight=400,MinWidth=510,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var grid=new Grid {Margin=new Thickness(14),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        var filter=new TextBox {Name="RuleLookupText",PlaceholderText=T("RuleLookupHint"),MaxLength=150,
            Text=string.IsNullOrWhiteSpace(_ruleFilter.Text)?_lastRuleSearch:_ruleFilter.Text};
        var kinds=new ComboBox {Name="RuleLookupKind",ItemsSource=new[]{T("RuleLookupAll"),T("RuleLookupEntries"),T("RuleLookupTests"),T("RuleLookupSteps")},SelectedIndex=0};
        var top=new DockPanel();DockPanel.SetDock(kinds,Dock.Right);top.Children.Add(kinds);top.Children.Add(filter);
        // Match typed links by identity even when several objects share a name.
        var names=_scene.Entities.ToDictionary(e=>e.Id,e=>e.Name);
        var targets=index.SelectMany(h=>h.Objects).Distinct()
            .OrderBy(id=>names.GetValueOrDefault(id),StringComparer.CurrentCultureIgnoreCase).ThenBy(id=>id).ToArray();
        var scope=new ComboBox {Name="RuleLookupObject",HorizontalAlignment=HorizontalAlignment.Stretch,
            ItemsSource=targets.Select(id=>(names.GetValueOrDefault(id)??T("GraphMissing"))+" ["+id.ToString("N")[..8]+"]")
                .Prepend(T("RuleLookupObjects")).ToArray(),SelectedIndex=0,IsEnabled=targets.Length>0};
        var current=(_ruleRoot.SelectedItem as Choice)?.Id;
        var local=new CheckBox {Name="RuleLookupLocal",Content=T("RuleLookupCurrent"),IsEnabled=current.HasValue,
            Margin=new Thickness(10,0,0,0)};
        var scopes=new DockPanel();DockPanel.SetDock(local,Dock.Right);
        scopes.Children.Add(local);scopes.Children.Add(scope);
        grid.Children.Add(new StackPanel {Spacing=6,Children={top,scopes}});
        var results=new ListBox {Name="RuleLookupResults"};
        Grid.SetRow(results,1);grid.Children.Add(results);
        var bottom=new WrapPanel();
        var count=Label("");
        count.Margin=new Thickness(6);
        bool graph=false;
        void Choose(bool canvas)
        {
            if(results.SelectedItem is not RuleHit hit)return;
            graph=canvas;window.Close(hit);
        }
        var open=MakeButton("RuleLookupOpen",()=>Choose(false));open.Name="OpenFoundRule";
        var canvasButton=MakeButton("RuleOpenGraph",()=>Choose(true));
        bottom.Children.Add(count);bottom.Children.Add(open);bottom.Children.Add(canvasButton);
        bottom.Children.Add(MakeButton("Cancel",()=>window.Close()));
        Grid.SetRow(bottom,2);grid.Children.Add(bottom);
        window.Content=grid;
        results.ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<RuleHit>((hit,_)=>
        {
            // Avalonia detaches the old content when the query replaces the item collection.
            if(hit is null)return new Border();
            var path=Label(hit.Path);path.Foreground=Brush.Parse("#FFC070");
            var row=new StackPanel {Spacing=3,Children={path,Label(hit.Caption+"  ["+hit.Node.ToString("N")[..8]+"]")}};
            ToolTip.SetTip(row,hit.Node.ToString());
            return row;
        });
        void Search()
        {
            var words=(filter.Text??"").Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries);
            bool exact=Guid.TryParse(filter.Text?.Trim(),out var nodeId) && index.Any(h=>h.Node==nodeId);
            var targetIndex=scope.SelectedIndex-1;
            var hits=index.Where(h=>(local.IsChecked!=true||h.Root==current)&&
                (targetIndex<0||h.Objects.Contains(targets[targetIndex]))&&
                (kinds.SelectedIndex<=0||h.Kind==kinds.SelectedIndex)&&
                (exact?h.Node==nodeId:words.All(w=>h.Search.Contains(w,StringComparison.OrdinalIgnoreCase)))).ToArray();
            results.ItemsSource=hits;
            results.SelectedIndex=hits.Length==0?-1:0;
            open.IsEnabled=canvasButton.IsEnabled=hits.Length>0;
            count.Text=hits.Length==0?T("RuleNone"):T("RuleLookupCount")+" "+hits.Length;
        }
        scope.SelectionChanged+=(_,_)=>Search();
        local.IsCheckedChanged+=(_,_)=>Search();
        filter.TextChanged+=(_,_)=>Search();
        kinds.SelectionChanged+=(_,_)=>Search();
        results.DoubleTapped+=(_,_)=>Choose(false);
        window.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape){e.Handled=true;window.Close();}
            else if(e.Key==Key.Enter){e.Handled=true;Choose(e.KeyModifiers.HasFlag(KeyModifiers.Control));}
            else if(filter.IsFocused && e.Key is Key.Up or Key.Down && results.ItemCount>0)
            {
                e.Handled=true;
                results.SelectedIndex=Math.Clamp(results.SelectedIndex+(e.Key==Key.Down?1:-1),0,results.ItemCount-1);
                results.ScrollIntoView(results.SelectedIndex);
            }
        };
        window.Opened+=(_,_)=>{filter.Focus();filter.SelectAll();};
        Search();
        var selected=await window.ShowDialog<RuleHit?>(this);
        if(selected is null || !ReferenceEquals(document,_draft.Document))return;
        var choice=_ruleRoot.Items.OfType<Choice>().FirstOrDefault(c=>c.Id==selected.Root);
        if(choice is null)return;
        _lastRuleSearch=filter.Text??"";
        _ruleFilter.Text="";
        _ruleRoot.SelectedItem=choice;
        RefreshRules();
        _armed=null;FocusNode(selected.Node);FocusRuleNode(selected.Node);
        if(graph)ShowRules(false);
        else if(_ruleRows.SelectedIndex>=0)_ruleRows.ScrollIntoView(_ruleRows.SelectedIndex);
        ShowGraphSidebar(GraphSidebarSection.Properties);
    }
}
