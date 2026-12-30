namespace ProjectForge.Editor;

/// <summary>Human-readable purpose and behavior of each built-in object script, independent of graph internals.</summary>
internal static class ReadyObjectScriptGuide
{
    [Flags]
    internal enum Purpose { All=0,Appearance=1,Animation=2,Movement=4,Lighting=8,Sound=16,Particles=32,State=64 }
    internal sealed record Guide(Purpose Purpose,string DescriptionKey);
    private static readonly IReadOnlyDictionary<string,Guide> Guides=new Dictionary<string,Guide>(StringComparer.Ordinal)
    {
        ["visibility-toggle"]=new(Purpose.Appearance,"ReadyScriptGuide-visibility-toggle"),
        ["hold-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-hold-opacity"),
        ["hold-mirror"]=new(Purpose.Appearance,"ReadyScriptGuide-hold-mirror"),
        ["movement-light"]=new(Purpose.Lighting,"ReadyScriptGuide-movement-light"),
        ["hold-animation"]=new(Purpose.Animation,"ReadyScriptGuide-hold-animation"),
        ["particle-burst"]=new(Purpose.Particles,"ReadyScriptGuide-particle-burst"),
        ["area-visibility"]=new(Purpose.Appearance,"ReadyScriptGuide-area-visibility"),
        ["held-movement"]=new(Purpose.Movement,"ReadyScriptGuide-held-movement"),
        ["held-velocity"]=new(Purpose.Movement,"ReadyScriptGuide-held-velocity"),
        ["resource-recharge"]=new(Purpose.State,"ReadyScriptGuide-resource-recharge"),
        ["resource-drain"]=new(Purpose.State,"ReadyScriptGuide-resource-drain"),
        ["light-pulse"]=new(Purpose.Lighting,"ReadyScriptGuide-light-pulse"),
        ["area-light"]=new(Purpose.Lighting,"ReadyScriptGuide-area-light"),
        ["interaction-sound"]=new(Purpose.Sound,"ReadyScriptGuide-interaction-sound"),
        ["area-sound"]=new(Purpose.Sound,"ReadyScriptGuide-area-sound"),
        ["held-scale"]=new(Purpose.Appearance,"ReadyScriptGuide-held-scale"),
        ["timer-rotate"]=new(Purpose.Movement,"ReadyScriptGuide-timer-rotate"),
        ["movement-color"]=new(Purpose.Appearance,"ReadyScriptGuide-movement-color"),
        ["one-shot-area"]=new(Purpose.State|Purpose.Appearance|Purpose.Sound,"ReadyScriptGuide-one-shot-area"),
        ["cycle-state"]=new(Purpose.State,"ReadyScriptGuide-cycle-state"),
        ["timed-visibility"]=new(Purpose.Appearance|Purpose.State,"ReadyScriptGuide-timed-visibility"),
        ["stock-restock"]=new(Purpose.State,"ReadyScriptGuide-stock-restock"),
        ["animation-toggle"]=new(Purpose.Animation,"ReadyScriptGuide-animation-toggle"),
        ["area-animation"]=new(Purpose.Animation,"ReadyScriptGuide-area-animation"),
        ["movement-animation"]=new(Purpose.Animation,"ReadyScriptGuide-movement-animation"),
        ["animation-sound"]=new(Purpose.Animation|Purpose.Sound,"ReadyScriptGuide-animation-sound"),
        ["pulse-scale"]=new(Purpose.Appearance,"ReadyScriptGuide-pulse-scale"),
        ["blink-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-blink-opacity"),
        ["area-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-area-opacity"),
        ["switch-light-sound"]=new(Purpose.Lighting|Purpose.Sound,"ReadyScriptGuide-switch-light-sound"),
        ["area-burst"]=new(Purpose.Particles|Purpose.Sound,"ReadyScriptGuide-area-burst"),
        ["held-particles"]=new(Purpose.Particles,"ReadyScriptGuide-held-particles"),
        ["timed-light"]=new(Purpose.Lighting|Purpose.State,"ReadyScriptGuide-timed-light"),
        ["area-count"]=new(Purpose.State,"ReadyScriptGuide-area-count"),
        ["free-wasd"]=new(Purpose.Movement,"ReadyScriptGuide-free-wasd"),
        ["toggle-movement"]=new(Purpose.Movement,"ReadyScriptGuide-toggle-movement"),
        ["held-rotation"]=new(Purpose.Movement,"ReadyScriptGuide-held-rotation"),
        ["key-impulse"]=new(Purpose.Movement,"ReadyScriptGuide-key-impulse"),
        ["held-spin"]=new(Purpose.Movement,"ReadyScriptGuide-held-spin"),
        ["angular-impulse"]=new(Purpose.Movement,"ReadyScriptGuide-angular-impulse"),
        ["key-brake"]=new(Purpose.Movement,"ReadyScriptGuide-key-brake"),
        ["key-position"]=new(Purpose.Movement,"ReadyScriptGuide-key-position"),
        ["toggle-particles"]=new(Purpose.Particles,"ReadyScriptGuide-toggle-particles"),
        ["cooldown-sound"]=new(Purpose.Sound|Purpose.State,"ReadyScriptGuide-cooldown-sound"),
        ["contact-sound"]=new(Purpose.Sound,"ReadyScriptGuide-contact-sound"),
        ["contact-tint"]=new(Purpose.Appearance,"ReadyScriptGuide-contact-tint"),
        ["contact-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-contact-opacity"),
        ["sensor-visitor-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-sensor-visitor-opacity"),
        ["sensor-zone-sound-once"]=new(Purpose.Sound|Purpose.State,"ReadyScriptGuide-sensor-zone-sound-once"),
        ["clip-hide"]=new(Purpose.Animation|Purpose.Appearance,"ReadyScriptGuide-clip-hide"),
        ["clip-particles"]=new(Purpose.Animation|Purpose.Particles,"ReadyScriptGuide-clip-particles"),
        ["marker-sound"]=new(Purpose.Animation|Purpose.Sound,"ReadyScriptGuide-marker-sound"),
        ["marker-particles"]=new(Purpose.Animation|Purpose.Particles,"ReadyScriptGuide-marker-particles"),
        ["marker-light"]=new(Purpose.Animation|Purpose.Lighting,"ReadyScriptGuide-marker-light"),
        ["counter-keys"]=new(Purpose.State,"ReadyScriptGuide-counter-keys"),
        ["counter-visibility"]=new(Purpose.State|Purpose.Appearance,"ReadyScriptGuide-counter-visibility"),
        ["resource-low-light"]=new(Purpose.State|Purpose.Lighting,"ReadyScriptGuide-resource-low-light"),
        ["timed-hide"]=new(Purpose.Appearance|Purpose.State,"ReadyScriptGuide-timed-hide"),
        ["held-sound"]=new(Purpose.Sound,"ReadyScriptGuide-held-sound"),
        ["timed-burst"]=new(Purpose.Particles|Purpose.State,"ReadyScriptGuide-timed-burst"),
        ["key-tint-toggle"]=new(Purpose.Appearance,"ReadyScriptGuide-key-tint-toggle"),
        ["key-mirror-toggle"]=new(Purpose.Appearance,"ReadyScriptGuide-key-mirror-toggle"),
        ["contact-impulse"]=new(Purpose.Movement,"ReadyScriptGuide-contact-impulse"),
        ["contact-particles"]=new(Purpose.Particles,"ReadyScriptGuide-contact-particles"),
        ["clip-sound"]=new(Purpose.Animation|Purpose.Sound,"ReadyScriptGuide-clip-sound"),
        ["marker-tint"]=new(Purpose.Animation|Purpose.Appearance,"ReadyScriptGuide-marker-tint"),
        ["area-key-sound"]=new(Purpose.Sound,"ReadyScriptGuide-area-key-sound"),
        ["area-key-animation"]=new(Purpose.Animation|Purpose.Sound,"ReadyScriptGuide-area-key-animation"),
        ["area-key-burst"]=new(Purpose.Particles,"ReadyScriptGuide-area-key-burst"),
        ["area-key-light"]=new(Purpose.Lighting,"ReadyScriptGuide-area-key-light"),
        ["area-recharge"]=new(Purpose.State,"ReadyScriptGuide-area-recharge"),
        ["area-key-count"]=new(Purpose.State,"ReadyScriptGuide-area-key-count"),
        ["held-light"]=new(Purpose.Lighting,"ReadyScriptGuide-held-light"),
        ["held-color"]=new(Purpose.Appearance,"ReadyScriptGuide-held-color"),
        ["movement-sound"]=new(Purpose.Movement|Purpose.Sound,"ReadyScriptGuide-movement-sound"),
        ["movement-burst"]=new(Purpose.Movement|Purpose.Particles,"ReadyScriptGuide-movement-burst"),
        ["contact-light"]=new(Purpose.Lighting,"ReadyScriptGuide-contact-light"),
        ["clip-light-off"]=new(Purpose.Animation|Purpose.Lighting,"ReadyScriptGuide-clip-light-off"),
        ["area-color"]=new(Purpose.Appearance,"ReadyScriptGuide-area-color"),
        ["area-mirror"]=new(Purpose.Appearance,"ReadyScriptGuide-area-mirror"),
        ["area-key-opacity"]=new(Purpose.Appearance,"ReadyScriptGuide-area-key-opacity"),
        ["area-loop-particles"]=new(Purpose.Particles,"ReadyScriptGuide-area-loop-particles"),
        ["key-position-pair"]=new(Purpose.Movement,"ReadyScriptGuide-key-position-pair"),
        ["key-turn-step"]=new(Purpose.Movement,"ReadyScriptGuide-key-turn-step"),
        ["key-light-color"]=new(Purpose.Lighting,"ReadyScriptGuide-key-light-color"),
        ["key-light-radius"]=new(Purpose.Lighting,"ReadyScriptGuide-key-light-radius"),
        ["sensor-visitor-tint"]=new(Purpose.Appearance,"ReadyScriptGuide-sensor-visitor-tint"),
        ["contact-radius"]=new(Purpose.Lighting,"ReadyScriptGuide-contact-radius"),
        ["clip-show"]=new(Purpose.Animation|Purpose.Appearance,"ReadyScriptGuide-clip-show"),
        ["marker-opacity"]=new(Purpose.Animation|Purpose.Appearance,"ReadyScriptGuide-marker-opacity"),
    };

    /// <summary>Stable built-in identity, independent of translated names.</summary>
    internal static bool IsKnownId(string? id)=>id is not null&&Guides.ContainsKey(id);

    internal static Guide? Find(ProjectObjectScriptLibrary.Entry entry)=>entry.IsBuiltIn?Guides.GetValueOrDefault(entry.File):null;
    internal static bool Matches(ProjectObjectScriptLibrary.Entry entry,Purpose purpose)=>purpose==Purpose.All||
        Find(entry) is {} guide&&(guide.Purpose&purpose)!=0;
    internal static string Label(Purpose purpose)=>EditorLocalization.Get("ReadyScriptPurpose"+purpose);
    internal static string Description(ProjectObjectScriptLibrary.Entry entry)=>Find(entry) is {} guide?EditorLocalization.Get(guide.DescriptionKey):"";
    internal static string Categories(ProjectObjectScriptLibrary.Entry entry)=>Find(entry) is {} guide
        ?string.Join(" · ",Enum.GetValues<Purpose>().Where(p=>p!=Purpose.All&&(guide.Purpose&p)!=0).Select(Label)):"";
}
