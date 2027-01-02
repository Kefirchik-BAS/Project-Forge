using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Capture a closed set of events from the current authored graph; reject cross-object or cross-event state.</summary>
    internal GraphDocument ExportObjectScript(Guid entry,Guid owner,string name,IReadOnlyCollection<Guid>? additional=null,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,string>? animationCaptions=null,IReadOnlyDictionary<Guid,string>? pairCaptions=null)
    {
        _=CompileDocument(Document);
        var requested = new[] { entry }.Concat(additional ?? Array.Empty<Guid>()).ToArray();
        if (requested.Length > 32 || requested.Distinct().Count() != requested.Length || !_sceneEntities.Contains(owner))
            throw GraphObjectScriptPackageFile.Invalid();
        var events = requested.Select(id => Document.Events.SingleOrDefault(e => e.EntryNodeId == id)
            ?? throw GraphObjectScriptPackageFile.Invalid()).ToArray();
        var ids = new HashSet<Guid>();
        bool explicitOwnerFormat=false;
        foreach (var evt in events)
        {
            if (!GraphObjectScriptPackageFile.PortableEvent(Document.Nodes.Single(n=>n.Id==evt.EntryNodeId))||
                ObjectRuleBranchOwner(Document,evt.EntryNodeId)!=owner) throw GraphObjectScriptPackageFile.Invalid();
            var reachable=GraphObjectScriptPackageFile.Reachable(Document, evt.EntryNodeId);
            explicitOwnerFormat|=GraphObjectScriptPackageFile.IsParameterWatch(Document.Nodes.Single(n=>n.Id==evt.EntryNodeId))||
                !Document.Nodes.Any(n=>reachable.Contains(n.Id)&&ReadId(n,"entity_id")==owner);
            ids.UnionWith(reachable);
        }
        if(Document.Events.Any(e=>!requested.Contains(e.EntryNodeId)&&ids.Contains(e.EntryNodeId))||
            Document.Connections.Any(e=>ids.Contains(e.ToNodeId)&&!ids.Contains(e.FromNodeId)))
            throw GraphObjectScriptPackageFile.Invalid();
        var used=new HashSet<Guid>();
        var nodes=Document.Nodes.Where(n=>ids.Contains(n.Id)).Select(n=>
        {
            var props=new Dictionary<string,JsonElement>(n.Properties);
            foreach(var p in n.Properties)
            {
                if(IsContactEvent(n.NodeTypeId)&&p.Key is "entity_id" or "other_entity_id")
                {
                    if(ReadId(n,p.Key) is not Guid participant||participant==GraphObjectScriptPackageFile.Self)throw GraphObjectScriptPackageFile.Invalid();
                    if(participant==owner)props[p.Key]=JsonSerializer.SerializeToElement(GraphObjectScriptPackageFile.Self);
                }
                else if(p.Key=="entity_id")
                {
                    if(ReadId(n,p.Key)!=owner)throw GraphObjectScriptPackageFile.Invalid();
                    props[p.Key]=JsonSerializer.SerializeToElement(GraphObjectScriptPackageFile.Self);
                }
                else if(GraphObjectScriptPackageFile.VariableProperty(p.Key)&&ReadId(n,p.Key) is Guid id)used.Add(id);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs"))
                    foreach(var binding in p.Value.EnumerateObject())
                        if(binding.Value.ValueKind==JsonValueKind.String&&binding.Value.TryGetGuid(out var variable))used.Add(variable);
            }
            return n with{Properties=props};
        }).ToArray();
        bool UsedVariable(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id)&&used.Contains(id);
        bool OutsideReference(GraphNode node)=>node.Properties.Any(p=>
            GraphObjectScriptPackageFile.VariableProperty(p.Key)&&UsedVariable(p.Value)||
            node.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs")&&p.Value.ValueKind==JsonValueKind.Object&&
            p.Value.EnumerateObject().Any(binding=>UsedVariable(binding.Value)));
        if(Document.Nodes.Any(n=>!ids.Contains(n.Id)&&OutsideReference(n)))
            throw GraphObjectScriptPackageFile.Invalid();
        var (functions,bodyIds)=GraphObjectScriptPackageFile.FunctionClosure(Document,nodes);
        if(bodyIds.Overlaps(ids))throw GraphObjectScriptPackageFile.Invalid();
        ids.UnionWith(bodyIds);
        var notes=GraphNodeNotes.Read(Document)??throw GraphObjectScriptPackageFile.Invalid();
        var parameterTemplates=ParameterOwners(Document).Where(p=>used.Contains(p.Key)).ToDictionary(p=>p.Key,p=>p.Value with{Entity=GraphObjectScriptPackageFile.Self});
        var animationSlots=GraphObjectScriptAnimationBindings.Slots(nodes,animationCaptions);
        var pairSlots=GraphObjectScriptPairBindings.Slots(nodes,pairCaptions);
        explicitOwnerFormat|=parameterTemplates.Count>0||animationSlots.Length>0||pairSlots.Length>0;
        var graph=GraphNodeNotes.Write(new GraphDocument
        {
            Format="forge-graph",SchemaVersion=1,GraphId=Guid.NewGuid(),Name=name.Trim(),
            Nodes=nodes.Concat(Document.Nodes.Where(n=>bodyIds.Contains(n.Id))).ToArray(),Events=events,Variables=Document.Variables.Where(v=>used.Contains(v.Id)).ToArray(),
            Connections=Document.Connections.Where(e=>ids.Contains(e.FromNodeId)).ToArray(),Functions=functions.Select(f=>f.Write()).ToArray(),ExposedParameters=[],
            Metadata=JsonSerializer.SerializeToElement(new Dictionary<string,int>{{GraphObjectScriptPackageFile.VersionKey,pairSlots.Length>0?6:animationSlots.Length>0?5:explicitOwnerFormat?4:events.Length>1?3:functions.Length==0?1:2}})
        },notes.Where(p=>ids.Contains(p.Key)).ToDictionary());
        if(explicitOwnerFormat)graph=WithObjectRuleOwners(graph,events.Select(e=>new KeyValuePair<Guid,Guid>(e.EntryNodeId,GraphObjectScriptPackageFile.Self)));
        if(parameterTemplates.Count>0)graph=WriteOwners(graph,parameterTemplates);
        if(animationSlots.Length>0)graph=GraphObjectScriptAnimationBindings.Write(graph,animationSlots);
        if(pairSlots.Length>0)graph=GraphObjectScriptPairBindings.Write(graph,pairSlots);
        GraphObjectScriptPackageFile.Validate(graph);
        // Detach caller-editable dictionaries/arrays from the scene graph.
        return GraphObjectScriptPackageFile.Parse(GraphObjectScriptPackageFile.Serialize(graph));
    }

    /// <summary>Compile an isolated candidate without touching scene source or undo history.</summary>
    internal void ValidateObjectScriptAttachment(GraphDocument package,Guid target,string? key=null,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? animationBindings=null,IReadOnlyDictionary<Guid,Guid>? pairBindings=null)
        =>_ = PrepareObjectScriptAttachment(package,target,key,animationBindings,pairBindings);

    /// <summary>Publish one complete, independent copy with fresh local state and exact Self target.</summary>
    internal Guid AttachObjectScript(GraphDocument package,Guid target,string? key=null,bool track=false,GraphDocument? sourceFile=null,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? animationBindings=null,IReadOnlyDictionary<Guid,Guid>? pairBindings=null)
    {
        var (next,entry)=PrepareObjectScriptAttachment(package,target,key,animationBindings,pairBindings);
        if (track)
        {
            var baseline=sourceFile??package;
            // A reviewed file may change local defaults/keys, but never its source pair anchors or node order.
            if (GraphObjectScriptPairBindings.Read(package).Length>0||GraphObjectScriptPairBindings.Read(baseline).Length>0)
            {
                GraphObjectScriptPackageFile.Validate(baseline);
                if(!baseline.Nodes.Select(n=>(n.Id,n.NodeTypeId)).SequenceEqual(package.Nodes.Select(n=>(n.Id,n.NodeTypeId)))||
                    baseline.Nodes.Zip(package.Nodes).Any(p=>IsContactEvent(p.First.NodeTypeId)&&
                        (!JsonElement.DeepEquals(p.First.Properties["entity_id"],p.Second.Properties["entity_id"])||
                         !JsonElement.DeepEquals(p.First.Properties["other_entity_id"],p.Second.Properties["other_entity_id"]))))
                    throw GraphObjectScriptPackageFile.Invalid();
            }
            next=TrackAttachment(next,baseline,target);
        }
        Change(next);return entry;
    }

    internal const int MaxObjectScriptGroup = 8;

    /// <summary>Identifies the exact target which prevented a cumulative group edit.</summary>
    internal sealed class ObjectScriptGroupTargetException(Guid target,Exception error):InvalidOperationException(error.Message,error)
    {
        internal Guid Target { get; }=target;
    }

    /// <summary>One exact object and its separately reviewed symbolic resource and contact bindings.</summary>
    internal sealed record ObjectScriptGroupTarget(Guid Target,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? Animations=null,
        IReadOnlyDictionary<Guid,Guid>? Partners=null,IReadOnlyDictionary<Guid,string>? Keys=null,IReadOnlyDictionary<Guid,int>? Values=null);

    /// <summary>Validate independent copies of a self-contained package without implicit bindings.</summary>
    internal void ValidateObjectScriptGroup(GraphDocument package,IReadOnlyList<Guid> targets)
        =>_ = PrepareObjectScriptGroup(package,UnboundGroup(package,targets),false,null);

    /// <summary>Attach a self-contained package with one Undo; bound packages must use the reviewed API.</summary>
    internal Guid[] AttachObjectScriptGroup(GraphDocument package,IReadOnlyList<Guid> targets,bool track=false,GraphDocument? sourceFile=null)
        =>AttachReviewedObjectScriptGroup(package,UnboundGroup(package,targets),track,sourceFile);

    /// <summary>Preserve the strict original API: never infer a missing animation or contact assignment.</summary>
    private static ObjectScriptGroupTarget[] UnboundGroup(GraphDocument package,IReadOnlyList<Guid> targets)
    {
        GraphObjectScriptPackageFile.Validate(package);
        if(GraphObjectScriptPairBindings.Read(package).Length!=0||GraphObjectScriptAnimationBindings.Read(package).Length!=0||
            targets.Count is < 2 or > MaxObjectScriptGroup)
            throw GraphObjectScriptPackageFile.Invalid();
        return targets.Select(id=>new ObjectScriptGroupTarget(id)).ToArray();
    }

    /// <summary>Validate all explicit target bindings cumulatively, including shared contact subscriptions and graph limits.</summary>
    internal void ValidateReviewedObjectScriptGroup(GraphDocument package,IReadOnlyList<ObjectScriptGroupTarget> targets)
        =>_ = PrepareObjectScriptGroup(package,targets,false,null);

    /// <summary>Publish all independent reviewed copies in one history entry, or none if any assignment fails.</summary>
    internal Guid[] AttachReviewedObjectScriptGroup(GraphDocument package,IReadOnlyList<ObjectScriptGroupTarget> targets,
        bool track=false,GraphDocument? sourceFile=null)
    {
        var (next,entries)=PrepareObjectScriptGroup(package,targets,track,sourceFile);
        Change(next);
        return entries;
    }

    /// <summary>Review complete explicit private defaults by variable UUID, preserving parameter declarations and bounds.</summary>
    internal static GraphDocument ReviewObjectScriptValues(GraphDocument package,IReadOnlyDictionary<Guid,int> values)
    {
        if(values.Count!=package.Variables.Length||package.Variables.Any(variable=>!values.ContainsKey(variable.Id)))
            throw GraphObjectScriptPackageFile.Invalid();
        var templates=GraphObjectScriptPackageFile.PortableParameters(package);
        var declarations=package.Variables.Select(variable=>
        {
            int value=values[variable.Id];
            if(templates.TryGetValue(variable.Id,out var template)&&(value<template.Minimum||value>template.Maximum))
                throw new InvalidOperationException(EditorLocalization.Format(IsColorParameter(package,variable.Id,template)?
                    "ObjScriptInvalidColor":"ObjScriptInvalidValue",variable.Name));
            return variable with{DefaultValue=JsonSerializer.SerializeToElement(value)};
        }).ToArray();
        return package with{Variables=declarations};
    }

    /// <summary>Apply exact event-entry keyboard choices only; all other source properties and identities remain unchanged.</summary>
    internal static GraphDocument ReviewObjectScriptKeys(GraphDocument package,IReadOnlyDictionary<Guid,string> keys)
    {
        var entries=package.Events.Where(e=>IsKeyEvent(e.EventTypeId)).ToArray();
        var used=new HashSet<(string Type,string Key)>();
        if(keys.Count!=entries.Length||entries.Any(e=>!keys.TryGetValue(e.EntryNodeId,out var key)||
            !GraphInputKeys.IsSupported(key)||!used.Add((e.EventTypeId,key))))
            throw new InvalidOperationException(EditorLocalization.Get("GraphKeyInvalid"));
        return package with{Nodes=package.Nodes.Select(node=>keys.TryGetValue(node.Id,out var key)?
            node with{Properties=new(node.Properties){["key"]=JsonSerializer.SerializeToElement(key)}}:node).ToArray()};
    }

    /// <summary>Use an isolated graph so later targets see subscriptions already claimed by earlier targets.</summary>
    private (GraphDocument Document,Guid[] Entries) PrepareObjectScriptGroup(GraphDocument package,IReadOnlyList<ObjectScriptGroupTarget> targets,
        bool track,GraphDocument? sourceFile)
    {
        GraphObjectScriptPackageFile.Validate(package);
        if(targets.Count is < 2 or > MaxObjectScriptGroup||targets.Select(target=>target.Target).Distinct().Count()!=targets.Count||
            targets.Any(target=>!_sceneEntities.Contains(target.Target)))
            throw GraphObjectScriptPackageFile.Invalid();
        var staged=CreateIsolatedDraft();
        var entries=new Guid[targets.Count];
        for(int i=0;i<targets.Count;i++)
        {
            var target=targets[i];
            try
            {
                var reviewed=target.Values is null?package:ReviewObjectScriptValues(package,target.Values);
                if(target.Keys is not null)reviewed=ReviewObjectScriptKeys(reviewed,target.Keys);
                entries[i]=staged.AttachObjectScript(reviewed,target.Target,track:track,sourceFile:sourceFile??package,
                    animationBindings:target.Animations,pairBindings:target.Partners);
            }
            catch(Exception error) when(error is GraphDiagnosticException||error is InvalidDataException||error is InvalidOperationException)
            {throw new ObjectScriptGroupTargetException(target.Target,error);}
        }
        return(staged.Document,entries);
    }

    /// <summary>Read-only component preflight shared by the library preview and full attachment.</summary>
    internal GraphObjectScriptPackageFile.Components MissingObjectScriptComponents(GraphDocument package,Guid target)=>
        MissingObjectScriptComponents(GraphObjectScriptPackageFile.RequiredComponents(package),target);

    internal GraphObjectScriptPackageFile.Components MissingObjectScriptComponents(GraphObjectScriptPackageFile.Components components,Guid target)=>
        components&~((_sceneAnimations.Contains(target)?GraphObjectScriptPackageFile.Components.Animation:0)|
            (_sceneEmitters.Contains(target)?GraphObjectScriptPackageFile.Components.Particles:0)|
            (_sceneLights.Contains(target)?GraphObjectScriptPackageFile.Components.Light:0)|
            (_transformTargets.Contains(target)?GraphObjectScriptPackageFile.Components.FreeTransform:0)|
            (_dynamicBodies.Contains(target)?GraphObjectScriptPackageFile.Components.DynamicBody:0)|
            (_angularBodies.Contains(target)?GraphObjectScriptPackageFile.Components.AngularBody:0));

    /// <summary>Report immediate incompatibilities only; exact slot/value choices still require full validation.
    /// Distinct-slot feasibility matches the existing attachment validators, never choosing a target for the user.</summary>
    internal string? ObjectScriptAvailability(GraphDocument package,Guid target,ObjectScriptRequirements? requirements=null,
        Func<GraphObjectScriptAnimationBindings.Slot,Guid[]>? animationChoices=null)
    {
        var profile=requirements??ObjectScriptRequirements.Read(package);
        var missing=MissingObjectScriptComponents(profile.Components,target);
        if(missing!=GraphObjectScriptPackageFile.Components.None)
            return EditorLocalization.Format("ObjScriptMissingComponents",GraphObjectScriptPackageFile.ComponentNames(missing));
        if(profile.EventTypes.Any(type=>!IsContactEvent(type)&&!ObjectEventAvailable(target,type))||
            Document.Events.Length+profile.EventCount>64||Document.Nodes.Length+profile.NodeCount>GraphCompiler.MaxGraphNodes)
            return EditorLocalization.Get("ObjScriptLibraryEventsUnavailable");
        if(!ObjectScriptRequirements.HasDistinctAssignments(profile.PairSlots.Select(slot=>ObjectPairBindingChoices(target,slot)).ToArray()))
            return EditorLocalization.Get("ObjPairBindingInvalid");
        // Distinct clip IDs and distinct marker IDs are required independently, exactly as ValidateAnimationBindings.
        if(profile.AnimationSlots.GroupBy(slot=>slot.Key.Field).Any(group=>!ObjectScriptRequirements.HasDistinctAssignments(
            group.Select(slot=>animationChoices?.Invoke(slot)??ObjectAnimationBindingChoices(target,slot)).ToArray())))
            return EditorLocalization.Get("ObjAnimationBindingInvalid");
        foreach(var group in profile.Keys)
            if(group.Count>FreeInputKeys(target,group.Type).Length)
                return EditorLocalization.Get("GraphKeyInvalid");
        return null;
    }

    private (GraphDocument Document,Guid Entry) PrepareObjectScriptAttachment(GraphDocument package,Guid target,string? key,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? animationBindings,IReadOnlyDictionary<Guid,Guid>? pairBindings)
    {
        GraphObjectScriptPackageFile.Validate(package);
        ValidatePairBindings(target,GraphObjectScriptPairBindings.Read(package),pairBindings);
        ValidateAnimationBindings(target,GraphObjectScriptAnimationBindings.Read(package),animationBindings);
        var missing=MissingObjectScriptComponents(package,target);
        if(missing!=GraphObjectScriptPackageFile.Components.None)
            throw new InvalidOperationException(EditorLocalization.Format("ObjScriptMissingComponents",GraphObjectScriptPackageFile.ComponentNames(missing)));
        var evt=package.Events[0];
        if(package.Events.Any(e=>!IsContactEvent(e.EventTypeId)&&!ObjectEventAvailable(target,e.EventTypeId))||Document.Events.Length+package.Events.Length>64||target==GraphObjectScriptPackageFile.Self||
            Document.Nodes.Length+package.Nodes.Length>GraphCompiler.MaxGraphNodes||GraphNodeNotes.Read(Document) is not {} notes)
            throw GraphObjectScriptPackageFile.Invalid();
        if(IsKeyEvent(evt.EventTypeId))
        {
            key??=ReadValue(package.Nodes.Single(n=>n.Id==evt.EntryNodeId),"key");
            if(!InputEventAvailable(target,evt.EventTypeId,key))
                throw GraphObjectScriptPackageFile.Invalid();
        }
        else if(key is not null)throw GraphObjectScriptPackageFile.Invalid();
        var functions=package.Functions.Select(raw=>GraphFunction.TryRead(raw,out var f)?f!:throw GraphObjectScriptPackageFile.Invalid()).ToArray();
        var ids=package.Nodes.Select(n=>n.Id).Concat(functions.Select(f=>f.Id)).ToDictionary(id=>id,_=>Guid.NewGuid());
        var variables=package.Variables.Select(v=>v.Id).Concat(functions.SelectMany(f=>f.Inputs.Concat(f.Outputs).Select(p=>p.Id)))
            .ToDictionary(id=>id,_=>Guid.NewGuid());
        var names=Document.Variables.Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string NewName(string original)
        {
            string root=original.Length>65?original[..65]:original;string name=root;
            for(int i=2;!names.Add(name);i++)name=root+" "+i;
            return name;
        }
        var functionNames=LocalFunctions().Select(f=>f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        string FunctionName(string original)
        {
            if(functionNames.Add(original))return original;
            for(int i=2;i<=GraphFunction.MaxFunctions+1;i++)
            {
                string suffix=" ("+i+")",name=original[..Math.Min(original.Length,80-suffix.Length)]+suffix;
                if(functionNames.Add(name))return name;
            }
            throw GraphObjectScriptPackageFile.Invalid();
        }
        GraphFunctionParameter Param(GraphFunctionParameter p)=>p with{Id=variables[p.Id]};
        var copiedFunctions=functions.Select(f=>(f with{Id=ids[f.Id],EntryNodeId=ids[f.EntryNodeId],Name=FunctionName(f.Name),
            Inputs=f.Inputs.Select(Param).ToArray(),Outputs=f.Outputs.Select(Param).ToArray()}).Write()).ToArray();
        JsonElement BindingValue(JsonElement value)=>value.ValueKind==JsonValueKind.String&&value.TryGetGuid(out var id)
            ?JsonSerializer.SerializeToElement(variables[id]):value;
        double offset=Document.Nodes.Length==0?0:Document.Nodes.Max(n=>n.Position.Y)+360-package.Nodes.Min(n=>n.Position.Y);
        var copies=package.Nodes.Select(n=>
        {
            var props=new Dictionary<string,JsonElement>(n.Properties);
            foreach(var p in n.Properties)
                if(p.Key=="entity_id")props[p.Key]=JsonSerializer.SerializeToElement(target);
                else if(GraphObjectScriptPackageFile.VariableProperty(p.Key))props[p.Key]=JsonSerializer.SerializeToElement(variables[ReadId(n,p.Key)!.Value]);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&p.Key=="function_id")props[p.Key]=JsonSerializer.SerializeToElement(ids[ReadId(n,p.Key)!.Value]);
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs"))
                    props[p.Key]=JsonSerializer.SerializeToElement(p.Value.EnumerateObject().ToDictionary(binding=>variables[Guid.Parse(binding.Name)].ToString("D"),binding=>BindingValue(binding.Value)));
            if(IsContactEvent(n.NodeTypeId))
            {
                if(!TryPairParticipant(n,GraphObjectScriptPackageFile.Self,out var source,out bool ownerFirst))
                    throw GraphObjectScriptPackageFile.Invalid();
                bool sensor=GraphNodeTypes.IsSensorEvent(n.NodeTypeId);
                var binding=ObjectPairTargets(target,n.NodeTypeId,sensor?ownerFirst:null).Single(p=>p.Other==pairBindings![source]);
                props["entity_id"]=JsonSerializer.SerializeToElement(binding.First);
                props["other_entity_id"]=JsonSerializer.SerializeToElement(binding.Second);
            }
            if(GraphObjectScriptAnimationBindings.Reference(n) is {} slot)props[slot.Field]=JsonSerializer.SerializeToElement(animationBindings![slot]);
            if(n.Id==evt.EntryNodeId&&key is not null)props["key"]=JsonSerializer.SerializeToElement(key);
            return n with{Id=ids[n.Id],Properties=props,Position=n.Position with{Y=n.Position.Y+offset}};
        }).ToArray();
        foreach(var note in GraphNodeNotes.Read(package)!)notes[ids[note.Key]]=note.Value;
        var next=GraphNodeNotes.Write(Document with
        {
            Nodes=Document.Nodes.Concat(copies).ToArray(),
            Functions=Document.Functions.Concat(copiedFunctions).ToArray(),
            Events=Document.Events.Concat(package.Events.Select(e=>e with{Id=Guid.NewGuid(),EntryNodeId=ids[e.EntryNodeId],Name=package.Name})).ToArray(),
            Variables=Document.Variables.Concat(package.Variables.Select(v=>v with{Id=variables[v.Id],Name=NewName(v.Name)})).ToArray(),
            Connections=Document.Connections.Concat(package.Connections.Select(e=>e with{Id=Guid.NewGuid(),FromNodeId=ids[e.FromNodeId],ToNodeId=ids[e.ToNodeId]})).ToArray()
        },notes);
        next=WithObjectRuleOwners(next,package.Events.Select(e=>new KeyValuePair<Guid,Guid>(ids[e.EntryNodeId],target)));
        var templates=GraphObjectScriptPackageFile.PortableParameters(package).ToDictionary(p=>variables[p.Key],p=>p.Value);
        next=BindImportedParameters(next,target,next.Variables.Skip(Document.Variables.Length),templates);
        _=CompileDocument(next);
        return(next,ids[evt.EntryNodeId]);
    }

    internal sealed record BranchEdit(Guid SourceEntry, Guid Entry, Guid Owner, Guid Node, string Type, string Field,
        JsonElement Before, JsonElement After);
    internal sealed record BranchReview(GraphDocument Source, Guid Entry, List<BranchEdit> Edits);

    /// <summary>Match closed branches by named ports and variable usage, never by display name or array order.</summary>
    internal BranchReview CompareObjectBranches(Guid entry, Guid owner)
    {
        var result = new BranchReview(Document, entry, new());
        var nodes = Document.Nodes.ToDictionary(n => n.Id);
        if (!nodes.TryGetValue(entry,out var root) || !GraphObjectScriptPackageFile.PortableEvent(root) || IsContactEvent(root.NodeTypeId) ||
            !Document.Events.Any(e => e.EntryNodeId == entry)) return result;
        var outgoing = Document.Connections.ToLookup(e => e.FromNodeId);
        var incoming = Document.Connections.ToLookup(e => e.ToNodeId);
        var starts = Document.Events.Select(e => e.EntryNodeId).ToHashSet();

        // A node fed by another event must never be edited through this operation.
        HashSet<Guid>? ClosedBranch(Guid start)
        {
            var ids = new HashSet<Guid>();
            var queue = new Queue<Guid>();
            queue.Enqueue(start);
            while (queue.TryDequeue(out var id))
                if (ids.Add(id)) foreach (var edge in outgoing[id]) queue.Enqueue(edge.ToNodeId);
            if (ids.Any(id => !nodes.ContainsKey(id) || id != start && starts.Contains(id) ||
                incoming[id].Any(edge => !ids.Contains(edge.FromNodeId)))) return null;
            return ids;
        }
        var original = ClosedBranch(entry);
        if (original is null || ObjectRuleBranchOwner(Document,entry)!=owner) return result;
        foreach (var other in Document.Events.Where(e => e.EntryNodeId != entry && e.EventTypeId == root.NodeTypeId))
        {
            var target = ClosedBranch(other.EntryNodeId);
            if (target is null || target.Count != original.Count || target.Overlaps(original)) continue;
            if(ObjectRuleBranchOwner(Document,other.EntryNodeId) is not Guid targetOwner||targetOwner==owner||!_sceneEntities.Contains(targetOwner))continue;
            Guid[] owners=[targetOwner];
            var mapping = new Dictionary<Guid,Guid>();
            var variables = new Dictionary<Guid,Guid>();
            var changes = new List<BranchEdit>();
            var work = new Queue<(Guid From,Guid To)>();
            work.Enqueue((entry,other.EntryNodeId));

            bool Match()
            {
                while (work.TryDequeue(out var pair))
                {
                    if (mapping.TryGetValue(pair.From,out var known))
                    {
                        if (known != pair.To) return false;
                        continue;
                    }
                    mapping.Add(pair.From,pair.To);
                    var a = nodes[pair.From];
                    var b = nodes[pair.To];
                    if (a.NodeTypeId != b.NodeTypeId || a.NodeVersion != b.NodeVersion ||
                        a.Properties.Count != b.Properties.Count ||
                        !GraphObjectScriptPackageFile.Allowed(a.NodeTypeId) && a.NodeTypeId != GraphNodeTypes.CallFunction) return false;
                    foreach (var (field,value) in a.Properties)
                    {
                        if (!b.Properties.TryGetValue(field,out var old)) return false;
                        if (field == "entity_id")
                        {
                            if (ReadId(a,field) != owner || ReadId(b,field) != owners[0]) return false;
                            continue;
                        }
                        if (GraphObjectScriptPackageFile.VariableProperty(field))
                        {
                            if (ReadId(a,field) is not Guid left || ReadId(b,field) is not Guid right) return false;
                            if (!variables.TryAdd(left,right) && variables[left] != right) return false;
                            continue;
                        }
                        // Preserve the target's event binding, local functions and argument maps.
                        if (field is "key" or "function_id" or "inputs" or "outputs" || old.GetRawText() == value.GetRawText()) continue;
                        if(GraphObjectScriptAnimationBindings.IsReference(field))return false;
                        if (field is not ("value" or "text" or "visible" or "percent" or "rgb" or "x_percent" or "y_percent"
                            or "x_tenths" or "y_tenths" or "degrees" or "x" or "y")) return false;
                        changes.Add(new(entry,other.EntryNodeId,owners[0],b.Id,b.NodeTypeId,field,old,value));
                    }
                    var outputs = outgoing[b.Id].ToArray();
                    if (outputs.Length != outgoing[a.Id].Count()) return false;
                    foreach (var edge in outgoing[a.Id])
                    {
                        var matches = outputs.Where(e => e.FromPortId == edge.FromPortId && e.ToPortId == edge.ToPortId).ToArray();
                        if (matches.Length != 1) return false;
                        work.Enqueue((edge.ToNodeId,matches[0].ToNodeId));
                    }
                }
                return mapping.Count == original.Count && mapping.Values.Distinct().Count() == target.Count &&
                    variables.Values.Distinct().Count() == variables.Count;
            }
            if (Match()) result.Edits.AddRange(changes);
        }
        return result;
    }

    /// <summary>Combine only reviewed changes from one revision. One target field has exactly one source.</summary>
    internal void ApplyObjectBatch(IReadOnlyCollection<BranchReview> reviews, IReadOnlyCollection<BranchEdit> selected)
    {
        if (reviews.Count == 0 || reviews.Any(r => !ReferenceEquals(r.Source,Document)))
            throw GraphObjectScriptPackageFile.Invalid();
        var combined = new BranchReview(Document, reviews.First().Entry, reviews.SelectMany(r => r.Edits).ToList());
        ApplyBranchReview(combined,selected);
    }

    /// <summary>Reject stale previews and compile the entire proposed change before committing one undo step.</summary>
    internal void ApplyBranchReview(BranchReview review, IReadOnlyCollection<BranchEdit> selected)
    {
        if (!ReferenceEquals(review.Source,Document) || selected.Count == 0 ||
            selected.GroupBy(e => (e.Node,e.Field)).Any(g => g.Count() > 1) ||
            selected.Except(review.Edits).Any()) throw GraphObjectScriptPackageFile.Invalid();
        var byNode = selected.ToLookup(e => e.Node);
        var next = Document with { Nodes = Document.Nodes.Select(n =>
        {
            if (!byNode.Contains(n.Id)) return n;
            var properties = new Dictionary<string,JsonElement>(n.Properties);
            foreach (var change in byNode[n.Id]) properties[change.Field] = change.After;
            return n with { Properties = properties };
        }).ToArray() };
        CompileDocument(next);
        Change(next);
    }

    private const string LinkMetadata = "forge_object_script_links_v1";
    private sealed record LinkedVariable(Guid Local, JsonElement Baseline);
    internal sealed record ScriptWire(Guid From,string Output,Guid To,string Input);

    /// <summary>Compare endpoints independently of connection IDs and file ordering.</summary>
    private static JsonElement WireSnapshot(GraphDocument graph,Dictionary<Guid,Guid>? mapping=null)
    {
        Guid Local(Guid id)=>mapping is null ? id : mapping[id];
        return JsonSerializer.SerializeToElement(graph.Connections.Select(c=>
            new ScriptWire(Local(c.FromNodeId),c.FromPortId,Local(c.ToNodeId),c.ToPortId))
            .OrderBy(w=>w.From).ThenBy(w=>w.Output,StringComparer.Ordinal)
            .ThenBy(w=>w.To).ThenBy(w=>w.Input,StringComparer.Ordinal).ToArray());
    }

    private sealed record Link(Guid Owner, Dictionary<Guid,Guid> Nodes,
        Dictionary<Guid,Dictionary<string,JsonElement>> Values, Dictionary<Guid,LinkedVariable>? Defaults=null,JsonElement? Wiring=null);
    internal sealed record FileEdit(Guid Owner, Guid Node, string Type, string Field,
        JsonElement Baseline, JsonElement Local, JsonElement Incoming, bool IsVariable=false,bool IsWiring=false,
        Dictionary<Guid,Guid>? Added=null,Guid[]? Removed=null,bool LocalRemoval=false,Dictionary<Guid,Guid>? Bindings=null,
        Dictionary<Guid,GraphVariable>? AddedVariables=null,Dictionary<Guid,GraphEvent>? AddedEvents=null,
        Dictionary<Guid,string>? EventKeys=null,Dictionary<Guid,ObjectPairBinding>? EventPairs=null,Guid[]? PairParticipants=null,Guid InstanceAnchor=default)
    {
        internal bool Conflict => LocalRemoval || !JsonElement.DeepEquals(Baseline,Local) && !JsonElement.DeepEquals(Local,Incoming);
        // Deletions and new subscriptions require individual review even when the baseline has not diverged.
        internal bool SafeForAutomaticSelection=>!Conflict&&Removed is not {Length:>0}&&AddedEvents is not {Count:>0};
    }
    internal sealed record FileReview(GraphDocument Source, GraphDocument Package, List<FileEdit> Edits, int Matched, int Skipped);

    /// <summary>Track only known editable literals. References, bindings and keyboard assignments remain local.</summary>
    private static bool SyncLiteral(string field) => field is "value" or "text" or "visible" or "percent" or "rgb"
        or "x_percent" or "y_percent" or "x_tenths" or "y_tenths" or "degrees" or "x" or "y" or "mode"
        or "interval_ticks" or "repeat" or "change_direction" or "watch_threshold";

    /// <summary>Allow integer actions and comparisons whose operands can be mapped to this instance.</summary>
    private static bool ScriptIntegerNode(string type)=>type is
        GraphNodeTypes.SetInt or GraphNodeTypes.AddInt or GraphNodeTypes.SubtractInt or
        GraphNodeTypes.MultiplyInt or GraphNodeTypes.DivideInt or GraphNodeTypes.ModuloInt or
        GraphNodeTypes.BranchIntGe or GraphNodeTypes.BranchIntGt or GraphNodeTypes.BranchIntLe or
        GraphNodeTypes.BranchIntLt or GraphNodeTypes.BranchIntEq or GraphNodeTypes.BranchIntNe;

    /// <summary>Pair participants are source anchors, not synchronizable literals.</summary>
    private static bool TrackedPairField(GraphNode node,string field)=>
        IsContactEvent(node.NodeTypeId)&&(field is "entity_id" or "other_entity_id");

    /// <summary>Read the counterpart of an exact pair and record whether the supplied owner is first.</summary>
    private static bool TryPairParticipant(GraphNode node,Guid owner,out Guid other,out bool ownerFirst)
    {
        other=Guid.Empty;ownerFirst=false;
        if(!IsContactEvent(node.NodeTypeId)||ReadId(node,"entity_id") is not Guid first||
            ReadId(node,"other_entity_id") is not Guid second||first==second||first==Guid.Empty||second==Guid.Empty||
            first!=owner&&second!=owner)return false;
        ownerFirst=first==owner;other=ownerFirst?second:first;return true;
    }

    /// <summary>Recover the current per-instance mapping; local participant edits are never overwritten.
    /// All previously grouped subscriptions must still agree; unknown/new anchors require explicit attachment.</summary>
    private bool ReadTrackedPairBindings(Link link,IReadOnlyDictionary<Guid,GraphNode> source,
        IReadOnlyDictionary<Guid,GraphNode> nodes,out Dictionary<Guid,Guid> mapping)
    {
        mapping=new();
        foreach(var (original,local) in link.Nodes)
        {
            if(!nodes.TryGetValue(local,out var current)||!IsContactEvent(current.NodeTypeId))continue;
            if(!source.TryGetValue(original,out var incoming)||incoming.NodeTypeId!=current.NodeTypeId||
                !link.Values.TryGetValue(original,out var baseline)||
                !baseline.TryGetValue("entity_id",out var first)||!baseline.TryGetValue("other_entity_id",out var second)||
                !JsonElement.DeepEquals(first,incoming.Properties["entity_id"])||!JsonElement.DeepEquals(second,incoming.Properties["other_entity_id"])||
                !TryPairParticipant(incoming,GraphObjectScriptPackageFile.Self,out var symbolic,out bool sourceFirst)||
                !TryPairParticipant(current,link.Owner,out var counterpart,out bool localFirst)||
                ObjectRuleBranchOwner(Document,local)!=link.Owner||!_sceneEntities.Contains(counterpart))return false;
            bool sensor=GraphNodeTypes.IsSensorEvent(current.NodeTypeId);
            var physicalFirst=ReadId(current,"entity_id")!.Value;var physicalSecond=ReadId(current,"other_entity_id")!.Value;
            if(sensor?(sourceFirst!=localFirst||!_triggers.Contains(physicalFirst)||
                !_dynamicBodies.Contains(physicalSecond)||!_solidBodies.Contains(physicalSecond)):
                (!_dynamicBodies.Contains(physicalFirst)||!_solidBodies.Contains(physicalFirst)||!_solidBodies.Contains(physicalSecond)))return false;
            if(mapping.TryGetValue(symbolic,out var previous)){if(previous!=counterpart)return false;}
            else if(mapping.ContainsValue(counterpart))return false;
            else mapping.Add(symbolic,counterpart);
        }
        return true;
    }

    private static bool TrackedField(string key)=>SyncLiteral(key)||GraphObjectScriptPackageFile.VariableProperty(key);

    private static List<Link> ReadLinks(GraphDocument graph)
    {
        if (graph.Metadata is not {ValueKind:JsonValueKind.Object} meta ||
            !meta.TryGetProperty(LinkMetadata,out var data)) return [];
        var links = data.Deserialize<List<Link>>() ?? throw GraphObjectScriptPackageFile.Invalid();
        var seen = new HashSet<Guid>();
        var trackedVariables = new HashSet<Guid>();
        if (links.Any(link => link is null || link.Nodes is null || link.Values is null ||
            link.Defaults?.Values.Any(v=>v is null || !trackedVariables.Add(v.Local)) == true ||
            link.Nodes.Count is < 2 or > 64 || link.Nodes.Values.Any(id => !seen.Add(id)) ||
            link.Values.Any(p => !link.Nodes.ContainsKey(p.Key) || p.Value is null)))
            throw GraphObjectScriptPackageFile.Invalid();
        return links;
    }

    /// <summary>Preserve other editor metadata. No file paths or external dependencies enter the graph.</summary>
    private static GraphDocument WriteLinks(GraphDocument graph,List<Link> links)
    {
        var meta = graph.Metadata is {ValueKind:JsonValueKind.Object} raw
            ? raw.EnumerateObject().ToDictionary(p => p.Name,p => p.Value) : new Dictionary<string,JsonElement>();
        meta[LinkMetadata] = JsonSerializer.SerializeToElement(links);
        var next = graph with { Metadata = JsonSerializer.SerializeToElement(meta) };
        _ = GraphJson.Serialize(next);
        return next;
    }

    /// <summary>Attachment appends copies in package order. Persist source IDs even when the file is renamed.</summary>
    private GraphDocument TrackAttachment(GraphDocument next,GraphDocument package,Guid owner)
    {
        var links = ReadLinks(Document);
        var live = Document.Nodes.Select(n => n.Id).ToHashSet();
        links.RemoveAll(link => !link.Nodes.Values.Any(live.Contains));
        var ids = package.Nodes.Select((n,i) => (n.Id, Copy:next.Nodes[Document.Nodes.Length+i].Id))
            .ToDictionary(p => p.Id,p => p.Copy);
        var values = package.Nodes.ToDictionary(n=>n.Id,n=>n.Properties.Where(p=>SyncLiteral(p.Key)||GraphObjectScriptAnimationBindings.IsReference(p.Key)||TrackedPairField(n,p.Key))
            .ToDictionary(p=>p.Key,p=>p.Value));
        // Keep the file baseline even if the user overrides a default during attachment.
        var defaults = package.Variables.Select((v,i)=>(v.Id,
            Binding:new LinkedVariable(next.Variables[Document.Variables.Length+i].Id,
                v.DefaultValue ?? JsonSerializer.SerializeToElement(0))))
            .ToDictionary(p=>p.Id,p=>p.Binding);
        foreach (var copy in next.Nodes.Skip(Document.Nodes.Length).Select((node,i)=>(node,i)))
            foreach (var property in copy.node.Properties.Where(p=>GraphObjectScriptPackageFile.VariableProperty(p.Key)))
                values[package.Nodes[copy.i].Id][property.Key]=property.Value;
        links.Add(new Link(owner,ids,values,defaults,WireSnapshot(package,ids)));
        return WriteLinks(next,links);
    }

    /// <summary>Compare the selected file against each tracked instance, including compatible structural additions.</summary>
    internal FileReview CompareScriptFile(GraphDocument package,Guid? instanceAnchor=null)
    {
        GraphObjectScriptPackageFile.Validate(package);
        var nodes = Document.Nodes.ToDictionary(n=>n.Id);
        var source = package.Nodes.ToDictionary(n=>n.Id);
        var roots = Document.Events.Select(e=>e.EntryNodeId).ToHashSet();
        var edits = new List<FileEdit>();
        var locals = Document.Variables.ToDictionary(v=>v.Id);
        var incomingVars = package.Variables.ToDictionary(v=>v.Id);
        var incomingParameters=GraphObjectScriptPackageFile.PortableParameters(package);
        var localParameters=ParameterOwners(Document);
        var reservedNames = Document.Variables.Select(v=>v.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var eventOwners=ObjectRuleOwners(Document);
        var reservedKeys = Document.Nodes.Where(n=>IsKeyEvent(n.NodeTypeId))
            .Select(n=>(Type:n.NodeTypeId,Key:ReadValue(n,"key") ?? "",Owner:eventOwners.GetValueOrDefault(n.Id))).ToHashSet();
        var reservedTriggers = Document.Nodes.Where(n=>IsTrigger(n.NodeTypeId)||IsMovementEvent(n.NodeTypeId))
            .Select(n=>(n.NodeTypeId,IsMovementEvent(n.NodeTypeId)?eventOwners.GetValueOrDefault(n.Id):ReadId(n,"entity_id")??Guid.Empty)).ToHashSet();
        var reservedPairs=Document.Nodes.Where(n=>IsContactEvent(n.NodeTypeId))
            .Select(n=>(n.NodeTypeId,GraphContactPair.Create(ReadId(n,"entity_id")!.Value,ReadId(n,"other_entity_id")!.Value,
                GraphNodeTypes.IsSensorEvent(n.NodeTypeId)))).ToHashSet();
        int matched = 0, skipped = 0;
        var links=ReadLinks(Document);
        if(instanceAnchor is Guid requestedAnchor&&links.All(link=>link.Nodes.Values.Order().First()!=requestedAnchor))
            throw GraphObjectScriptPackageFile.Invalid();
        foreach (var link in links)
        {
            Guid trackedAnchor=link.Nodes.Values.Order().First();
            if(instanceAnchor is Guid requested&&trackedAnchor!=requested)continue;
            if (!package.Events.Any(e=>link.Nodes.ContainsKey(e.EntryNodeId))) continue;
            var ids = new Dictionary<Guid,Guid>(link.Nodes);
            var members = ids.Values.ToHashSet();
            if(!ReadTrackedPairBindings(link,source,nodes,out var pairBindings)){skipped++;continue;}
            var pairParticipants=pairBindings.Values.Order().ToArray();
            bool Compatible()
            {
                if (link.Defaults is {} map &&
                    map.Any(p=>!incomingVars.ContainsKey(p.Key) || !locals.ContainsKey(p.Value.Local)||
                        incomingParameters.TryGetValue(p.Key,out var template)&&
                        (!localParameters.TryGetValue(p.Value.Local,out var local)||local.Entity!=link.Owner||
                            local.Minimum!=template.Minimum||local.Maximum!=template.Maximum||local.Toggle!=template.Toggle))) return false;
                var newVariables = link.Defaults is null ? Array.Empty<Guid>() :
                    incomingVars.Keys.Where(id=>!link.Defaults.ContainsKey(id)).ToArray();
                if (newVariables.Length>0 && (package.Functions.Length!=0 ||
                    Document.Variables.Length+newVariables.Length>32)) return false;
                if (!_sceneEntities.Contains(link.Owner) || package.Nodes.Length>64) return false;
                var existingEvents=package.Events.Where(e=>ids.ContainsKey(e.EntryNodeId)).ToArray();
                var newEvents=package.Events.Where(e=>!ids.ContainsKey(e.EntryNodeId)).ToArray();
                if (existingEvents.Length==0 || existingEvents.Any(e=>!roots.Contains(ids[e.EntryNodeId])) ||
                    link.Nodes.Where(p=>roots.Contains(p.Value)).Any(p=>existingEvents.All(e=>e.EntryNodeId!=p.Key)) ||
                    Document.Events.Length+newEvents.Length>64) return false;
                var anchor=existingEvents[0].EntryNodeId;
                var added=source.Keys.Except(ids.Keys).ToDictionary(id=>id,_=>Guid.NewGuid());
                var removed=ids.Keys.Except(source.Keys).ToArray();
                bool localRemoval=false;
                var eventNodes=newEvents.SelectMany(e=>GraphObjectScriptPackageFile.Reachable(package,e.EntryNodeId)).ToHashSet();
                // Only complete independent new handlers can be appended; no shared old branch is reassigned.
                if (eventNodes.Any(id=>!added.ContainsKey(id)) ||
                    existingEvents.Any(e=>GraphObjectScriptPackageFile.Reachable(package,e.EntryNodeId).Overlaps(eventNodes))) return false;
                var candidateKeys=new HashSet<(string Type,string Key,Guid Owner)>(reservedKeys);
                var candidateTriggers=new HashSet<(string,Guid)>(reservedTriggers);
                var chosenKeys=new Dictionary<Guid,string>();
                var candidatePairs=new HashSet<(string,GraphContactPair)>(reservedPairs);
                var chosenPairs=new Dictionary<Guid,ObjectPairBinding>();
                var preferred=new Dictionary<string,string>();
                foreach (var ev in existingEvents.Where(e=>IsKeyEvent(e.EventTypeId)))
                    if (ReadValue(source[ev.EntryNodeId],"key") is {} original &&
                        nodes.TryGetValue(ids[ev.EntryNodeId],out var localNode) &&
                        ReadValue(localNode,"key") is {} localKey) preferred.TryAdd(original,localKey);
                foreach (var ev in newEvents)
                {
                    if (!IsContactEvent(ev.EventTypeId)&&!ObjectEventAvailable(link.Owner,ev.EventTypeId)) return false;
                    if (IsKeyEvent(ev.EventTypeId))
                    {
                        string original=ReadValue(source[ev.EntryNodeId],"key") ?? "";
                        string want=preferred.GetValueOrDefault(original,original);
                        bool Free(string key)=>!candidateKeys.Any(k=>k.Type==ev.EventTypeId&&k.Key==key&&(k.Owner==Guid.Empty||k.Owner==link.Owner));
                        var key=GraphInputKeys.All.FirstOrDefault(k=>k==want && Free(k)) ??
                            GraphInputKeys.All.FirstOrDefault(Free);
                        if (key is null) return false;
                        candidateKeys.Add((ev.EventTypeId,key,link.Owner));
                        chosenKeys.Add(ev.EntryNodeId,key);
                        preferred.TryAdd(original,key);
                    }
                    else if(IsContactEvent(ev.EventTypeId))
                    {
                        var incoming=source[ev.EntryNodeId];
                        if(!TryPairParticipant(incoming,GraphObjectScriptPackageFile.Self,out var symbolic,out bool sourceFirst)||
                            !pairBindings.TryGetValue(symbolic,out var localParticipant))return false;
                        bool sensor=GraphNodeTypes.IsSensorEvent(ev.EventTypeId);
                        var binding=ObjectPairTargets(link.Owner,ev.EventTypeId,sensor?sourceFirst:null).SingleOrDefault(p=>p.Other==localParticipant&&
                            (!sensor||(p.First==link.Owner)==sourceFirst));
                        if(binding is null||!candidatePairs.Add((ev.EventTypeId,GraphContactPair.Create(binding.First,binding.Second,sensor))))return false;
                        chosenPairs.Add(ev.EntryNodeId,binding);
                    }
                    else if ((IsTrigger(ev.EventTypeId)||IsMovementEvent(ev.EventTypeId))&&
                        !candidateTriggers.Add((ev.EventTypeId,link.Owner))) return false;
                }
                var newIds = newVariables.ToHashSet();
                // New declarations can enter only together with the new nodes that use them.
                if (newIds.Count>0 && source.Values.Where(n=>!added.ContainsKey(n.Id)).Any(n=>
                    n.Properties.Keys.Where(GraphObjectScriptPackageFile.VariableProperty)
                        .Any(k=>ReadId(n,k) is Guid id && newIds.Contains(id)))) return false;
                // References must belong to this copy. Never resolve a variable by its display name.
                if (added.Count+removed.Length>0)
                {
                    if (link.Wiring is null || package.Functions.Length!=0 ||
                        GraphNodeNotes.Read(Document) is not {} notes || GraphNodeNotes.Read(package) is not {} incomingNotes)
                        return false;
                    foreach (var id in added.Keys)
                    {
                        var action=source[id];
                        bool newHandler=eventNodes.Contains(id);
                        if ((!newHandler && incomingNotes.ContainsKey(id)) ||
                            (!newHandler && !action.Properties.ContainsKey("entity_id") && !ScriptIntegerNode(action.NodeTypeId)) ||
                            action.Properties.Keys.Any(k=>k!="entity_id" && !TrackedField(k) &&
                                !(newHandler && IsKeyEvent(action.NodeTypeId) && k=="key")&&
                                !(newHandler&&chosenPairs.ContainsKey(id)&&k=="other_entity_id"))) return false;
                        foreach (var key in action.Properties.Keys.Where(GraphObjectScriptPackageFile.VariableProperty))
                            if (ReadId(action,key) is not Guid variable || (link.Defaults?.ContainsKey(variable)!=true && !newIds.Contains(variable)))
                                return false;
                    }
                    foreach (var id in removed)
                    {
                        if (!nodes.TryGetValue(ids[id],out var action) || roots.Contains(action.Id) ||
                            notes.ContainsKey(action.Id) ||
                            (action.Properties.ContainsKey("entity_id") ? ReadId(action,"entity_id")!=link.Owner :
                                !ScriptIntegerNode(action.NodeTypeId)) ||
                            !link.Values.TryGetValue(id,out var saved) ||
                            action.Properties.Keys.Any(k=>k!="entity_id" && !TrackedField(k))) return false;
                        localRemoval |= saved.Any(p=>!action.Properties.TryGetValue(p.Key,out var value) ||
                            !JsonElement.DeepEquals(p.Value,value)) || action.Properties.Keys.Count(TrackedField)!=saved.Count;
                    }
                }
                foreach (var (original,local) in ids)
                {
                    if (removed.Contains(original)) continue;
                    if (!nodes.TryGetValue(local,out var n) || !source.TryGetValue(original,out var incoming) ||
                        n.NodeTypeId != incoming.NodeTypeId || n.NodeVersion != incoming.NodeVersion ||
                        !n.Properties.Keys.ToHashSet().SetEquals(incoming.Properties.Keys) ||
                        incoming.Properties.ContainsKey("entity_id") && !IsContactEvent(incoming.NodeTypeId)&&ReadId(n,"entity_id") != link.Owner) return false;
                    if(GraphObjectScriptAnimationBindings.Reference(incoming) is {} slot&&
                        (!link.Values.TryGetValue(original,out var recorded)||!recorded.TryGetValue(slot.Field,out var baselineSlot)||
                        !JsonElement.DeepEquals(baselineSlot,incoming.Properties[slot.Field])))return false;
                }
                var wires = Document.Connections.Where(c=>members.Contains(c.FromNodeId)||members.Contains(c.ToNodeId)).ToArray();
                if (wires.Any(c=>!members.Contains(c.FromNodeId)||!members.Contains(c.ToNodeId))) return false;
                var current = WireSnapshot(Document with { Connections=wires });
                foreach (var pair in added) ids.Add(pair.Key,pair.Value);
                var proposed = WireSnapshot(package,ids);
                if (link.Wiring is not {} baseline) return newIds.Count==0 && JsonElement.DeepEquals(current,proposed);
                if (!JsonElement.DeepEquals(baseline,proposed))
                {
                    var bindings=link.Defaults?.ToDictionary(p=>p.Key,p=>p.Value.Local) ?? new();
                    var declarations=new Dictionary<Guid,GraphVariable>();
                    foreach (var id in newVariables)
                    {
                        var incoming=incomingVars[id];
                        string root=incoming.Name.Length>65 ? incoming.Name[..65] : incoming.Name;
                        string name=root;
                        for (int i=2;!reservedNames.Add(name);i++) name=root+" "+i;
                        var variable=incoming with { Id=Guid.NewGuid(),Name=name };
                        bindings.Add(id,variable.Id);
                        declarations.Add(id,variable);
                    }
                    reservedKeys=candidateKeys;
                    reservedTriggers=candidateTriggers;
                    reservedPairs=candidatePairs;
                    var events=newEvents.ToDictionary(e=>e.EntryNodeId,e=>e with
                    { Id=Guid.NewGuid(),EntryNodeId=ids[e.EntryNodeId],Name=package.Name });
                    edits.Add(new(link.Owner,ids[anchor],"","wiring",baseline,current,proposed,IsWiring:true,
                        Added:added,Removed:removed.Select(id=>ids[id]).ToArray(),LocalRemoval:localRemoval,
                        Bindings:bindings,AddedVariables:declarations,AddedEvents:events,EventKeys:chosenKeys,
                        EventPairs:chosenPairs,PairParticipants:pairParticipants,InstanceAnchor:trackedAnchor));
                }
                else if (newIds.Count>0) return false;
                return true;
            }
            if (!Compatible()) { skipped++; continue; }
            matched++;
            if (link.Defaults is {} defaults)
            foreach (var (id,binding) in defaults)
            {
                var variable = locals[binding.Local];
                var value = incomingVars[id].DefaultValue ?? JsonSerializer.SerializeToElement(0);
                if (JsonElement.DeepEquals(binding.Baseline,value)) continue;
                edits.Add(new(link.Owner,variable.Id,variable.Name,"default",binding.Baseline,
                    variable.DefaultValue ?? JsonSerializer.SerializeToElement(0),value,true,PairParticipants:pairParticipants,InstanceAnchor:trackedAnchor));
            }
            foreach (var (original,values) in link.Values)
            foreach (var (field,baseline) in values)
            {
                if (!source.ContainsKey(original)) continue;
                var node = nodes[ids[original]];
                if (!SyncLiteral(field) || !source[original].Properties.TryGetValue(field,out var incoming) ||
                    JsonElement.DeepEquals(incoming,baseline)) continue;
                edits.Add(new(link.Owner,node.Id,node.NodeTypeId,field,baseline,node.Properties[field],incoming,PairParticipants:pairParticipants,InstanceAnchor:trackedAnchor));
            }
        }
        return new FileReview(Document,package,edits,matched,skipped);
    }

    /// <summary>Update only approved properties and their baselines in one undoable revision.</summary>
    internal void ApplyScriptFile(FileReview review,IReadOnlyCollection<FileEdit> selected)
    {
        if (!ReferenceEquals(review.Source,Document) || selected.Count==0 || selected.Except(review.Edits).Any())
            throw GraphObjectScriptPackageFile.Invalid();
        var links = ReadLinks(Document);
        var lookup = links.SelectMany(l=>l.Nodes.Select(pair=>(Id:pair.Value,Values:l.Values.GetValueOrDefault(pair.Key))))
            .ToDictionary(p=>p.Id,p=>p.Values);
        var edits = selected.Where(e=>!e.IsVariable && !e.IsWiring).ToLookup(e=>e.Node);
        var defaults = selected.Where(e=>e.IsVariable).ToDictionary(e=>e.Node);
        foreach (var link in links)
        {
            if (link.Defaults is not {} map) continue;
            foreach (var (id,binding) in map.ToArray())
                if (defaults.TryGetValue(binding.Local,out var edit))
                    map[id] = binding with { Baseline=edit.Incoming };
        }
        var next = Document with { Variables = Document.Variables.Select(v=>defaults.TryGetValue(v.Id,out var update)
            ? v with { DefaultValue=update.Incoming } : v).ToArray(), Nodes = Document.Nodes.Select(node =>
        {
            if (!edits.Contains(node.Id)) return node;
            var properties = new Dictionary<string,JsonElement>(node.Properties);
            foreach (var edit in edits[node.Id])
            {
                properties[edit.Field] = edit.Incoming;
                lookup[node.Id]![edit.Field] = edit.Incoming;
            }
            return node with { Properties=properties };
        }).ToArray() };
        // Replace a complete set together to avoid partial port rewrites.
        foreach (var edit in selected.Where(e=>e.IsWiring))
        {
            int index=links.FindIndex(l=>l.Nodes.ContainsValue(edit.Node));
            var link=links[index];
            var members=link.Nodes.Values.ToHashSet();
            if (edit.Added is {} added && edit.Removed is {} removed && added.Count+removed.Length>0)
            {
                // New variables and their consuming nodes share the same selected structural update.
                if (edit.AddedVariables is {Count:>0} declarations)
                {
                    foreach (var (original,variable) in declarations)
                        link.Defaults!.Add(original,new LinkedVariable(variable.Id,
                            variable.DefaultValue ?? JsonSerializer.SerializeToElement(0)));
                    next=next with { Variables=next.Variables.Concat(declarations.Values).ToArray() };
                    var sourceParameters=GraphObjectScriptPackageFile.PortableParameters(review.Package);
                    var templates=declarations.Where(p=>sourceParameters.ContainsKey(p.Key)).ToDictionary(p=>p.Value.Id,p=>sourceParameters[p.Key]);
                    next=BindImportedParameters(next,edit.Owner,declarations.Values,templates);
                }
                var anchor=next.Nodes.Single(n=>n.Id==edit.Node).Position;
                var originId=link.Nodes.Single(p=>p.Value==edit.Node).Key;
                var origin=review.Package.Nodes.Single(n=>n.Id==originId).Position;
                foreach (var id in link.Nodes.Where(p=>removed.Contains(p.Value)).Select(p=>p.Key).ToArray())
                {
                    link.Nodes.Remove(id);
                    link.Values.Remove(id);
                }
                var notes=GraphNodeNotes.Read(next) ?? throw GraphObjectScriptPackageFile.Invalid();
                var incomingNotes=GraphNodeNotes.Read(review.Package) ?? throw GraphObjectScriptPackageFile.Invalid();
                var actions=review.Package.Nodes.Where(n=>added.ContainsKey(n.Id)).Select(n=>
                {
                    link.Nodes.Add(n.Id,added[n.Id]);
                    var properties=new Dictionary<string,JsonElement>(n.Properties);
                    if (properties.ContainsKey("entity_id")) properties["entity_id"]=JsonSerializer.SerializeToElement(link.Owner);
                    if (edit.EventKeys?.TryGetValue(n.Id,out var eventKey)==true)
                        properties["key"]=JsonSerializer.SerializeToElement(eventKey);
                    if(edit.EventPairs?.TryGetValue(n.Id,out var pair)==true)
                    {
                        properties["entity_id"]=JsonSerializer.SerializeToElement(pair.First);
                        properties["other_entity_id"]=JsonSerializer.SerializeToElement(pair.Second);
                    }
                    if (incomingNotes.TryGetValue(n.Id,out var note)) notes[added[n.Id]]=note;
                    foreach (var key in n.Properties.Keys.Where(GraphObjectScriptPackageFile.VariableProperty))
                        properties[key]=JsonSerializer.SerializeToElement(link.Defaults![ReadId(n,key)!.Value].Local);
                    var anchors=properties.Where(p=>TrackedField(p.Key)).ToDictionary(p=>p.Key,p=>p.Value);
                    foreach(var reference in n.Properties.Where(p=>TrackedPairField(n,p.Key)))anchors[reference.Key]=reference.Value;
                    link.Values.Add(n.Id,anchors);
                    return n with { Id=added[n.Id],Properties=properties,Position=n.Position with {
                        X=anchor.X+(n.Position.X-origin.X),Y=anchor.Y+(n.Position.Y-origin.Y) } };
                }).ToArray();
                next=GraphNodeNotes.Write(next with {
                    Nodes=next.Nodes.Where(n=>!removed.Contains(n.Id)).Concat(actions).ToArray(),
                    Events=next.Events.Concat(edit.AddedEvents?.Values.AsEnumerable() ?? Enumerable.Empty<GraphEvent>()).ToArray()
                },notes);
                if(edit.AddedEvents is {} addedEvents)
                    next=WithObjectRuleOwners(next,addedEvents.Values.Select(e=>new KeyValuePair<Guid,Guid>(e.EntryNodeId,link.Owner)));
                if (next.Nodes.Length>GraphCompiler.MaxGraphNodes) throw GraphObjectScriptPackageFile.Invalid();
            }
            var retained=next.Connections.Where(c=>!members.Contains(c.FromNodeId)).ToArray();
            var mapped=review.Package.Connections.Select(c=>c with {
                FromNodeId=link.Nodes[c.FromNodeId],ToNodeId=link.Nodes[c.ToNodeId] });
            var existing=next.Connections.ToDictionary(c=>(c.FromNodeId,c.FromPortId,c.ToNodeId,c.ToPortId));
            next=next with { Connections=retained.Concat(mapped.Select(c=>
                existing.TryGetValue((c.FromNodeId,c.FromPortId,c.ToNodeId,c.ToPortId),out var old)
                    ? old : c with { Id=Guid.NewGuid() })).ToArray() };
            links[index]=link with { Wiring=edit.Incoming };
        }
        next = WriteLinks(next,links);
        CompileDocument(next);
        Change(next);
    }
}
