using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Text owned by the runtime graph. Static HUD lettering, speaker and art remain in their normal editors.</summary>
internal sealed record DialogueGraphText(string Welcome,string LeftChoice,string RightChoice,
    string LeftLine,string RightLine,string LeftEnding,string RightEnding,string? Outside=null,string? Near=null)
{
    // Use the same length, line-break and Unicode rules as the existing project-creation draft.
    internal bool IsValid=>new DialogueLabCopy("_",Welcome,LeftChoice,RightChoice,LeftLine,RightLine,LeftEnding,RightEnding).IsValid&&
        (Outside is null||new DialogueLabCopy("_",Outside,"1","2","_","_","_","_").IsValid)&&
        (Near is null||new DialogueLabCopy("_",Near,"1","2","_","_","_","_").IsValid);
}

/// <summary>Exact graph-local IDs of a single recognized two-branch dialogue.</summary>
internal sealed record DialogueTextBranch(Guid Reset,Guid Selected,Guid Other,Guid Line,Guid Ending);
internal sealed record DialogueTextChange(Guid NodeId,string Before,string After);

internal sealed record DialogueTextTopology(Guid State,Guid Reset,Guid StartMessage,Guid ResetKey,Guid ResetClick,Guid ResetButton,
    Guid LeftButton,Guid RightButton,Guid NextButton,Guid Sprite1,Guid Sprite2,Guid ResetEnableLeft,Guid? Zone,Guid? OutsideCaption,
    Guid? ZoneEnter,Guid? ZoneExit,Guid? OutsideDisableLeft,Guid? InteractionEntry,string? InteractionKey,Guid? NearCaption);

internal sealed record DialogueTextShape(GraphDocument Source,Guid Welcome,DialogueTextBranch Left,DialogueTextBranch Right,DialogueTextTopology Topology)
{
    private string Text(Guid id)=>SceneGraphDraft.ReadValue(Source.Nodes.Single(n=>n.Id==id),"text");
    private static string BaseChoice(string text,int number)
    {
        string suffix=$" ({number})";
        return text.EndsWith(suffix,StringComparison.Ordinal)?text[..^suffix.Length]:text;
    }
    internal DialogueGraphText Initial=>new(Text(Welcome),BaseChoice(Text(Left.Reset),1),BaseChoice(Text(Right.Reset),2),
        Text(Left.Line),Text(Right.Line),Text(Left.Ending),Text(Right.Ending),Topology.OutsideCaption is Guid outside?Text(outside):null,Topology.NearCaption is Guid near?Text(near):null);

    /// <summary>Only changed fields are touched. Preserve manually authored selected/other captions unless their base choice changes.</summary>
    internal DialogueTextChange[] Changes(DialogueGraphText value)
    {
        var changes=new List<DialogueTextChange>();var initial=Initial;
        Add(Welcome,value.Welcome);Add(Left.Line,value.LeftLine);Add(Right.Line,value.RightLine);
        Add(Left.Ending,value.LeftEnding);Add(Right.Ending,value.RightEnding);
        if(Topology.OutsideCaption is Guid prompt&&value.Outside is { } outside)Add(prompt,outside);
        if(Topology.NearCaption is Guid nearPrompt&&value.Near is { } near)Add(nearPrompt,near);
        Choice(value.LeftChoice,initial.LeftChoice,Left,1);Choice(value.RightChoice,initial.RightChoice,Right,2);
        return changes.ToArray();
        void Add(Guid id,string text){string before=Text(id);if(before!=text)changes.Add(new(id,before,text));}
        void Choice(string text,string before,DialogueTextBranch branch,int number)
        {
            if(text==before)return;
            Add(branch.Reset,$"{text} ({number})");Add(branch.Selected,"✓ "+text);Add(branch.Other,text);
        }
    }
    /// <summary>Preview the exact resolved runtime caption, including untouched custom variants.</summary>
    internal string Preview(Guid node,DialogueGraphText value)=>Changes(value).FirstOrDefault(change=>change.NodeId==node)?.After??Text(node);
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _dialogueTextSource;
    private DialogueTextShape? _dialogueTextShape;

