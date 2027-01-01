using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Border? _objectDropOverlay;
    private (Guid Node,Guid Entity)? _objectDropHover;

    /// <summary>Show the exact linked object, even if its UUID is no longer available to a valid runtime target.</summary>
    internal string ObjectTargetCaption(GraphNode node,string field)
    {
        if(SceneGraphDraft.ReadId(node,field) is not Guid id||id==Guid.Empty)
            return "⚠ "+T(node.Properties.ContainsKey(field)?"GraphObjectDropInvalidId":"GraphMissing");
        var entity=SummaryEntity(node,field);
        string suffix=" ["+id.ToString("N")[..8]+"]";
        return entity is null?"⚠ "+T("GraphMissing")+suffix:
            (!entity.Enabled?"⚠ "+T("GraphInspectorLinkDisabled")+" · ":"")+entity.Name+suffix;
    }

    /// <summary>Keep full UUIDs visible in the card tooltip without duplicating long text in the compact graph.</summary>
    private string ObjectTargetIdentity(GraphNode node)
    {
        var lines=new List<string>();
        void Add(string field,string label)
        {
            if(SceneGraphDraft.ReadId(node,field) is Guid id)
                lines.Add(T(label)+": "+id.ToString("D"));
        }
        if(GraphObjectContextIndex.HasPrimary2D(node.NodeTypeId))Add("entity_id","GraphInspectorLinkPrimary");
        if(GraphObjectContextIndex.HasSecondary2D(node.NodeTypeId))Add("other_entity_id","GraphInspectorLinkSecondary");
        return string.Join("\n",lines);
    }

    /// <summary>Scene object source in the ordinary Data sidebar; only the chosen exact object is rendered.</summary>
    private Control BuildObjectSource()
    {
        var search=new TextBox{Name="GraphObjectSourceSearch",PlaceholderText=T("GraphTargetSearchHint"),MaxLength=150};
        var picker=new ComboBox{Name="GraphObjectSource",HorizontalAlignment=HorizontalAlignment.Stretch};
        var preview=new StackPanel{Name="GraphObjectSourcePreview",Spacing=4};
        var grip=new Border{Name="GraphObjectSourceGrip",Padding=new Thickness(5),Background=Brush.Parse("#353B47"),
            Cursor=new Cursor(StandardCursorType.SizeAll),Child=new TextBlock{Text="⠿",VerticalAlignment=VerticalAlignment.Center}};
        var bind=new Button{Name="GraphObjectSourceBind",Content=T("GraphObjectDropBind"),HorizontalAlignment=HorizontalAlignment.Stretch};
        ToolTip.SetTip(grip,T("GraphObjectDropGrip"));
        Avalonia.Automation.AutomationProperties.SetName(grip,T("GraphObjectDropGrip"));
        bool Matches(ForgeSceneEntity entity)
        {
            string query=(search.Text??"").Trim();
            return ContainsPaletteTerm(entity.Name,query)||ContainsPaletteTerm(entity.Id.ToString("D"),query)||
                ContainsPaletteTerm(ForgeSceneSprite2D.ReadAssetPath(entity)??"",query);
        }
        ForgeSceneEntity? Current()=>picker.SelectedItem is Choice choice?
            _scene.Entities.FirstOrDefault(e=>e.Id==choice.Id&&Matches(e)):null;
        void Update()
        {
            var entity=Current();preview.Children.Clear();
            if(entity is not null)
            {
                var card=ObjectCard(entity,compact:true);card.Name="GraphObjectSourceCard";preview.Children.Add(card);
                if(!entity.Enabled)preview.Children.Add(Label(T("GraphInspectorLinkDisabled")));
            }
            grip.IsEnabled=bind.IsEnabled=entity?.Enabled==true;
        }
        void Filter()
        {
            Guid? prior=(picker.SelectedItem as Choice)?.Id;
            var rows=_scene.Entities.Where(Matches).Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")[..8]+"]")).ToArray();
            picker.ItemsSource=rows;picker.SelectedItem=rows.FirstOrDefault(r=>r.Id==prior)??rows.FirstOrDefault();
            Update();
        }
        picker.SelectionChanged+=(_,_)=>Update();
        search.PropertyChanged+=(_,change)=>{if(change.Property==TextBox.TextProperty)Filter();};
        bind.Click+=async(_,_)=>
        {
            if(_selected is Guid target&&Current() is {Enabled:true} entity)
                await ShowObjectBindingAsync(target,entity.Id);
            else _status.Text=T("GraphObjectDropSelectNode");
        };
        (IPointer Pointer,Guid Entity,GraphDocument Source)? drag=null;
        grip.PointerPressed+=(_,e)=>
        {
            if(_saving||_quickAddPending||drag.HasValue||!e.GetCurrentPoint(grip).Properties.IsLeftButtonPressed||
                Current() is not {Enabled:true} entity)return;
            drag=(e.Pointer,entity.Id,_draft.Document);e.Pointer.Capture(grip);e.Handled=true;
        };
        grip.PointerCaptureLost+=(_,_)=>{drag=null;ClearObjectDropHover();};
        grip.PointerMoved+=(_,e)=>
        {
            if(drag is not {} pending||pending.Pointer!=e.Pointer)return;
            if(!ReferenceEquals(pending.Source,_draft.Document)||!new Rect(_scroll.Bounds.Size).Contains(e.GetPosition(_scroll)))
            {ClearObjectDropHover();return;}
            PreviewObjectDrop(e.GetPosition(_canvas),pending.Entity);
        };
        grip.PointerReleased+=async(_,e)=>
        {
            if(drag is not {} pending||pending.Pointer!=e.Pointer)return;
            var point=e.GetPosition(_canvas);var view=e.GetPosition(_scroll);
            ClearObjectDropHover();drag=null;e.Pointer.Capture(null);e.Handled=true;
            if(!ReferenceEquals(pending.Source,_draft.Document)||!new Rect(_scroll.Bounds.Size).Contains(view)||
                !new Rect(_canvas.Bounds.Size).Contains(point)||!_canvas.IsEffectivelyVisible)return;
            if(VariableDropTarget(point) is Guid node)await ShowObjectBindingAsync(node,pending.Entity);
            else _status.Text=T("GraphObjectDropSelectNode");
        };
        var row=new Grid{ColumnDefinitions=new("*,Auto"),ColumnSpacing=4,Children={picker,grip}};Grid.SetColumn(grip,1);
        var body=new StackPanel{Spacing=5,Children={Label(T("GraphObjectDropHelp")),search,row,preview,bind}};
        var expander=new Expander{Name="GraphObjectSourcePanel",Header=T("GraphObjectDropTitle"),Content=body,
            HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Stretch};
        expander.PropertyChanged+=(_,change)=>{if(change.Property==Expander.IsExpandedProperty&&expander.IsExpanded)Filter();};
        return expander;
    }

    private void ClearObjectDropHover()
    {
        if(_objectDropOverlay is {} overlay)_canvas.Children.Remove(overlay);
        _objectDropOverlay=null;_objectDropHover=null;
    }

    /// <summary>Preview compatible authored fields on the topmost actual card; red means no field can receive this UUID.</summary>
    private void PreviewObjectDrop(Point point,Guid entity)
    {
        if(VariableDropTarget(point) is not Guid id||!_cards.TryGetValue(id,out var card))
        {ClearObjectDropHover();return;}
        if(_objectDropHover is {} hover&&hover.Node==id&&hover.Entity==entity)return;
        ClearObjectDropHover();
        var slots=_draft.ObjectTargetSlots(id,entity);
        var name=_scene.Entities.FirstOrDefault(e=>e.Id==entity)?.Name??T("GraphMissing");
        var overlay=new Border{Name="GraphObjectDropPreview",IsHitTestVisible=false,Width=card.Width,Height=card.Height,
            Background=Brush.Parse(slots.Length==0?"#B8762E38":"#B817594C"),
            Child=new TextBlock{Text=name+"\n"+(slots.Length==0?T("GraphObjectDropIncompatible"):string.Join(" / ",slots.Select(s=>s.Caption))),
                TextWrapping=TextWrapping.Wrap,FontSize=11,Foreground=Brushes.White,VerticalAlignment=VerticalAlignment.Center,
                TextAlignment=TextAlignment.Center,Margin=new Thickness(4)}};
        Canvas.SetLeft(overlay,Canvas.GetLeft(card));Canvas.SetTop(overlay,Canvas.GetTop(card));
        _canvas.Children.Add(overlay);_objectDropOverlay=overlay;_objectDropHover=(id,entity);
    }

    /// <summary>Drag and keyboard/menu routes share a reviewed exact object and field, with no pending edits before Apply.</summary>
    private async Task ShowObjectBindingAsync(Guid nodeId,Guid? dragged=null)
    {
        if(_saving||_quickAddPending||_draft.Find(nodeId) is not {} node)return;
        var source=_draft.Document;
        if(!SceneGraphDraft.SupportsObjectTargetDrop(node.NodeTypeId))
        {_status.Text=T("GraphObjectDropIncompatible");return;}
        var entities=_scene.Entities.Where(e=>e.Enabled&&(!dragged.HasValue||e.Id==dragged.Value)&&
            _draft.ObjectTargetSlots(nodeId,e.Id).Length>0).ToArray();
        if(entities.Length==0){_status.Text=T("GraphObjectDropIncompatible");return;}
        var choices=entities.Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")[..8]+"]")).ToArray();
        _quickAddPending=true;
        try
        {
            var dialog=new Window{Name="GraphObjectBindingWindow",Title=T("GraphObjectDropTitle"),Width=600,Height=500,MinWidth=440,MinHeight=400,
                WindowStartupLocation=WindowStartupLocation.CenterOwner};
            var picker=new ComboBox{Name="GraphObjectBindingObject",ItemsSource=choices,SelectedIndex=0,IsEnabled=!dragged.HasValue,
                HorizontalAlignment=HorizontalAlignment.Stretch};
            var fields=new ListBox{Name="GraphObjectBindingSlots"};
            var details=new StackPanel{Spacing=5};
            var apply=new Button{Name="GraphObjectBindingApply",Content=T("GraphApply"),IsEnabled=false};apply.Classes.Add("primary");
            var cancel=new Button{Name="GraphObjectBindingCancel",Content=T("Cancel"),IsCancel=true};
            bool Current()=>!_saving&&ReferenceEquals(source,_draft.Document)&&ReferenceEquals(node,_draft.Find(nodeId));
            (Guid Entity,SceneGraphDraft.ObjectTargetSlot Slot)? Read()
            {
                if(!Current()||picker.SelectedItem is not Choice choice||fields.SelectedItem is not SceneGraphDraft.ObjectTargetSlot slot||
                    !_draft.ObjectTargetSlots(nodeId,choice.Id).Contains(slot))return null;
                return (choice.Id,slot);
            }
            void Review()
            {
                details.Children.Clear();var selected=Read();apply.IsEnabled=selected.HasValue;
                if(selected is not {} binding){details.Children.Add(Label(T("GraphObjectDropIncompatible")));return;}
                var entity=entities.Single(e=>e.Id==binding.Entity);
                details.Children.Add(Label(binding.Slot.Caption+" · "+ObjectTargetCaption(node,binding.Slot.Field)+" →"));
                var card=ObjectCard(entity,compact:true);card.Name="GraphObjectBindingCard";details.Children.Add(card);
                details.Children.Add(Label(entity.Id.ToString("D")));
            }
            void RefreshSlots()
            {
                string? previous=(fields.SelectedItem as SceneGraphDraft.ObjectTargetSlot)?.Field;
                var rows=Current()&&picker.SelectedItem is Choice choice?_draft.ObjectTargetSlots(nodeId,choice.Id):[];
                fields.ItemsSource=rows;
                fields.SelectedItem=rows.FirstOrDefault(s=>s.Field==previous)??rows.FirstOrDefault();
                Review();
            }
            picker.SelectionChanged+=(_,_)=>RefreshSlots();fields.SelectionChanged+=(_,_)=>Review();
            cancel.Click+=(_,_)=>dialog.Close(null);
            apply.Click+=(_,_)=>{if(Read() is {} binding)dialog.Close(binding);else RefreshSlots();};
            var layout=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),RowSpacing=8};
            layout.Children.Add(new StackPanel{Spacing=5,Children={Label(NodeLabel(node.NodeTypeId)+" ["+node.Id.ToString("N")[..8]+"]",true),picker}});
            var body=new Grid{ColumnDefinitions=new("*,1.4*"),ColumnSpacing=8};
            body.Children.Add(StudioDialog.Section(T("GraphObjectDropFields"),fields));
            var right=StudioDialog.Section(T("GraphTargetChoose"),new ScrollViewer{Content=details});Grid.SetColumn(right,1);body.Children.Add(right);
            Grid.SetRow(body,1);layout.Children.Add(body);
            var footer=new StackPanel{Orientation=Orientation.Horizontal,HorizontalAlignment=HorizontalAlignment.Right,Spacing=8,Children={cancel,apply}};
            Grid.SetRow(footer,2);layout.Children.Add(footer);dialog.Content=layout;RefreshSlots();
            var result=await dialog.ShowDialog<(Guid Entity,SceneGraphDraft.ObjectTargetSlot Slot)?>(this);
            if(result is not {} reviewed)return;
            if(!Current()){_status.Text=T("GraphObjectDropStale");return;}
            TryEdit(()=>{
                bool changed=_draft.BindObjectTarget(source,nodeId,reviewed.Entity,reviewed.Slot);
                if(changed){_selected=nodeId;_groupNodes.Clear();Refresh();FocusNode(nodeId);}
                _status.Text=T(changed?"GraphObjectDropDone":"GraphObjectDropUnchanged");
            });
        }
        finally{_quickAddPending=false;}
    }
}
