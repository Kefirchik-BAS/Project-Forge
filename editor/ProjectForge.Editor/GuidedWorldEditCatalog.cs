using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact existing guided mechanics; never infer a recipe from an object's name or occupied zone.</summary>
internal enum GuidedWorldEditKind { SwitchPuzzle,ProgressZone,TimedActivation,LockedPortal,ChoicePortal,CompositeGate,Exchange,Storage }
internal sealed record GuidedWorldEditRoute(GuidedWorldEditKind Kind,Guid Owner,Guid Entry);
internal static class GuidedWorldEditCatalog
{
    internal static GuidedWorldEditRoute[] Read(SceneGraphDraft draft,ForgeSceneManifest scene)
    {
        var routes=new List<GuidedWorldEditRoute>();
        // Each existing recognizer owns its proof of the complete route and rejects foreign/manual graph changes.
        void Add(IEnumerable<GuidedWorldEditRoute> entries)=>routes.AddRange(entries);
        Add(draft.SwitchPuzzleEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.SwitchPuzzle,s.Station,s.Entry)));
        Add(draft.ProgressZoneEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.ProgressZone,s.Trigger,s.Entry)));
        Add(draft.TimedActivationEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.TimedActivation,s.Trigger,s.Entry)));
        Add(draft.LockedPortalEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.LockedPortal,s.Trigger,s.Entry)));
        Add(draft.ChoicePortalEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.ChoicePortal,s.Trigger,s.Entry)));
        Add(draft.CompositeGateEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.CompositeGate,s.Trigger,s.Entry)));
        Add(draft.QuestTurnInEdits(scene).Where(s=>s.Repeatable).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.Exchange,s.Trigger,s.Entry)));
        Add(draft.StorageTransferEdits(scene).Select(s=>new GuidedWorldEditRoute(GuidedWorldEditKind.Storage,s.Trigger,s.Entry)));
        // If a damaged or ambiguous graph could imply more than one choice, do not choose for the author.
        return routes.GroupBy(r=>(r.Kind,r.Owner)).Where(g=>g.Count()==1).Select(g=>g.Single()).ToArray();
    }
    internal static GuidedWorldEditRoute[] Read(ForgeSceneManifest scene,ForgeSceneManifest[] catalog,SceneGraphSource? source)
    {
        if(source is null)return [];
        try{return Read(QuestJournalAuthoring.MakeDraft(scene,catalog,source),scene);}
        catch(Exception error)when(error is InvalidOperationException or InvalidDataException or ArgumentException or GraphDiagnosticException or KeyNotFoundException)
        {return [];}
    }
    internal static GuidedWorldEditKind? Kind(string preset)=>preset switch
    {
        "SharedSwitch"=>GuidedWorldEditKind.SwitchPuzzle,"ProgressZone"=>GuidedWorldEditKind.ProgressZone,
        "TimedActivation"=>GuidedWorldEditKind.TimedActivation,"LockedPortal"=>GuidedWorldEditKind.LockedPortal,
        "ChoicePortal"=>GuidedWorldEditKind.ChoicePortal,"CompositeGate"=>GuidedWorldEditKind.CompositeGate,
        "RepeatableExchange"=>GuidedWorldEditKind.Exchange,"StorageTransfer"=>GuidedWorldEditKind.Storage,_=>null
    };
}

internal sealed partial class GraphEditorWindow
{
    /// <summary>Open exactly the existing specialized modal in its normal isolated graph session.</summary>
    private void OpenGuidedWorldEdit(GuidedWorldEditRoute route)
    {
        if(!IsVisible||_saving||_closePromptPending||!GuidedWorldEditCatalog.Read(_draft,_scene).Contains(route))
        {if(IsVisible)_status.Text=T("InspectGraphSourceChanged");return;}
        FocusNode(route.Entry);
        switch(route.Kind)
        {
            case GuidedWorldEditKind.SwitchPuzzle:OpenSwitchPuzzleEdit();break;
            case GuidedWorldEditKind.ProgressZone:OpenProgressZoneEdit();break;
            case GuidedWorldEditKind.TimedActivation:OpenTimedActivationEdit();break;
            case GuidedWorldEditKind.LockedPortal:OpenLockedPortalEdit();break;
            case GuidedWorldEditKind.ChoicePortal:OpenChoicePortalEdit();break;
            case GuidedWorldEditKind.CompositeGate:OpenCompositeGateEdit();break;
            case GuidedWorldEditKind.Exchange:OpenQuestTurnInEdit();break;
            case GuidedWorldEditKind.Storage:OpenStorageTransferEdit();break;
        }
    }
}
