using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal const string ParameterOwnersKey="forge_parameter_owners_v1";
    internal sealed record ParameterOwner(Guid Entity,string Label,int? Minimum=null,int? Maximum=null,bool Toggle=false);

    /// <summary>Color presentation is derived from the exact authored RGB operand and matching domain; no names or new metadata.</summary>
    internal static bool IsColorParameter(GraphDocument graph,Guid id,ParameterOwner? binding)=>
        binding is {Toggle:false,Minimum:0,Maximum:GraphNodeTypes.MaxSpriteTint}&&
        graph.Nodes.Any(n=>(n.NodeTypeId is GraphNodeTypes.SetTint or GraphNodeTypes.SetLightColor)&&ReadId(n,"operand_variable_id")==id);

    /// <summary>Ownership is authored by ID. Old, unbound graph variables remain shared.</summary>
    internal static Dictionary<Guid,ParameterOwner> ParameterOwners(GraphDocument graph)
    {
        if(graph.Metadata is not {ValueKind:JsonValueKind.Object} meta ||
            !meta.TryGetProperty(ParameterOwnersKey,out var raw)) return [];
        var owners=raw.Deserialize<Dictionary<Guid,ParameterOwner>>() ?? throw new InvalidDataException();
        var live=graph.Variables.Select(v=>v.Id).ToHashSet();
        return owners.Where(p=>live.Contains(p.Key) && p.Value is not null &&
            !string.IsNullOrWhiteSpace(p.Value.Label)).ToDictionary(p=>p.Key,p=>p.Value);
    }

    /// <summary>Keep unrelated editor metadata intact and validate before recording history.</summary>
    private static GraphDocument WriteOwners(GraphDocument graph,Dictionary<Guid,ParameterOwner> owners)
    {
        var meta=graph.Metadata is {ValueKind:JsonValueKind.Object} raw ?
            raw.EnumerateObject().ToDictionary(p=>p.Name,p=>p.Value) : new Dictionary<string,JsonElement>();
        if(owners.Count==0) meta.Remove(ParameterOwnersKey);
        else meta[ParameterOwnersKey]=JsonSerializer.SerializeToElement(owners);
        var next=graph with { Metadata=JsonSerializer.SerializeToElement(meta) };
        _=GraphJson.Serialize(next);
        return next;
    }

    /// <summary>Each imported declaration already has its own graph ID. Associate it with the receiving object.</summary>
    private static GraphDocument BindImportedParameters(GraphDocument graph,Guid owner,IEnumerable<GraphVariable> added,
        IReadOnlyDictionary<Guid,ParameterOwner>? templates=null)
    {
        var owners=ParameterOwners(graph);
        bool changed=false;
        var labels=owners.Values.Where(p=>p.Entity==owner).Select(p=>p.Label).ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach(var variable in added)
        {
            var template=templates?.GetValueOrDefault(variable.Id)??new ParameterOwner(owner,variable.Name);
            string basis=template.Label,label=basis;
            for(int i=2;!labels.Add(label);i++)
            {
                string suffix=" ("+i+")";
                int length=Math.Min(basis.Length,80-suffix.Length);
                if(char.IsHighSurrogate(basis[length-1]))length--;
                label=basis[..length].TrimEnd()+suffix;
            }
            owners[variable.Id]=template with{Entity=owner,Label=label};
            changed=true;
        }
        return changed ? WriteOwners(graph,owners) : graph;
    }

    /// <summary>One undo step covers both the editable integer and its owner, including a rename.</summary>
    internal Guid SaveObjectParameter(Guid owner,string entityName,string name,int value,Guid? existing=null,
        int? minimum=null,int? maximum=null,bool toggle=false)
    {
        var owners=ParameterOwners(Document);
        if(toggle){minimum=0;maximum=1;}
        if(minimum.HasValue!=maximum.HasValue || minimum>=maximum || value<minimum || value>maximum)
            throw new InvalidOperationException(EditorLocalization.Get("OwnRangeInvalid"));
        name=name.Trim();
        if(!_sceneEntities.Contains(owner) || name.Length is <1 or >80 ||
            existing is Guid id && (!owners.TryGetValue(id,out var binding) || binding.Entity!=owner) ||
            owners.Any(p=>p.Key!=existing && p.Value.Entity==owner && string.Equals(p.Value.Label,name,StringComparison.OrdinalIgnoreCase)))
            throw new InvalidOperationException(EditorLocalization.Get("ObjInlineDuplicate"));
        string basis=string.IsNullOrEmpty(entityName)?name:entityName+" · "+name;
        string UniqueName()
        {
            for(int i=1;i<=Document.Variables.Length+1;i++)
            {
                string suffix=i==1?"":" ("+i+")";
                int length=Math.Min(basis.Length,80-suffix.Length);
                if(char.IsHighSurrogate(basis[length-1])) length--;
                var candidate=basis[..length].TrimEnd()+suffix;
                if(!Document.Variables.Any(v=>v.Id!=existing && string.Equals(v.Name,candidate,StringComparison.OrdinalIgnoreCase)))
                    return candidate;
            }
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        }
        var draft=CreateIsolatedDraft();
        var key=existing??draft.AddVariable(UniqueName(),value);
        if(existing.HasValue) draft.UpdateVariable(key,UniqueName(),value);
        owners[key]=new(owner,name,minimum,maximum,toggle);
        // Follow edited limits only for bound extrema. Explicit thresholds stay independent.
        var next=draft.Document;
        if(existing.HasValue)
        {
            var nodes=next.Nodes.Select(node=>
            {
                if(node.NodeTypeId!=GraphNodeTypes.Timer || ReadId(node,"variable_id")!=key ||
                    ReadValue(node,"change_direction") is not ("2" or "-2"))return node;
                var limit=ReadValue(node,"change_direction")=="2"?maximum:minimum;
                if(limit is null)throw new InvalidOperationException(EditorLocalization.Get("ParamKeepRange"));
                return node with { Properties=new(node.Properties)
                    {["watch_threshold"]=JsonSerializer.SerializeToElement(limit.Value)} };
            }).ToArray();
            next=next with {Nodes=nodes};
        }
        Change(WriteOwners(next,owners));
        return key;
    }

    /// <summary>Retain the normal graph reference check when deleting a declaration.</summary>
    internal void DeleteObjectParameter(Guid owner,Guid key)
    {
        if(!ParameterOwners(Document).TryGetValue(key,out var item)||item.Entity!=owner)
            throw new InvalidOperationException(EditorLocalization.Get("GraphVariableInvalid"));
        var draft=CreateIsolatedDraft();
        draft.RemoveVariable(key);
        Change(WriteOwners(draft.Document,ParameterOwners(draft.Document)));
    }
}
