using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Input subscriptions are shared only between distinct explicit object owners.</summary>
    internal bool InputEventAvailable(Guid? owner,string type,string? key=null,Guid? except=null)
    {
        if(!IsKeyEvent(type)&&!IsMovementEvent(type)||IsKeyEvent(type)&&!GraphInputKeys.IsSupported(key))
            return false;
        var owners=ObjectRuleOwners(Document);
        return !Document.Nodes.Any(n=>n.Id!=except&&n.NodeTypeId==type&&
            (IsMovementEvent(type)||ReadValue(n,"key")==key)&&GraphEventOwnership.Conflicts(owners,owner,n.Id));
    }

    /// <summary>Physical keys available to this owner and edge; unowned events are reserved globally.</summary>
    internal string[] FreeInputKeys(Guid? owner,string type,Guid? except=null)
    {
        if(!IsKeyEvent(type))return [];
        var owners=ObjectRuleOwners(Document);
        var used=Document.Nodes.Where(n=>n.Id!=except&&n.NodeTypeId==type&&GraphEventOwnership.Conflicts(owners,owner,n.Id))
            .Select(n=>ReadValue(n,"key")).ToHashSet(StringComparer.Ordinal);
        return GraphInputKeys.All.Where(key=>!used.Contains(key)).ToArray();
    }

    /// <summary>Expose only events that the chosen target can own in this draft.</summary>
    internal bool ObjectEventAvailable(Guid id, string type) =>
        _sceneEntities.Contains(id) && (IsKeyEvent(type)
            ? FreeInputKeys(id,type).Length>0
            : type==GraphNodeTypes.Timer || (type is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker)&&ObjectAnimationEvents(id,type).Length>0 || IsMovementEvent(type)&&InputEventAvailable(id,type) ||
              IsContactEvent(type)&&ObjectPairTargets(id,type).Length>0 ||
              IsTrigger(type) && _triggers.Contains(id) &&
              !Document.Nodes.Any(n => n.NodeTypeId == type && ReadId(n, "entity_id") == id));

    /// <summary>Exact free animation subscriptions; clip/marker identities are never matched by name.</summary>
    internal Guid[] ObjectAnimationEvents(Guid owner,string type)
    {
        if(!_sceneEntities.Contains(owner)||!_sceneAnimations.Contains(owner))return [];
        return type switch
        {
            GraphNodeTypes.AnimationCompleted=>_animationClips.GetValueOrDefault(owner)?.Where(id=>!AnimationCompletionUsed(owner,id)).Order().ToArray()??[],
            GraphNodeTypes.AnimationMarker=>_animationMarkers.GetValueOrDefault(owner)?.Where(id=>!AnimationMarkerUsed(owner,id)).Order().ToArray()??[],
            _=>[]
        };
    }

    /// <summary>Exact clips of the selected enabled animation object, including loops for selection actions.</summary>
    internal Guid[] ObjectAnimationClips(Guid owner)=>_sceneEntities.Contains(owner)&&_sceneAnimations.Contains(owner)
        ?_animationClips.GetValueOrDefault(owner)?.Order().ToArray()??[]:[];

    /// <summary>A single ordered effect; values and references belong to the exact selected object.</summary>
    internal sealed record RuleAction(string Type,int Amount=0,bool Visible=true,Guid? Destination=null,
        Guid? Operand=null,bool Toggle=false,Guid? Function=null,GraphFunctionPackage? Ready=null,ReadyFunctionBindings? Bindings=null,string? Text=null,int SecondaryAmount=0,Guid? SecondaryOperand=null,string? NewResultName=null,Guid? Clip=null);
    internal const int MaxRuleActions=8;
    /// <summary>A comparison of two pre-event values, or a value and a literal.</summary>
    internal sealed record RuleCondition(Guid Variable,string Comparison,int Value=0,Guid? Operand=null);
    internal const int MaxRuleConditions=8;


    /// <summary>Visual actions applicable to the exact selected object; no implicit component creation.</summary>
    internal string[] ObjectRuleVisualActions(Guid owner)
    {
        if(!_sceneEntities.Contains(owner))return [];
        var actions=new List<string>{GraphNodeTypes.SetVisible,GraphNodeTypes.SetOpacity,GraphNodeTypes.SetTint,GraphNodeTypes.FollowCamera,GraphNodeTypes.SetMirror,GraphNodeTypes.PlayMaterialAudio,GraphNodeTypes.ReadTransform2D};
        if(_dynamicBodies.Contains(owner))actions.AddRange([GraphNodeTypes.SetVelocity2D,GraphNodeTypes.ApplyImpulse2D]);
        if(_angularBodies.Contains(owner))actions.AddRange([GraphNodeTypes.SetAngularVelocity2D,GraphNodeTypes.ApplyAngularImpulse2D]);
        if(_transformTargets.Contains(owner))actions.AddRange([GraphNodeTypes.SetPosition2D,GraphNodeTypes.Translate2D,GraphNodeTypes.SetRotation2D,GraphNodeTypes.Rotate2D,GraphNodeTypes.SetScale2D]);
        if(_sceneAnimations.Contains(owner))actions.AddRange([GraphNodeTypes.ControlAnimation,GraphNodeTypes.ReadAnimationState]);
        if(ObjectAnimationClips(owner).Length>0)actions.Add(GraphNodeTypes.SelectAnimation);
        if(_sceneEmitters.Contains(owner))actions.Add(GraphNodeTypes.ParticleBurst);
        if(_sceneLights.Contains(owner))actions.AddRange([GraphNodeTypes.SetLightIntensity,GraphNodeTypes.SetLightCone,GraphNodeTypes.SetLightRadius,GraphNodeTypes.SetLightColor,GraphNodeTypes.SetLightTint]);
        return actions.ToArray();
    }

    /// <summary>Typed snapshot reads produce an integer for subsequent actions on the same path.</summary>
    internal static bool RuleSnapshotRead(string type)=>type is GraphNodeTypes.ReadTransform2D or GraphNodeTypes.ReadAnimationState;
    internal static bool ValidRuleReadSource(string type,string? field)=>type==GraphNodeTypes.ReadTransform2D
        ?GraphNodeTypes.IsTransformReadSource(field):type==GraphNodeTypes.ReadAnimationState&&GraphNodeTypes.IsAnimationReadSource(field);

    /// <summary>Actions with a single bounded integer value; their existing graph nodes also accept a variable.</summary>
    internal static bool RuleVisualNumber(string type)=>type is GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint or GraphNodeTypes.SetMirror or
        GraphNodeTypes.ParticleBurst or GraphNodeTypes.SetLightIntensity or GraphNodeTypes.SetLightCone or GraphNodeTypes.SetLightRadius or GraphNodeTypes.SetLightColor or GraphNodeTypes.SetLightTint;

    /// <summary>Use the exact same literal limits enforced by the runtime and graph inspector.</summary>
    internal static (int Minimum,int Maximum) RuleVisualRange(string type)=>type switch
    {
        GraphNodeTypes.SetMirror=>(0,3),
        GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor=>(0,GraphNodeTypes.MaxSpriteTint),
        GraphNodeTypes.ParticleBurst=>(0,GraphNodeTypes.MaxParticleBurst),
        GraphNodeTypes.SetLightCone=>(10,360),
        GraphNodeTypes.SetLightRadius=>(16,2000),
        _=>(0,100)
    };

    /// <summary>Compatibility entry point for a single effect followed by an optional call.</summary>
    internal Guid CreateObjectBranch(Guid owner, string title, string trigger, string key,
        string action, int amount, bool visible, Guid? variable, string comparison, int threshold, Guid? function,
        string? parameterName=null, int initialValue=0,string? parameterOwnerName=null,Guid? watchVariable=null,int watchDirection=0,int? watchThreshold=null,
        Guid? destination=null,Guid? operand=null,bool toggle=false) =>
        CreateObjectRule(owner,title,trigger,key,function is Guid call
            ? [new(action,amount,visible,destination,operand,toggle),new(GraphNodeTypes.CallFunction,Function:call)]
            : [new(action,amount,visible,destination,operand,toggle)],[],variable,comparison,threshold,
            parameterName,initialValue,parameterOwnerName,watchVariable,watchDirection,watchThreshold);

    /// <summary>Construct both ordered paths in isolation; a failed action never publishes a partial rule.</summary>
    internal Guid CreateObjectRule(Guid owner,string title,string trigger,string key,
        IReadOnlyList<RuleAction> actions,IReadOnlyList<RuleAction> otherwise,Guid? variable,string comparison,int threshold,
        string? parameterName=null,int initialValue=0,string? parameterOwnerName=null,Guid? watchVariable=null,
        int watchDirection=0,int? watchThreshold=null,int timerTicks=60,bool timerRepeat=true,
        Guid? conditionOperand=null,IReadOnlyList<RuleCondition>? extraConditions=null,bool anyCondition=false,Guid? animationEventId=null,Guid? pairOther=null)
    {
        var owners=ParameterOwners(Document);
        extraConditions??=[];
        bool hasCondition=variable.HasValue||parameterName is not null;
        bool animationEvent=trigger is GraphNodeTypes.AnimationCompleted or GraphNodeTypes.AnimationMarker;
        bool pairEvent=IsContactEvent(trigger);
        var pairBinding=pairEvent&&pairOther is Guid other?ObjectPairTargets(owner,trigger).SingleOrDefault(p=>p.Other==other):null;
        bool allowed=pairEvent?pairBinding is not null&&watchVariable is null&&animationEventId is null:!pairOther.HasValue&&(animationEvent?watchVariable is null&&animationEventId is Guid animationId&&ObjectAnimationEvents(owner,trigger).Contains(animationId):
            animationEventId is null && (watchVariable is Guid watched
            ? trigger==GraphNodeTypes.Timer && _sceneEntities.Contains(owner) &&
              owners.TryGetValue(watched,out var binding) && binding.Entity==owner &&
              watchDirection is >= -3 and <= 3
            : ObjectEventAvailable(owner,trigger)));
        if(!allowed || string.IsNullOrWhiteSpace(title) || actions.Count is < 1 or > MaxRuleActions ||
            otherwise.Count>MaxRuleActions || otherwise.Count>0&&!hasCondition ||
            extraConditions.Count>=MaxRuleConditions||!hasCondition&&(extraConditions.Count>0||conditionOperand.HasValue||anyCondition))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        if(trigger==GraphNodeTypes.Timer&&!watchVariable.HasValue&&timerTicks is <1 or >GraphCompiler.MaxTimerTicks)
            throw new InvalidOperationException(EditorLocalization.Get("GraphTimerInvalid"));
        // Every condition is evaluated before actions; only already declared graph variables or this object's
        // parameters are eligible. No result from a later action may leak into the condition.
        var existingConditionVariables=Document.Variables.Select(v=>v.Id).ToHashSet();
        bool AllowedConditionVariable(Guid id)=>existingConditionVariables.Contains(id)&&
            (!owners.TryGetValue(id,out var declared)||declared.Entity==owner);
        void ValidateCondition(Guid? lhs,string op,Guid? rhs)
        {
            if(!GraphNodeTypes.IsBranch(op)||lhs is Guid left&&!AllowedConditionVariable(left)||
                rhs is Guid right&&!AllowedConditionVariable(right))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        }
        if(hasCondition)ValidateCondition(variable,comparison,conditionOperand);
        foreach(var condition in extraConditions)ValidateCondition(condition.Variable,condition.Comparison,condition.Operand);
        var visualActions=ObjectRuleVisualActions(owner).ToHashSet();
        foreach(var step in actions.Concat(otherwise))
        {
            bool arithmetic=GraphNodeTypes.IsInteger(step.Type)&&!GraphNodeTypes.IsBranch(step.Type);
            if(step.Operand is Guid rhs&&owners.TryGetValue(rhs,out var input)&&input.Entity!=owner)
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            if(step.SecondaryOperand is Guid rhs2&&owners.TryGetValue(rhs2,out var input2)&&input2.Entity!=owner)
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            bool transform=GraphNodeTypes.IsTransformCommand(step.Type),physics=GraphNodeTypes.IsPhysics2DCommand(step.Type);
            bool pair=GraphNodeTypes.IsPairTransformCommand(step.Type)||GraphNodeTypes.IsPairPhysics2DCommand(step.Type);
            if(!pair&&(step.SecondaryOperand.HasValue||step.SecondaryAmount!=0)||
                transform&&!GraphNodeTypes.ValidTransformConstants(step.Type,step.Operand.HasValue?null:step.Amount,
                    !pair||step.SecondaryOperand.HasValue?null:step.SecondaryAmount)||
                physics&&!GraphNodeTypes.ValidPhysics2DConstants(step.Type,step.Operand.HasValue?null:step.Amount,
                    !pair||step.SecondaryOperand.HasValue?null:step.SecondaryAmount))
                throw new InvalidOperationException(EditorLocalization.Get("ObjInvalid"));
            bool read=RuleSnapshotRead(step.Type);
            if(step.Type!=GraphNodeTypes.ControlAnimation&&!read&&step.Text is not null||!read&&step.NewResultName is not null)
                throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
            if(read)
            {
                if(!visualActions.Contains(step.Type)||!ValidRuleReadSource(step.Type,step.Text)||
                    step.Destination is not Guid readDestination||readDestination==Guid.Empty||step.Toggle||step.Operand.HasValue||step.Amount!=0)
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                if(step.NewResultName is { } resultName)
                {
                    if(existingConditionVariables.Contains(readDestination)||resultName.Trim().Length is <1 or >80)
                        throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                }
                else if(!existingConditionVariables.Contains(readDestination)||
                    owners.TryGetValue(readDestination,out var readOwner)&&(readOwner.Entity!=owner||readOwner.Toggle))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                if(watchVariable==readDestination)throw new InvalidOperationException(EditorLocalization.Get("RuleSelfWrite"));
            }
            else if(arithmetic)
            {
                if(step.Destination is not Guid output || !owners.TryGetValue(output,out var property) || property.Entity!=owner ||
                    step.Toggle && !property.Toggle ||
                    property.Toggle && (step.Type!=GraphNodeTypes.SetInt || step.Operand.HasValue || step.Amount is not (0 or 1)))
                    throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                if(GraphNodeTypes.RequiresNonZero(step.Type)&&!step.Operand.HasValue&&step.Amount==0)
                    throw new InvalidOperationException(EditorLocalization.Get("GraphDivisorInvalid"));
                if(watchVariable==step.Destination)
                    throw new InvalidOperationException(EditorLocalization.Get("RuleSelfWrite"));
            }
            else if(step.Toggle || step.Destination.HasValue || step.Operand.HasValue&&!RuleVisualNumber(step.Type)&&!transform&&!physics ||
                !visualActions.Contains(step.Type)&&step.Type!=GraphNodeTypes.CallFunction)
                throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
            if(step.Type==GraphNodeTypes.SelectAnimation
                ?step.Clip is not Guid clip||!ObjectAnimationClips(owner).Contains(clip)||step.Amount!=0
                :step.Clip.HasValue)
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationClipInvalid"));
            if(step.Type==GraphNodeTypes.ControlAnimation&&!GraphNodeTypes.TryAnimationAction(step.Text,out _))
                throw new InvalidOperationException(EditorLocalization.Get("GraphAnimationInvalid"));
            if(RuleVisualNumber(step.Type)&&!step.Operand.HasValue)
            {
                var range=RuleVisualRange(step.Type);
                if(step.Amount<range.Minimum||step.Amount>range.Maximum)
                    throw new InvalidOperationException(EditorLocalization.Get("ObjInvalid"));
            }
            bool call=step.Type==GraphNodeTypes.CallFunction;
            if(call?(step.Function.HasValue==(step.Ready is not null)):(step.Function.HasValue||step.Ready is not null||step.Bindings is not null))
                throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
            if(call)
            {
                var function=step.Ready?.Root??LocalFunctions().FirstOrDefault(f=>f.Id==step.Function);
                if(function is null||step.Ready is not null&&step.Bindings is null)throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionMissing"));
                if(step.Bindings is { } reviewed)
                {
                    ValidateConfiguredBindings(function,reviewed);
                    // Object rules may reference unowned graph variables or the exact owner's parameters.
                    var refs=reviewed.References();
                    if(refs.Any(id=>owners.TryGetValue(id,out var target)&&target.Entity!=owner))
                        throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
                    if(watchVariable is Guid watchedParameter&&reviewed.Outputs.Values.Contains(watchedParameter))
                        throw new InvalidOperationException(EditorLocalization.Get("RuleSelfWrite"));
                }
            }
        }
        // A new result can only be referenced by a subsequent action in the same path.
        // Validate provisional identities before constructing either path, so a reordered or deleted card cannot bind accidentally.
        var existing=Document.Variables.Select(v=>v.Id).ToHashSet();
        var declarations=new HashSet<Guid>(existing);
        foreach(var step in actions.Concat(otherwise))
        {
            if(step.NewResultName is not null&&step.Destination is Guid result&&!declarations.Add(result))
                throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
            if(step.Bindings?.NewOutputIds is { } ids)
                foreach(var id in ids.Values)
                    if(!declarations.Add(id))throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
        }
        void CheckPath(IReadOnlyList<RuleAction> path)
        {
            var available=new HashSet<Guid>(existing);
            foreach(var step in path)
            {
                if(step.Operand is Guid operand&&!available.Contains(operand)||
                    step.SecondaryOperand is Guid second&&!available.Contains(second))
                    throw new InvalidOperationException(EditorLocalization.Get("RulePendingUnavailable"));
                if(step.Bindings is { } binding)
                {
                    if(binding.References().Any(id=>!available.Contains(id)))
                        throw new InvalidOperationException(EditorLocalization.Get("RulePendingUnavailable"));
                    if(binding.NewOutputIds is { } ids)available.UnionWith(ids.Values);
                }
                if(step.NewResultName is not null&&step.Destination is Guid result)available.Add(result);
            }
        }
        CheckPath(actions);CheckPath(otherwise);
        if(watchVariable is Guid sourceId)
        {
            var ownerInfo=ParameterOwners(Document)[sourceId];
            watchThreshold=watchDirection switch
            {
                2=>ownerInfo.Maximum,
                -2=>ownerInfo.Minimum,
                3 or -3=>watchThreshold,
                _=>null
            };
            if(Math.Abs(watchDirection)>=2 && watchThreshold is null)
                throw new InvalidOperationException(EditorLocalization.Get("OwnRangeInvalid"));
        }
        var next = CreateIsolatedDraft();
        double y = Document.Nodes.Length == 0 ? 50 : Document.Nodes.Max(n => n.Position.Y) + 360;
        if (y > 98900) throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
        double x = 40;
        // Import a chosen portable definition once per rule, below both action paths, even if several cards call it.
        double bodyY=y+1600;
        var imported=new Dictionary<Guid,(GraphFunctionPackage Package,GraphFunction Function)>();
        GraphFunction FunctionFor(RuleAction step)
        {
            if(step.Ready is not { } package)return next.LocalFunctions().Single(f=>f.Id==step.Function);
            if(imported.TryGetValue(package.RootId,out var previous))
            {
                if(!ReferenceEquals(previous.Package,package))throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
                return previous.Function;
            }
            Guid functionEntry=next.ImportFunctionPackage(package,40,bodyY);
            var function=next.LocalFunctions().Single(f=>f.EntryNodeId==functionEntry);
            bodyY+=package.Nodes.Max(n=>n.Position.Y)-package.Nodes.Min(n=>n.Position.Y)+500;
            imported.Add(package.RootId,(package,function));
            return function;
        }
        Guid Append(string type, Guid? functionId = null)
        {
            var id = next.AddNode(type, x, y, functionId);
            x += 400;
            return id;
        }
        if (parameterName is not null)
        {
            if (variable.HasValue || string.IsNullOrWhiteSpace(parameterName))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            variable=next.SaveObjectParameter(owner,parameterOwnerName??"",parameterName,initialValue);
        }
        var entry = IsKeyEvent(trigger)||IsMovementEvent(trigger)?next.AddNode(trigger,x,y,eventOwner:owner):next.AddNode(trigger,x,y);
        x+=400;
        next.SetProperties(entry, key, pairBinding?.First??(IsTrigger(trigger)||animationEvent ? owner : null), watchVariable.HasValue?1:trigger==GraphNodeTypes.Timer?timerTicks:0,repeat:watchVariable.HasValue||timerRepeat,
            otherEntity:pairBinding?.Second,watchVariable:watchVariable,watchDirection:watchDirection,watchThreshold:watchThreshold,
            animationClipId:trigger==GraphNodeTypes.AnimationCompleted?animationEventId:null,
            animationMarkerId:trigger==GraphNodeTypes.AnimationMarker?animationEventId:null);
        next.SetNodeNote(entry, title.Trim());
        // Converging toggle arms both join the next step, so actions never execute twice.
        void Path(IReadOnlyList<(Guid Id,string Port)> roots,IReadOnlyList<RuleAction> steps)
        {
            var tails=roots.ToList();
            foreach(var step in steps)
            {
                var function=step.Type==GraphNodeTypes.CallFunction?FunctionFor(step):null;
                if(step.NewResultName is { } resultName&&step.Destination is Guid result)
                    next.AddVariableWithIdentity(resultName,0,result);
                var node=Append(step.Toggle?GraphNodeTypes.BranchIntEq:step.Type,function?.Id);
                if(RuleSnapshotRead(step.Type))
                    next.SetProperties(node,step.Text!,owner,0,otherEntity:step.Destination);
                else if(step.Type!=GraphNodeTypes.CallFunction)
                    next.SetProperties(node,step.Text??"",step.Destination??owner,step.Toggle?0:step.Amount,
                        operandVariable:step.Operand,visible:step.Visible,secondaryValue:step.SecondaryAmount,secondaryOperandVariable:step.SecondaryOperand,animationClipId:step.Clip);
                foreach(var tail in tails)next.Connect(tail.Id,tail.Port,node);
                if(function is not null&&step.Bindings is { } reviewed)
                    BindConfiguredCall(next,node,step.Ready?.Root??function,function,reviewed);
                tails.Clear();
                if(step.Toggle)
                {
                    var off=next.AddNode(GraphNodeTypes.SetInt,x,y+320);
                    var on=Append(GraphNodeTypes.SetInt);
                    next.SetProperties(off,"",step.Destination,0);
                    next.SetProperties(on,"",step.Destination,1);
                    next.Connect(node,"true",on);
                    next.Connect(node,"false",off);
                    tails.Add((on,"out")); tails.Add((off,"out"));
                }
                else tails.Add((node,"out"));
            }
            var end=Append(GraphNodeTypes.End);
            foreach(var tail in tails)next.Connect(tail.Id,tail.Port,end);
        }
        if(variable is Guid test)
        {
            // Short-circuit conjunction/disjunction with a single shared action sequence for each outcome.
            // A rule with eight conditions still emits at most one copy of each action and function call.
            var conditions=new[]{new RuleCondition(test,comparison,threshold,conditionOperand)}.Concat(extraConditions).ToArray();
            var pass=new List<(Guid Id,string Port)>();var fail=new List<(Guid Id,string Port)>();
            Guid cursor=entry;string port="out";
            for(int i=0;i<conditions.Length;i++)
            {
                var condition=conditions[i];
                Guid branch=Append(condition.Comparison);
                next.SetProperties(branch,"",condition.Variable,condition.Value,operandVariable:condition.Operand);
                next.Connect(cursor,port,branch);
                if(i==conditions.Length-1||anyCondition)pass.Add((branch,"true"));
                if(i==conditions.Length-1||!anyCondition)fail.Add((branch,"false"));
                cursor=branch;port=anyCondition?"false":"true";
            }
            double branchX=x;
            Path(pass,actions);
            x=branchX;y+=680;
            Path(fail,otherwise);
        }
        else Path([(entry,"out")],actions);
        var owned=WithObjectRuleOwners(next.Document,[new(entry,owner)]);
        CompileDocument(owned);
        Change(owned);
        return entry;
    }

    /// <summary>Copy a complete event branch and retarget direct references to its owner only.</summary>
    internal Guid CopyObjectBranch(Guid entry, Guid source, Guid target, string key, string title,
        IReadOnlyDictionary<GraphObjectScriptAnimationBindings.Key,Guid>? animationBindings=null,IReadOnlyDictionary<Guid,Guid>? pairBindings=null)
    {
        var evt = Document.Events.Single(e => e.EntryNodeId == entry);
        if(IsContactEvent(evt.EventTypeId))
        {
            if(source==target||!string.IsNullOrEmpty(key))throw GraphObjectScriptPackageFile.Invalid();
            return AttachObjectScript(ExportObjectScript(entry,source,title),target,animationBindings:animationBindings,pairBindings:pairBindings);
        }
        if(pairBindings is {Count:>0})throw GraphObjectScriptPackageFile.Invalid();
        var ruleOwners=ObjectRuleOwners(Document);
        bool hasOwner=ruleOwners.TryGetValue(entry,out var declaredOwner);
        if (hasOwner&&declaredOwner!=source||source == target || !ObjectEventAvailable(target, evt.EventTypeId) ||
            string.IsNullOrWhiteSpace(title) || !GraphNodeNotes.Valid(title) || Notes() is not { } oldNotes ||
            (IsKeyEvent(evt.EventTypeId) && !InputEventAvailable(target,evt.EventTypeId,key)) ||
            (IsTrigger(evt.EventTypeId) && ReadId(Find(entry)!, "entity_id") != source))
            throw new InvalidOperationException(EditorLocalization.Get("ObjUnavailable"));
        var children = Document.Connections.ToLookup(c => c.FromNodeId, c => c.ToNodeId);
        var ids = new Dictionary<Guid,Guid>();
        var pending = new Queue<Guid>();
        pending.Enqueue(entry);
        while (pending.TryDequeue(out var current))
        {
            if (!ids.TryAdd(current, Guid.NewGuid())) continue;
            foreach (var child in children[current]) pending.Enqueue(child);
        }
        var branch = Document.Nodes.Where(n => ids.ContainsKey(n.Id)).ToArray();
        // Object-only copying cannot implicitly remap both endpoints of a scene-specific distance condition.
        if(branch.Any(n=>n.NodeTypeId==GraphNodeTypes.BranchDistance2D))
            throw new InvalidOperationException(EditorLocalization.Get("GraphDistanceCopyUnsupported"));
        var slots=GraphObjectScriptAnimationBindings.Slots(branch);
        if(branch.Any(n=>GraphObjectScriptAnimationBindings.Reference(n).HasValue&&ReadId(n,"entity_id")!=source))
            throw GraphObjectScriptPackageFile.Invalid();
        ValidateAnimationBindings(target,slots,animationBindings);
        // Resolve local declarations by owner and unique label. Never silently write back to the source.
        var owners=ParameterOwners(Document);
        var remap=new Dictionary<Guid,Guid>();
        foreach(var reference in branch.SelectMany(n=>VariableReferences(n)).Select(p=>p.Id).Distinct())
        {
            if(!owners.TryGetValue(reference,out var local)||local.Entity!=source)continue;
            var matches=owners.Where(p=>p.Value.Entity==target && p.Value.Toggle==local.Toggle &&
                string.Equals(p.Value.Label,local.Label,StringComparison.OrdinalIgnoreCase)).ToArray();
            if(matches.Length!=1)throw new InvalidOperationException(EditorLocalization.Get("RuleMissingTarget")+" "+local.Label);
            remap.Add(reference,matches[0].Key);
        }
        if (branch.Length != ids.Count || remap.Count==0 && !hasOwner && !branch.Any(n => ReadId(n, "entity_id") == source) ||
            Document.Nodes.Length + branch.Length > GraphCompiler.MaxGraphNodes ||
            Document.Events.Length >= 64 || Document.Connections.Any(c => ids.ContainsKey(c.ToNodeId) && !ids.ContainsKey(c.FromNodeId)))
            throw new InvalidOperationException(EditorLocalization.Get("ObjCopyInvalid"));
        double offset = Document.Nodes.Max(n => n.Position.Y) + 360 - branch.Min(n => n.Position.Y);
        var notes = new Dictionary<Guid,string>(oldNotes);
        var copies = branch.Select(node =>
        {
            var properties = new Dictionary<string,System.Text.Json.JsonElement>(node.Properties);
            foreach(var field in node.Properties.Keys.Where(GraphObjectScriptPackageFile.VariableProperty))
                if(ReadId(node,field) is Guid original && remap.TryGetValue(original,out var replacement))
                    properties[field]=System.Text.Json.JsonSerializer.SerializeToElement(replacement);
            // Call parameter keys belong to the unchanged function interface. Only the exact variable UUID values are retargeted.
            foreach(var field in new[]{"inputs","outputs"})
            {
                if(!properties.TryGetValue(field,out var map)||map.ValueKind!=System.Text.Json.JsonValueKind.Object)continue;
                var values=map.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value);
                bool changed=false;
                foreach(var (parameter,binding) in values.ToArray())
                    if(binding.ValueKind==System.Text.Json.JsonValueKind.String&&binding.TryGetGuid(out var original)&&remap.TryGetValue(original,out var replacement))
                    {values[parameter]=System.Text.Json.JsonSerializer.SerializeToElement(replacement);changed=true;}
                if(changed)properties[field]=System.Text.Json.JsonSerializer.SerializeToElement(values);
            }
            if (ReadId(node,"entity_id") == source)
                properties["entity_id"] = System.Text.Json.JsonSerializer.SerializeToElement(target);
            if(node.Id==entry&&GraphObjectScriptPackageFile.IsParameterWatch(node)&&ReadValue(node,"change_direction") is "2" or "-2")
            {
                if(ReadId(node,"variable_id") is not Guid watched||!remap.TryGetValue(watched,out var replacement))
                    throw new InvalidOperationException(EditorLocalization.Get("RuleMissingTarget"));
                int? bound=ReadValue(node,"change_direction")=="2"?owners[replacement].Maximum:owners[replacement].Minimum;
                if(!bound.HasValue)throw new InvalidOperationException(EditorLocalization.Get("RuleMissingTarget"));
                properties["watch_threshold"]=System.Text.Json.JsonSerializer.SerializeToElement(bound.Value);
            }
            if(GraphObjectScriptAnimationBindings.Reference(node) is {} slot)
                properties[slot.Field]=System.Text.Json.JsonSerializer.SerializeToElement(animationBindings![slot]);
            if (node.Id == entry && IsKeyEvent(evt.EventTypeId))
                properties["key"] = System.Text.Json.JsonSerializer.SerializeToElement(key);
            var id = ids[node.Id];
            if (node.Id == entry) notes[id] = title.Trim();
            else if (oldNotes.TryGetValue(node.Id,out var note)) notes[id] = note;
            if (node.Position.Y + offset > 100000)
                throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
            return node with { Id = id, Properties = properties, Position = node.Position with { Y = node.Position.Y + offset } };
        }).ToArray();
        var wires = Document.Connections.Where(c => ids.ContainsKey(c.FromNodeId)).Select(c =>
            c with { Id = Guid.NewGuid(), FromNodeId = ids[c.FromNodeId], ToNodeId = ids[c.ToNodeId] });
        var next = GraphNodeNotes.Write(Document with
        {
            Nodes = Document.Nodes.Concat(copies).ToArray(),
            Connections = Document.Connections.Concat(wires).ToArray(),
            Events = Document.Events.Append(evt with { Id = Guid.NewGuid(), EntryNodeId = ids[entry] }).ToArray()
        }, notes);
        next=WithObjectRuleOwners(next,[new(ids[entry],target)]);
        CompileDocument(next);
        Change(next);
        return ids[entry];
    }
}
