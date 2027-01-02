using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>A group of existing HUD elements controlled by a private, scene-local open state.</summary>
internal sealed record HudPanelSettings(Guid[] Elements,string? ToggleKey,Guid? OpenButton,Guid? CloseButton,bool InitiallyVisible)
{
    // Twelve inventory stacks each use an icon, counter and selector, plus detail/Use/Close.
    // One visibility dispatch executes only one 39-element branch, not both branches.
    internal const int MaximumElements=3*InventorySlotsSettings.MaximumSlots+3;
    internal bool IsValid=>Elements is {Length:>=2 and <=MaximumElements}&&Elements.All(id=>id!=Guid.Empty)&&
        Elements.Distinct().Count()==Elements.Length&&
        (ToggleKey is not null||OpenButton.HasValue&&CloseButton.HasValue)&&
        (ToggleKey is null||GraphInputKeys.IsSupported(ToggleKey))&&
        (OpenButton is null||OpenButton.Value!=Guid.Empty&&!Elements.Contains(OpenButton.Value))&&
        (CloseButton is null||CloseButton.Value!=Guid.Empty)&&
        !(OpenButton.HasValue&&OpenButton==CloseButton);

    /// <summary>Visibility belongs to one authoring feature; caption, value and existing click actions remain independent.</summary>
    internal static HudText[] AvailableElements(ForgeSceneManifest scene,GraphDocument source)
    {
        var owned=source.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible)
            .Select(n=>SceneGraphDraft.ReadId(n,"element_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Elements(scene).Where(e=>!owned.Contains(e.Id)).ToArray();
    }

    /// <summary>Do not take movement or any scene/object-scoped input already used by the graph.</summary>
    internal static string[] AvailableKeys(ForgeSceneManifest scene,GraphDocument source)=>QuestTurnInSettings.AvailableKeys(scene,source);

    /// <summary>Free explicit click sources. Disabled or externally visibility/enabled-controlled controls are not stolen.</summary>
    internal static HudButton[] AvailableButtons(ForgeSceneManifest scene,GraphDocument source)
    {
        var owned=source.Nodes.Where(n=>n.NodeTypeId is GraphNodeTypes.UiClick or GraphNodeTypes.SetHudButtonEnabled or GraphNodeTypes.SetHudVisible)
            .Select(n=>SceneGraphDraft.ReadId(n,n.NodeTypeId==GraphNodeTypes.SetHudVisible?"element_id":"button_id")).OfType<Guid>().ToHashSet();
        return SceneHud.Read(scene).Buttons.Where(b=>!b.DisabledAtStart&&!owned.Contains(b.Id)).ToArray();
    }

    /// <summary>An open controller must remain accessible while the group is closed; an internal close controller is allowed.</summary>
    internal bool SourcesAvailable(ForgeSceneManifest scene,GraphDocument source)
    {
        if(!IsValid||!Elements.All(AvailableElements(scene,source).Select(e=>e.Id).ToHashSet().Contains))return false;
        if(ToggleKey is not null&&!AvailableKeys(scene,source).Contains(ToggleKey,StringComparer.Ordinal))return false;
        var buttons=AvailableButtons(scene,source);
        return (OpenButton is null||buttons.Any(b=>b.Id==OpenButton&&!b.HiddenAtStart))&&
            (CloseButton is null||buttons.Any(b=>b.Id==CloseButton&&(!b.HiddenAtStart||Elements.Contains(b.Id))));
    }
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Generate one atomic panel visibility function, an initialization call, and only the selected free input events.</summary>
    internal Guid InsertHudPanel(ForgeSceneManifest scene,HudPanelSettings options)
    {
        if(!options.SourcesAvailable(scene,Document)||!options.Elements.All(_hudElements.Contains)||
            options.OpenButton is Guid open&&!_sceneButtons.Contains(open)||options.CloseButton is Guid close&&!_sceneButtons.Contains(close))
            throw new InvalidOperationException(EditorLocalization.Get("HudPanelUnavailable"));
        var next=CreateIsolatedDraft();double y=Document.Nodes.Length==0?50:Math.Max(50,Document.Nodes.Max(n=>n.Position.Y)+360);
        if(y+1400>100000)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        string label=EditorLocalization.Get("HudPanelState"),name=label;
        for(int i=2;next.Document.Variables.Any(v=>string.Equals(v.Name,name,StringComparison.OrdinalIgnoreCase));i++)name=label+" "+i;
        Guid state=next.AddVariable(name,options.InitiallyVisible?1:0);
        string functionLabel=EditorLocalization.Get("HudPanelFunction"),functionName=functionLabel;
        for(int i=2;next.LocalFunctions().Any(f=>string.Equals(f.Name,functionName,StringComparison.OrdinalIgnoreCase));i++)functionName=functionLabel+" "+i;
        double bodyY=y+1000,returnX=600+options.Elements.Length*280;
        Guid entry=next.AddFunction(functionName,40,bodyY,returnX);
        Guid function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry).Id;
        Guid result=next.Document.Connections.Single(e=>e.FromNodeId==entry&&e.FromPortId=="out").ToNodeId;
        Guid branch=next.AddNode(GraphNodeTypes.BranchIntEq,320,bodyY);next.SetProperties(branch,"",state,1);
        next.Connect(entry,"out",branch);
        VisibilityChain(true,bodyY,"true");
        VisibilityChain(false,bodyY+220,"false");

        // Publish the chosen initial state on every world start without replacing the existing Start continuation.
        var existing=next.Document.Nodes.SingleOrDefault(n=>n.NodeTypeId==GraphNodeTypes.Start);
        Guid start=existing?.Id??next.AddNode(GraphNodeTypes.Start,40,y);
        Guid continuation=existing is null?next.AddNode(GraphNodeTypes.End,880,y):
            next.Document.Connections.SingleOrDefault(e=>e.FromNodeId==start&&e.FromPortId=="out")?.ToNodeId
            ??throw new InvalidOperationException(EditorLocalization.Get("GraphMissionStartIncomplete"));
        Guid init=next.AddNode(GraphNodeTypes.CallFunction,600,y,function);next.Connect(start,"out",init);next.Connect(init,"out",continuation);

        if(options.ToggleKey is string key)
        {
            Guid trigger=next.AddNode(GraphNodeTypes.KeyDown,40,y+180);next.SetProperties(trigger,key,null,0);
            Guid decide=next.AddNode(GraphNodeTypes.BranchIntEq,320,y+180);next.SetProperties(decide,"",state,1);
            Guid hide=SetState(0,600,y+180),show=SetState(1,600,y+360),call=next.AddNode(GraphNodeTypes.CallFunction,880,y+180,function);
            Guid end=next.AddNode(GraphNodeTypes.End,1160,y+180);
            next.Connect(trigger,"out",decide);next.Connect(decide,"true",hide);next.Connect(decide,"false",show);
            next.Connect(hide,"out",call);next.Connect(show,"out",call);next.Connect(call,"out",end);
        }
        if(options.OpenButton is Guid openId)Button(openId,1,y+540);
        if(options.CloseButton is Guid closeId)Button(closeId,0,y+720);
        if(next.NotesEditable)next.SetNodeNote(entry,EditorLocalization.Get("HudPanelHelp"));
        _=next.Compile();Change(next.Document);return entry;

        void VisibilityChain(bool visible,double row,string port)
        {
            Guid previous=branch;string output=port;
            for(int i=0;i<options.Elements.Length;i++)
            {
                Guid node=next.AddNode(GraphNodeTypes.SetHudVisible,600+i*280,row);
                next.SetProperties(node,"",options.Elements[i],0,visible:visible);
                next.Connect(previous,output,node);previous=node;output="out";
            }
            next.Connect(previous,output,result);
        }
        Guid SetState(int value,double x,double row)
        {
            Guid node=next.AddNode(GraphNodeTypes.SetInt,x,row);next.SetProperties(node,"",state,value);return node;
        }
        void Button(Guid id,int value,double row)
        {
            Guid source=next.AddNode(GraphNodeTypes.UiClick,40,row);next.SetProperties(source,"",id,0);
            Guid set=SetState(value,320,row),call=next.AddNode(GraphNodeTypes.CallFunction,600,row,function);
            Guid end=next.AddNode(GraphNodeTypes.End,880,row);
            next.Connect(source,"out",set);next.Connect(set,"out",call);next.Connect(call,"out",end);
        }
    }
}
