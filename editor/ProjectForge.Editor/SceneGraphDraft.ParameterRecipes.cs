using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class SceneGraphDraft
{
    internal sealed record NewParameterRuleSettings(string Label,int Initial,int Minimum,int Maximum,string Key,int Ticks,bool Repeat);
    internal sealed record PreparedParameterRule(GraphDocument Source,GraphDocument Candidate,Guid Owner,Guid Parameter,Guid Entry);

    /// <summary>Prepare an ordinary rule and exact owned parameter in a detached draft. No changes until confirmation.</summary>
    internal GraphRuleRecipeCatalog.Filled PrepareParameterRecipe(Guid owner,string entityName,GraphRuleRecipeCatalog.Recipe recipe,NewParameterRuleSettings settings)
    {
        if(recipe.Parameter==GraphRuleRecipeCatalog.ParameterUse.None||
            !GraphRuleRecipeCatalog.Compatible(this,owner,allowNewParameter:true).Any(r=>r.Id==recipe.Id)||
            Document.Variables.Length>=32)throw new InvalidOperationException(EditorLocalization.Get("GraphNodeUnavailable"));
        var source=Document;
        var next=CreateIsolatedDraft();
        bool toggle=recipe.Parameter==GraphRuleRecipeCatalog.ParameterUse.Toggle;
        var id=next.SaveObjectParameter(owner,entityName,settings.Label,settings.Initial,
            minimum:toggle?0:settings.Minimum,maximum:toggle?1:settings.Maximum,toggle:toggle);
        var filled=GraphRuleRecipeCatalog.Bind(next,owner,recipe,id);
        var condition=filled.Condition;
        var entry=next.CreateObjectRule(owner,recipe.Title,recipe.Event,settings.Key,filled.Actions,filled.Otherwise,
            condition?.Variable,condition?.Comparison??"",condition?.Value??0,watchVariable:filled.WatchVariable,
            watchDirection:filled.WatchDirection,timerTicks:settings.Ticks,timerRepeat:settings.Repeat);
        return filled with{Prepared=new(source,next.Document,owner,id,entry)};
    }

    /// <summary>Publish only the reviewed exact draft in one history step, never a partial parameter or rule.</summary>
    internal Guid ApplyPreparedParameterRecipe(PreparedParameterRule prepared)
    {
        if(!ReferenceEquals(prepared.Source,Document)||!_sceneEntities.Contains(prepared.Owner)||
            prepared.Candidate.Variables.Length!=Document.Variables.Length+1||
            !ParameterOwners(prepared.Candidate).TryGetValue(prepared.Parameter,out var parameter)||parameter.Entity!=prepared.Owner||
            !ObjectRuleOwners(prepared.Candidate).TryGetValue(prepared.Entry,out var owner)||owner!=prepared.Owner)
            throw new InvalidOperationException(EditorLocalization.Get("ObjUnavailable"));
        _=CompileDocument(prepared.Candidate);Change(prepared.Candidate);
        return prepared.Entry;
    }
}
