using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Bindings reviewed against the original portable function's parameter identities.</summary>
internal sealed record ReadyFunctionBindings(IReadOnlyDictionary<Guid,JsonElement> Inputs,
    IReadOnlyDictionary<Guid,Guid> Outputs,IReadOnlyDictionary<Guid,string> NewOutputs,
    IReadOnlyDictionary<Guid,Guid>? NewOutputIds=null)
{
    /// <summary>Exact graph variable references, excluding literal input values and new declarations.</summary>
    internal IEnumerable<Guid> References()=>Inputs.Values.Where(v=>v.ValueKind==JsonValueKind.String&&v.TryGetGuid(out _))
        .Select(v=>v.GetGuid()).Concat(Outputs.Values);
}

internal sealed partial class SceneGraphDraft
{
    /// <summary>Check exact route and construction budgets before showing a ready function as insertable.</summary>
    internal bool CanInsertReadyFunction(GraphFunctionPackage package, Guid source, string port)
    {
        bool linked=Document.Connections.Any(e=>e.FromNodeId==source&&e.FromPortId==port);
        return Document.Functions.Length+package.Functions.Length<=GraphFunction.MaxFunctions&&
            Document.Nodes.Length+package.Nodes.Length+1<=GraphCompiler.MaxGraphNodes&&
            Document.Connections.Length+package.Connections.Length+1<=GraphCompiler.MaxGraphConnections&&
            (linked?CanInsertOnConnection(source,port,GraphNodeTypes.CallFunction):CanAppendOnOutput(source,port,GraphNodeTypes.CallFunction));
    }

    /// <summary>Check that an existing named function can be called without importing another definition.</summary>
    internal bool CanInsertLocalFunction(Guid functionId,Guid source,string port)
    {
        bool linked=Document.Connections.Any(e=>e.FromNodeId==source&&e.FromPortId==port);
        return LocalFunctions().Any(f=>f.Id==functionId)&&
            (linked?CanInsertOnConnection(source,port,GraphNodeTypes.CallFunction):CanAppendOnOutput(source,port,GraphNodeTypes.CallFunction));
    }

    /// <summary>Insert a configured call without duplicating or editing its existing function definition.</summary>
    internal Guid InsertLocalFunction(Guid functionId,Guid source,string port,GraphPosition callPosition,ReadyFunctionBindings bindings)
    {
        if(!CanInsertLocalFunction(functionId,source,port))
            throw new InvalidOperationException(EditorLocalization.Get("GraphQuickConnectStale"));
        var root=LocalFunctions().Single(f=>f.Id==functionId);
        return InsertConfiguredFunction(root,null,source,port,callPosition,callPosition,bindings);
    }

    /// <summary>Import an independent portable function, wire the call and configure parameters/results as one edit.</summary>
    internal Guid InsertReadyFunction(GraphFunctionPackage package,Guid source,string port,GraphPosition bodyPosition,
        GraphPosition callPosition,ReadyFunctionBindings bindings)
    {
        if(!CanInsertReadyFunction(package,source,port))
            throw new InvalidOperationException(EditorLocalization.Get("GraphQuickConnectStale"));
        return InsertConfiguredFunction(package.Root,package,source,port,bodyPosition,callPosition,bindings);
    }

    /// <summary>Change only an existing call's bindings and optional new result variables. Preserve its identity,
    /// declaration, position, routes and every other node; unchanged settings produce no history entry.</summary>
    internal bool ConfigureLocalCall(Guid call,Guid functionId,ReadyFunctionBindings bindings)
    {
        if(Find(call) is not { NodeTypeId:GraphNodeTypes.CallFunction } original||ReadId(original,"function_id")!=functionId||
            LocalFunctions().FirstOrDefault(f=>f.Id==functionId) is not { } function)
            throw new InvalidOperationException(EditorLocalization.Get("GraphQuickConnectStale"));
        ValidateConfiguredBindings(function,bindings);
        bool validSource=true;
        try{Compile();}catch(GraphDiagnosticException){validSource=false;}
        var next=CreateIsolatedDraft();
        BindConfiguredCall(next,call,function,function,bindings);
        if(bindings.NewOutputs.Count==0&&next.Find(call) is { } updated&&original.Properties.Count==updated.Properties.Count&&
            original.Properties.All(p=>updated.Properties.TryGetValue(p.Key,out var value)&&JsonElement.DeepEquals(p.Value,value)))return false;
        if(validSource)CompileDocument(next.Document);
        Change(next.Document);
        return true;
    }

