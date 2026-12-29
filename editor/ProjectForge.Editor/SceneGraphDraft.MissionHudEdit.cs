using ProjectForge.VisualLogic;
using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Exact three-caption mission function, including two-counter quest templates.</summary>
internal sealed record MissionHudEditShape(GraphDocument Source,Guid Entry,Guid Function,Guid Target,string ReadyKey,string ProgressKey,
    Guid ReadyCondition,Guid ProgressCondition,Guid InitialCaption,Guid ProgressCaption,Guid ReadyCaption,HashSet<Guid> Nodes,Guid? TerminalCaption=null)
{
    internal bool TwoKeys=>ReadyKey!=ProgressKey;
    private GraphNode Node(Guid id)=>Source.Nodes.Single(n=>n.Id==id);
    private int Number(Guid id)=>int.Parse(SceneGraphDraft.ReadValue(Node(id),"value"),CultureInfo.InvariantCulture);
    private string Text(Guid id)=>SceneGraphDraft.ReadValue(Node(id),"text");
    internal MissionHudRecipeSettings Initial=>new(ReadyKey,Number(ReadyCondition),Target,Text(InitialCaption),Text(ProgressCaption),Text(ReadyCaption),
        TwoKeys?ProgressKey:null,Number(ProgressCondition));
    internal string? TerminalText=>TerminalCaption is Guid id?Text(id):null;
    internal bool Accepts(MissionHudRecipeSettings values,string? terminalText=null)=>values.IsValid&&values.TextId==Target&&values.CounterKey==ReadyKey&&values.ProgressCounterKey==(TwoKeys?ProgressKey:null)&&
        (terminalText is null||TerminalCaption.HasValue&&GraphNodeTypes.ValidHudText(terminalText));

    /// <summary>Precisely identify the changed numeric and string literals without changing IDs or resource references.</summary>
    internal (Guid Id,string Property,JsonElement Before,JsonElement After)[] Changes(MissionHudRecipeSettings values,string? terminalText=null)
    {
        var result=new List<(Guid,string,JsonElement,JsonElement)>();
        Add(ReadyCondition,"value",JsonSerializer.SerializeToElement(values.Threshold));
        Add(ProgressCondition,"value",JsonSerializer.SerializeToElement(values.ProgressThreshold));
        Add(InitialCaption,"text",JsonSerializer.SerializeToElement(values.InitialText));
        Add(ProgressCaption,"text",JsonSerializer.SerializeToElement(values.ProgressText));
        Add(ReadyCaption,"text",JsonSerializer.SerializeToElement(values.ReadyText));
        if(TerminalCaption is Guid terminal&&terminalText is not null)Add(terminal,"text",JsonSerializer.SerializeToElement(terminalText));
        return result.ToArray();
        void Add(Guid id,string property,JsonElement value){var before=Node(id).Properties[property];if(property=="text"?before.GetString()!=value.GetString():before.GetInt32()!=value.GetInt32())result.Add((id,property,before,value));}
    }
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _missionEditSource;
    private ForgeSceneManifest? _missionEditScene;
    private MissionHudEditShape[] _missionEditShapes=[];

    /// <summary>Detect only complete read-only three-caption functions and their exact HUD target.</summary>
    internal MissionHudEditShape[] MissionHudEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_missionEditSource,Document)&&ReferenceEquals(_missionEditScene,scene))return _missionEditShapes;
        _missionEditSource=Document;_missionEditScene=scene;
        _missionEditShapes=!SupportedFunctions(Document.Functions)?[]:LocalFunctions().Select(f=>RecognizeMissionHudEdit(scene,f,true)).OfType<MissionHudEditShape>().ToArray();
        return _missionEditShapes;
    }

    private MissionHudEditShape? RecognizeMissionHudEdit(ForgeSceneManifest scene,GraphFunction function,bool allowTerminalCaption=false)
    {
        var doc=Document;
        try
        {
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            var nodes=doc.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=doc.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            GraphNode Kind(GraphNode n,string type)=>n.NodeTypeId==type?n:throw new InvalidDataException();
            GraphNode Next(GraphNode n,string type,string port="out")=>Kind(Out(n,port),type);
            Require(function.Inputs.Length==0&&function.Outputs.Length==0);
            var entry=Kind(nodes[function.EntryNodeId],GraphNodeTypes.FunctionEntry);
            var ready=Next(entry,GraphNodeTypes.BranchSessionInt);var progress=Next(ready,GraphNodeTypes.BranchSessionInt,"false");
            string readyKey=ReadValue(ready,"key"),progressKey=ReadValue(progress,"key");
            Require(ReadValue(ready,"operation")=="ge"&&ReadValue(progress,"operation")=="ge"&&CollectibleScriptSettings.IsCounterKey(readyKey)&&CollectibleScriptSettings.IsCounterKey(progressKey));
            var readyCaption=Next(ready,GraphNodeTypes.SetHudText,"true");
            var progressCaption=Next(progress,GraphNodeTypes.SetHudText,"true");var initialCaption=Next(progress,GraphNodeTypes.SetHudText,"false");
            var end=Next(readyCaption,GraphNodeTypes.ReturnFunction);
            Require(Next(progressCaption,GraphNodeTypes.ReturnFunction).Id==end.Id&&Next(initialCaption,GraphNodeTypes.ReturnFunction).Id==end.Id);
            Guid target=ReadId(readyCaption,"element_id")??throw new InvalidDataException();
            Require(_hudTexts.Contains(target)&&SceneHud.Read(scene).Texts.Any(t=>t.Id==target&&t.Binding is null)&&
                ReadId(progressCaption,"element_id")==target&&ReadId(initialCaption,"element_id")==target);
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(recognized.Count==7&&!doc.Connections.Any(e=>(recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            // The one exact final caption immediately before Win is part of the authored mission, not a competing writer.
            // No arbitrary timer/event/visibility writer, multiple terminal captions or extra terminal edges are admitted.
            var extra=doc.Nodes.Where(n=>!recognized.Contains(n.Id)&&n.NodeTypeId is GraphNodeTypes.SetHudText or GraphNodeTypes.SetHudVisible&&ReadId(n,"element_id")==target).ToArray();
            Guid? terminalCaption=null;
            if(extra.Length!=0)
            {
                Require(allowTerminalCaption&&extra.Length==1);
                var caption=extra[0];Require(caption.NodeTypeId==GraphNodeTypes.SetHudText&&GraphNodeTypes.ValidHudText(ReadValue(caption,"text")));
                var incoming=doc.Connections.Where(e=>e.ToNodeId==caption.Id).Take(2).ToArray();
                Require(incoming is [{ToPortId:"in"}]);
                GraphNode TerminalNext(GraphNode node,string type)
                {
                    var found=doc.Connections.Where(e=>e.FromNodeId==node.Id).Take(2).ToArray();
                    if(found is not [var link]||link.FromPortId!="out"||link.ToPortId!="in"||!nodes.TryGetValue(link.ToNodeId,out var next)||next.NodeTypeId!=type)
                        throw new InvalidDataException();
                    return next;
                }
                var win=TerminalNext(caption,GraphNodeTypes.Win);var terminalEnd=TerminalNext(win,GraphNodeTypes.End);
                Require(doc.Connections.Count(e=>e.ToNodeId==win.Id)==1&&
                    !doc.Connections.Any(e=>e.FromNodeId==terminalEnd.Id)&&
                    !recognized.Contains(win.Id)&&!recognized.Contains(terminalEnd.Id));
                terminalCaption=caption.Id;
            }
            var calls=doc.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&ReadId(n,"function_id")==function.Id).Select(n=>n.Id).ToHashSet();
            Require(calls.Count>=2&&doc.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.Timer&&ReadValue(n,"interval_ticks")==MissionHudRecipeSettings.RefreshTicks.ToString(CultureInfo.InvariantCulture)&&
                n.Properties.TryGetValue("repeat",out var repeat)&&repeat.ValueKind==JsonValueKind.True&&doc.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"&&calls.Contains(e.ToNodeId))));
            if(terminalCaption is Guid captionId)recognized.Add(captionId);
            var shape=new MissionHudEditShape(doc,entry.Id,function.Id,target,readyKey,progressKey,ready.Id,progress.Id,initialCaption.Id,progressCaption.Id,readyCaption.Id,recognized,terminalCaption);
            return shape.Initial.IsValid?shape:null;
        }
        catch(InvalidDataException){return null;}catch(ArgumentException){return null;}catch(KeyNotFoundException){return null;}catch(InvalidOperationException){return null;}catch(FormatException){return null;}catch(OverflowException){return null;}
    }

    /// <summary>Change only threshold/caption literals after rechecking source snapshot; one Undo.</summary>
    internal bool ApplyMissionHudEdit(ForgeSceneManifest scene,MissionHudEditShape shape,MissionHudRecipeSettings values,string? terminalText=null)
    {
        if(!ReferenceEquals(shape.Source,Document)||MissionHudEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||current.Target!=shape.Target||current.TerminalCaption!=shape.TerminalCaption||!current.Accepts(values,terminalText))
            throw new InvalidOperationException(EditorLocalization.Get("GraphMissionEditUnsupported"));
        var changes=current.Changes(values,terminalText);if(changes.Length==0)return false;var patch=changes.ToDictionary(c=>c.Id);
        var candidate=Document with{Nodes=Document.Nodes.Select(n=>patch.TryGetValue(n.Id,out var change)?n with
            {Properties=new Dictionary<string,JsonElement>(n.Properties){[change.Property]=change.After}}:n).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
