using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Classifies authored variable references, not presumed runtime or execution order.</summary>
[Flags]
internal enum StudioVariableAccess { None=0, Read=1, Write=2, Update=Read|Write, Other=4 }

internal static class StudioVariableUsage
{
    /// <summary>Classify known fields from the actual compiler contract; unknown fields remain references.</summary>
    internal static StudioVariableAccess Access(GraphNode node, string field)
    {
        if(field=="outputs")return StudioVariableAccess.Write;
        if(field is "inputs" or "operand_variable_id" or "secondary_operand_variable_id" or "tertiary_operand_variable_id")
            return StudioVariableAccess.Read;
        if(field!="variable_id")return StudioVariableAccess.Other;
        return node.NodeTypeId switch
        {
            GraphNodeTypes.RandomInt or GraphNodeTypes.SetInt or GraphNodeTypes.LoadSessionInt or GraphNodeTypes.ReadGameInt or
            GraphNodeTypes.ReadTileRouteLength2D or GraphNodeTypes.ReadSphereCount3D or
            GraphNodeTypes.ReadLinearSpeed3D or GraphNodeTypes.ReadAngularSpeed3D or
            GraphNodeTypes.ReadPosition3D or GraphNodeTypes.ReadPose3D or GraphNodeTypes.ReadTransform2D or
            GraphNodeTypes.ReadAnimationState or GraphNodeTypes.BehaviourIntEvent => StudioVariableAccess.Write,
            GraphNodeTypes.AddInt or GraphNodeTypes.SubtractInt or GraphNodeTypes.MultiplyInt or
            GraphNodeTypes.DivideInt or GraphNodeTypes.ModuloInt => StudioVariableAccess.Update,
            GraphNodeTypes.MessageInt or GraphNodeTypes.StoreSessionInt or GraphNodeTypes.Timer or
            GraphNodeTypes.BranchIntGe or GraphNodeTypes.BranchIntGt or GraphNodeTypes.BranchIntLe or
            GraphNodeTypes.BranchIntLt or GraphNodeTypes.BranchIntEq or GraphNodeTypes.BranchIntNe => StudioVariableAccess.Read,
            _ => StudioVariableAccess.Other
        };
    }

    /// <summary>Index exact UUIDs in document order, merging multiple roles on one card.</summary>
    internal static Dictionary<Guid,StudioVariableAccess> Read(GraphDocument document,Guid variable,Func<Guid,bool>? inScope=null)
    {
        var result=new Dictionary<Guid,StudioVariableAccess>();
        foreach(var node in document.Nodes)
        {
            if(inScope is not null&&!inScope(node.Id))continue;
            var access=StudioVariableAccess.None;
            foreach(var reference in SceneGraphDraft.VariableReferences(node))
                if(reference.Id==variable)access|=Access(node,reference.Field);
            if(access!=StudioVariableAccess.None)result[node.Id]=access;
        }
        return result;
    }

    internal static bool Matches(StudioVariableAccess access,int filter)=>filter switch
    {
        1=>(access&StudioVariableAccess.Read)!=0,
        2=>(access&StudioVariableAccess.Write)!=0,
        3=>(access&(StudioVariableAccess.Read|StudioVariableAccess.Write))==(StudioVariableAccess.Read|StudioVariableAccess.Write),
        _=>access!=StudioVariableAccess.None
    };

    internal static string Color(StudioVariableAccess access)=>(access&(StudioVariableAccess.Read|StudioVariableAccess.Write)) switch
    {
        StudioVariableAccess.Read=>"#17404B",
        StudioVariableAccess.Write=>"#49355E",
        StudioVariableAccess.Update=>"#554624",
        _=>"#38435A"
    };
}

