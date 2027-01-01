using System.Text.Json;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Portable event source and optional pure local functions, copied explicitly into a scene graph.</summary>
internal static class GraphObjectScriptPackageFile
{
    internal const string Extension=".forgeObjectScript";
    internal const string VersionKey="forge_object_script_version";
    internal static readonly Guid Self=new("ffffffff-ffff-4fff-8fff-ffffffffffff");
    internal static bool EventType(string type)=>type is GraphNodeTypes.TriggerEnter or GraphNodeTypes.TriggerExit or GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp or GraphNodeTypes.Timer or GraphNodeTypes.MovementStart or GraphNodeTypes.MovementStop or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker || GraphNodeTypes.IsPairEvent(type);
    /// <summary>Parameter watchers use v4 with detached parameter declarations; legacy files still forbid them.</summary>
    internal static bool IsParameterWatch(GraphNode node)=>node.NodeTypeId==GraphNodeTypes.Timer&&node.Properties.ContainsKey("variable_id");
    internal static bool PortableEvent(GraphNode node)=>EventType(node.NodeTypeId);
    internal static bool VariableProperty(string name)=>name is "variable_id" or "operand_variable_id" or "secondary_operand_variable_id" or "tertiary_operand_variable_id";
    internal static bool Allowed(string type)=>EventType(type)||type is GraphNodeTypes.End or GraphNodeTypes.Message or GraphNodeTypes.MessageInt or GraphNodeTypes.ClearMessage
        or GraphNodeTypes.SetInt or GraphNodeTypes.AddInt or GraphNodeTypes.SubtractInt or GraphNodeTypes.MultiplyInt or GraphNodeTypes.DivideInt or GraphNodeTypes.ModuloInt
        or GraphNodeTypes.BranchIntGe or GraphNodeTypes.BranchIntGt or GraphNodeTypes.BranchIntLe or GraphNodeTypes.BranchIntLt or GraphNodeTypes.BranchIntEq or GraphNodeTypes.BranchIntNe
        or GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint or GraphNodeTypes.SetMirror or GraphNodeTypes.FollowCamera
        or GraphNodeTypes.PlayMaterialAudio or GraphNodeTypes.ReadAnimationState or GraphNodeTypes.ControlAnimation or GraphNodeTypes.SelectAnimation or GraphNodeTypes.BranchAnimationClip or GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone
        or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint
        or GraphNodeTypes.SetVelocity2D or GraphNodeTypes.ApplyImpulse2D or GraphNodeTypes.SetAngularVelocity2D or GraphNodeTypes.ApplyAngularImpulse2D
        or GraphNodeTypes.SetPosition2D or GraphNodeTypes.Translate2D or GraphNodeTypes.SetRotation2D or GraphNodeTypes.Rotate2D or GraphNodeTypes.SetScale2D or GraphNodeTypes.ReadTransform2D;

    [Flags] internal enum Components { None=0,Animation=1,Particles=2,Light=4,FreeTransform=8,DynamicBody=16,AngularBody=32 }
    /// <summary>Derive required components directly from the validated nodes; no external asset is inferred.</summary>
    internal static Components RequiredComponents(GraphDocument graph)
    {
        Components result=Components.None;
        foreach(var node in graph.Nodes)
            result|=node.NodeTypeId switch
            {
                GraphNodeTypes.ControlAnimation or GraphNodeTypes.ReadAnimationState or GraphNodeTypes.SelectAnimation or GraphNodeTypes.BranchAnimationClip or GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker=>Components.Animation,
                GraphNodeTypes.ParticleBurst=>Components.Particles,
                GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint=>Components.Light,
                _ when GraphNodeTypes.IsTransformCommand(node.NodeTypeId)=>Components.FreeTransform,
                _ when GraphNodeTypes.IsPairPhysics2DCommand(node.NodeTypeId)=>Components.DynamicBody,
                _ when GraphNodeTypes.IsPhysics2DCommand(node.NodeTypeId)=>Components.AngularBody,
                _=>Components.None
            };
        return result;
    }

    /// <summary>Human-readable component requirements shared by attachment validation and the preview.</summary>
    internal static string ComponentNames(Components components)=>string.Join(", ",new[]{
        (Components.Animation,"ObjScriptAnimationComponent"),(Components.Particles,"GraphParticleTarget"),(Components.Light,"GraphLightTarget"),(Components.FreeTransform,"ObjScriptFreeTransform"),
        (Components.DynamicBody,"ObjScriptDynamicBody"),(Components.AngularBody,"ObjScriptAngularBody")}
        .Where(pair=>(components&pair.Item1)!=0).Select(pair=>EditorLocalization.Get(pair.Item2)));

