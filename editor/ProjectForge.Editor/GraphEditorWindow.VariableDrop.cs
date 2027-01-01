using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Use the topmost actual card bounds in canvas coordinates, not graph position guesses.</summary>
    private Guid? VariableDropTarget(Point point)
    {
        foreach(var card in _canvas.Children.OfType<Border>().Reverse())
            if(card.Tag is Guid id&&_cards.TryGetValue(id,out var actual)&&ReferenceEquals(card,actual)&&card.IsEffectivelyVisible&&
                new Rect(Canvas.GetLeft(card),Canvas.GetTop(card),card.Width,card.Height).Contains(point))return id;
        return null;
    }

    /// <summary>Review the exact authored slot before any draft edit. A dragged UUID is fixed; the card menu allows a scoped variable choice.</summary>
    private async Task ShowVariableBindingAsync(Guid nodeId,Guid? dragged=null)
    {
        if(_saving||_quickAddPending||_draft.Find(nodeId) is not {} node)return;
        var source=_draft.Document;
        if(!SceneGraphDraft.SupportsVariableDrop(node.NodeTypeId))
        {_status.Text=T("GraphVariableDropUnsupported");return;}
        var variables=_draft.VariablesForNode(nodeId).Where(v=>v.DataType=="Int32"&&(!dragged.HasValue||v.Id==dragged.Value))
            .Where(v=>_draft.VariableDropSlots(nodeId,v.Id).Length>0)
            .Select(v=>new Choice(v.Id,v.Name+" ["+v.Id.ToString("N")[..8]+"]")).ToArray();
        if(variables.Length==0){_status.Text=T("GraphVariableDropUnsupported");return;}
        _quickAddPending=true;
        try
        {
            var dialog=new Window{Name="GraphVariableBindingWindow",Title=T("GraphVariableDropTitle"),Width=560,Height=440,MinWidth=420,MinHeight=340,
                WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var variable=new ComboBox{Name="GraphVariableBindingVariable",ItemsSource=variables,SelectedIndex=0,IsEnabled=!dragged.HasValue,
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var slots=new ListBox{Name="GraphVariableBindingSlots"};
            var title=Label(NodeLabel(node.NodeTypeId)+" ["+node.Id.ToString("N")[..8]+"]",true);
            ToolTip.SetTip(title,node.Id.ToString("D"));
            var hint=Label(T("GraphVariableDropHelp"));var details=Label("");details.Name="GraphVariableBindingDetails";
            var apply=new Button{Name="GraphVariableBindingApply",Content=T("GraphApply"),IsDefault=true,IsEnabled=false};apply.Classes.Add("primary");
            var cancel=new Button{Name="GraphVariableBindingCancel",Content=T("Cancel"),IsCancel=true};
            bool Current()=>!_saving&&ReferenceEquals(source,_draft.Document)&&ReferenceEquals(node,_draft.Find(nodeId));
            (Guid Variable,SceneGraphDraft.VariableDropSlot Slot)? Read()
            {
                if(!Current()||variable.SelectedItem is not Choice choice||slots.SelectedItem is not SceneGraphDraft.VariableDropSlot slot||
                    !_draft.VariableDropSlots(nodeId,choice.Id).Contains(slot))return null;
                return (choice.Id,slot);
            }
            void Review()
            {
                var value=Read();apply.IsEnabled=value.HasValue;
                details.Text=value is {} binding?EditorLocalization.Format("GraphVariableDropReview",binding.Slot.Caption,binding.Slot.Current,
                    variables.Single(v=>v.Id==binding.Variable).Label,binding.Variable.ToString("D")):T("GraphVariableDropUnsupported");
            }
            void RefreshSlots()
            {
                var previous=slots.SelectedItem as SceneGraphDraft.VariableDropSlot;
                var rows=Current()&&variable.SelectedItem is Choice choice?_draft.VariableDropSlots(nodeId,choice.Id):[];
                slots.ItemsSource=rows;slots.SelectedItem=rows.FirstOrDefault(x=>x.Field==previous?.Field&&x.Parameter==previous?.Parameter)??rows.FirstOrDefault();
                Review();
            }
            variable.SelectionChanged+=(_,_)=>RefreshSlots();slots.SelectionChanged+=(_,_)=>Review();
            cancel.Click+=(_,_)=>dialog.Close(null);
            apply.Click+=(_,_)=>{if(Read() is {} binding)dialog.Close(binding);else RefreshSlots();};
            var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
            layout.Children.Add(new StackPanel{Spacing=5,Children={title,hint,variable}});
            var section=StudioDialog.Section(T("GraphVariableDropSlots"),slots);Grid.SetRow(section,1);layout.Children.Add(section);
            var footer=new StackPanel{Spacing=5,Children={details,new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,
                Spacing=8,Children={cancel,apply}}}};
            Grid.SetRow(footer,2);layout.Children.Add(footer);dialog.Content=layout;RefreshSlots();
            var result=await dialog.ShowDialog<(Guid Variable,SceneGraphDraft.VariableDropSlot Slot)?>(this);
            if(result is not {} reviewed)return;
            if(!Current()){_status.Text=T("GraphVariableDropStale");return;}
            TryEdit(()=>{
                bool changed=_draft.BindVariableDrop(source,nodeId,reviewed.Variable,reviewed.Slot);
                if(changed){_selected=nodeId;_groupNodes.Clear();Refresh();FocusNode(nodeId);}
                _status.Text=T(changed?"GraphVariableDropDone":"GraphVariableDropUnchanged");
            });
        }
        finally{_quickAddPending=false;}
    }

    // Only the active drag shows data targets. The middle of the card retains the full field picker.
    private (Guid Node, string Field, SceneGraphDraft.VariableDropSlot? Slot, string Hint, Border Overlay)? _integerHover;

    /// <summary>Remove the temporary target on cancellation, lost capture or release.</summary>
    private void ClearIntegerHover()
    {
        if (_integerHover is not { } hover) return;
        _canvas.Children.Remove(hover.Overlay);
        _integerHover = null;
    }

    /// <summary>Resolve logical card thirds in canvas coordinates at any zoom level.</summary>
    internal static string? IntegerDropField(double y, double height) =>
        height <= 0 || y < 0 || y > height ? null :
        y < height / 3 ? "operand_variable_id" : y > height * 2 / 3 ? "variable_id" : null;

    /// <summary>Preview the exact field and reject incompatible scopes before editing the document.</summary>
    private void PreviewIntegerDrop(Point point, Guid variable)
    {
        if (VariableDropTarget(point) is not Guid id || _draft.Find(id) is not { } node ||
            !SceneGraphDraft.IsInteger(node.NodeTypeId))
        { ClearIntegerHover(); return; }
        var card = _cards[id];
        var field = IntegerDropField(point.Y - Canvas.GetTop(card), card.Height);
        if (field is null) { ClearIntegerHover(); return; }
        if (_integerHover is { } old && old.Node == id && old.Field == field) return;
        ClearIntegerHover();
        var slot = _draft.VariableDropSlots(id, variable).FirstOrDefault(s => s.Field == field);
        bool operand = field == "operand_variable_id";
        bool compare = GraphNodeTypes.IsBranch(node.NodeTypeId);
        string label = T(operand ? (compare ? "GraphIntCompareRight" : "GraphIntSource") :
            compare ? "GraphIntCompareLeft" : node.NodeTypeId == GraphNodeTypes.SetInt ? "GraphIntTarget" : "GraphIntUpdateTarget");
        string hint = slot is not null ? label :
            !_draft.VariablesForNode(id).Any(v => v.Id == variable && v.DataType == "Int32") ? T("GraphIntDropScope") :
            operand ? T("GraphIntDropConflict") : T("GraphIntDropWatch");
        var overlay = new Border
        {
            Name = "GraphIntegerDropPreview", IsHitTestVisible = false, Width = card.Width, Height = card.Height / 3,
            Background = Avalonia.Media.Brush.Parse(slot is null ? "#762E38" : "#17594C"),
            Child = new TextBlock { Text = hint, TextWrapping = Avalonia.Media.TextWrapping.Wrap, FontSize = 11,
                Foreground = Avalonia.Media.Brushes.White, VerticalAlignment = VerticalAlignment.Center,
                TextAlignment = Avalonia.Media.TextAlignment.Center }
        };
        Canvas.SetLeft(overlay, Canvas.GetLeft(card));
        Canvas.SetTop(overlay, Canvas.GetTop(card) + (operand ? 0 : card.Height * 2 / 3));
        _canvas.Children.Add(overlay);
        _integerHover = (id, field, slot, hint, overlay);
    }
}
