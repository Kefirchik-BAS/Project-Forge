using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Exact literal nodes for one already authored stage. No structural edits are made.</summary>
internal sealed record MultiStepDialogueStageEdit(int Id,Guid Caption,Guid[] Labels,Guid[] Destinations);

internal sealed record MultiStepDialogueEditShape(GraphDocument Source,Guid Entry,MultiStepDialogueSettings Initial,
    MultiStepDialogueStageEdit[] Stages,HashSet<Guid> Nodes)
{
    /// <summary>Stable row IDs, choice counts, shared key and all scene/input identities cannot change.</summary>
    internal bool Accepts(MultiStepDialogueSettings values)=>
        values.IsValid&&values.TriggerId==Initial.TriggerId&&values.TextId==Initial.TextId&&
        values.FirstButton==Initial.FirstButton&&values.SecondButton==Initial.SecondButton&&
        values.StateKey==Initial.StateKey&&values.FirstKey==Initial.FirstKey&&values.SecondKey==Initial.SecondKey&&
        values.Stages.Length==Stages.Length&&values.Stages.All(stage=>
            Stages.Any(shape=>shape.Id==stage.Id&&shape.Labels.Length==stage.Choices.Length));
}

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _multiDialogueEditSource;
    private ForgeSceneManifest? _multiDialogueEditScene;
    private MultiStepDialogueEditShape[] _multiDialogueEditShapes=[];

    /// <summary>Inspect only changed immutable snapshots; unrelated manual edits do not make a recognized dialogue disappear.</summary>
    internal MultiStepDialogueEditShape[] MultiStepDialogueEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_multiDialogueEditSource,Document)&&ReferenceEquals(_multiDialogueEditScene,scene))return _multiDialogueEditShapes;
        _multiDialogueEditSource=Document;_multiDialogueEditScene=scene;
        _multiDialogueEditShapes=Document.Nodes.Where(node=>node.NodeTypeId==GraphNodeTypes.TriggerEnter)
            .Select(node=>RecognizeMultiStepDialogue(scene,node)).OfType<MultiStepDialogueEditShape>().ToArray();
        return _multiDialogueEditShapes;
    }

    /// <summary>Recognize the exact generated dialogue by typed properties and edges, never by layout or captions.</summary>
    private MultiStepDialogueEditShape? RecognizeMultiStepDialogue(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(node=>node.Id);
            var edges=new HashSet<GraphConnection>();
            void Require(bool valid){if(!valid)throw new InvalidDataException();}
            GraphNode One(IEnumerable<GraphNode> list)=>list.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Shape(GraphNode node,string type,params string[] properties)
            {
                Require(node.NodeTypeId==type&&node.Properties.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(properties));return node;
            }
            GraphNode Out(GraphNode from,string port="out")
            {
                var found=document.Connections.Where(edge=>edge.FromNodeId==from.Id&&edge.FromPortId==port).Take(2).ToArray();
                if(found is not [var edge]||edge.ToPortId!="in"||!nodes.TryGetValue(edge.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(edge);return target;
            }
            Guid Ref(GraphNode node,string property)=>ReadId(node,property) is Guid id&&id!=Guid.Empty?id:throw new InvalidDataException();
            int Number(GraphNode node,string property)=>node.Properties.TryGetValue(property,out var raw)&&raw.ValueKind==JsonValueKind.Number&&
                raw.TryGetInt32(out int value)?value:throw new InvalidDataException();
            string Literal(GraphNode node,string property)=>node.Properties.TryGetValue(property,out var raw)&&raw.ValueKind==JsonValueKind.String&&
                raw.GetString() is string value?value:throw new InvalidDataException();
            bool Flag(GraphNode node,string property)=>node.Properties.TryGetValue(property,out var raw)&&raw.ValueKind is JsonValueKind.True or JsonValueKind.False
                ?raw.GetBoolean():throw new InvalidDataException();
            GraphNode Same(GraphNode node,GraphNode expected){Require(node.Id==expected.Id);return node;}
            GraphNode Visible(GraphNode node,Guid target,bool value)
            {
                Shape(node,GraphNodeTypes.SetHudVisible,"element_id","visible");
                Require(Ref(node,"element_id")==target&&Flag(node,"visible")==value);return node;
            }
            GraphNode Enabled(GraphNode node,Guid target,bool value)
            {
                Shape(node,GraphNodeTypes.SetHudButtonEnabled,"button_id","enabled");
                Require(Ref(node,"button_id")==target&&Flag(node,"enabled")==value);return node;
            }
            GraphNode State(GraphNode node,string type,string key,string operation)
            {
                Shape(node,type,"key","operation","value");
                Require(Literal(node,"key")==key&&Literal(node,"operation")==operation);return node;
            }
            GraphNode Local(GraphNode node,string type,Guid variable,int value)
            {
                Shape(node,type,"variable_id","value");
                Require(Ref(node,"variable_id")==variable&&Number(node,"value")==value);return node;
            }

            Shape(entry,GraphNodeTypes.TriggerEnter,"entity_id");Guid trigger=Ref(entry,"entity_id");
            var enterSet=Shape(Out(entry),GraphNodeTypes.SetInt,"variable_id","value");Guid inside=Ref(enterSet,"variable_id");
            Require(Number(enterSet,"value")==1&&document.Variables.Any(variable=>variable.Id==inside&&variable.DataType=="Int32"&&
                variable.Exposed!=true&&variable.DefaultValue is {} value&&value.ValueKind==JsonValueKind.Number&&value.TryGetInt32(out int initial)&&initial==0));
            var render=Shape(Out(enterSet),GraphNodeTypes.SetHudVisible,"element_id","visible");Guid captionId=Ref(render,"element_id");
            Require(Flag(render,"visible"));
            var exit=Shape(One(document.Nodes.Where(node=>node.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(node,"entity_id")==trigger)),
                GraphNodeTypes.TriggerExit,"entity_id");
            var exitSet=Local(Out(exit),GraphNodeTypes.SetInt,inside,0);
            var exitCaption=Visible(Out(exitSet),captionId,false);
            var disableFirst=Shape(Out(exitCaption),GraphNodeTypes.SetHudButtonEnabled,"button_id","enabled");Guid firstButton=Ref(disableFirst,"button_id");
            Enabled(disableFirst,firstButton,false);var hideFirst=Visible(Out(disableFirst),firstButton,false);
            var disableSecond=Shape(Out(hideFirst),GraphNodeTypes.SetHudButtonEnabled,"button_id","enabled");Guid secondButton=Ref(disableSecond,"button_id");
            Enabled(disableSecond,secondButton,false);var hideSecond=Visible(Out(disableSecond),secondButton,false);
            var done=Shape(Out(hideSecond),GraphNodeTypes.End);
            Require(new[]{captionId,firstButton,secondButton}.Distinct().Count()==3);

            // The common renderer uniquely determines stable row IDs and each stage's live choice controls.
            var cursor=Shape(Out(render),GraphNodeTypes.BranchSessionInt,"key","operation","value");
            string stateKey=Literal(cursor,"key");
            var rows=new List<(int Id,GraphNode Caption,GraphNode[] Labels)>();
            while(cursor.NodeTypeId==GraphNodeTypes.BranchSessionInt)
            {
                Require(rows.Count<6);State(cursor,GraphNodeTypes.BranchSessionInt,stateKey,"eq");
                int id=Number(cursor,"value");Require(id==rows.Count); // Current authoring window has stable consecutive IDs.
                var row=ReadPresentation(Out(cursor,"true"),true);
                rows.Add((id,row.Caption,row.Labels));cursor=Out(cursor,"false");
            }
            Require(rows.Count is >=2 and <=6);
            _=ReadPresentation(cursor,false); // Unknown state is presentation only, never an editable stage.

            (GraphNode Caption,GraphNode[] Labels) ReadPresentation(GraphNode caption,bool allowChoices)
            {
                Shape(caption,GraphNodeTypes.SetHudText,"element_id","text");
                Require(Ref(caption,"element_id")==captionId&&GraphNodeTypes.ValidHudText(Literal(caption,"text")));
                var labels=new List<GraphNode>();var tail=caption;
                foreach(Guid button in new[]{firstButton,secondButton})
                {
                    var next=Out(tail);bool shown=next.NodeTypeId==GraphNodeTypes.SetHudButtonText;
                    if(shown)
                    {
                        Require(allowChoices&&(button==firstButton||labels.Count==1));
                        Shape(next,GraphNodeTypes.SetHudButtonText,"button_id","text");
                        Require(Ref(next,"button_id")==button&&GraphNodeTypes.ValidHudText(Literal(next,"text")));
                        labels.Add(next);next=Out(next);
                    }
                    var enabled=Enabled(next,button,shown);
                    tail=Visible(Out(enabled),button,shown);
                }
                Same(Out(tail),done);return(caption,labels.ToArray());
            }

            // Both slots must start at the same private near flag, match exactly the stages displaying that slot,
            // write a literal destination, and converge into the exact render root. No alternate incoming flow.
            var nearGuards=document.Nodes.Where(node=>node.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(node,"variable_id")==inside).ToArray();
            Require(nearGuards.Length==2);
            var inputKeys=new string?[2];var seenSlots=new HashSet<int>();
            var writes=new Dictionary<(int Stage,int Slot),GraphNode>();
            foreach(var guard in nearGuards)
            {
                Local(guard,GraphNodeTypes.BranchIntEq,inside,1);Same(Out(guard,"false"),done);
                var inputs=document.Connections.Where(edge=>edge.ToNodeId==guard.Id).Select(edge=>nodes[edge.FromNodeId]).ToArray();
                Require(inputs.Length is >=1 and <=2&&inputs.Select(input=>input.NodeTypeId).Distinct().Count()==inputs.Length);
                var click=Shape(One(inputs.Where(input=>input.NodeTypeId==GraphNodeTypes.UiClick)),GraphNodeTypes.UiClick,"button_id");
                Guid button=Ref(click,"button_id");int slot=button==firstButton?0:button==secondButton?1:-1;
                Require(slot>=0&&seenSlots.Add(slot));Same(Out(click),guard);
                foreach(var input in inputs.Where(input=>input.Id!=click.Id))
                {
                    Shape(input,GraphNodeTypes.KeyDown,"key");Same(Out(input),guard);
                    inputKeys[slot]=Literal(input,"key");
                }
                var branch=Out(guard,"true");
                foreach(var row in rows.Where(row=>row.Labels.Length>slot))
                {
                    State(branch,GraphNodeTypes.BranchSessionInt,stateKey,"eq");Require(Number(branch,"value")==row.Id);
                    var write=State(Out(branch,"true"),GraphNodeTypes.CommandSessionInt,stateKey,"set");
                    Require(writes.TryAdd((row.Id,slot),write));Same(Out(write),render);branch=Out(branch,"false");
                }
                Same(branch,done);
            }
            Require(seenSlots.Count==2);

            // All incident connections and private variable references must remain confined to this exact recognized shape.
            var recognized=edges.SelectMany(edge=>new[]{edge.FromNodeId,edge.ToNodeId}).ToHashSet();
            int choiceCount=rows.Sum(row=>row.Labels.Length);
            Require(recognized.Count==20+6*rows.Count+3*choiceCount+inputKeys.Count(key=>key is not null));
            Require(!document.Connections.Any(edge=>(recognized.Contains(edge.FromNodeId)||recognized.Contains(edge.ToNodeId))&&!edges.Contains(edge)));
            var eventNodes=document.Nodes.Where(node=>recognized.Contains(node.Id)&&IsEvent(node.NodeTypeId)).ToDictionary(node=>node.Id);
            var events=document.Events.Where(item=>recognized.Contains(item.EntryNodeId)).ToArray();
            Require(events.Length==eventNodes.Count&&events.Select(item=>item.EntryNodeId).Distinct().Count()==events.Length&&
                events.All(item=>eventNodes.TryGetValue(item.EntryNodeId,out var node)&&node.NodeTypeId==item.EventTypeId));
            Require(!document.Nodes.Any(node=>!recognized.Contains(node.Id)&&UsesVariable(node,inside)));
            Require(TryReadObjectRuleOwners(document,out var owners)&&!owners.Keys.Any(recognized.Contains));
            var remaining=document with{Nodes=document.Nodes.Where(node=>!recognized.Contains(node.Id)).ToArray()};
            var settings=new MultiStepDialogueSettings(trigger,captionId,firstButton,secondButton,stateKey,
                rows.Select(row=>new MultiStepDialogueStage(row.Id,Literal(row.Caption,"text"),row.Labels.Select((label,slot)=>
                    new MultiStepDialogueChoice(Literal(label,"text"),Number(writes[(row.Id,slot)],"value"))).ToArray())).ToArray(),
                inputKeys[0],inputKeys[1]);
            // Reuse the insertion's strict scene/player/hidden HUD/known writer/input checks with own verified nodes removed.
            Require(settings.SourcesAvailable(scene,remaining)&&_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&
                _hudTexts.Contains(captionId)&&_hudElements.Contains(captionId)&&
                new[]{firstButton,secondButton}.All(button=>_sceneButtons.Contains(button)&&_hudElements.Contains(button)));
            var editable=rows.Select(row=>new MultiStepDialogueStageEdit(row.Id,row.Caption.Id,row.Labels.Select(label=>label.Id).ToArray(),
                row.Labels.Select((_,slot)=>writes[(row.Id,slot)].Id).ToArray())).ToArray();
            return new(document,entry.Id,settings,editable,recognized);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Re-recognize the same immutable draft and update only stage/choice text and literal destination values.</summary>
    internal bool ApplyMultiStepDialogueEdit(ForgeSceneManifest scene,MultiStepDialogueEditShape shape,MultiStepDialogueSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||Find(shape.Entry) is not {} entry||
            RecognizeMultiStepDialogue(scene,entry) is not {} current||!current.Accepts(values))
            throw new InvalidOperationException(EditorLocalization.Get("ScriptMultiDialogueEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        foreach(var stage in values.Stages)
        {
            var ids=current.Stages.Single(row=>row.Id==stage.Id);
            var before=current.Initial.Stages.Single(row=>row.Id==stage.Id);
            if(stage.Text!=before.Text)patch.Add(ids.Caption,("text",JsonSerializer.SerializeToElement(stage.Text)));
            for(int slot=0;slot<stage.Choices.Length;slot++)
            {
                if(stage.Choices[slot].Text!=before.Choices[slot].Text)
                    patch.Add(ids.Labels[slot],("text",JsonSerializer.SerializeToElement(stage.Choices[slot].Text)));
                if(stage.Choices[slot].Destination!=before.Choices[slot].Destination)
                    patch.Add(ids.Destinations[slot],("value",JsonSerializer.SerializeToElement(stage.Choices[slot].Destination)));
            }
        }
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        _=CreateIsolatedDraft(candidate).Compile();Change(candidate);return true;
    }
}