    internal static InvalidDataException Invalid()=>new(EditorLocalization.Get("ObjectScriptFileInvalid"));

    /// <summary>Read strict v4 parameter settings. Labels are local to Self; every UUID is a declared variable.</summary>
    internal static Dictionary<Guid,SceneGraphDraft.ParameterOwner> PortableParameters(GraphDocument graph)
    {
        var result=new Dictionary<Guid,SceneGraphDraft.ParameterOwner>();
        if(graph.Metadata is not {ValueKind:JsonValueKind.Object} meta||!meta.TryGetProperty(SceneGraphDraft.ParameterOwnersKey,out var raw))
            return result;
        if(raw.ValueKind!=JsonValueKind.Object)throw Invalid();
        var variables=graph.Variables.ToDictionary(v=>v.Id);
        var labels=new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach(var pair in raw.EnumerateObject())
        {
            if(result.Count>=16||!Guid.TryParse(pair.Name,out var id)||!variables.TryGetValue(id,out var variable)||
                pair.Value.ValueKind!=JsonValueKind.Object)throw Invalid();
            var fields=pair.Value.EnumerateObject().Select(p=>p.Name).ToArray();
            if(fields.Length!=5||!fields.ToHashSet(StringComparer.Ordinal).SetEquals(["Entity","Label","Minimum","Maximum","Toggle"]))throw Invalid();
            SceneGraphDraft.ParameterOwner? info;
            try{info=pair.Value.Deserialize<SceneGraphDraft.ParameterOwner>();}catch(JsonException){throw Invalid();}
            if(info is null||info.Entity!=Self||info.Label is not {Length:>=1 and <=80}||string.IsNullOrWhiteSpace(info.Label)||
                !labels.Add(info.Label)||info.Minimum.HasValue!=info.Maximum.HasValue||info.Minimum>=info.Maximum||
                info.Toggle&&(info.Minimum!=0||info.Maximum!=1)||!result.TryAdd(id,info))throw Invalid();
            int number=0;
            if(variable.DefaultValue is {} value&&(value.ValueKind!=JsonValueKind.Number||!value.TryGetInt32(out number)))throw Invalid();
            if(number<info.Minimum||number>info.Maximum)throw Invalid();
        }
        return result;
    }

