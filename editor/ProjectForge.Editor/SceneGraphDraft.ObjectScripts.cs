using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    /// <summary>Expose only events that the chosen target can own in this draft.</summary>
    internal bool ObjectEventAvailable(Guid id, string type) =>
        _sceneEntities.Contains(id) && (IsKeyEvent(type)
            ? GraphInputKeys.All.Any(key => !Document.Nodes.Any(n => n.NodeTypeId == type && ReadValue(n, "key") == key))
            : IsTrigger(type) && _triggers.Contains(id) &&
              !Document.Nodes.Any(n => n.NodeTypeId == type && ReadId(n, "entity_id") == id));

    /// <summary>Construct an editable event branch in isolation. Record only the fully compiled result.</summary>
    internal Guid CreateObjectBranch(Guid owner, string title, string trigger, string key,
        string action, int amount, bool visible, Guid? variable, string comparison, int threshold, Guid? function,
        string? parameterName=null, int initialValue=0,string? parameterOwnerName=null,Guid? watchVariable=null,int watchDirection=0,int? watchThreshold=null,
        Guid? destination=null,Guid? operand=null,bool toggle=false)
    {
        bool allowed=watchVariable is Guid watched
            ? trigger==GraphNodeTypes.Timer && _sceneEntities.Contains(owner) &&
              ParameterOwners(Document).TryGetValue(watched,out var binding) && binding.Entity==owner &&
              watchDirection is >= -3 and <= 3
            : ObjectEventAvailable(owner,trigger);
        bool arithmetic=action is GraphNodeTypes.SetInt or GraphNodeTypes.AddInt or GraphNodeTypes.SubtractInt or GraphNodeTypes.MultiplyInt;
        if(arithmetic)
        {
            var owners=ParameterOwners(Document);
            if(destination is not Guid output || !owners.TryGetValue(output,out var property) || property.Entity!=owner ||
                operand is Guid rhs && (!owners.TryGetValue(rhs,out var input)||input.Entity!=owner) ||
                toggle && !property.Toggle ||
                property.Toggle && (action!=GraphNodeTypes.SetInt || operand.HasValue || amount is not (0 or 1)))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            if(watchVariable==destination)
                throw new InvalidOperationException(EditorLocalization.Get("RuleSelfWrite"));
        }
        if (!allowed || string.IsNullOrWhiteSpace(title) ||
            !arithmetic && action is not (GraphNodeTypes.SetVisible or GraphNodeTypes.SetOpacity or GraphNodeTypes.SetTint or GraphNodeTypes.FollowCamera))
            throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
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
        if (y > 99600) throw new InvalidOperationException(EditorLocalization.Get("GraphArrangeTooLarge"));
        double x = 40;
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
        var entry = Append(trigger);
        next.SetProperties(entry, key, IsTrigger(trigger) ? owner : null, watchVariable.HasValue?1:0,
            watchVariable:watchVariable,watchDirection:watchDirection,watchThreshold:watchThreshold);
        next.SetNodeNote(entry, title.Trim());
        var previous = entry;
        var port = "out";
        if (variable is Guid test)
        {
            if (comparison is not (GraphNodeTypes.BranchIntGe or GraphNodeTypes.BranchIntEq or GraphNodeTypes.BranchIntLt or
                GraphNodeTypes.BranchIntGt or GraphNodeTypes.BranchIntLe or GraphNodeTypes.BranchIntNe))
                throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
            var branch = Append(comparison);
            next.SetProperties(branch, "", test, threshold);
            next.Connect(previous, port, branch);
            var skip = next.AddNode(GraphNodeTypes.End, x, y + 320);
            next.Connect(branch, "false", skip);
            previous = branch;
            port = "true";
        }
        // Both toggle paths converge before the optional function, which must run only once.
        var effect=Append(toggle?GraphNodeTypes.BranchIntEq:action);
        next.SetProperties(effect,"",arithmetic?destination:owner,toggle?0:amount,operandVariable:operand,visible:visible);
        next.Connect(previous,port,effect);
        Guid? alternate=null;
        if(toggle)
        {
            var off=next.AddNode(GraphNodeTypes.SetInt,x,y+320);
            var on=Append(GraphNodeTypes.SetInt);
            next.SetProperties(off,"",destination,0);
            next.SetProperties(on,"",destination,1);
            next.Connect(effect,"true",on);
            next.Connect(effect,"false",off);
            effect=on;
            alternate=off;
        }
        var tail=function is Guid call?Append(GraphNodeTypes.CallFunction,call):Append(GraphNodeTypes.End);
        next.Connect(effect,"out",tail);
        if(alternate is Guid other)next.Connect(other,"out",tail);
        if(function.HasValue)next.Connect(tail,"out",Append(GraphNodeTypes.End));
        CompileDocument(next.Document);
        Change(next.Document);
        return entry;
    }

    /// <summary>Copy a complete event branch and retarget direct references to its owner only.</summary>
    internal Guid CopyObjectBranch(Guid entry, Guid source, Guid target, string key, string title)
    {
        var evt = Document.Events.Single(e => e.EntryNodeId == entry);
        if (source == target || !ObjectEventAvailable(target, evt.EventTypeId) ||
            string.IsNullOrWhiteSpace(title) || !GraphNodeNotes.Valid(title) || Notes() is not { } oldNotes ||
            (IsKeyEvent(evt.EventTypeId) && !GraphInputKeys.IsSupported(key)) ||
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
        if (branch.Length != ids.Count || remap.Count==0 && !branch.Any(n => ReadId(n, "entity_id") == source) ||
            Document.Nodes.Length + branch.Length > GraphCompiler.MaxNodes ||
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
            if (ReadId(node,"entity_id") == source)
                properties["entity_id"] = System.Text.Json.JsonSerializer.SerializeToElement(target);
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
        CompileDocument(next);
        Change(next);
        return ids[entry];
    }
}
