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
        Title=L("GameInputLabelsTitle");Width=660;Height=570;MinWidth=420;MinHeight=340;WindowStartupLocation=WindowStartupLocation.CenterOwner;
        var rows=new StackPanel{Spacing=8};
        rows.Children.Add(new TextBlock{Text=L("GameInputLabelsHelp"),TextWrapping=TextWrapping.Wrap});
        _fields=new TextBox[_bindings.Length];
        for(int i=0;i<_bindings.Length;i++)
        {
            var binding=_bindings[i];
            var field=new TextBox{Name="GameInputLabel"+i.ToString(System.Globalization.CultureInfo.InvariantCulture),
                Text=existing.GetValueOrDefault(binding)??"",MaxLength=GameInputLabels.MaximumText,PlaceholderText=L("GameInputLabelsEmpty")};
            _fields[i]=field;field.TextChanged+=(_,_)=>Refresh();
            var row=new Grid{ColumnDefinitions=new("145,*"),ColumnSpacing=8};
            string caption=EditorLocalization.Get(binding.Pressed?"GraphKeyDown":"GraphKeyUp")+" · "+GraphEditorWindow.KeyLabel(binding.Key);
            if(owners.TryGetValue(binding.EntryId,out var owner))
                caption+="\n"+(scene.Entities.FirstOrDefault(e=>e.Id==owner)?.Name??L("ObjUnavailable"))+" ["+owner.ToString("N")[..8]+"]";
            row.Children.Add(new TextBlock{Text=caption,VerticalAlignment=VerticalAlignment.Center,TextWrapping=TextWrapping.Wrap});
            Grid.SetColumn(field,1);row.Children.Add(field);rows.Children.Add(row);
        }
        if(_original.Length!=existing.Count)rows.Children.Add(new TextBlock{Text=L("GameInputLabelsStale"),Foreground=Brushes.Gold,TextWrapping=TextWrapping.Wrap});
        rows.Children.Add(new TextBlock{Text=L("GameInputLabelsPreviewTitle"),FontWeight=FontWeight.Bold});
        rows.Children.Add(_preview);
        _apply.Content=L("ForgeApplyShort");
        var cancel=new Button{Name="GameInputLabelsCancel",Content=L("Cancel"),IsCancel=true};
        cancel.Click+=(_,_)=>Close(null);_apply.Click+=(_,_)=>{if(Values() is {} labels&&_apply.IsEnabled)Close(labels);};
        var buttons=new WrapPanel{HorizontalAlignment=HorizontalAlignment.Right};
        cancel.Margin=new Thickness(0,0,8,4);buttons.Children.Add(cancel);buttons.Children.Add(_apply);
        var layout=new DockPanel{Margin=new Thickness(16),LastChildFill=true};
        DockPanel.SetDock(buttons,Dock.Bottom);layout.Children.Add(buttons);layout.Children.Add(new ScrollViewer{Content=rows});Content=layout;
        _initialized=true;Refresh();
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