    /// <summary>Only a detached, complete closure is permitted: every object reference is Self; every variable is local.</summary>
    internal static void Validate(GraphDocument graph)
    {
        if(graph.Metadata is not {ValueKind:JsonValueKind.Object} meta||!meta.TryGetProperty(VersionKey,out var version)||
            version.ValueKind!=JsonValueKind.Number||!version.TryGetInt32(out int v)||v is not (1 or 2 or 3 or 4 or 5 or 6)||
            meta.EnumerateObject().Any(p=>p.Name is not (VersionKey or GraphNodeNotes.Key)&&
                (v<4||p.Name is not (SceneGraphDraft.ObjectRuleOwnersKey or SceneGraphDraft.ParameterOwnersKey))&&
                (v<5||p.Name!=GraphObjectScriptAnimationBindings.MetadataKey)&&
                (v!=6||p.Name!=GraphObjectScriptPairBindings.MetadataKey))||
            graph.Events is not {Length:>=1 and <=32}||graph.Events.Any(e=>e is null||!EventType(e.EventTypeId)||e.Id==Self)||
            (v==3 ? graph.Events.Length<2 : v<4&&graph.Events.Length!=1)||graph.Functions is null||
            (v==1&&graph.Functions.Length!=0)||(v==2&&graph.Functions.Length==0)||graph.Functions.Length>GraphFunction.MaxFunctions||
            graph.ExposedParameters is not {Length:0}||graph.Nodes is not {Length:>=2 and <=64}||
            graph.Variables is not {Length:<=16}||graph.Connections is null||
            graph.Nodes.Any(n=>n is null||n.Properties is null||n.Id==Self)||
            graph.Variables.Any(x=>x is null||x.Id==Self)||graph.GraphId==Self||
            graph.Connections.Any(e=>e is null||e.Id==Self)||
            graph.Name is not {Length:>0 and <=72}||!GraphNodeNotes.Valid(graph.Name))
            throw Invalid();
        // v4/v5 are explicit, never inferred from arbitrary file UUIDs. The older formats retain their exact constraints.
        if(v>=4&&(!SceneGraphDraft.TryReadObjectRuleOwners(graph,out var owners)||
            owners.Count!=graph.Events.Length||owners.Values.Any(owner=>owner!=Self)||
            !owners.Keys.ToHashSet().SetEquals(graph.Events.Select(e=>e.EntryNodeId))))throw Invalid();
        var portableParameters=v>=4?PortableParameters(graph):new Dictionary<Guid,SceneGraphDraft.ParameterOwner>();
        // The entire candidate is compiled before following calls; no unknown properties or malformed argument maps survive.
        var onlySelf=new HashSet<Guid>{Self};
        var animationSlots=GraphObjectScriptAnimationBindings.Read(graph);
        if(v<5&&animationSlots.Length!=0||v==5&&animationSlots.Length==0)throw Invalid();
        var pairSlots=GraphObjectScriptPairBindings.Read(graph);
        if((v==6)!=(pairSlots.Length>0))throw Invalid();
        var pairEvents=graph.Nodes.Where(n=>GraphNodeTypes.IsPairEvent(n.NodeTypeId)).ToArray();
        if(pairEvents.Any(n=>!graph.Events.Any(e=>e.EntryNodeId==n.Id&&e.EventTypeId==n.NodeTypeId)))throw Invalid();
        var entities=pairSlots.Select(slot=>slot.Source).Append(Self).ToHashSet();
        var triggers=new HashSet<Guid>(onlySelf);
        var solids=new HashSet<Guid>();
        var dynamic=new HashSet<Guid>(onlySelf);
        foreach(var n in pairEvents)
        {
            var first=SceneGraphDraft.ReadId(n,"entity_id")!.Value;
            var second=SceneGraphDraft.ReadId(n,"other_entity_id")!.Value;
            if(GraphNodeTypes.IsSensorEvent(n.NodeTypeId)){triggers.Add(first);dynamic.Add(second);solids.Add(second);}
            else{dynamic.Add(first);solids.Add(first);solids.Add(second);}
        }
        // An independent zone owner may also have a solid collider. The destination scene's
        // directed-role binding validates its actual independent zone and dynamic body membership.
        var clips=new Dictionary<Guid,IReadOnlySet<Guid>>{{Self,animationSlots.Where(s=>s.Key.Field=="clip_id").Select(s=>s.Key.Source).ToHashSet()}};
        var markers=new Dictionary<Guid,IReadOnlySet<Guid>>{{Self,animationSlots.Where(s=>s.Key.Field=="marker_id").Select(s=>s.Key.Source).ToHashSet()}};
        _=GraphCompiler.Compile(graph,sceneTriggers:triggers,sceneEntities:entities,transformTargets:onlySelf,dynamicBodies:dynamic,solidBodies:v==6?solids:null,angularBodies:onlySelf,sceneAnimations:onlySelf,sceneLights:onlySelf,sceneEmitters:onlySelf,animationClips:clips,animationMarkers:markers);
        var reached=new HashSet<Guid>();
        foreach(var evt in graph.Events)
        {
            var eventNode=graph.Nodes.Single(n=>n.Id==evt.EntryNodeId);
            if(!PortableEvent(eventNode))throw Invalid();
            if(IsParameterWatch(eventNode))
            {
                if(v<4||SceneGraphDraft.ReadId(eventNode,"variable_id") is not Guid watched||
                    !portableParameters.TryGetValue(watched,out var parameter))throw Invalid();
                int direction=eventNode.Properties["change_direction"].GetInt32();
                int? bound=direction==2?parameter.Maximum:direction==-2?parameter.Minimum:null;
                if(direction is 2 or -2&&(bound is null||eventNode.Properties["watch_threshold"].GetInt32()!=bound))throw Invalid();
            }
            var branch=Reachable(graph,evt.EntryNodeId);
            if(v<4&&!graph.Nodes.Any(n=>branch.Contains(n.Id)&&SceneGraphDraft.ReadId(n,"entity_id")==Self))
                throw Invalid();
            reached.UnionWith(branch);
        }
        var eventNodes=graph.Nodes.Where(n=>reached.Contains(n.Id)).ToArray();
        if(eventNodes.Any(n=>!Allowed(n.NodeTypeId)&&!(v>=2&&n.NodeTypeId==GraphNodeTypes.CallFunction)))throw Invalid();
        var (functions,bodyIds)=FunctionClosure(graph,eventNodes);
        if(functions.Length!=graph.Functions.Length||bodyIds.Overlaps(reached)||
            functions.Any(f=>f.Id==Self||f.Inputs.Concat(f.Outputs).Any(p=>p.Id==Self))||
            reached.Count+bodyIds.Count!=graph.Nodes.Length)throw Invalid();
        var variables=graph.Variables.Select(x=>x.Id).ToHashSet();
        var used=new HashSet<Guid>();
        bool self=false;
        foreach(var n in eventNodes)
            foreach(var p in n.Properties)
            {
                if(GraphNodeTypes.IsPairEvent(n.NodeTypeId)&&p.Key is "entity_id" or "other_entity_id")
                {
                    if(v!=6||p.Value.ValueKind!=JsonValueKind.String||!p.Value.TryGetGuid(out var pairId)||!entities.Contains(pairId))throw Invalid();
                    self|=pairId==Self;
                }
                else if(p.Key=="entity_id")
                {
                    if(p.Value.ValueKind!=JsonValueKind.String||!p.Value.TryGetGuid(out var id)||id!=Self)throw Invalid();
                    self=true;
                }
                else if(VariableProperty(p.Key))
                {
                    if(p.Value.ValueKind!=JsonValueKind.String||!p.Value.TryGetGuid(out var id)||!variables.Contains(id))throw Invalid();
                    used.Add(id);
                }
                else if(n.NodeTypeId==GraphNodeTypes.CallFunction&&(p.Key is "inputs" or "outputs"))
                    foreach(var binding in p.Value.EnumerateObject())
                        if(binding.Value.ValueKind==JsonValueKind.String&&binding.Value.TryGetGuid(out var id))
                        {if(!variables.Contains(id))throw Invalid();used.Add(id);}
            }
        if(v<4&&!self||!variables.SetEquals(used)||GraphNodeNotes.Read(graph) is not {} notes||
            notes.Keys.Any(id=>!graph.Nodes.Any(n=>n.Id==id)))throw Invalid();
    }

