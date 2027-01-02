using Avalonia.Controls;
using Avalonia.Media;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Explain all currently knowable requirements for one exact selected package. Candidate UUIDs are observations, never chosen bindings.</summary>
    private void BuildObjectScriptRequirementsPreview(StackPanel host,ObjectScriptRequirements profile,ForgeSceneEntity? entity,
        SceneAnimationLibrary? library,IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,string> captions)
    {
        host.Children.Clear();
        host.Children.Add(Label(T(entity is null?"ObjScriptRequirementsUnknownTarget":"ObjScriptRequirementsHelp")));
        TextBlock Row(string name,string text,bool? ready=null,string? tip=null)
        {
            var row=new TextBlock{Name=name,Text=(ready==true?"✓ ":ready==false?"⚠ ":"")+text,TextWrapping=TextWrapping.Wrap,FontSize=12};
            if(ready.HasValue)row.Foreground=Brush.Parse(ready.Value?"#A4D7B3":"#FFA78F");
            if(tip is not null)ToolTip.SetTip(row,tip);
            host.Children.Add(row);return row;
        }
        var flags=Enum.GetValues<GraphObjectScriptPackageFile.Components>().Where(flag=>flag!=GraphObjectScriptPackageFile.Components.None&&
            profile.Components.HasFlag(flag)).ToArray();
        if(flags.Length==0)Row("ObjectScriptRequirementNoComponents",T("ObjScriptRequirementsNoComponents"));
        var missing=entity is null?GraphObjectScriptPackageFile.Components.None:_draft.MissingObjectScriptComponents(profile.Components,entity.Id);
        foreach(var flag in flags)
        {
            bool? ready=entity is null?null:!missing.HasFlag(flag);
            string component=GraphObjectScriptPackageFile.ComponentNames(flag);
            Row("ObjectScriptRequirementComponent"+flag,component+" · "+T(ready switch{true=>"ObjScriptRequirementPresent",
                false=>"ObjScriptRequirementMissing",_=>"ObjScriptRequirementNeeded"}),ready);
        }

        if(!profile.HasBindings)Row("ObjectScriptRequirementNoBindings",T("ObjScriptRequirementsNoBindings"));

        string Names(Guid[] ids,Func<Guid,string> caption)=>string.Join(", ",ids.Take(3).Select(id=>caption(id)+" ["+id.ToString("N")[..8]+"]"))+
            (ids.Length>3?" …":"");
        string Tip(Guid[] ids,Func<Guid,string> caption)=>string.Join("\n",ids.Take(8).Select(id=>caption(id)+" · "+id.ToString("D")))+
            (ids.Length>8?"\n…":"");
        string PairName(Guid id)=>_scene.Entities.FirstOrDefault(e=>e.Id==id) is {} target?GraphNodeNotes.Preview(target.Name,100):id.ToString("D");
        var pairs=new List<Guid[]>();
        for(int i=0;i<profile.PairSlots.Length;i++)
        {
            var slot=profile.PairSlots[i];
            string title=T("RulePairOther")+" · "+slot.Caption+" ["+slot.Source.ToString("N")[..8]+"]";
            if(entity is null){Row("ObjectScriptRequirementPair"+i,title+" · "+T("ObjScriptRequirementChoose"));continue;}
            var choices=_draft.ObjectPairBindingChoices(entity.Id,slot);pairs.Add(choices);
            Row("ObjectScriptRequirementPair"+i,title+" · "+EditorLocalization.Format("ObjScriptRequirementChoices",choices.Length)+
                (choices.Length>0?"\n"+Names(choices,PairName):""),choices.Length>0,Tip(choices,PairName));
        }
        if(entity is not null&&pairs.Count>1)
        {
            bool possible=ObjectScriptRequirements.HasDistinctAssignments(pairs);
            Row("ObjectScriptRequirementPairMatching",T(possible?"ObjScriptRequirementDistinctPairsYes":"ObjScriptRequirementDistinctPairsNo"),possible);
        }

        var animationChoices=new List<(string Field,Guid[] Choices)>();
        for(int i=0;i<profile.AnimationSlots.Length;i++)
        {
            var slot=profile.AnimationSlots[i];
            string title=T(slot.Key.Field=="clip_id"?"GraphAnimationClip":"GraphAnimationMarker")+" · "+slot.Caption+" ["+slot.Key.Source.ToString("N")[..8]+"]";
            if(slot.Completion)title+=" · "+T("ObjScriptRequirementNonLoop");
            if(entity is null){Row("ObjectScriptRequirementAnimation"+i,title+" · "+T("ObjScriptRequirementChoose"));continue;}
            var choices=AvailableAnimationBindingChoices(entity,slot,library,captions);
            animationChoices.Add((slot.Key.Field,choices));
            string Caption(Guid id)=>captions.GetValueOrDefault(new(slot.Key.Field,id),id.ToString("D"));
            Row("ObjectScriptRequirementAnimation"+i,title+" · "+EditorLocalization.Format("ObjScriptRequirementChoices",choices.Length)+
                (choices.Length>0?"\n"+Names(choices,Caption):""),choices.Length>0,Tip(choices,Caption));
        }
        if(entity is not null)
            foreach(var group in animationChoices.GroupBy(x=>x.Field).Where(g=>g.Count()>1))
            {
                bool possible=ObjectScriptRequirements.HasDistinctAssignments(group.Select(x=>x.Choices).ToArray());
                Row("ObjectScriptRequirementAnimationMatching_"+group.Key,T(group.Key=="clip_id"?"GraphAnimationClip":"GraphAnimationMarker")+" · "+
                    T(possible?"ObjScriptRequirementDistinctAnimationYes":"ObjScriptRequirementDistinctAnimationNo"),possible);
            }

        for(int i=0;i<profile.Keys.Length;i++)
        {
            var group=profile.Keys[i];
            string title=NodeLabel(group.Type);
            if(entity is null){Row("ObjectScriptRequirementKey"+i,EditorLocalization.Format("ObjScriptRequirementKeyNeeded",title,group.Count));continue;}
            var free=_draft.FreeInputKeys(entity.Id,group.Type);
            Row("ObjectScriptRequirementKey"+i,EditorLocalization.Format("ObjScriptRequirementKeyFree",title,group.Count,free.Length),
                free.Length>=group.Count,string.Join(", ",free.Take(12))+(free.Length>12?" …":""));
        }
        foreach(string type in profile.EventTypes.Where(type=>!SceneGraphDraft.IsKeyEvent(type)))
        {
            bool? ready=entity is null?null:SceneGraphDraft.IsContactEvent(type)
                ?profile.PairSlots.Where(slot=>slot.Uses.Any(use=>use.Type==type)).All(slot=>_draft.ObjectPairBindingChoices(entity.Id,slot).Length>0)
                :_draft.ObjectEventAvailable(entity.Id,type);
            Row("ObjectScriptRequirementEvent"+host.Children.Count,NodeLabel(type)+" · "+T(ready switch
                {true=>"ObjScriptRequirementEventAvailable",false=>"ObjScriptRequirementEventUnavailable",_=>"ObjScriptRequirementNeeded"}),ready);
        }
        if(entity is not null)
        {
            int events=_draft.Document.Events.Length+profile.EventCount,nodes=_draft.Document.Nodes.Length+profile.NodeCount;
            Row("ObjectScriptRequirementQuota",EditorLocalization.Format("ObjScriptRequirementQuota",events,64,nodes,GraphCompiler.MaxGraphNodes),
                events<=64&&nodes<=GraphCompiler.MaxGraphNodes);
        }
    }
}
