namespace ProjectForge.Editor;

/// <summary>Two independent read-only session requirements, evaluated using ALL or ANY.</summary>
internal sealed record CompositeGateSettings(string FirstKey,int FirstThreshold,string SecondKey,int SecondThreshold,
    string BlockMessage,ObjectiveGateAction Action,Guid? Destination=null,bool RequireBoth=true)
{
    internal ObjectiveGateSettings First => new(FirstKey,FirstThreshold,BlockMessage,Action,Destination);
    internal bool IsValid => First.IsValid && CollectibleScriptSettings.IsCounterKey(SecondKey) &&
        !string.Equals(FirstKey,SecondKey,StringComparison.Ordinal) && SecondThreshold is >=1 and <=1_000_000;
    internal bool TargetsValid(IReadOnlySet<Guid> otherScenes)=>IsValid&&First.TargetsValid(otherScenes);

    /// <summary>Identify the first unmet requirement and report its exact current value without writing the session.</summary>
    internal string FailurePrefix(bool second)=>EditorLocalization.Format(RequireBoth?"ScriptCompositeProgress":"ScriptCompositeAnyProgress",BlockMessage,
        second?SecondKey:FirstKey,second?SecondThreshold:FirstThreshold);
}
