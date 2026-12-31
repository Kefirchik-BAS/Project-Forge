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
    private PickupChoice[] _visible=[];
    private readonly HashSet<Guid> _selected=[];
    private readonly TextBlock _count;
    private bool _filtering;
    internal event Action? Changed;

    internal CollectibleGroupRecipePanel(ForgeSceneManifest scene,GraphDocument graph,string controlPrefix="GraphCollectibleGroup")
    {
        string L(string key)=>EditorLocalization.Get(key);
        Spacing=6;IsVisible=false;
        _eligible=CollectibleGroupSettings.AvailableEntities(scene,graph).Select(e=>new PickupChoice(e.Id,PortalRepairWindow.Destination.Safe(e.Name)+" · "+e.Id.ToString("D"))).ToArray();
        _visible=_eligible;
        _items=new ListBox{Name=controlPrefix+"Items",ItemsSource=_eligible,SelectionMode=SelectionMode.Multiple,Height=190,
            ItemTemplate=new Avalonia.Controls.Templates.FuncDataTemplate<PickupChoice>((item,_)=>item is null?null:new TextBlock{Text=item.Label,TextWrapping=TextWrapping.Wrap})};
        var search=new TextBox{Name=controlPrefix+"Search",PlaceholderText=L("StudioIdentitySearchHint"),MaxLength=180};
        _count=new TextBlock{Name=controlPrefix+"SearchCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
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
        Children.Add(new TextBlock{Text=L("GraphCollectibleGroupChoose"),TextWrapping=TextWrapping.Wrap});Children.Add(search);Children.Add(_items);Children.Add(_count);Children.Add(actions);
        Children.Add(new TextBlock{Text=L("ScriptCollectibleCounter")});Children.Add(_key);Children.Add(suggestions);
        Children.Add(new TextBlock{Text=L("GraphCollectibleGroupPerItem")});Children.Add(_quantity);
        Children.Add(new TextBlock{Text=L("ScriptInteractionPrefix")});Children.Add(_prefix);Children.Add(_preview);
        Children.Add(new TextBlock{Text=L(controlPrefix=="GraphCollectibleGroup"?"GraphCollectibleGroupHelp":"GraphCollectionObjectiveGroupHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        void ShowSelection()
        {
            bool wasFiltering=_filtering;_filtering=true;
            try{_items.SelectedItems!.Clear();foreach(var item in _visible.Where(item=>_selected.Contains(item.Id)))_items.SelectedItems!.Add(item);}
            finally{_filtering=wasFiltering;}
        }
        void RefreshActions()
        {
            string query=search.Text?.Trim()??"";
            int total=_selected.Count+_visible.Count(item=>!_selected.Contains(item.Id));
            all.Content=L(query.Length==0?"GraphCollectibleGroupAll":"RecipeGroupAllVisible");all.IsEnabled=_visible.Length>0&&total>=(query.Length==0?2:1)&&total<=CollectibleGroupSettings.MaximumItems;
            clear.Content=L(query.Length==0?"GraphCollectibleGroupClear":"RecipeGroupClearAll");
            clear.IsEnabled=_selected.Count>0;
        }
        search.TextChanged+=(_,_)=>{
            string query=search.Text?.Trim()??"";
            _visible=_eligible.Where(item=>item.Label.Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
            _filtering=true;try{_items.ItemsSource=_visible;ShowSelection();}finally{_filtering=false;}RefreshActions();Update();
        };
        all.Click+=(_,_)=>{
            if(!all.IsEnabled)return;
            foreach(var item in _visible)_selected.Add(item.Id);ShowSelection();RefreshActions();Update();
        };
        clear.Click+=(_,_)=>{_selected.Clear();ShowSelection();RefreshActions();Update();};
        suggestions.SelectionChanged+=(_,_)=>{if(suggestions.SelectedItem is string key)_key.Text=key;};
        _items.SelectionChanged+=(_,_)=>{if(_filtering)return;_selected.ExceptWith(_visible.Select(item=>item.Id));_selected.UnionWith(_items.SelectedItems!.OfType<PickupChoice>().Select(item=>item.Id));RefreshActions();Update();};_key.TextChanged+=(_,_)=>Update();_quantity.TextChanged+=(_,_)=>Update();_prefix.TextChanged+=(_,_)=>Update();
        RefreshActions();Update();
    }

    /// <summary>Return only a fully valid snapshot; preserve authored scene ordering deterministically.</summary>
    internal CollectibleGroupSettings? Read()
    {
        if(!int.TryParse(_quantity.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount))return null;
        var selected=_selected;
        var options=new CollectibleGroupSettings(_eligible.Where(item=>selected.Contains(item.Id)).Select(item=>item.Id).ToArray(),
            new(_key.Text??"",amount,_prefix.Text??""));
        return options.IsValid?options:null;
    }

    internal string Error()=>_eligible.Length<2?"GraphCollectibleGroupUnavailable":"GraphCollectibleGroupInvalid";

    private void Update()
    {
        // The selection model is the full UUID set, not just the current ListBox projection.
        var selected=_selected;
        _count.Text=EditorLocalization.Format("RecipeGroupSelected",selected.Count,_visible.Count(item=>selected.Contains(item.Id)),_visible.Length,_eligible.Length);
        var selectedLabels=_eligible.Where(item=>selected.Contains(item.Id)).Select(item=>item.Label);
        string guidance=_eligible.Length<2?EditorLocalization.Get("GraphCollectibleGroupUnavailable"):
            selected.Count<2?EditorLocalization.Get("RecipeNeedTwoPickups"):
            selected.Count>CollectibleGroupSettings.MaximumItems?EditorLocalization.Get("GraphCollectibleGroupInvalid"):
            !CollectibleScriptSettings.IsCounterKey(_key.Text)?EditorLocalization.Get("RecipeInvalidSharedKey"):
            !int.TryParse(_quantity.Text,NumberStyles.Integer,CultureInfo.InvariantCulture,out int amount)||amount is <1 or >100?EditorLocalization.Get("RecipePickupAmountRange"):
            string.IsNullOrWhiteSpace(_prefix.Text)?EditorLocalization.Get("RecipeMissingCaption"):EditorLocalization.Get("GraphCollectibleGroupInvalid");
        _preview.Text=Read() is {} options?EditorLocalization.Format("GraphCollectibleGroupPreview",options.Entities.Length,options.Item.Amount,options.Entities.Length*options.Item.Amount,options.Item.CounterKey)+"\n"+string.Join("\n",selectedLabels):
            EditorLocalization.Format("GraphCollectibleGroupSelected",selected.Count)+"\n"+guidance+
            (selected.Count>0?"\n"+string.Join("\n",selectedLabels):"");
        Changed?.Invoke();
    }
}