    /// <summary>Reject unknown or intersecting parameter identities before creating any candidate variables.</summary>
    private static void ValidateConfiguredBindings(GraphFunction root,ReadyFunctionBindings bindings)
    {
        if(bindings.Inputs.Keys.Any(id=>!root.Inputs.Any(p=>p.Id==id))||
            bindings.Outputs.Keys.Concat(bindings.NewOutputs.Keys).Any(id=>!root.Outputs.Any(p=>p.Id==id))||
            bindings.Outputs.Keys.Intersect(bindings.NewOutputs.Keys).Any()||
            bindings.NewOutputIds is { } ids&&(!ids.Keys.ToHashSet().SetEquals(bindings.NewOutputs.Keys)||
                ids.Values.Any(id=>id==Guid.Empty)||ids.Values.Distinct().Count()!=ids.Count))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
    }

    /// <summary>All changes stay in an isolated candidate until valid; undo restores the exact original graph.</summary>
    private Guid InsertConfiguredFunction(GraphFunction root,GraphFunctionPackage? package,Guid source,string port,
        GraphPosition bodyPosition,GraphPosition callPosition,ReadyFunctionBindings bindings)
    {
        ValidateConfiguredBindings(root,bindings);
        var linked=Document.Connections.Any(e=>e.FromNodeId==source&&e.FromPortId==port);
        bool validSource=true;
        try{Compile();}catch(GraphDiagnosticException){validSource=false;}
        var next=CreateIsolatedDraft();
        var function=root;
        if(package is not null)
        {
            Guid entry=next.ImportFunctionPackage(package,bodyPosition.X,bodyPosition.Y);
            function=next.LocalFunctions().Single(f=>f.EntryNodeId==entry);
        }
        Guid call=linked?next.InsertOnConnection(source,port,GraphNodeTypes.CallFunction,callPosition.X,callPosition.Y,function.Id):
            next.AppendOnOutput(source,port,GraphNodeTypes.CallFunction,callPosition.X,callPosition.Y,function.Id);
        BindConfiguredCall(next,call,root,function,bindings);
        // A valid linked graph must remain valid. A free output or unrelated unfinished draft may require further authoring.
        if(validSource&&linked)CompileDocument(next.Document);
        Change(next.Document);
        return call;
    }

    /// <summary>Translate the reviewed interface to the target declaration, then validate all binding scopes on the candidate.</summary>
    private static void BindConfiguredCall(SceneGraphDraft next,Guid call,GraphFunction root,GraphFunction function,ReadyFunctionBindings bindings)
    {
        var inputs=new Dictionary<Guid,JsonElement>();var outputs=new Dictionary<Guid,Guid>();
        // Import remaps UUIDs, not the declared parameter order. Verify both interfaces before translating bindings.
        if(root.Inputs.Length!=function.Inputs.Length||root.Outputs.Length!=function.Outputs.Length||
            !root.Inputs.Select(p=>(p.Name,p.DefaultValue)).SequenceEqual(function.Inputs.Select(p=>(p.Name,p.DefaultValue)))||
            !root.Outputs.Select(p=>(p.Name,p.DefaultValue)).SequenceEqual(function.Outputs.Select(p=>(p.Name,p.DefaultValue))))
            throw new InvalidOperationException(EditorLocalization.Get("GraphFunctionBindingInvalid"));
        for(int i=0;i<root.Inputs.Length;i++)
            if(bindings.Inputs.TryGetValue(root.Inputs[i].Id,out var value))inputs.Add(function.Inputs[i].Id,value);
        for(int i=0;i<root.Outputs.Length;i++)
        {
            var parameter=root.Outputs[i];
            if(bindings.Outputs.TryGetValue(parameter.Id,out var output))outputs.Add(function.Outputs[i].Id,output);
            else if(bindings.NewOutputs.TryGetValue(parameter.Id,out var name))
                outputs.Add(function.Outputs[i].Id,bindings.NewOutputIds?.TryGetValue(parameter.Id,out var identity)==true
                    ?next.AddVariableWithIdentity(name,parameter.DefaultValue,identity):next.AddVariable(name,parameter.DefaultValue));
        }
        // A direct result binding must not write the watched parameter of an event whose path reaches this call.
        if(outputs.Count>0&&next.Document.Events.Any(evt=>next.Find(evt.EntryNodeId) is {NodeTypeId:GraphNodeTypes.Timer} entry&&
            ReadId(entry,"variable_id") is Guid watched&&outputs.Values.Contains(watched)&&GraphRuleProjection.Read(next.Document,entry.Id).Any(step=>step.Node==call)))
            throw new InvalidOperationException(EditorLocalization.Get("RuleSelfWrite"));
        next.SetFunctionCall(call,function.Id,inputs,outputs);
    }
}
