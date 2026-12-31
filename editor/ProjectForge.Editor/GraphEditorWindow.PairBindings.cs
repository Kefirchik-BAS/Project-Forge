using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Capture bounded display names; slots always retain their original exact identity.</summary>
    private Dictionary<Guid,string> ScriptPairCaptions()=>_scene.Entities.ToDictionary(e=>e.Id,
        e=>GraphNodeNotes.Preview(e.Name,120) is {Length:>0} name&&!name.Any(char.IsControl)?name:e.Id.ToString("D"));

    /// <summary>Each symbolic participant is assigned once and reviewed visually before attachment.</summary>
    private Dictionary<Guid,ComboBox> PairBindingRows(StackPanel panel,GraphObjectScriptPairBindings.Slot[] slots,ForgeSceneEntity owner,Action changed,string namePrefix="ObjectScript")
    {
        var fields=new Dictionary<Guid,ComboBox>();
        if(slots.Length==0)return fields;
        panel.Children.Add(Label(T("ObjPairBindings"),true));
        foreach(var slot in slots)
        {
            panel.Children.Add(Label(slot.Caption+" ["+slot.Source.ToString("N")[..8]+"] · "+
                string.Join(" / ",slot.Uses.Select(u=>NodeLabel(u.Type)+" ("+
                    T(GraphNodeTypes.IsSensorEvent(u.Type)?u.OwnerFirst?"RulePairOwnerSensor":"RulePairOwnerVisitor":"RulePairOwnerBody")+")"))));
            var choices=_draft.ObjectPairBindingChoices(owner.Id,slot).Select(id=>_scene.Entities.Single(e=>e.Id==id))
                .OrderBy(e=>e.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Id)
                .Select(e=>new Choice(e.Id,e.Name+" ["+e.Id.ToString("N")[..8]+"]")).ToArray();
            var pick=new ComboBox{Name=namePrefix+"Pair"+fields.Count,HorizontalAlignment=HorizontalAlignment.Stretch,
                PlaceholderText=T("RulePairChoose"),ItemsSource=choices,SelectedIndex=-1};
            var search=new TextBox{Name=namePrefix+"PairSearch"+fields.Count,PlaceholderText=T("RulePairSearch"),MaxLength=100};
            panel.Children.Add(search);panel.Children.Add(pick);
            var preview=new StackPanel{Spacing=3};panel.Children.Add(preview);
            pick.SelectionChanged+=(_,_)=>{
                preview.Children.Clear();
                if(pick.SelectedItem is Choice selected)
                {
                    preview.Children.Add(ObjectCard(_scene.Entities.Single(e=>e.Id==selected.Id)));
                    preview.Children.Add(Label(selected.Id.ToString("D")));
                }
                changed();
            };
            search.TextChanged+=(_,_)=>{
                var keep=(pick.SelectedItem as Choice)?.Id;
                string query=(search.Text??"").Trim();
                var matches=choices.Where(c=>c.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)||
                    c.Id.ToString().Contains(query,StringComparison.OrdinalIgnoreCase)).ToArray();
                pick.ItemsSource=matches;
                pick.SelectedIndex=keep.HasValue?Array.FindIndex(matches,c=>c.Id==keep):-1;
                changed();
            };
            fields.Add(slot.Source,pick);
        }
        return fields;
    }

    /// <summary>Read all selected exact UUIDs, never defaults based on name or source identity.</summary>
    private static Dictionary<Guid,Guid> ReadPairBindingRows(Dictionary<Guid,ComboBox> fields)
        =>fields.ToDictionary(p=>p.Key,p=>p.Value.SelectedItem is Choice choice?choice.Id:
            throw new InvalidOperationException(T("ObjPairBindingInvalid")));
}