internal sealed partial class GraphEditorWindow
{
    private Guid? _variableFocusId;
    private Guid? _variableFocusOwner;
    private GraphDocument? _variableFocusSource;
    private Dictionary<Guid,StudioVariableAccess> _variableFocusRows=[];
    private bool _variableFocusPainted;
    private readonly Button _variableFocusPin=new(){Name="GraphDataFocusPin"};
    private readonly Button _variableFocusClear=new(){Name="GraphDataFocusClear"};
    private readonly Button _variableFocusFit=new(){Name="GraphDataFocusFit"};
    private readonly Button _variableFocusPrevious=new(){Name="GraphDataFocusPrevious"};
    private readonly Button _variableFocusNext=new(){Name="GraphDataFocusNext"};
    private readonly ComboBox _variableFocusFilter=new(){Name="GraphDataFocusFilter",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _variableFocusInfo=new(){Name="GraphDataFocusInfo",TextWrapping=TextWrapping.Wrap,FontSize=12};
    private readonly StackPanel _variableFocusDetails=new(){Spacing=5,IsVisible=false};
    private static readonly IBrush NormalDataCard=Brush.Parse("#232A35");
    private static readonly IBrush ReadDataCard=Brush.Parse(StudioVariableUsage.Color(StudioVariableAccess.Read));
    private static readonly IBrush WriteDataCard=Brush.Parse(StudioVariableUsage.Color(StudioVariableAccess.Write));
    private static readonly IBrush UpdateDataCard=Brush.Parse(StudioVariableUsage.Color(StudioVariableAccess.Update));
    private static readonly IBrush OtherDataCard=Brush.Parse(StudioVariableUsage.Color(StudioVariableAccess.Other));

    /// <summary>Keep the pinned variable independent of the current selection and explain the actual data roles.</summary>
    private Control BuildVariableFocusPanel()
    {
        _variableFocusPin.Content=T("GraphDataFocusPin");
        _variableFocusPin.HorizontalAlignment=HorizontalAlignment.Stretch;
        ToolTip.SetTip(_variableFocusPin,T("GraphDataFocusHelp"));
        _variableFocusPin.Click+=(_,_)=>{if(_variablePicker.SelectedItem is Choice choice)PinVariableFocus(choice.Id);};
        _variablePicker.SelectionChanged+=(_,_)=>_variableFocusPin.IsEnabled=_variablePicker.SelectedItem is Choice;
        _variableFocusPin.IsEnabled=_variablePicker.SelectedItem is Choice;
        _variableFocusFilter.ItemsSource=new[]{T("GraphDataFocusAll"),T("GraphDataFocusRead"),T("GraphDataFocusWrite"),T("GraphDataFocusBoth")};
        _variableFocusFilter.SelectedIndex=0;
        _variableFocusFilter.SelectionChanged+=(_,_)=>{if(_variableFocusId.HasValue)RefreshWireFocus();};
        _variableFocusClear.Content=T("GraphDataFocusClear");
        _variableFocusClear.Click+=(_,_)=>ClearVariableFocus();
        _variableFocusFit.Content=T("GraphDataFocusFit");
        _variableFocusFit.Click+=(_,_)=>FrameCardSet(FocusedVariableCards());
        void Nav(Button button,string symbol,string key,int step)
        {
            button.Content=symbol;button.Padding=new Thickness(7,4);
            ToolTip.SetTip(button,T(key));
            Avalonia.Automation.AutomationProperties.SetName(button,T(key));
            button.Click+=(_,_)=>NavigateVariableFocus(step);
        }
        Nav(_variableFocusPrevious,"←","GraphDataFocusPreviousHelp",-1);
        Nav(_variableFocusNext,"→","GraphDataFocusNextHelp",1);
        var legend=new WrapPanel();
        void Legend(string key,IBrush brush)=>legend.Children.Add(new Border{Background=brush,CornerRadius=new CornerRadius(3),
            Padding=new Thickness(5,2),Margin=new Thickness(0,0,4,3),Child=new TextBlock{Text=T(key),FontSize=11,Foreground=Brushes.White}});
        Legend("GraphDataFocusRead",ReadDataCard);Legend("GraphDataFocusWrite",WriteDataCard);
        Legend("GraphDataFocusBoth",UpdateDataCard);Legend("GraphDataFocusOther",OtherDataCard);
        _variableFocusDetails.Children.Add(_variableFocusInfo);
        _variableFocusDetails.Children.Add(legend);
        _variableFocusDetails.Children.Add(_variableFocusFilter);
        _variableFocusDetails.Children.Add(new WrapPanel{Children={_variableFocusPrevious,_variableFocusNext,_variableFocusFit,_variableFocusClear}});
        return new StackPanel{Spacing=5,Children={_variableFocusPin,_variableFocusDetails}};
    }

    /// <summary>Resolve an exact declaration. A private parameter belongs only to its declared function, never the caller.</summary>
    private (string Name,string Type,string? Scope)? ResolveVariableFocus(Guid id,Guid? owner)
    {
        if(owner is null)
        {
            var globals=_draft.Document.Variables.Where(v=>v.Id==id).Take(2).ToArray();
            return globals.Length==1?(globals[0].Name,globals[0].DataType,null):null;
        }
        var functions=_draft.LocalFunctions().Where(f=>f.Id==owner).Take(2).ToArray();
        if(functions.Length!=1||_draft.Document.Variables.Any(v=>v.Id==id))return null;
        var function=functions[0];
        if(_draft.FunctionScope(function.EntryNodeId)?.Id!=owner)return null;
        var parameters=function.Inputs.Select(p=>(Parameter:p,Kind:T("GraphFunctionInput")))
            .Concat(function.Outputs.Select(p=>(Parameter:p,Kind:T("GraphFunctionOutput"))))
            .Where(p=>p.Parameter.Id==id).Take(2).ToArray();
        if(parameters.Length!=1)return null;
        return (parameters[0].Parameter.Name,"Int32",function.Name+" · "+parameters[0].Kind);
    }

    /// <summary>Switch from execution-path highlighting to variable references, without editing the graph.</summary>
    private void PinVariableFocus(Guid id,Guid? owner=null)
    {
        if(ResolveVariableFocus(id,owner) is null)return;
        _flowRoot=null;_flowSource=null;_flowPath=null;
        _variableFocusId=id;_variableFocusOwner=owner;_variableFocusSource=null;
        _variableFocusFilter.SelectedIndex=0;
        RefreshWireFocus();
    }

    /// <summary>Reveal the exact private declaration overlay from either its entry or a reference in the body.</summary>
    private void PinFunctionVariableFocus(Guid id,Guid owner)
    {
        if(ResolveVariableFocus(id,owner) is null)return;
        ShowGraphSidebar(GraphSidebarSection.Data);PinVariableFocus(id,owner);
        Avalonia.Threading.Dispatcher.UIThread.Post(()=>
        {
            if(IsVisible&&_variableFocusId==id&&_variableFocusOwner==owner&&_variableFocusDetails.IsEffectivelyVisible)
                _variableFocusInfo.BringIntoView();
        },Avalonia.Threading.DispatcherPriority.Loaded);
    }

    /// <summary>Clear the overlay only, retaining the graph selection and all authored values.</summary>
    private void ClearVariableFocus()
    {
        _variableFocusId=null;_variableFocusOwner=null;_variableFocusSource=null;_variableFocusRows.Clear();
        RefreshWireFocus();
    }

    /// <summary>Use the document order and actual filtered references, never labels or inferred runtime wires.</summary>
    private Guid[] FocusedVariableCards()=>_variableFocusId is null?[]:
        _variableFocusRows.Where(pair=>StudioVariableUsage.Matches(pair.Value,_variableFocusFilter.SelectedIndex))
            .Select(pair=>pair.Key).Where(_cards.ContainsKey).ToArray();

    /// <summary>Cycle through filtered references without modifying the current variable or its values.</summary>
    private void NavigateVariableFocus(int step)
    {
        var ids=FocusedVariableCards();if(ids.Length==0)return;
        int current=_selected is Guid id?Array.IndexOf(ids,id):-1;
        int next=current<0?(step>0?0:ids.Length-1):(current+step+ids.Length)%ids.Length;
        FocusNode(ids[next]);
    }

    /// <summary>Refresh by immutable draft identity, restoring ordinary card colors when the pin is removed.</summary>
    private void RefreshVariableFocus()
    {
        var declaration=_variableFocusId is Guid id?ResolveVariableFocus(id,_variableFocusOwner):null;
        if(declaration is not {} variable)
        {
            _variableFocusId=null;_variableFocusOwner=null;_variableFocusSource=null;_variableFocusRows.Clear();
            _variableFocusDetails.IsVisible=false;
            if(_variableFocusPainted)foreach(var card in _cards.Values)card.Background=NormalDataCard;
            _variableFocusPainted=false;
            return;
        }
        if(!ReferenceEquals(_variableFocusSource,_draft.Document))
        {
            _variableFocusSource=_draft.Document;
            var owner=_variableFocusOwner;
            _variableFocusRows=StudioVariableUsage.Read(_draft.Document,_variableFocusId!.Value,
                owner is Guid function?node=>_draft.FunctionScope(node)?.Id==function:null);
        }
        var filter=_variableFocusFilter.SelectedIndex;
        var ids=FocusedVariableCards();
        _variableFocusPainted=true;
        foreach(var (node,card) in _cards)
        {
            var access=_variableFocusRows.GetValueOrDefault(node);
            bool match=StudioVariableUsage.Matches(access,filter);
            card.Background=match?(access&(StudioVariableAccess.Read|StudioVariableAccess.Write)) switch
            {
                StudioVariableAccess.Read=>ReadDataCard, StudioVariableAccess.Write=>WriteDataCard,
                StudioVariableAccess.Update=>UpdateDataCard, _=>OtherDataCard
            }:NormalDataCard;
            card.Opacity=match||_selected==node||_groupNodes.Contains(node)?1:.39;
        }
        _variableFocusDetails.IsVisible=true;
        _variableFocusInfo.Text=variable.Name+" · "+variable.Type+"\n"+(variable.Scope is null?"":variable.Scope+"\n")+
            EditorLocalization.Format("GraphDataFocusCount",ids.Length,_variableFocusRows.Count);
        ToolTip.SetTip(_variableFocusInfo,_variableFocusId!.Value.ToString("D")+"\n"+(variable.Scope is null?"":variable.Scope+"\n")+T("GraphDataFocusHelp"));
        _variableFocusFit.IsEnabled=_variableFocusPrevious.IsEnabled=_variableFocusNext.IsEnabled=ids.Length>0;
        _flowButton.IsEnabled=true;
        _flowButton.Content=T("GraphDataFocusToolbar")+" · "+ids.Length;
        ToolTip.SetTip(_flowButton,T("GraphDataFocusHelp")+"\n"+variable.Name);
    }
}
