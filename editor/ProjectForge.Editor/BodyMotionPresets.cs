namespace ProjectForge.Editor;

/// <summary>Ready 2D dynamic body profiles. Only behavior fields are copied; geometry, layers and links are independent.</summary>
internal static class BodyMotionPresets
{
    internal sealed record Entry(string Id, double Density, double Friction, double Bounce, double Gravity,
        double LinearDamping, double AngularDamping, bool FixedRotation=false, bool Platformer=false, double JumpSpeed=6)
    {
        public override string ToString()=>EditorLocalization.Get("BodyProfile-"+Id);
        internal string Description=>EditorLocalization.Get("BodyProfileHelp-"+Id);
    }

    /// <summary>Presets are authored starting points, not exclusive material definitions or promises about exact motion.</summary>
    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]
    {
        new("crate",0.7,0.65,0.08,1,0.15,0.25),
        new("metal",7.8,0.35,0.12,1,0.05,0.1),
        new("stone",2.5,0.85,0.02,1,0.2,0.3),
        new("rubber",1.1,0.7,0.85,1,0.05,0.08),
        new("ice",0.9,0.02,0.05,1,0,0),
        new("soft",0.35,0.9,0,1,1.5,2),
        new("platform-player",1,0.4,0,1,0,1,true,true,6),
        new("topdown-player",1,0.4,0,0,5,5,true),
        new("topdown-prop",0.8,0.35,0.1,0,2,2),
        new("space",1,0.1,0.15,0,0,0),
        new("float",0.2,0.1,0.1,0.2,0.5,1),
        new("lift",0.5,0.2,0.05,-0.5,1,1),
        new("heavy-slide",5,0.04,0.05,1,0.1,0.2),
        new("spring-ball",0.5,0.3,0.95,1,0.02,0.04),
        new("slow-fall",0.3,0.3,0.05,0.35,1.2,1.5),
        new("sticky",1.3,0.95,0,1,2.5,3),
        new("topdown-glide",0.7,0.15,0.15,0,0.2,0.2,true),
        new("floating-decor",0.2,0.1,0.1,0,1.5,0.4)
    });
}
