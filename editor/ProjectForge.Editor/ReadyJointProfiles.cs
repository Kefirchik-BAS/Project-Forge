using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Reusable authoring values for a distance constraint, not simulated outcomes.</summary>
internal static class ReadyJointProfiles
{
    internal sealed record Entry(string Id,bool Spring,double LengthFactor,double? Hertz=null,double? Damping=null)
    {
        public override string ToString()=>EditorLocalization.Get("ReadyJoint-"+Id);
        internal string Description=>EditorLocalization.Get("ReadyJointHelp-"+Id);

        /// <summary>Resolve the rest length from actual anchor distance, rejecting out-of-range values without silent clamping.</summary>
        internal double? LengthAt(double distance)
        {
            double length=distance*LengthFactor;
            return double.IsFinite(length)&&length is >=1 and <=50000?length:null;
        }
    }

    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]{
        new("rigid-fit",false,1),new("rigid-short",false,.8),new("rigid-long",false,1.2),
        new("soft",true,1,1.5,.4),new("balanced",true,1,4,.7),new("stiff",true,1,12,.8),
        new("bouncy",true,1,3,.15),new("damped",true,1,5,1),new("suspension",true,1,8,.85),
        new("short-spring",true,.75,3,.65),new("long-spring",true,1.25,4,.75),
        new("gentle-short",true,.9,1.5,.8)
    });

    internal static IEnumerable<Entry> Compatible(bool? locked)=>All.Where(p=>locked is null||p.Spring==locked);
    internal static string Number(double value)=>value.ToString("R",CultureInfo.InvariantCulture);
}
