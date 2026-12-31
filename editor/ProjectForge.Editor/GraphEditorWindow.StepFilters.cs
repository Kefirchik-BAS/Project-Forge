using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private readonly ComboBox _stepFilter = new() { Name="StudioStepFilter", Width=133 };
    private readonly Button _resetSteps = new() { Name="StudioResetSteps", Content="×", Padding=new Thickness(6,2), IsVisible=false };
    private readonly Button _targetChip = new() { Name="StudioTargetFilter", IsVisible=false, HorizontalAlignment=HorizontalAlignment.Left };
    private Guid? _targetFilter;

    /// <summary>Owner and event are navigation scope and are preserved when clearing filters.</summary>
    private bool HasRuleFilters => _stepFilter.SelectedIndex>0 || _targetFilter.HasValue || !string.IsNullOrEmpty(_ruleFilter.Text);

    /// <summary>Use one compact selector so the rule list keeps its vertical space.</summary>
    private void BuildStepFilters(Grid bar)
    {
        _stepFilter.ItemsSource = new[] { "StepAll", "StepEntries", "StepConditions", "StepActions", "StepVariables",
            "StepTargets", "StepTrue", "StepFalse", "StepReferences", "StepMissing" }.Select(k=>T(k)).ToArray();
        _stepFilter.SelectedIndex=0;
        _stepFilter.SelectionChanged+=(_,_)=>RefreshRules();
        Grid.SetColumn(_stepFilter,1); bar.Children.Add(_stepFilter);
        Grid.SetColumn(_resetSteps,2); bar.Children.Add(_resetSteps);
        ToolTip.SetTip(_stepFilter,T("StepScopeHelp"));
        ToolTip.SetTip(_resetSteps,T("StepReset"));
        ToolTip.SetTip(_targetChip,T("StepClearTarget"));
        Avalonia.Automation.AutomationProperties.SetName(_resetSteps,T("StepReset"));
        Avalonia.Automation.AutomationProperties.SetName(_stepFilter,T("StepScopeHelp"));
        _resetSteps.Click+=(_,_)=>ResetStepFilters();
        _targetChip.Click+=(_,_)=>{ _targetFilter=null; RefreshRules(); };
    }

    /// <summary>Reset all three axes as a single refresh, including a zero-result search.</summary>
    private void ResetStepFilters()
    {
        _targetFilter=null;
        _ruleFilter.Text="";
        _stepFilter.SelectedIndex=0;
        RefreshRules();
    }

    /// <summary>Test typed graph data. True and false refer to the direct incoming output.</summary>
    private bool StepMatchesFilter(GraphRuleProjection.Step step,Guid[] targets,Guid[] variables,Dictionary<Guid,ForgeSceneEntity> entities)
    {
        if (_targetFilter is Guid target && !targets.Contains(target)) return false;
        return _stepFilter.SelectedIndex switch
        {
            1 => step.Kind==GraphRuleProjection.StepKind.Entry,
            2 => step.Kind==GraphRuleProjection.StepKind.Condition,
            3 => step.Kind==GraphRuleProjection.StepKind.Action,
            4 => variables.Length>0,
            5 => targets.Length>0,
            6 => step.Port=="true",
            7 => step.Port=="false",
            8 => step.Kind==GraphRuleProjection.StepKind.Reference,
            9 => step.Kind==GraphRuleProjection.StepKind.Missing || targets.Any(id=>!entities.ContainsKey(id)),
            _ => true
        };
    }

    /// <summary>Filter by exact object identity even when display names coincide.</summary>
    private WrapPanel BuildRuleTargetLinks(Guid[] targets,Func<Guid,string> title,Dictionary<Guid,ForgeSceneEntity> entities)
    {
        var links=new WrapPanel();
        foreach(var id in targets)
        {
            var link=new Button { Name="StudioRuleTarget", Tag=id, Margin=new Thickness(0,0,4,2),
                Padding=new Thickness(5,2), MinHeight=23, HorizontalContentAlignment=HorizontalAlignment.Left,
                Content=new TextBlock { Text=title(id), FontSize=11, TextWrapping=TextWrapping.Wrap,
                    Foreground=Brush.Parse(entities.ContainsKey(id)?"#A9DBF5":"#FF998F") } };
            ToolTip.SetTip(link,T("StepByTarget")+"\n"+title(id)+"\n"+id);
            link.Click+=(_,e)=>{ e.Handled=true; _targetFilter=id; RefreshRules(); };
            links.Children.Add(link);
        }
        return links;
    }

    /// <summary>Jump to the original node only while the row still belongs to the active draft.</summary>
    private Button BuildStepJump(Guid id,GraphDocument document)
    {
        var jump=new Button { Name="StudioStepJump", Tag=id, Content="↗", Padding=new Thickness(7,3),
            VerticalAlignment=VerticalAlignment.Center };
        ToolTip.SetTip(jump,T("StepJump"));
        Avalonia.Automation.AutomationProperties.SetName(jump,T("StepJump"));
        jump.Click+=(_,e)=>
        {
            e.Handled=true;
            if(!ReferenceEquals(document,_draft.Document)||_draft.Find(id) is null)return;
            _armed=null;
            ShowRules(false);
            FocusNode(id);
            ShowGraphSidebar(GraphSidebarSection.Properties);
        };
        return jump;
    }
}
