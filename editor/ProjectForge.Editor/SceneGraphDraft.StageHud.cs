using ProjectForge.VisualLogic;

using ProjectForge.GameUI;

namespace ProjectForge.Editor;

/// <summary>Independent read-only mapping from a public shared state to one unbound HUD caption.</summary>
internal sealed record StageHudSettings(string Key,Guid Target,string[] Captions,string Unknown)
{
    internal bool IsValid=>GraphNodeTypes.IsSessionWatchKey(Key)&&Target!=Guid.Empty&&Captions is {Length:>=3 and <=7}&&
        Captions.All(GraphNodeTypes.ValidHudText)&&GraphNodeTypes.ValidHudText(Unknown);
    internal string Caption(int value)=>value>=0&&value<Captions.Length?Captions[value]:Unknown;

    /// <summary>Visibility is independent of caption ownership, so an initially closed panel can update its live text.</summary>
    internal static HudText[] AvailableTexts(ForgeSceneManifest scene,GraphDocument source)
    {
        var owned=source.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudText)
            .Select(n=>SceneGraphDraft.ReadId(n,"element_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Read(scene).Texts.Where(t=>t.Binding is null&&!owned.Contains(t.Id)).ToArray();
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Apply a state-to-caption map at Start and on committed changes, without polling or altering state.</summary>
    internal Guid InsertStageHud(ForgeSceneManifest scene,StageHudSettings options)
    {
        if(!options.IsValid||!_hudTexts.Contains(options.Target)||
            !StageHudSettings.AvailableTexts(scene,Document).Any(t=>t.Id==options.Target))
            throw new InvalidOperationException(EditorLocalization.Get("StageHudUnavailable"));
        var next=CreateIsolatedDraft();double y=Document.Nodes.Length==0?50:Math.Max(50,Document.Nodes.Max(n=>n.Position.Y)+360);
        if(y+options.Captions.Length*220+700>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("StageHudFunction"),name=label;
        for(int i=2;next.LocalFunctions().Any(f=>string.Equals(f.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid entry=next.AddFunction(name,40,y+300,1440);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid prior=entry;string port="out";
        for(int i=0;i<options.Captions.Length;i++)
        {
            double row=y+300+220*i;
            Guid branch=next.AddNode(GraphNodeTypes.BranchSessionInt,320,row);
            next.SetProperties(branch,options.Key,null,i,sessionOperation:"eq");
            next.Connect(prior,port,branch);next.Connect(branch,"true",Caption(options.Captions[i],row));
            prior=branch;port="false";
        }
        next.Connect(prior,port,Caption(options.Unknown,y+300+options.Captions.Length*220));
        // Start retains the original continuation. A dedicated watch catches all later committed changes.
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??next.AddNode(GraphNodeTypes.Start,40,y);
        Guid continuation=existing is null?next.AddNode(GraphNodeTypes.End,880,y):
            next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??throw new InvalidOperationException(EditorLocalization.Get("GraphMissionStartIncomplete"));
        Guid call=next.AddNode(GraphNodeTypes.CallFunction,320,y,function);
        next.Connect(start,"out",call);next.Connect(call,"out",continuation);
        Guid watch=next.AddNode(GraphNodeTypes.SessionIntChanged,40,y+150);
        next.SetProperties(watch,options.Key,null,0,sessionOperation:"0");
        Guid watchCall=next.AddNode(GraphNodeTypes.CallFunction,320,y+150,function);
        Guid end=next.AddNode(GraphNodeTypes.End,880,y+150);
        next.Connect(watch,"out",watchCall);next.Connect(watchCall,"out",end);
        if(next.NotesEditable)next.SetNodeNote(entry,EditorLocalization.Get("StageHudHelp"));
        _=next.Compile();Change(next.Document);return entry;
        Guid Caption(string value,double row)
        {
            Guid id=next.AddNode(GraphNodeTypes.SetHudText,880,row);
            next.SetProperties(id,value,options.Target,0);next.Connect(id,"out",result);return id;
        }
    }
}
