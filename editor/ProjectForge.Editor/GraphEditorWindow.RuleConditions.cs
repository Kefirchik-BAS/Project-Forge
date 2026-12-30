using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private sealed record RuleConditionCard(Control View,Button Remove,Func<SceneGraphDraft.RuleCondition> Read,Func<string> Describe);

    /// <summary>Build a comparison with independent, exact Int32 variable identities on either side.</summary>
    private RuleConditionCard MakeRuleConditionCard(Choice[] variables,Choice[] operands,string[] labels,string[] types,Action changed)
    {
        var panel=new StackPanel{Spacing=4};
        var remove=MakeButton("OwnRemove",()=>{});
        remove.Name="RuleRemoveCondition";
        panel.Children.Add(remove);
        var left=new ComboBox{Name="RuleExtraConditionLeft",ItemsSource=variables,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var compare=new ComboBox{Name="RuleExtraConditionCompare",ItemsSource=labels,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var right=new ComboBox{Name="RuleExtraConditionRight",ItemsSource=operands,SelectedIndex=0,HorizontalAlignment=HorizontalAlignment.Stretch};
        var value=new TextBox{Name="RuleExtraConditionValue",Text="0",MaxLength=11};
        foreach(var c in new Control[]{left,compare,right,value})panel.Children.Add(c);
        bool Literal()=>right.SelectedItem is Choice{Id:var id}&&id==Guid.Empty;
        right.SelectionChanged+=(_,_)=>{value.IsVisible=Literal();changed();};
        left.SelectionChanged+=(_,_)=>changed();compare.SelectionChanged+=(_,_)=>changed();value.TextChanged+=(_,_)=>changed();
        SceneGraphDraft.RuleCondition Read()
        {
            if(left.SelectedItem is not Choice lhs||right.SelectedItem is not Choice rhs||compare.SelectedIndex<0||compare.SelectedIndex>=types.Length)
                throw new InvalidOperationException(T("GraphVariableInvalid"));
            int number=0;
            if(rhs.Id==Guid.Empty&&!int.TryParse(value.Text,out number))throw new InvalidOperationException(T("ObjInvalid"));
            return new(lhs.Id,types[compare.SelectedIndex],number,rhs.Id==Guid.Empty?null:rhs.Id);
        }
        return new(new Border{Padding=new Thickness(8),CornerRadius=new CornerRadius(5),BorderBrush=Brush.Parse("#54606F"),
            BorderThickness=new Thickness(1),Child=panel},remove,Read,
            ()=>left.SelectedItem+" "+compare.SelectedItem+" "+(Literal()?value.Text:right.SelectedItem?.ToString()));
    }
}
