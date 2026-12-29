using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    internal sealed record ParameterRow(Guid Id,string Caption,string Label,int Sample,int Low,int High)
    {
        internal HudBinding Source=>new(){Source=HudValueSource.GraphInt,VariableId=Id};
        public override string ToString()=>Caption;
    }

    /// <summary>Project the current scene names and saved defaults without matching variables by name.</summary>
    internal static ParameterRow[] ParameterRows(GraphDocument? graph,ForgeSceneEntity[] entities)
    {
        if(graph is null)return [];
        var owners=SceneGraphDraft.ParameterOwners(graph);
        var rows=new List<ParameterRow>();
        foreach(var variable in graph.Variables)
        {
            if(variable.DataType!="Int32" || !owners.TryGetValue(variable.Id,out var binding) ||
                entities.FirstOrDefault(e=>e.Id==binding.Entity) is not {} entity)continue;
            int value=variable.DefaultValue is {ValueKind:System.Text.Json.JsonValueKind.Number} raw &&
                raw.TryGetInt32(out int number)?number:0;
            int low=binding.Minimum??Math.Min(0,value),high=binding.Maximum??Math.Max(100,value);
            if(low>=high){low=Math.Min(0,value);high=Math.Max(100,value);}
            string caption=entity.Name+" ["+entity.Id.ToString("N")[..8]+"] · "+binding.Label+" = "+value;
            rows.Add(new(variable.Id,caption,binding.Label,value,low,high));
        }
        return rows.OrderBy(r=>r.Caption,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }

    /// <summary>Try sample values in isolation and commit only the chosen binding to the HUD draft.</summary>
    private async Task PickObjectParameterAsync(ParameterRow[] rows)
    {
        var index=_list.SelectedIndex;
        var target=index>=0 && index<Items.Length ? Items[index]:null;
        var dialog=new Window {Name="HudObjectParameters",Title=T("HudOwnPick"),Width=620,Height=550,
            MinWidth=460,MinHeight=420,WindowStartupLocation=WindowStartupLocation.CenterOwner};
        var root=new Grid {Margin=new Thickness(16),RowDefinitions=new("Auto,*,Auto"),RowSpacing=10};
        var search=new TextBox {Name="HudParameterSearch",PlaceholderText=T("HudOwnSearch")};
        var list=new ListBox {Name="HudParameterChoices"};
        var bottom=new StackPanel {Spacing=7};
        root.Children.Add(search);Grid.SetRow(list,1);root.Children.Add(list);
        Grid.SetRow(bottom,2);root.Children.Add(bottom);
        var preview=new TextBlock {Foreground=Brush.Parse("#FFC070"),FontSize=18,TextWrapping=TextWrapping.Wrap};
        var bar=new ProgressBar {Minimum=0,Maximum=1,Height=10};
        var slider=new Slider {TickFrequency=1,IsSnapToTickEnabled=true};
        var buttons=new WrapPanel();
        var text=Button("HudOwnText",()=>dialog.Close(1));
        var meter=Button("HudOwnMeter",()=>dialog.Close(2));
        var bind=Button("HudOwnBind",()=>dialog.Close(3));
        bind.IsVisible=target is not null and not HudButton and not HudImage;
        ToolTip.SetTip(bind,T("HudOwnBindHint"));
        buttons.Children.Add(text);buttons.Children.Add(meter);buttons.Children.Add(bind);
        buttons.Children.Add(Button("Cancel",()=>dialog.Close(0)));
        bottom.Children.Add(preview);bottom.Children.Add(bar);bottom.Children.Add(slider);
        bottom.Children.Add(new TextBlock {Text=T("HudOwnSample"),TextWrapping=TextWrapping.Wrap});
        bottom.Children.Add(buttons);dialog.Content=root;
        void Render()
        {
            if(list.SelectedItem is not ParameterRow row)return;
            int sample=(int)Math.Round(slider.Value);
            preview.Text=row.Label+"  "+sample+"    ["+row.Low+" … "+row.High+"]";
            bar.Value=((double)sample-row.Low)/((double)row.High-row.Low);
        }
        void SelectRow()
        {
            bool valid=list.SelectedItem is ParameterRow;
            text.IsEnabled=valid && _draft.Texts.Length<HudLayout.MaxTexts;
            meter.IsEnabled=valid && _draft.Meters.Length<HudLayout.MaxMeters;
            bind.IsEnabled=valid;
            slider.IsVisible=bar.IsVisible=valid;
            if(list.SelectedItem is not ParameterRow row){preview.Text=T("HudOwnEmpty");return;}
            if(row.Low>=slider.Maximum)slider.Maximum=row.High;
            slider.Minimum=row.Low;slider.Maximum=row.High;
            slider.Value=Math.Clamp(row.Sample,row.Low,row.High);Render();
        }
        void Filter()
        {
            var id=(list.SelectedItem as ParameterRow)?.Id??target?.Binding?.VariableId;
            var terms=(search.Text??"").Split(' ',StringSplitOptions.RemoveEmptyEntries);
            var results=rows.Where(r=>terms.All(t=>r.Caption.Contains(t,StringComparison.CurrentCultureIgnoreCase))).ToArray();
            list.ItemsSource=results;
            list.SelectedIndex=results.Length==0?-1:Math.Max(0,Array.FindIndex(results,r=>r.Id==id));
            SelectRow();
        }
        slider.PropertyChanged+=(_,e)=>{if(e.Property==Slider.ValueProperty)Render();};
        list.SelectionChanged+=(_,_)=>SelectRow();
        search.TextChanged+=(_,_)=>Filter();
        Filter();
        int choice=await dialog.ShowDialog<int>(this);
        if(choice==0 || list.SelectedItem is not ParameterRow selected || !IsVisible)return;
        if(choice==1)AddBoundText(selected);
        else if(choice==2)AddBoundMeter(selected);
        else if(choice==3 && target is not null && _list.SelectedIndex==index)
        {
            var previous=_binding.SelectedIndex;
            string? oldLow=_minimum.Text,oldHigh=_maximum.Text,oldKey=_sessionKey.Text;
            int slot=Array.FindIndex(_bindings,x=>x.Binding==selected.Source);
            if(slot<0)return;
            _binding.SelectedIndex=slot;
            if(target is HudMeter)
            {
                _minimum.Text=selected.Low.ToString();
                _maximum.Text=selected.High.ToString();
            }
            if(!Apply())
            {
                _binding.SelectedIndex=previous;
                _sessionKey.Text=oldKey;_minimum.Text=oldLow;_maximum.Text=oldHigh;
            }
        }
    }
}
