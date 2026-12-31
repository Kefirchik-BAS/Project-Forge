using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One draft for exact registered input labels; preview is text only and Apply is a single scene edit.</summary>
internal sealed class GameInputLabelsWindow : Window
{
    private readonly GameInputBinding[] _bindings;
    private readonly GameInputLabel[] _original;
    private readonly TextBox[] _fields;
    private readonly TextBlock _preview=new(){Name="GameInputLabelsPreview",TextWrapping=TextWrapping.Wrap};
    private readonly Button _apply=new(){Name="GameInputLabelsApply"};
    private bool _initialized;

    internal GameInputLabelsWindow(ForgeSceneManifest scene,GraphDocument graph)
    {
        _bindings=GameInputLabels.Bindings(graph);_original=GameInputLabels.Read(scene);
        var existing=GameInputLabels.Resolve(scene,graph).ToDictionary(label=>label.Binding,label=>label.Text);
        if(!GraphEventOwnership.TryRead(graph,out var owners))owners.Clear();
        string L(string key)=>EditorLocalization.Get(key);
        Title=L("GameInputLabelsTitle");Width=970;Height=615;MinWidth=650;MinHeight=400;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var grid=new Grid{Margin=new Thickness(12),RowDefinitions=new("Auto,*,Auto"),ColumnDefinitions=new("*,6,*"),RowSpacing=8,ColumnSpacing=5};
        var header=StudioAssetCatalog.Surface(new StackPanel{Spacing=5,Children={
            new TextBlock{Text=EditorLocalization.Format("GameAuthorScene",scene.Name,scene.SceneId),FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},
            new TextBlock{Text=L("GameInputLabelsHelp"),TextWrapping=TextWrapping.Wrap}}});
        Grid.SetColumnSpan(header,3);grid.Children.Add(header);
        var search=new TextBox{Name="GameInputLabelsSearch",PlaceholderText=L("GameInputLabelsSearchHint"),MaxLength=200};
        var filter=new ComboBox{Name="GameInputLabelsFilter",HorizontalAlignment=HorizontalAlignment.Stretch,ItemsSource=new[]{
            L("PrefabReviewAll"),L("GraphKeyDown"),L("GraphKeyUp"),L("GameInputLabelsFilled"),L("GameInputLabelsMissing")},SelectedIndex=0};
        var count=new TextBlock{Name="GameInputLabelsCount",FontSize=11,TextWrapping=TextWrapping.Wrap};
        var rows=new StackPanel{Spacing=6};
        _fields=new TextBox[_bindings.Length];
        var cards=new (Control Card,string Search)[_bindings.Length];
        for(int i=0;i<_bindings.Length;i++)
        {
            var binding=_bindings[i];
            var field=new TextBox{Name="GameInputLabel"+i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Text=existing.GetValueOrDefault(binding)??"",MaxLength=GameInputLabels.MaximumText,PlaceholderText=L("GameInputLabelsEmpty")};
            _fields[i]=field;
            string caption=L(binding.Pressed?"GraphKeyDown":"GraphKeyUp")+" · "+GraphEditorWindow.KeyLabel(binding.Key);
            string ownerIdentity="";
            if(owners.TryGetValue(binding.EntryId,out var owner))
            {
                ownerIdentity=owner.ToString("D");
                caption+=" · "+(scene.Entities.FirstOrDefault(e=>e.Id==owner)?.Name??L("ObjUnavailable"))+" ["+owner.ToString("N")[..8]+"]";
            }
            var identity=new SelectableTextBlock{Text=binding.EntryId.ToString("D"),FontSize=10,Opacity=.8,TextWrapping=TextWrapping.Wrap};
            ToolTip.SetTip(identity,binding.EventId.ToString("D"));
            var card=StudioAssetCatalog.Surface(new StackPanel{Spacing=4,Children={new TextBlock{
                Text=caption,FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap},identity,field}});
            cards[i]=(card,caption+" "+binding.Key+" "+ownerIdentity+" "+binding.EntryId.ToString("D")+" "+binding.EventId.ToString("D"));rows.Children.Add(card);
        }
        var board=new Grid{RowDefinitions=new("Auto,Auto,*,Auto"),RowSpacing=5,Children={search}};
        Grid.SetRow(filter,1);board.Children.Add(filter);
        var scroll=new ScrollViewer{Content=rows};Grid.SetRow(scroll,2);board.Children.Add(scroll);Grid.SetRow(count,3);board.Children.Add(count);
        var form=StudioDialog.Section(L("GameAuthorFields"),board);Grid.SetRow(form,1);grid.Children.Add(form);
        StudioDialog.Divider(grid,1,1,"GameInputLabelsReviewDivider");
        var preview=new StackPanel{Spacing=8,Children={new TextBlock{Text=L("GameInputLabelsFilterHelp"),TextWrapping=TextWrapping.Wrap,FontSize=11},
            StudioAssetCatalog.Surface(_preview)}};
        if(_original.Length!=existing.Count)preview.Children.Insert(0,new TextBlock{Text=L("GameInputLabelsStale"),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap});
        var review=StudioDialog.Section(L("GameInputLabelsPreviewTitle"),new ScrollViewer{Content=preview});Grid.SetRow(review,1);Grid.SetColumn(review,2);grid.Children.Add(review);
        _apply.Content=L("ForgeApplyShort");_apply.Classes.Add("primary");
        var cancel=new Button{Name="GameInputLabelsCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(Values() is {} labels&&_apply.IsEnabled)Close(labels);};
        var buttons=new StackPanel{Orientation=Orientation.Horizontal,Spacing=8,HorizontalAlignment=HorizontalAlignment.Right,Children={cancel,_apply}};
        Grid.SetRow(buttons,2);Grid.SetColumnSpan(buttons,3);grid.Children.Add(buttons);Content=grid;
        void Filter()
        {
            string query=search.Text?.Trim()??"";int filled=0,shown=0;
            for(int i=0;i<_bindings.Length;i++)
            {
                string value=_fields[i].Text?.Trim()??"";bool present=value.Length>0;if(present)filled++;
                bool allowed=filter.SelectedIndex switch{1=>_bindings[i].Pressed,2=>!_bindings[i].Pressed,3=>present,4=>!present,_=>true};
                cards[i].Card.IsVisible=(_fields[i].IsFocused&&cards[i].Card.IsVisible)||
                    (allowed&&(cards[i].Search+" "+value).Contains(query,StringComparison.OrdinalIgnoreCase));
                if(cards[i].Card.IsVisible)shown++;
            }
            count.Text=EditorLocalization.Format("GameInputLabelsCount",filled,_bindings.Length,shown);
        }
        foreach(var field in _fields)
        {
            field.TextChanged+=(_,_)=>{Refresh();Filter();};
            field.LostFocus+=(_,_)=>Filter();
        }
        filter.SelectionChanged+=(_,_)=>Filter();search.TextChanged+=(_,_)=>Filter();
        _initialized=true;Refresh();Filter();
    }

    private GameInputLabel[]? Values()
    {
        var result=new List<GameInputLabel>();
        for(int i=0;i<_fields.Length;i++)
        {
            string text=_fields[i].Text?.Trim()??"";
            if(text.Length==0)continue;
            if(!GameInputLabels.ValidText(text))return null;
            var binding=_bindings[i];result.Add(new(binding.EventId,binding.EntryId,binding.Kind,binding.Key,text));
        }
        return result.ToArray();
    }

    private void Refresh()
    {
        if(!_initialized)return;
        var values=Values();
        _apply.IsEnabled=values is not null&&!_original.SequenceEqual(values);
        if(values is null){_preview.Text=EditorLocalization.Get("GameInputLabelsInvalid");return;}
        string Label(IGrouping<string,GameInputBinding> bindings)
        {
            var labels=values.Where(value=>bindings.Any(binding=>value.Binding==binding)).Select(value=>value.Text).Distinct(StringComparer.Ordinal).ToArray();
            return GameControlsWindow.PlayerKeyLabel(bindings.Key)+(labels.Length==0?"":" — "+string.Join(" · ",labels));
        }
        string Group(bool pressed)
        {
            var entries=_bindings.Where(binding=>binding.Pressed==pressed).GroupBy(binding=>binding.Key).Select(Label).ToArray();
            return entries.Length==0?EditorLocalization.Get("GameControlsNone"):string.Join(", ",entries);
        }
        _preview.Text=EditorLocalization.Format("GameControlsPress",Group(true))+"\n"+EditorLocalization.Format("GameControlsRelease",Group(false));
    }
}
