using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Direct authored dependencies in an open graph, keeping distinct identity namespaces and shared paths.</summary>
internal static class GraphDependencyIndex
{
    internal enum TargetKind { Owner, Object2D, Object3D, Variable, Parameter, Function }
    internal enum LinkStatus { Present, Disabled, Missing }
    internal sealed record Row(Guid? Root,Guid Node,Guid? Owner,Guid Target,Guid? ParameterOwner,TargetKind Kind,
        string RootName,string? TargetName,string Role,string? Slot,LinkStatus Status,LinkStatus OwnerStatus);

    /// <summary>Inspect all nodes, including disconnected cards, without inferring transitive calls or executing code.</summary>
    internal static Row[] Read(SceneGraphDraft draft,ForgeSceneManifest scene)
    {
        var document=draft.Document;
        var entities=scene.Entities.ToDictionary(e=>e.Id);
        var spatial=ScenePrimitives3D.Read(scene).ToDictionary(e=>e.Id);
        var variables=document.Variables.ToDictionary(v=>v.Id);
        var functions=draft.LocalFunctions().ToDictionary(f=>f.Id);
        var owners=SceneGraphDraft.ObjectRuleOwners(document);
        var parameters=SceneGraphDraft.ParameterOwners(document);
        var nodes=document.Nodes.ToDictionary(n=>n.Id);
        var outgoing=document.Connections.ToLookup(c=>c.FromNodeId,c=>c.ToNodeId);
        var contexts=new Dictionary<Guid,List<(Guid Root,string Name,Guid? Owner,Guid? Function)>>();
        var rows=new List<Row>();
        LinkStatus Status2D(Guid id)=>entities.TryGetValue(id,out var e)?e.Enabled?LinkStatus.Present:LinkStatus.Disabled:LinkStatus.Missing;
        LinkStatus Status3D(Guid id)=>spatial.TryGetValue(id,out var e)?e.Enabled?LinkStatus.Present:LinkStatus.Disabled:LinkStatus.Missing;

        // One visit per distinct root and node, even when a branch joins or a damaged draft contains a cycle.
        void Visit(Guid root,string name,Guid? owner,Guid? function)
        {
            var pending=new Stack<Guid>();var seen=new HashSet<Guid>();pending.Push(root);
            while(pending.TryPop(out var id))
            {
                if(!seen.Add(id)||!nodes.ContainsKey(id))continue;
                if(!contexts.TryGetValue(id,out var list))contexts[id]=list=[];
                list.Add((root,name,owner,function));
                foreach(var next in outgoing[id])pending.Push(next);
            }
        }
        foreach(var evt in document.Events)
            Visit(evt.EntryNodeId,evt.Name,owners.TryGetValue(evt.EntryNodeId,out var owner)?owner:null,null);
        foreach(var function in functions.Values)Visit(function.EntryNodeId,function.Name,null,function.Id);

        foreach(var node in document.Nodes)
        {
            var refs=new List<(Guid Id,TargetKind Kind,string? Name,string Role,LinkStatus Status)>();
            foreach(string field in new[]{"entity_id","other_entity_id","object_3d_id","from_3d_id","to_3d_id"})
            {
                if(SceneGraphDraft.ReadId(node,field) is not Guid id)continue;
                bool is2d=field is "entity_id" or "other_entity_id";
                refs.Add((id,is2d?TargetKind.Object2D:TargetKind.Object3D,
                    is2d?entities.GetValueOrDefault(id)?.Name:spatial.TryGetValue(id,out var primitive)?primitive.Name:null,
                    field, is2d?Status2D(id):Status3D(id)));
            }
            if(node.NodeTypeId==GraphNodeTypes.CallFunction&&SceneGraphDraft.ReadId(node,"function_id") is Guid called)
                refs.Add((called,TargetKind.Function,functions.GetValueOrDefault(called)?.Name,"function_id",
                    functions.ContainsKey(called)?LinkStatus.Present:LinkStatus.Missing));

            void Add(Guid? root,string rootName,Guid? owner,Guid? function)
            {
                var ownerStatus=owner is Guid own?Status2D(own):LinkStatus.Present;
                void Row(Guid id,Guid? parameterOwner,TargetKind kind,string? name,string role,LinkStatus status,string? slot=null)=>
                    rows.Add(new(root,node.Id,owner,id,parameterOwner,kind,rootName,name,role,slot,status,ownerStatus));
                if(root==node.Id&&owner is Guid source)
                    Row(source,null,TargetKind.Owner,entities.GetValueOrDefault(source)?.Name,"owner",ownerStatus);
                foreach(var r in refs)Row(r.Id,null,r.Kind,r.Name,r.Role,r.Status);
                foreach(var variable in SceneGraphDraft.VariableReferences(node))
                {
                    if(parameters.TryGetValue(variable.Id,out var parameter)&&variables.ContainsKey(variable.Id))
                    {
                        Row(variable.Id,parameter.Entity,TargetKind.Parameter,parameter.Label,variable.Role,Status2D(parameter.Entity),variable.Parameter);
                        continue;
                    }
                    string? name=variables.GetValueOrDefault(variable.Id)?.Name;
                    if(name is null&&function is Guid scoped&&functions.TryGetValue(scoped,out var fn))
                        name=fn.Inputs.Concat(fn.Outputs).FirstOrDefault(p=>p.Id==variable.Id)?.Name;
                    Row(variable.Id,null,TargetKind.Variable,name,variable.Role,name is null?LinkStatus.Missing:LinkStatus.Present,variable.Parameter);
                }
            }
            if(contexts.TryGetValue(node.Id,out var contextsForNode))
                foreach(var context in contextsForNode)Add(context.Root,context.Name,context.Owner,context.Function);
            else Add(null,"",null,null);
        }
        return rows.Distinct().OrderByDescending(r=>r.Status!=LinkStatus.Present||r.OwnerStatus!=LinkStatus.Present)
            .ThenBy(r=>r.RootName,StringComparer.CurrentCultureIgnoreCase).ThenBy(r=>r.Root).ThenBy(r=>r.Node)
            .ThenBy(r=>r.Kind).ThenBy(r=>r.Target).ThenBy(r=>r.Role,StringComparer.Ordinal).ThenBy(r=>r.Slot,StringComparer.Ordinal).ToArray();
    }
}
