using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;
using ProjectForge.GameSdk;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private GraphDocument? _outcomeDocument;
    private readonly Dictionary<(Guid Source,string Port),Guid> _outcomeTargets=new();

    /// <summary>Show the immediate result on both branch handles, including links outside the viewport.
    /// Index only branches and never recurse into downstream conditions or cycles.</summary>
    private string CardPortLabel(GraphNode node,string port,bool detailed=false)
    {
        string label=PortLabel(port);
        if(port is not ("true" or "false"))return label;
        var document=_draft.Document;
        if(!ReferenceEquals(_outcomeDocument,document))
        {
            _outcomeTargets.Clear();
            foreach(var edge in document.Connections)
                if(edge.FromPortId is "true" or "false")
                    _outcomeTargets.TryAdd((edge.FromNodeId,edge.FromPortId),edge.ToNodeId);
            _outcomeDocument=document;
        }
        if(!_outcomeTargets.TryGetValue((node.Id,port),out var id))
            return label+"\n"+T("GraphPortEmptyHint");
        if(_draft.Find(id) is not {} target)return label+"\n"+T("GraphMissing");
        string title=CardTitle(target);
        string info=detailed?CardSummary(target):"";
        return label+"\n"+title+(string.IsNullOrWhiteSpace(info)?"":"\n"+info);
    }

    /// <summary>Use the same predicate when measuring a header and adding its edit control.</summary>
    private static bool HasInlineText(GraphNode node) =>
        node.NodeTypeId==GraphNodeTypes.Message || SceneGraphDraft.IsKeyEvent(node.NodeTypeId);

    /// <summary>Stage a message or input on the card. Only explicit confirmation writes a single history entry.</summary>
    private void EditCardText(Canvas content,GraphNode node)
    {
        if(content.Children.Any(c=>c.Name=="GraphCardFieldPanel")||_saving)return;
        var source=_draft.Document;
        bool message=node.NodeTypeId==GraphNodeTypes.Message;
        string original=SceneGraphDraft.ReadValue(node,message?"text":"key");
        var panel=new Border {Name="GraphCardFieldPanel",Background=Brush.Parse("#191F2A"),
            CornerRadius=new CornerRadius(5),Padding=new Thickness(4),Width=content.Width-8,
            Height=Math.Min(116,content.Height-8)};
        var body=new Grid{RowDefinitions=new RowDefinitions("*,Auto"),RowSpacing=4};
        panel.Child=body;
        TextBox? text=null;
        ComboBox? keys=null;
        Control field;
        if(message)
        {
            text=new TextBox{Name="GraphCardMessage",Text=original,MaxLength=300,
                AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,MinHeight=0,Padding=new Thickness(5)};
            field=text;
        }
        else
        {
            var options=GraphInputKeys.All.Select(key=>new KeyOption(key,KeyLabel(key))).ToArray();
            keys=new ComboBox{Name="GraphCardKey",ItemsSource=options,
                SelectedIndex=Array.FindIndex(options,k=>k.Key==original),
                HorizontalAlignment=HorizontalAlignment.Stretch,VerticalAlignment=VerticalAlignment.Center};
            field=keys;
        }
        Avalonia.Automation.AutomationProperties.SetName(field,T(message?"GraphMessage":"GraphKeyPhysical"));
        body.Children.Add(field);
        var actions=new Grid{ColumnDefinitions=new ColumnDefinitions("*,Auto"),ColumnSpacing=4};
        Grid.SetRow(actions,1);body.Children.Add(actions);
        void CloseField()
        {
            content.Children.Remove(panel);
            _scroll.Focus();
        }
        void Apply()
        {
            if(_saving||!ReferenceEquals(source,_draft.Document))
            { CloseField();_status.Text=T("GraphVariableDropStale");return; }
            string value=text?.Text??(keys?.SelectedItem as KeyOption)?.Key??"";
            if(value==original){CloseField();return;}
            TryEdit(()=>{
                _draft.SetProperties(node.Id,value,null,0);
                CloseField();Refresh();
            });
        }
        var accept=new Button{Name="GraphCardApply",Content=T("GraphApply"),MinWidth=0,Padding=new Thickness(3),
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Center};
        accept.Classes.Add("primary");
        accept.Click+=(_,_)=>Apply();
        var cancel=new Button{Name="GraphCardCancel",Content="×",MinWidth=26,Padding=new Thickness(4,2)};
        ToolTip.SetTip(cancel,T("Cancel"));
        Avalonia.Automation.AutomationProperties.SetName(cancel,T("Cancel"));
        cancel.Click+=(_,_)=>CloseField();
        actions.Children.Add(accept);Grid.SetColumn(cancel,1);actions.Children.Add(cancel);
        panel.AddHandler(InputElement.KeyDownEvent,(_,e)=>{
            if(keys?.IsDropDownOpen==true)return;
            if(e.Key==Key.Escape){e.Handled=true;CloseField();}
            else if(e.Key==Key.Enter&&e.KeyModifiers==KeyModifiers.Control){e.Handled=true;Apply();}
        },Avalonia.Interactivity.RoutingStrategies.Tunnel);
        Canvas.SetLeft(panel,4);Canvas.SetTop(panel,4);
        content.Children.Add(panel);field.Focus();text?.SelectAll();
    }
}
