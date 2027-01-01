namespace ProjectForge.Editor;

/// <summary>Original ready-to-edit light configurations using the same ordinary scene component.</summary>
internal static class PointLightPresets
{
    internal sealed record Entry(string Id,PointLight2D Settings)
    {
        public override string ToString()=>EditorLocalization.Get("LightPreset-"+Id);
    }
    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]
    {
        new("candle",new(90,65,0xFFC36B,60)),
        new("torch",new(170,90,0xFF9B40,65)),
        new("room",new(330,85,0xFFF1CF,25)),
        new("fluorescent",new(260,90,0xD5EDFF,30)),
        new("moon",new(650,55,0x91B5FF,35)),
        new("neon-blue",new(200,88,0x35D9FF,95)),
        new("neon-pink",new(200,88,0xFF66CA,95)),
        new("warning",new(150,90,0xFF4A3F,85)),
        new("flashlight",new(410,100,0xFFF4D8,16,38)),
        new("floodlight",new(520,95,0xE2EEFF,18,120)),
        new("spotlight",new(340,92,0xFFD49A,45,65)),
        new("soft-fill",new(400,42,0xFFFFFF,0)),
        new("night-lamp",new(145,48,0xFFD19B,45)),
        new("cold-corridor",new(240,78,0xB6CDFF,49)),
        new("emerald-glow",new(150,75,0x62E8A6,85)),
        new("violet-glow",new(185,65,0xC58DFF,85)),
        new("wide-worklight",new(550,85,0xFFF2DA,28,150)),
        new("narrow-beam",new(600,95,0xE2F0FF,18,24))
    });
}
