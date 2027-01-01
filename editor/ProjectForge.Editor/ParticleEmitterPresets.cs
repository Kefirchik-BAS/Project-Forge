using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Original, editable presets using the ordinary bounded particle settings; no project assets are required.</summary>
internal static class ParticleEmitterPresets
{
    internal sealed record Entry(string Id,ParticleEmitterSettings Settings)
    {
        public override string ToString()=>EditorLocalization.Get("ParticlePreset-"+Id);
    }

    /// <summary>All shapes, transitions and burst-only effects use the same runtime as manually configured ones.</summary>
    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]
    {
        new("sparks",new(65,45,140,-90,90,300,4,0xFFC55C,1,0xE94A2B,ParticleShape.Diamond)),
        new("smoke",new(22,140,30,-90,35,-22,8,0x7C8795,26,0xB4B8BF,ParticleShape.Circle)),
        new("embers",new(18,110,45,-90,80,-8,4,0xFFB343,1,0xB64128,ParticleShape.Diamond)),
        new("fountain",new(50,100,145,-90,42,210,6,0x62B6FF,3,0xB8F8FF,ParticleShape.Circle)),
        new("mist",new(18,160,18,0,360,0,20,0x9BAEBA,40,0xD5E4E6,ParticleShape.Circle)),
        new("healing",new(32,80,70,-90,110,-15,5,0x6CE3AD,2,0xDDFFC6,ParticleShape.Diamond)),
        new("impact",new(0,30,180,0,360,120,5,0xFFF0AE,1,0xF5A45C,ParticleShape.Square)),
        new("dust",new(0,55,55,-90,160,10,10,0xCDB694,20,0xB19C86,ParticleShape.Circle)),
        new("snow",new(30,150,30,90,90,35,4,0xF4FCFF,2,0xBDE6FF,ParticleShape.Circle)),
        new("magic",new(40,100,75,0,360,0,5,0x9671FF,2,0xF3ABFF,ParticleShape.Diamond)),
        new("rain",new(50,70,130,90,12,70,3,0x70B9EF,2,0xBCE7FF,ParticleShape.Circle)),
        new("fire",new(76,54,78,-90,42,-55,16,0xFFF29A,2,0xEE3C12,ParticleShape.Circle)),
        new("explosion",new(0,42,255,0,360,90,18,0xFFF1B0,2,0xC83212,ParticleShape.Circle)),
        new("bubbles",new(18,125,50,-90,40,-5,8,0x91DCFF,14,0xC5F6FF,ParticleShape.Circle))
    });
}
