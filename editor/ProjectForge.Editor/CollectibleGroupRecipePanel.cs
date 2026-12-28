using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Explicit multi-selection and total preview, with no scene or graph mutation before Apply.</summary>
internal sealed class CollectibleGroupRecipePanel:StackPanel
{
    private sealed record PickupChoice(Guid Id,string Label){public override string ToString()=>Label;}
    private readonly ListBox _items;
    private readonly TextBox _key,_quantity,_prefix;
    private readonly TextBlock _preview;
    private readonly PickupChoice[] _eligible;
    internal event Action? Changed;

    internal CollectibleGroupRecipePanel(ForgeSceneManifest scene,GraphDocument graph,string controlPrefix="GraphCollectibleGroup")
    {
        string L(string key)=>EditorLocalization.Get(key);
        Spacing=6;IsVisible=false;
        _eligible=CollectibleGroupSettings.AvailableEntities(scene,graph).Select(e=>new PickupChoice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        _items=new ListBox{Name=controlPrefix+"Items",ItemsSource=_eligible,SelectionMode=SelectionMode.Multiple,Height=190};
        _key=new TextBox{Name=controlPrefix+"Key",Text=CollectibleScriptSettings.Default.CounterKey,MaxLength=GraphSessionState.MaxKeyLength};
        _quantity=new TextBox{Name=controlPrefix+"Amount",Text="1",MaxLength=3};
        _prefix=new TextBox{Name=controlPrefix+"Prefix",Text=CollectibleScriptSettings.Default.Prefix,MaxLength=160};
        var suggestions=new ComboBox{Name=controlPrefix+"Suggestions",HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=L("ScriptCollectibleSuggestions"),
            ItemsSource=SceneSessionKeyCatalog.Collect(graph,SceneHud.Read(scene),scene.Entities).Select(k=>k.Key).Where(CollectibleScriptSettings.IsCounterKey).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray()};
        suggestions.IsVisible=suggestions.Items.Count!=0;
        var all=new Button{Name=controlPrefix+"SelectAll",Content=L("GraphCollectibleGroupAll"),IsEnabled=_eligible.Length is >=2 and <=CollectibleGroupSettings.MaximumItems};
        var clear=new Button{Name=controlPrefix+"Clear",Content=L("GraphCollectibleGroupClear")};
        var actions=new WrapPanel{Orientation=Orientation.Horizontal,Children={all,clear}};all.Margin=new Thickness(0,0,8,2);
        _preview=new TextBlock{Name=controlPrefix+"Preview",TextWrapping=TextWrapping.Wrap,Opacity=.9};
        Children.Add(new TextBlock{Text=L("GraphCollectibleGroupChoose"),TextWrapping=TextWrapping.Wrap});Children.Add(_items);Children.Add(actions);
        Children.Add(new TextBlock{Text=L("ScriptCollectibleCounter")});Children.Add(_key);Children.Add(suggestions);
        Children.Add(new TextBlock{Text=L("GraphCollectibleGroupPerItem")});Children.Add(_quantity);
        Children.Add(new TextBlock{Text=L("ScriptInteractionPrefix")});Children.Add(_prefix);Children.Add(_preview);
        Children.Add(new TextBlock{Text=L(controlPrefix=="GraphCollectibleGroup"?"GraphCollectibleGroupHelp":"GraphCollectionObjectiveGroupHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        all.Click+=(_,_)=>{_items.SelectedItems!.Clear();foreach(var item in _eligible)_items.SelectedItems!.Add(item);};
        clear.Click+=(_,_)=>_items.SelectedItems!.Clear();
        suggestions.SelectionChanged+=(_,_)=>{if(suggestions.SelectedItem is string key)_key.Text=key;};
        _items.SelectionChanged+=(_,_)=>Update();_key.TextChanged+=(_,_)=>Update();_quantity.TextChanged+=(_,_)=>Update();_prefix.TextChanged+=(_,_)=>Update();
        Update();
    }

    /// <summary>Return only a fully valid snapshot; preserve authored scene ordering deterministically.</summary>
    internal CollectibleGroupSettings? Read()
    {
        if(!int.TryParse(_quantity.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount))return null;
        var selected=_items.SelectedItems!.OfType<PickupChoice>().Select(item=>item.Id).ToHashSet();
        var options=new CollectibleGroupSettings(_eligible.Where(item=>selected.Contains(item.Id)).Select(item=>item.Id).ToArray(),
            new(_key.Text??"",amount,_prefix.Text??""));
        return options.IsValid?options:null;
    }

    internal string Error()=>_eligible.Length<2?"GraphCollectibleGroupUnavailable":"GraphCollectibleGroupInvalid";

    private void Update()
    {
        var selected=_items.SelectedItems!.OfType<PickupChoice>().Select(item=>item.Id).ToHashSet();
        var selectedLabels=_eligible.Where(item=>selected.Contains(item.Id)).Select(item=>item.Label);
        _preview.Text=Read() is {} options?EditorLocalization.Format("GraphCollectibleGroupPreview",options.Entities.Length,options.Item.Amount,options.Entities.Length*options.Item.Amount,options.Item.CounterKey)+"\n"+string.Join("\n",selectedLabels):
            EditorLocalization.Format("GraphCollectibleGroupSelected",selected.Count)+
            (selected.Count>CollectibleGroupSettings.MaximumItems?"\n"+EditorLocalization.Get("GraphCollectibleGroupInvalid"):selected.Count>0?"\n"+string.Join("\n",selectedLabels):"");
        Changed?.Invoke();
    }
}