    /// <summary>Cache only the immutable current graph snapshot; any graph edit or Undo rechecks its structure.</summary>
    internal DialogueTextShape? DialogueText()
    {
        if(ReferenceEquals(_dialogueTextSource,Document))return _dialogueTextShape;
        _dialogueTextSource=Document;_dialogueTextShape=RecognizeDialogueText();return _dialogueTextShape;
    }

    /// <summary>Recognize a fixed two-choice graph by exact connections, state guards and HUD UUIDs, never by names or layout.</summary>
    private DialogueTextShape? RecognizeDialogueText()
    {
        var document=Document;
        if(_sceneButtons.Count<4||_hudTexts.Count==0||new[]{"1","2","Enter","R"}.Any(key=>
            !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&ReadValue(n,"key")==key)))return null;
        try
        {
            // Every required edge is unique; an incomplete or altered topology simply stays in the normal graph editor.
            var nodes=document.Nodes.ToDictionary(n=>n.Id);
            var recognizedEdges=new HashSet<GraphConnection>();
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var edges=document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(edges is not [var edge]||!nodes.TryGetValue(edge.ToNodeId,out var target)||edge.ToPortId!="in")throw new InvalidDataException();
                recognizedEdges.Add(edge);return target;
            }
            GraphNode Kind(GraphNode node,string type)=>node.NodeTypeId==type?node:throw new InvalidDataException();
            GraphNode Next(GraphNode node,string type,string port="out")=>Kind(Out(node,port),type);
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            void Same(GraphNode a,GraphNode b)=>Require(a.Id==b.Id);
            Guid Ref(GraphNode n,string key)=>ReadId(n,key)??throw new InvalidDataException();
            bool Flag(GraphNode n,string key,bool value)=>n.Properties.TryGetValue(key,out var raw)&&raw.ValueKind==(value?JsonValueKind.True:JsonValueKind.False);
            GraphNode Key(string key)=>One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&ReadValue(n,"key")==key));
            GraphNode ButtonEntry(GraphNode target)
            {
                var entry=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.UiClick&&
                    document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="out"&&e.ToNodeId==target.Id)));
                Same(Out(entry),target);Require(_sceneButtons.Contains(Ref(entry,"button_id")));return entry;
            }
            Guid ButtonFor(GraphNode target)=>Ref(ButtonEntry(target),"button_id");
            GraphNode Enable(GraphNode from,Guid button,bool enabled)
            {
                var node=Next(from,GraphNodeTypes.SetHudButtonEnabled);
                Require(Ref(node,"button_id")==button&&Flag(node,"enabled",enabled));return node;
            }
            GraphNode ButtonText(GraphNode from,Guid button)
            {
                var node=Next(from,GraphNodeTypes.SetHudButtonText);Require(Ref(node,"button_id")==button);return node;
            }
            var start=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.Start));
            var startMessage=Next(start,GraphNodeTypes.Message);var resetKey=Key("R");
            var resetPath=Out(resetKey);bool proximity=resetPath.NodeTypeId==GraphNodeTypes.BranchIntGe;
            var reset=proximity?Next(resetPath,GraphNodeTypes.SetInt,"true"):Kind(resetPath,GraphNodeTypes.SetInt);
            var resetClick=ButtonEntry(resetPath);Guid resetButton=Ref(resetClick,"button_id"),state=Ref(reset,"variable_id");
            Require(document.Variables.Any(v=>v.Id==state)&&ReadValue(reset,"value")=="0");
            Guid? zone=null;Guid? outsideCaption=null,zoneEnter=null,zoneExit=null,outsideDisableLeft=null,interactionEntry=null,nearCaption=null;
            string? interactionKey=null;GraphNode? outsideState=null,nearState=null,interactionGuard=null;
            if(proximity)
            {
                Require(Ref(resetPath,"variable_id")==state&&ReadValue(resetPath,"value")=="0");_=Next(resetPath,GraphNodeTypes.End,"false");
                outsideState=Next(startMessage,GraphNodeTypes.SetInt);Require(Ref(outsideState,"variable_id")==state&&ReadValue(outsideState,"value")=="-1");
                var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&document.Connections.Any(e=>e.FromNodeId==n.Id&&e.ToNodeId==outsideState.Id)));
                Same(Out(exit),outsideState);zone=Ref(exit,"entity_id");zoneExit=exit.Id;Require(_triggers.Contains(zone.Value)&&_sceneEntities.Contains(zone.Value));
                var enter=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==zone));zoneEnter=enter.Id;
                var entryPath=Out(enter);
                if(entryPath.Id!=reset.Id)
                {
                    nearState=Kind(entryPath,GraphNodeTypes.SetInt);Require(Ref(nearState,"variable_id")==state&&ReadValue(nearState,"value")=="-2");
                    interactionGuard=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&
                        document.Connections.Any(e=>e.FromNodeId==n.Id&&e.FromPortId=="true"&&e.ToNodeId==reset.Id)));
                    Require(Ref(interactionGuard,"variable_id")==state&&ReadValue(interactionGuard,"value")=="-2");
                    Same(Out(interactionGuard,"true"),reset);_=Next(interactionGuard,GraphNodeTypes.End,"false");
                    var key=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.KeyDown&&document.Connections.Any(e=>e.FromNodeId==n.Id&&e.ToNodeId==interactionGuard.Id)));
                    Same(Out(key),interactionGuard);interactionEntry=key.Id;interactionKey=ReadValue(key,"key");
                    Require(DialogueInteractionSettings.IsInteractionKey(interactionKey));
                }
            }
            else Same(Next(startMessage,GraphNodeTypes.SetInt),reset);
            var welcome=Next(reset,GraphNodeTypes.SetHudText);Guid caption=Ref(welcome,"element_id");Require(_hudTexts.Contains(caption));
            var leftGuard=Next(Key("1"),GraphNodeTypes.BranchIntEq);var rightGuard=Next(Key("2"),GraphNodeTypes.BranchIntEq);
            var advance=Next(Key("Enter"),GraphNodeTypes.BranchIntEq);
            Guid leftButton=ButtonFor(leftGuard),rightButton=ButtonFor(rightGuard),nextButton=ButtonFor(advance);
            Require(new[]{leftButton,rightButton,nextButton,resetButton}.Distinct().Count()==4);
            var resetEnableReset=proximity?Enable(welcome,resetButton,true):welcome;
            var resetEnableLeft=Enable(resetEnableReset,leftButton,true);var resetEnableRight=Enable(resetEnableLeft,rightButton,true);
            var resetDisableNext=Enable(resetEnableRight,nextButton,false);
            var resetLeft=ButtonText(resetDisableNext,leftButton);
            var resetRight=ButtonText(resetLeft,rightButton);
            var resetNext=ButtonText(resetRight,nextButton);
            var resetSprite1=Next(resetNext,GraphNodeTypes.SetVisible);var resetSprite2=Next(resetSprite1,GraphNodeTypes.SetVisible);
            Guid sprite1=Ref(resetSprite1,"entity_id"),sprite2=Ref(resetSprite2,"entity_id");
            Require(sprite1!=sprite2&&_sceneEntities.Contains(sprite1)&&_sceneEntities.Contains(sprite2)&&Flag(resetSprite1,"visible",true)&&Flag(resetSprite2,"visible",true));
            _=Next(resetSprite2,GraphNodeTypes.End);
            var extraState=new List<Guid>();var extraEnabled=new List<Guid>();
            if(proximity&&outsideState is not null)
            {
                extraState.Add(resetPath.Id);extraState.Add(outsideState.Id);extraEnabled.Add(resetEnableReset.Id);
                var prompt=Next(outsideState,GraphNodeTypes.SetHudText);Require(Ref(prompt,"element_id")==caption);outsideCaption=prompt.Id;
                var disabled=prompt;
                foreach(var button in new[]{leftButton,rightButton,nextButton,resetButton})
                {
                    disabled=Enable(disabled,button,false);outsideDisableLeft??=disabled.Id;extraEnabled.Add(disabled.Id);
                }
                if(nearState is not null&&interactionGuard is not null)
                {
                    extraState.Add(nearState.Id);extraState.Add(interactionGuard.Id);
                    var near=Next(nearState,GraphNodeTypes.SetHudText);Require(Ref(near,"element_id")==caption);nearCaption=near.Id;
                    Require(Out(near).Id==outsideDisableLeft);
                }
                var firstSprite=Next(disabled,GraphNodeTypes.SetVisible);var secondSprite=Next(firstSprite,GraphNodeTypes.SetVisible);
                Require(Ref(firstSprite,"entity_id")==sprite1&&Ref(secondSprite,"entity_id")==sprite2&&Flag(firstSprite,"visible",true)&&Flag(secondSprite,"visible",true));
                _=Next(secondSprite,GraphNodeTypes.End);
            }
            void State(GraphNode node,int value)=>Require(Ref(node,"variable_id")==state&&ReadValue(node,"value")==value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            GraphNode Caption(GraphNode from)
            {
                var node=Next(from,GraphNodeTypes.SetHudText);Require(Ref(node,"element_id")==caption);return node;
            }
            (GraphNode StateNode,GraphNode Line,GraphNode Selected,GraphNode Other,GraphNode Disable) Branch(GraphNode guard,int value,Guid own,Guid other)
            {
                State(guard,0);_=Next(guard,GraphNodeTypes.End,"false");
                var selected=Next(guard,GraphNodeTypes.SetInt,"true");State(selected,value);
                var line=Caption(selected);var hide=Next(line,GraphNodeTypes.SetVisible);
                Require(Flag(hide,"visible",false)&&new[]{sprite1,sprite2}.Contains(Ref(hide,"entity_id")));
                var selectedText=ButtonText(hide,own);var otherText=ButtonText(selectedText,other);
                return(selected,line,selectedText,otherText,Enable(otherText,leftButton,false));
            }
            var left=Branch(leftGuard,1,leftButton,rightButton);var right=Branch(rightGuard,2,rightButton,leftButton);
            // Initial visibility may be edited cosmetically; the two branches must still hide distinct scene objects.
            Require(Ref(Out(left.Line),"entity_id")!=Ref(Out(right.Line),"entity_id"));
            Same(left.Disable,right.Disable);var disableRight=Enable(left.Disable,rightButton,false);var enableNext=Enable(disableRight,nextButton,true);
            _=Next(enableNext,GraphNodeTypes.End);
            State(advance,1);var leftEndState=Next(advance,GraphNodeTypes.SetInt,"true");State(leftEndState,3);
            var otherGuard=Next(advance,GraphNodeTypes.BranchIntEq,"false");State(otherGuard,2);
            var rightEndState=Next(otherGuard,GraphNodeTypes.SetInt,"true");State(rightEndState,4);_=Next(otherGuard,GraphNodeTypes.End,"false");
            var leftEnding=Caption(leftEndState);var rightEnding=Caption(rightEndState);
            var disableNext=Enable(leftEnding,nextButton,false);Same(disableNext,Enable(rightEnding,nextButton,false));
            var completedNext=ButtonText(disableNext,nextButton);_=Next(completedNext,GraphNodeTypes.End);
            // Do not silently fight another writer of the same state, button availability or caption.
            var stateNodes=new[]{reset.Id,leftGuard.Id,rightGuard.Id,advance.Id,otherGuard.Id,left.StateNode.Id,right.StateNode.Id,leftEndState.Id,rightEndState.Id}.Concat(extraState).ToHashSet();
            var enabledNodes=new[]{resetEnableLeft.Id,resetEnableRight.Id,resetDisableNext.Id,left.Disable.Id,disableRight.Id,enableNext.Id,disableNext.Id}.Concat(extraEnabled).ToHashSet();
            // Function result bindings write to caller variables without a direct variable_id property.
            // A second writer could otherwise turn the outside sentinel into a valid choice state.
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&
                outputs.ValueKind==JsonValueKind.Object&&outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&destination==state)));
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==state).Select(n=>n.Id).ToHashSet().SetEquals(stateNodes)&&
                document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudButtonEnabled&&ReadId(n,"button_id") is Guid b&&(b==leftButton||b==rightButton||b==nextButton||proximity&&b==resetButton)).Select(n=>n.Id).ToHashSet().SetEquals(enabledNodes)&&
                document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudButtonText&&ReadId(n,"button_id")==nextButton).Select(n=>n.Id).ToHashSet().SetEquals([resetNext.Id,completedNext.Id])&&
                !document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.SetHudVisible&&ReadId(n,"element_id") is Guid id&&(id==caption||id==leftButton||id==rightButton||id==nextButton||proximity&&id==resetButton)));
            // Do not silently fight another text writer, timer, or function for these captions.
            var captions=new[]{welcome.Id,left.Line.Id,right.Line.Id,leftEnding.Id,rightEnding.Id}.ToHashSet();
            if(outsideCaption is Guid promptId)captions.Add(promptId);
            if(nearCaption is Guid nearId)captions.Add(nearId);
            var choiceText=new[]{resetLeft.Id,resetRight.Id,left.Selected.Id,left.Other.Id,right.Selected.Id,right.Other.Id}.ToHashSet();
            Require(captions.Count==(nearCaption.HasValue?7:proximity?6:5)&&choiceText.Count==6&&document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudText&&ReadId(n,"element_id")==caption).Select(n=>n.Id).ToHashSet().SetEquals(captions)&&
                document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.SetHudButtonText&&ReadId(n,"button_id") is Guid b&&(b==leftButton||b==rightButton)).Select(n=>n.Id).ToHashSet().SetEquals(choiceText));
            // No other event may enter midway through this state machine. Disconnected author logic remains untouched.
            var recognizedNodes=recognizedEdges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            Require(!document.Connections.Any(e=>(recognizedNodes.Contains(e.FromNodeId)||recognizedNodes.Contains(e.ToNodeId))&&!recognizedEdges.Contains(e)));
            return new(document,welcome.Id,new(resetLeft.Id,left.Selected.Id,right.Other.Id,left.Line.Id,leftEnding.Id),
                new(resetRight.Id,right.Selected.Id,left.Other.Id,right.Line.Id,rightEnding.Id),
                new(state,reset.Id,startMessage.Id,resetKey.Id,resetClick.Id,resetButton,leftButton,rightButton,nextButton,sprite1,sprite2,resetEnableLeft.Id,zone,outsideCaption,
                    zoneEnter,zoneExit,outsideDisableLeft,interactionEntry,interactionKey,nearCaption));
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
    }

    /// <summary>Apply a checked text-only candidate, retaining all other nodes, links, IDs and metadata in one undo.</summary>
    internal bool ApplyDialogueText(DialogueTextShape shape,DialogueGraphText values)
    {
        if(!ReferenceEquals(shape.Source,Document)||DialogueText() is not { } current||current.Welcome!=shape.Welcome||current.Left!=shape.Left||current.Right!=shape.Right)
            throw new InvalidOperationException(EditorLocalization.Get("DialogueExistingUnsupported"));
        if(!values.IsValid||current.Topology.OutsideCaption.HasValue!=(values.Outside is not null)||current.Topology.NearCaption.HasValue!=(values.Near is not null))throw new InvalidOperationException(EditorLocalization.Get("DialogueCopyInvalid"));
        var changes=current.Changes(values);
        if(changes.Length==0)return false;
        var patch=changes.ToDictionary(change=>change.NodeId);
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){["text"]=JsonSerializer.SerializeToElement(change.After)}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,_sceneObjects3D,
            _dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
