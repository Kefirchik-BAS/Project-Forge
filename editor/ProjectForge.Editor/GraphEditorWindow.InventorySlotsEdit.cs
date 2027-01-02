using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _inventorySlotsEditing;

    /// <summary>Offer the specialized command only on nodes belonging to a recognized inventory, not on the crowded main toolbar.</summary>
    private void InstallInventorySlotsEditMenu(GraphNode node,ContextMenu menu)
    {
        if(!_draft.InventorySlotsEdits(_scene).Any(e=>e.Nodes.Contains(node.Id)&&e.Slots.Any(s=>s.Initial.Action!=InventorySlotAction.None)))return;
        var item=new MenuItem{Header=T("InventorySlotsEditTitle"),Name="GraphInventorySlotsEditMenu"};
        item.Click+=(_,_)=>{_groupNodes.Clear();_selected=node.Id;OpenInventorySlotsEdit();};
        menu.Items.Add(item);
    }

    /// <summary>Review the exact recognized screen without touching its HUD or project data, then apply one graph edit.</summary>
    private async void OpenInventorySlotsEdit()
    {
        if(_saving||_closePromptPending||_inventorySlotsEditing)return;
        var snapshot=_draft.Document;
        var shapes=_draft.InventorySlotsEdits(_scene).Where(e=>e.Slots.Any(s=>s.Initial.Action!=InventorySlotAction.None)).ToArray();
        if(shapes.Length==0){_status.Text=T("InventorySlotsEditUnavailable");return;}
        Guid? preferred=_selected is Guid id?shapes.SingleOrDefault(e=>e.Nodes.Contains(id))?.Entry:null;
        _inventorySlotsEditing=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var defaults=(_project.SessionDefaults??[]).ToDictionary(v=>v.Key,v=>v.Value,StringComparer.Ordinal);
            var result=await new InventorySlotsEditWindow(shapes,preferred,defaults).ShowDialog<InventorySlotsEditWindow.Result?>(this);
            if(result is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var source=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||source?.Digest!=_digest){_status.Text=T("InventorySlotsEditUnavailable");return;}
            TryEdit(()=>{
                if(!_draft.EditInventorySlots(_scene,result.Edit,result.Values)){_status.Text=T("InventorySlotsEditNoChange");return;}
                if(_selected is not Guid selected||!result.Edit.Nodes.Contains(selected))_selected=result.Edit.Entry;
                _armed=null;Refresh();if(_selected is Guid focus)FocusNode(focus);
                _status.Text=T("InventorySlotsEditApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_inventorySlotsEditing=false;}
    }
}

/// <summary>Configure exact existing slot action amounts with a local, editable test balance and health preview.</summary>
internal sealed class InventorySlotsEditWindow:Window
{
    internal sealed record Result(InventorySlotsEdit Edit,InventorySlotBalance[] Values);
    private sealed record Choice(InventorySlotsEdit Edit){public override string ToString()=>Edit.Screen+" · "+Edit.Entry.ToString("N")[..8];}
    private sealed record Row(InventorySlotEditRow Slot,TextBox Cost,TextBox Heal,TextBox Balance,TextBox Health,TextBox Increase,TextBox EffectBalance,TextBlock Preview);
    internal InventorySlotsEditWindow(InventorySlotsEdit[] shapes,Guid? preferred,IReadOnlyDictionary<string,int> defaults)
    {
        string L(string key)=>EditorLocalization.Get(key);
        string F(string key,params object[] args)=>EditorLocalization.Format(key,args);
        static TextBlock Caption(string s)=>new(){Text=s,TextWrapping=TextWrapping.Wrap};
        static StackPanel Field(string title,Control control)=>new(){Spacing=3,Children={Caption(title),control}};
        static TextBox Entry(string name,int value,int max)=>new(){Name=name,Text=value.ToString(System.Globalization.CultureInfo.InvariantCulture),MaxLength=max,MinHeight=32};
        static bool Number(TextBox field,out int value)=>int.TryParse(field.Text,System.Globalization.NumberStyles.Integer,System.Globalization.CultureInfo.InvariantCulture,out value);
        Name="InventorySlotsEditWindow";Title=L("InventorySlotsEditTitle");Width=850;Height=690;MinWidth=650;MinHeight=450;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var choices=shapes.Select(e=>new Choice(e)).ToArray();
        var picker=new ComboBox{Name="InventorySlotsEditScreen",ItemsSource=choices,SelectedIndex=preferred is Guid id?
            Array.FindIndex(choices,c=>c.Edit.Entry==id):choices.Length==1?0:-1,HorizontalAlignment=HorizontalAlignment.Stretch};
        var cards=new StackPanel{Spacing=8};var rows=new List<Row>();
        var status=Caption("");status.Name="InventorySlotsEditStatus";
        var apply=new Button{Name="InventorySlotsEditApply",Content=L("InventorySlotsEditApply")};apply.Classes.Add("primary");
        var cancel=new Button{Name="InventorySlotsEditCancel",Content=L("Cancel")};
        var body=new StackPanel{Spacing=8,Children={Caption(L("InventorySlotsEditHelp")+(shapes.Any(shape=>shape.Slots.Any(slot=>slot.Initial.Action==InventorySlotAction.GrantShared))?" "+InventorySlotEffectText.EditHelp:"")),Field(L("InventorySlotsScreen"),picker),cards}};
        var dock=new DockPanel{Margin=new Thickness(14),LastChildFill=true};
        var footer=new StackPanel{Spacing=6,Children={status,new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,apply}}}};
        DockPanel.SetDock(footer,Dock.Bottom);dock.Children.Add(footer);dock.Children.Add(new ScrollViewer{Content=body});Content=dock;

        InventorySlotBalance[] Values()=>rows.Select(r=>new InventorySlotBalance(
            Number(r.Cost,out int cost)?cost:-1,Number(r.Heal,out int heal)?heal:-1,Number(r.Increase,out int increase)?increase:-1)).ToArray();
        void Refresh()
        {
            var edit=(picker.SelectedItem as Choice)?.Edit;var values=Values();
            bool valid=edit is not null&&edit.Accepts(values);apply.IsEnabled=valid;
            status.Text=valid?L("InventorySlotsEditReady"):edit is null?L("InventorySlotsEditChoose"):L("InventorySlotsUnavailable");
            for(int i=0;i<rows.Count;i++)
            {
                var row=rows[i];var spec=row.Slot.Initial with{Cost=values[i].Cost,Healing=values[i].Healing,EffectAmount=values[i].EffectAmount};
                if(!spec.IsValid||!Number(row.Balance,out int amount)||amount<0||!Number(row.Health,out int health)||health is <0 or >100)
                {row.Preview.Text=L("InventorySlotsEditInvalidPreview");continue;}
                if(spec.Action==InventorySlotAction.GrantShared)
                {
                    if(!Number(row.EffectBalance,out int effectValue)){row.Preview.Text=L("InventorySlotsEditInvalidPreview");continue;}
                    row.Preview.Text=spec.Description+"\n"+(amount<spec.Cost?F("InventorySlotInsufficient",spec.Name,spec.Cost):
                        effectValue<0||effectValue>int.MaxValue-spec.EffectAmount?InventorySlotEffectText.Blocked(spec.EffectKey!):
                        InventorySlotEffectText.Preview(amount,amount-spec.Cost,spec.EffectKey!,effectValue,effectValue+spec.EffectAmount));
                    continue;
                }
                row.Preview.Text=spec.Description+"\n"+(spec.Action==InventorySlotAction.None?F("InventorySlotsEditPreview",amount,amount,health,health):
                    spec.Action==InventorySlotAction.Heal&&health==0?L("GraphConsumableNotLiving"):
                    spec.Action==InventorySlotAction.Heal&&health==100?L("GraphConsumableFullHealth"):
                    amount<spec.Cost?F("InventorySlotInsufficient",spec.Name,spec.Cost):
                    F("InventorySlotsEditPreview",amount,amount-spec.Cost,health,spec.Action==InventorySlotAction.Heal?Math.Min(100,health+spec.Healing):health));
            }
        }
        void Rebuild()
        {
            cards.Children.Clear();rows.Clear();
            if(picker.SelectedItem is Choice choice)
            {
                for(int i=0;i<choice.Edit.Slots.Length;i++)
                {
                    var r=choice.Edit.Slots[i];var spec=r.Initial;string suffix=i.ToString(System.Globalization.CultureInfo.InvariantCulture);
                    var cost=Entry("InventorySlotsEditCost"+suffix,spec.Cost,7);cost.IsReadOnly=spec.Action==InventorySlotAction.None;
                    var heal=Entry("InventorySlotsEditHeal"+suffix,spec.Healing,3);heal.IsReadOnly=spec.Action!=InventorySlotAction.Heal;
                    var balance=Entry("InventorySlotsEditBalance"+suffix,Math.Max(0,defaults.GetValueOrDefault(spec.Key)),11);
                    var health=Entry("InventorySlotsEditHealth"+suffix,40,3);
                    var increase=Entry("InventorySlotsEditIncrease"+suffix,spec.EffectAmount,7);increase.IsReadOnly=spec.Action!=InventorySlotAction.GrantShared;
                    var effectBalance=Entry("InventorySlotsEditEffectBalance"+suffix,spec.EffectKey is string target?defaults.GetValueOrDefault(target):0,11);
                    var preview=Caption("");preview.Name="InventorySlotsEditPreview"+suffix;
                    rows.Add(new(r,cost,heal,balance,health,increase,effectBalance,preview));
                    var identity=Caption(spec.Key+" · "+Path.GetFileName(spec.Icon));
                    ToolTip.SetTip(identity,spec.Key+"\n"+spec.Icon+"\n"+r.Selector.ToString("D"));
                    var amounts=new Grid{ColumnDefinitions=new("*,*"),RowDefinitions=new("Auto,Auto"),ColumnSpacing=10,RowSpacing=6};
                    void Place(string label,Control input,int column,int row)
                    {var field=Field(label,input);Grid.SetColumn(field,column);Grid.SetRow(field,row);amounts.Children.Add(field);}
                    Place(L("InventorySlotCost"),cost,0,0);Place(L("InventorySlotHealing"),heal,1,0);
                    Place(L("InventorySlotsEditSampleBalance"),balance,0,1);Place(L("InventorySlotsEditSampleHealth"),health,1,1);
                    var fields=new StackPanel{Spacing=5,Children={new TextBlock{Text=F("InventorySlotNumber",i+1)+" · "+spec.Name,FontWeight=FontWeight.Bold},
                        identity,amounts,preview}};
                    if(spec.Action==InventorySlotAction.GrantShared)
                    {fields.Children.Insert(2,Field(InventorySlotEffectText.Amount+" · "+spec.EffectKey,increase));
                        fields.Children.Insert(3,Field(InventorySlotEffectText.Sample,effectBalance));}
                    cards.Children.Add(StudioAssetCatalog.Surface(fields));
                    foreach(var box in new[]{cost,heal,balance,health,increase,effectBalance})box.PropertyChanged+=(_,args)=>{if(args.Property==TextBox.TextProperty)Refresh();};
                }
            }
            Refresh();
        }
        picker.SelectionChanged+=(_,_)=>Rebuild();
        apply.Click+=(_,_)=>{var values=Values();if(picker.SelectedItem is Choice choice&&choice.Edit.Accepts(values))Close(new Result(choice.Edit,values));else Refresh();};
        cancel.Click+=(_,_)=>Close(null);Rebuild();
    }
}
