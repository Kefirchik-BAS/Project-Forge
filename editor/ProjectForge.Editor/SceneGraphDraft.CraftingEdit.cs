using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Recognized crafting transaction; only coupled amounts and the authored result message may change.</summary>
internal sealed record CraftingEditShape(GraphDocument Source,Guid Entry,Guid Trigger,CraftingSettings Initial,
    Guid FirstCondition,Guid FirstSpend,Guid FirstMissing,string FirstFormat,
    Guid SecondCondition,Guid SecondSpend,Guid SecondMissing,string SecondFormat,
    Guid Capacity,Guid Award,Guid Success,HashSet<Guid> Nodes);

internal sealed partial class SceneGraphDraft
{
    private GraphDocument? _craftEditSource;
    private ForgeSceneManifest? _craftEditScene;
    private CraftingEditShape[] _craftEdits=[];

    /// <summary>Return only complete, unmodified generated crafting paths in the current snapshot.</summary>
    internal CraftingEditShape[] CraftingEdits(ForgeSceneManifest scene)
    {
        if(ReferenceEquals(_craftEditSource,Document)&&ReferenceEquals(_craftEditScene,scene))return _craftEdits;
        _craftEditSource=Document;_craftEditScene=scene;
        _craftEdits=Document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter)
            .Select(n=>RecognizeCrafting(scene,n)).OfType<CraftingEditShape>().ToArray();
        return _craftEdits;
    }

    private CraftingEditShape? RecognizeCrafting(ForgeSceneManifest scene,GraphNode entry)
    {
        var document=Document;
        try
        {
            var nodes=document.Nodes.ToDictionary(n=>n.Id);var edges=new HashSet<GraphConnection>();
            void Require(bool ok){if(!ok)throw new InvalidDataException();}
            GraphNode One(IEnumerable<GraphNode> source)=>source.Take(2).ToArray() is [var item]?item:throw new InvalidDataException();
            GraphNode Out(GraphNode from,string port="out")
            {
                var edge= document.Connections.Where(e=>e.FromNodeId==from.Id&&e.FromPortId==port).Take(2).ToArray();
                if(edge is not [var link]||link.ToPortId!="in"||!nodes.TryGetValue(link.ToNodeId,out var target))throw new InvalidDataException();
                edges.Add(link);return target;
            }
            GraphNode Next(GraphNode from,string type,string port="out")
            {
                var node=Out(from,port);Require(node.NodeTypeId==type);return node;
            }
            Guid Ref(GraphNode node,string property)=>ReadId(node,property)??throw new InvalidDataException();
            int Num(GraphNode node)=>int.TryParse(ReadValue(node,"value"),NumberStyles.Integer,CultureInfo.InvariantCulture,out int value)?value:throw new InvalidDataException();
            string Key(GraphNode node)=>ReadValue(node,"key");
            void Local(GraphNode node,Guid variable,int value)=>Require(Ref(node,"variable_id")==variable&&Num(node)==value);
            void Initial(Guid id)=>Require(document.Variables.Any(v=>v.Id==id&&v.Exposed!=true&&v.DefaultValue is {} raw&&raw.TryGetInt32(out int v0)&&v0==0));
            void Shared(GraphNode node,string key,string op,int amount)=>Require(Key(node)==key&&ReadValue(node,"operation")==op&&Num(node)==amount);
            void Authored(GraphNode node,string resource,params object[] args)=>Require(EditorLocalization.DialogVariants(resource)
                .Any(format=>string.Format(CultureInfo.InvariantCulture,format,args)==ReadValue(node,"text")));
            Guid trigger=Ref(entry,"entity_id");
            Require(_triggers.Contains(trigger)&&_sceneEntities.Contains(trigger)&&scene.Entities.Any(e=>e.Id==trigger&&QuestTurnInSettings.SupportsEntity(e)));
            Require(One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerEnter&&ReadId(n,"entity_id")==trigger)).Id==entry.Id);
            var enterSet=Next(entry,GraphNodeTypes.SetInt);Guid inside=Ref(enterSet,"variable_id");Initial(inside);Local(enterSet,inside,1);
            var prompt=Next(enterSet,GraphNodeTypes.Message);_=Next(prompt,GraphNodeTypes.End);
            var exit=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.TriggerExit&&ReadId(n,"entity_id")==trigger));
            var exitSet=Next(exit,GraphNodeTypes.SetInt);Local(exitSet,inside,0);_=Next(exitSet,GraphNodeTypes.End);
            var near=One(document.Nodes.Where(n=>n.NodeTypeId==GraphNodeTypes.BranchIntEq&&ReadId(n,"variable_id")==inside));Local(near,inside,1);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==inside).Select(n=>n.Id).ToHashSet().SetEquals([enterSet.Id,exitSet.Id,near.Id]));
            var inputs=document.Connections.Where(e=>e.ToNodeId==near.Id).Select(e=>nodes[e.FromNodeId]).ToArray();
            Require(inputs.Length is >=1 and <=2&&inputs.Select(n=>n.NodeTypeId).Distinct().Count()==inputs.Length);
            string? key=null;Guid? button=null;
            foreach(var input in inputs)
            {
                Require(Out(input).Id==near.Id);
                if(input.NodeTypeId==GraphNodeTypes.KeyDown){key=Key(input);Require(GraphInputKeys.IsSupported(key));}
                else if(input.NodeTypeId==GraphNodeTypes.UiClick){button=Ref(input,"button_id");Require(_sceneButtons.Contains(button.Value));}
                else throw new InvalidDataException();
            }
            if(key is null)Authored(prompt,"ScriptCraftNearButton");
            else Authored(prompt,button.HasValue?"ScriptCraftNearBoth":"ScriptCraftNearKey",key);
            var outside=Next(near,GraphNodeTypes.Message,"false");Authored(outside,"ScriptCraftOutside");_=Next(outside,GraphNodeTypes.End);
            var first=Next(near,GraphNodeTypes.BranchSessionInt,"true");
            var second=Next(first,GraphNodeTypes.BranchSessionInt,"true");
            var capacity=Next(second,GraphNodeTypes.BranchSessionInt,"true");
            GraphNode? lower=null;
            if(ReadValue(capacity,"operation")=="ge")
            {
                lower=capacity;capacity=Next(lower,GraphNodeTypes.BranchSessionInt,"true");
            }
            var spend1=Next(capacity,GraphNodeTypes.CommandSessionInt,"true");
            var spend2=Next(spend1,GraphNodeTypes.CommandSessionInt);
            var award=Next(spend2,GraphNodeTypes.CommandSessionInt);
            var success=Next(award,GraphNodeTypes.Message);_=Next(success,GraphNodeTypes.End);
            long limit=(long)Num(capacity)+Num(award);
            Require(lower is null?limit==int.MaxValue:limit is >=1 and <=int.MaxValue);
            var settings=new CraftingSettings(Key(first),Num(first),Key(second),Num(second),Key(award),Num(award),ReadValue(success,"text"),key,button,
                lower is null?null:(int)limit);
            if(lower is not null)Shared(lower,settings.OutputKey,"ge",0);
            Require(settings.IsValid);
            Shared(first,settings.FirstKey,"ge",settings.FirstAmount);Shared(second,settings.SecondKey,"ge",settings.SecondAmount);
            Shared(capacity,settings.OutputKey,"le",settings.Capacity-settings.OutputAmount);
            Shared(spend1,settings.FirstKey,"subtract",settings.FirstAmount);Shared(spend2,settings.SecondKey,"subtract",settings.SecondAmount);
            Shared(award,settings.OutputKey,"add",settings.OutputAmount);
            var overflow=Next(capacity,GraphNodeTypes.Message,"false");
            if(lower is not null)Require(Out(lower,"false").Id==overflow.Id);
            Authored(overflow,"ScriptQuestRewardFull");_=Next(overflow,GraphNodeTypes.End);
            var read1=Next(first,GraphNodeTypes.LoadSessionInt,"false");Guid available=Ref(read1,"variable_id");
            Require(available!=inside);Initial(available);
            (GraphNode Node,string Format) Missing(GraphNode read,string stock,int amount)
            {
                Require(Ref(read,"variable_id")==available&&Key(read)==stock);
                var message=Next(read,GraphNodeTypes.MessageInt);Require(Ref(message,"variable_id")==available);_=Next(message,GraphNodeTypes.End);
                var format=EditorLocalization.DialogVariants("ScriptCraftMissing").SingleOrDefault(f=>string.Format(CultureInfo.InvariantCulture,f,stock,amount)==ReadValue(message,"text"))
                    ??throw new InvalidDataException();
                return(message,format);
            }
            var missing1=Missing(read1,settings.FirstKey,settings.FirstAmount);
            var read2=Next(second,GraphNodeTypes.LoadSessionInt,"false");var missing2=Missing(read2,settings.SecondKey,settings.SecondAmount);
            Require(document.Nodes.Where(n=>ReadId(n,"variable_id")==available).Select(n=>n.Id).ToHashSet().SetEquals([read1.Id,read2.Id,missing1.Node.Id,missing2.Node.Id]));
            Require(!document.Nodes.Any(n=>n.NodeTypeId==GraphNodeTypes.CallFunction&&n.Properties.TryGetValue("outputs",out var outputs)&&outputs.ValueKind==JsonValueKind.Object&&
                outputs.EnumerateObject().Any(p=>p.Value.ValueKind==JsonValueKind.String&&p.Value.TryGetGuid(out var destination)&&(destination==inside||destination==available))));
            var recognized=edges.SelectMany(e=>new[]{e.FromNodeId,e.ToNodeId}).ToHashSet();
            // The attach recipe has distinct paths, including all seven terminal nodes.
            Require(recognized.Count==26+inputs.Length+(lower is null?0:1)&&!document.Connections.Any(e=>
                (recognized.Contains(e.FromNodeId)||recognized.Contains(e.ToNodeId))&&!edges.Contains(e)));
            return new(document,entry.Id,trigger,settings,first.Id,spend1.Id,missing1.Node.Id,missing1.Format,
                second.Id,spend2.Id,missing2.Node.Id,missing2.Format,capacity.Id,award.Id,success.Id,recognized);
        }
        catch(InvalidDataException){return null;}
        catch(ArgumentException){return null;}
        catch(KeyNotFoundException){return null;}
        catch(InvalidOperationException){return null;}
    }

    /// <summary>Change all coupled thresholds, shortage messages, spend and capacity/award literals in one Undo.</summary>
    internal bool ApplyCraftingEdit(ForgeSceneManifest scene,CraftingEditShape shape,CraftingSettings values)
    {
        if(!ReferenceEquals(shape.Source,Document)||CraftingEdits(scene).SingleOrDefault(s=>s.Entry==shape.Entry) is not {} current||
            current.Trigger!=shape.Trigger||!values.IsValid||values.FirstKey!=current.Initial.FirstKey||values.SecondKey!=current.Initial.SecondKey||
            values.OutputKey!=current.Initial.OutputKey||values.OutputCapacity!=current.Initial.OutputCapacity||values.Key!=current.Initial.Key||values.Button!=current.Initial.Button)
            throw new InvalidOperationException(EditorLocalization.Get("ScriptCraftEditUnsupported"));
        var patch=new Dictionary<Guid,(string Property,JsonElement Value)>();
        void Number(Guid id,int amount){if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"value")!=amount.ToString(CultureInfo.InvariantCulture))patch.Add(id,("value",JsonSerializer.SerializeToElement(amount)));}
        void Text(Guid id,string value){if(ReadValue(Document.Nodes.Single(n=>n.Id==id),"text")!=value)patch.Add(id,("text",JsonSerializer.SerializeToElement(value)));}
        Number(current.FirstCondition,values.FirstAmount);Number(current.FirstSpend,values.FirstAmount);
        Text(current.FirstMissing,string.Format(CultureInfo.InvariantCulture,current.FirstFormat,values.FirstKey,values.FirstAmount));
        Number(current.SecondCondition,values.SecondAmount);Number(current.SecondSpend,values.SecondAmount);
        Text(current.SecondMissing,string.Format(CultureInfo.InvariantCulture,current.SecondFormat,values.SecondKey,values.SecondAmount));
        Number(current.Capacity,values.Capacity-values.OutputAmount);Number(current.Award,values.OutputAmount);Text(current.Success,values.SuccessText);
        if(patch.Count==0)return false;
        var candidate=Document with{Nodes=Document.Nodes.Select(node=>patch.TryGetValue(node.Id,out var change)?node with
        {Properties=new Dictionary<string,JsonElement>(node.Properties){[change.Property]=change.Value}}:node).ToArray()};
        var checkedDraft=new SceneGraphDraft(candidate,_triggers,_sceneTargets,_sceneEntities,_sceneButtons,_hudElements,_sceneAnimations,
            _animationClips,_dynamicBodies,_solidBodies,_angularBodies,_transformTargets,_sceneLights,_sceneEmitters,
            _sceneObjects3D,_dynamicBodies3D,_physicalBodies3D,_positionTargets3D,_animationMarkers,_hudTexts,_behaviourKinds);
        _=checkedDraft.Compile();Change(candidate);return true;
    }
}