    /// <summary>Reuse the pure function package validator for every root call and union exact dependency closure.</summary>
    internal static (GraphFunction[] Functions,HashSet<Guid> BodyIds) FunctionClosure(GraphDocument graph,IEnumerable<GraphNode> eventNodes)
    {
        var declarations=new Dictionary<Guid,GraphFunction>();var bodyIds=new HashSet<Guid>();
        foreach(var root in eventNodes.Where(n=>n.NodeTypeId==GraphNodeTypes.CallFunction)
            .Select(n=>SceneGraphDraft.ReadId(n,"function_id")??throw Invalid()).Distinct())
        {
            if(declarations.ContainsKey(root))continue;
            var closure=GraphFunctionPackage.Capture(graph,root);
            foreach(var function in closure.Functions)declarations.TryAdd(function.Id,function);
            bodyIds.UnionWith(closure.Nodes.Select(n=>n.Id));
        }
        return(declarations.Values.ToArray(),bodyIds);
    }

    /// <summary>Traverse only explicit directed flow edges.</summary>
    internal static HashSet<Guid> Reachable(GraphDocument graph,Guid entry)
    {
        var links=graph.Connections.ToLookup(e=>e.FromNodeId,e=>e.ToNodeId);
        var seen=new HashSet<Guid>();var pending=new Queue<Guid>();pending.Enqueue(entry);
        while(pending.TryDequeue(out var id))if(seen.Add(id))
            foreach(var target in links[id])pending.Enqueue(target);
        return seen;
    }

    internal static byte[] Serialize(GraphDocument graph){Validate(graph);return GraphJson.Serialize(graph);}
    internal static GraphDocument Parse(ReadOnlySpan<byte> bytes){var graph=GraphJson.Parse(bytes);Validate(graph);return graph;}

    /// <summary>Read only the explicitly selected bounded regular source file.</summary>
    internal static async Task<GraphDocument> ReadAsync(string path)
    {
        Check(path);
        if((File.GetAttributes(path)&(FileAttributes.Directory|FileAttributes.ReparsePoint))!=0)throw Invalid();
        await using var stream=new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read,4096,useAsync:true);
        if(stream.Length is <1 or >GraphJson.MaxBytes)throw Invalid();
        var bytes=new byte[(int)stream.Length];await stream.ReadExactlyAsync(bytes);
        if(stream.ReadByte()!=-1)throw Invalid();return Parse(bytes);
    }

    /// <summary>Never overwrite any existing asset. Publish in the same directory with atomic no-replace semantics.</summary>
    internal static async Task SaveNewAsync(string path,GraphDocument graph)
    {
        path=Path.GetFullPath(path);Check(path);var bytes=Serialize(graph);
        string temporary=Path.Combine(Path.GetDirectoryName(path)!,Guid.NewGuid().ToString("N")+".forgeObjectScript.tmp");
        bool created=false;
        try
        {
            await using(var stream=new FileStream(temporary,FileMode.CreateNew,FileAccess.Write,FileShare.None,4096,useAsync:true))
            {created=true;await stream.WriteAsync(bytes);await stream.FlushAsync();}
            AtomicFilePublication.MoveNoReplace(temporary,path);created=false;
        }
        finally{if(created)File.Delete(temporary);}
    }

    private static void Check(string path){if(!string.Equals(Path.GetExtension(path),Extension,StringComparison.OrdinalIgnoreCase))throw Invalid();}
}
