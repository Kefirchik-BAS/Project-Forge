namespace ProjectForge.Editor;

/// <summary>A read-only minimum gate on a named, real shared value (level, reputation, attribute, etc.).</summary>
internal sealed record SharedValueRequirement(string Key,int Minimum)
{
    internal bool IsValid=>CollectibleScriptSettings.IsCounterKey(Key)&&Minimum is >=1 and <=1_000_000;
    internal bool Known(ProjectSharedKeyReport report)=>IsValid&&report.Rows.Any(row=>row.Key==Key);
    internal string Caption=>Key+" ≥ "+Minimum;
    internal string Denied=>ProjectItems.L("Требование не выполнено: ","Requirement not met: ")+Caption;
}
