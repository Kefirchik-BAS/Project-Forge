using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Human captions come from the entity's exact animation library; IDs still define all choices.</summary>
    private static Dictionary<GraphObjectScriptAnimationBindings.Key,string> ScriptAnimationCaptions(ForgeSceneEntity entity)=>
        ScriptAnimationCaptions(SceneAnimationLibrary.Read(entity));

    private static Dictionary<GraphObjectScriptAnimationBindings.Key,string> ScriptAnimationCaptions(SceneAnimationLibrary? library)
    {
        var result=new Dictionary<GraphObjectScriptAnimationBindings.Key,string>();
        if(library is null)return result;
        foreach(var clip in library.Clips)
        {
            result[new("clip_id",clip.Id)]=GraphNodeNotes.Preview(clip.Name,160);
            foreach(var marker in clip.Clip.MarkerValues().OfType<AnimationFrameMarker>())
                result[new("marker_id",marker.Id)]=GraphNodeNotes.Preview(clip.Name+" · "+marker.Name,160);
        }
        return result;
    }

    /// <summary>Exact choices presented by Configure, including the non-looping completion requirement and typed captions.</summary>
    private Guid[] AvailableAnimationBindingChoices(ForgeSceneEntity target,GraphObjectScriptAnimationBindings.Slot slot,
        SceneAnimationLibrary? library,IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,string> captions)=>
        _draft.ObjectAnimationBindingChoices(target.Id,slot).Where(id=>!slot.Completion||library?.Find(id) is {Clip.Loop:false})
            .Where(id=>captions.ContainsKey(new(slot.Key.Field,id))).ToArray();

    /// <summary>Each symbolic slot has an explicit, typed target chooser; no name or ID is preselected.</summary>
    private Dictionary<GraphObjectScriptAnimationBindings.Key,ComboBox> AnimationBindingRows(StackPanel panel,
        GraphObjectScriptAnimationBindings.Slot[] slots,ForgeSceneEntity target,Action changed,string namePrefix="ObjectScript")
    {
        var result=new Dictionary<GraphObjectScriptAnimationBindings.Key,ComboBox>();
        if(slots.Length==0)return result;
        panel.Children.Add(Label(T("ObjAnimationBindings"),true));
        panel.Children.Add(Label(T("ObjAnimationBindingHelp")));
        var library=SceneAnimationLibrary.Read(target);
        var captions=ScriptAnimationCaptions(library);
        foreach(var slot in slots)
        {
            var choices=AvailableAnimationBindingChoices(target,slot,library,captions)
                .Select(id=>new Choice(id,captions[new(slot.Key.Field,id)]+" ["+id.ToString("N")[..8]+"]")).ToArray();
            panel.Children.Add(Label(T(slot.Key.Field=="clip_id"?"GraphAnimationClip":"GraphAnimationMarker")+
                " · "+slot.Caption+" ["+slot.Key.Source.ToString("N")[..8]+"]"));
            var picker=new ComboBox{Name=namePrefix+"AnimationBinding"+result.Count,ItemsSource=choices,SelectedIndex=-1,
                HorizontalAlignment=HorizontalAlignment.Stretch,PlaceholderText=T("ObjAnimationBindingSelect")};
            panel.Children.Add(picker);
            picker.SelectionChanged+=(_,_)=>changed();
            result.Add(slot.Key,picker);
        }
        return result;
    }

    /// <summary>Reread the entire current form before publishing any attachment or independent copy.</summary>
    private static Dictionary<GraphObjectScriptAnimationBindings.Key,Guid> ReadAnimationBindingRows(
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,ComboBox> fields)
    {
        var map=new Dictionary<GraphObjectScriptAnimationBindings.Key,Guid>();
        foreach(var pair in fields)
        {
            if(pair.Value.SelectedItem is not Choice selected)throw new InvalidOperationException(T("ObjAnimationBindingInvalid"));
            map.Add(pair.Key,selected.Id);
        }
        if(map.GroupBy(p=>(p.Key.Field,p.Value)).Any(g=>g.Count()>1))throw new InvalidOperationException(T("ObjAnimationBindingInvalid"));
        return map;
    }
}
