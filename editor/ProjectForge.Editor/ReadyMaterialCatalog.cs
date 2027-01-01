using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Ready 2D material recipes, never automatically assigned or inserted into projects.</summary>
internal static class ReadyMaterialCatalog
{
    internal sealed record Entry(string Id,string NameKey,int Category,string Tint,int Opacity,int Blend,ForgeMaterialPhysics? Physics)
    {
        public override string ToString()=>EditorLocalization.Get(NameKey);
        internal string Description=>EditorLocalization.Get("ReadyMaterialHelp-"+Id);

        /// <summary>Create an independent material with no sound and a fresh UUID not present in the draft.</summary>
        internal ForgeMaterial Copy(IReadOnlyCollection<ForgeMaterial> existing)
        {
            var name=ToString();string unique=name;int number=2;
            while(existing.Any(m=>m.Name.Equals(unique,StringComparison.OrdinalIgnoreCase)))
            {
                string suffix=" "+number.ToString(CultureInfo.InvariantCulture);
                string prefix=name[..Math.Min(name.Length,80-suffix.Length)];
                if(prefix.Length>0&&char.IsHighSurrogate(prefix[^1]))prefix=prefix[..^1];
                unique=prefix.TrimEnd()+suffix;number++;
            }
            Guid id;
            do{id=Guid.NewGuid();}while(existing.Any(m=>m.Id==id));
            var material=new ForgeMaterial{Id=id,Name=unique,Tint=Tint,Opacity=Opacity,Blend=Blend,Physics=Physics};
            SceneMaterials.Validate([material]);return material;
        }
    }

    /// <summary>Read the eight legacy recipes without changing the existing quick list or empty-library population.</summary>
    private static Entry Legacy(string id,string key,int category)
    {
        var t=SceneMaterials.Templates.Single(item=>item.Key==key);
        return new(id,t.Key,category,t.Tint,t.Opacity,t.Blend,t.Physics);
    }
    private static Entry New(string id,int category,string tint,int opacity,int blend,ForgeMaterialPhysics? physics)=>
        new(id,"ReadyMaterialName-"+id,category,tint,opacity,blend,physics);

    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]{
        Legacy("default","MaterialDefault",1),Legacy("wood","MaterialWood",1),
        Legacy("stone","MaterialStone",1),Legacy("metal","MaterialMetal",1),
        Legacy("glass","MaterialGlass",3),Legacy("fire","MaterialFire",4),
        Legacy("water","MaterialWater",3),Legacy("glow","MaterialGlow",4),
        New("concrete",1,"#A6A19A",100,0,new(2.4,.85,.05)),
        New("ceramic",1,"#E7D7C6",100,0,new(2.2,.45,.08)),
        New("copper",1,"#C98156",100,0,new(8.9,.35,.15)),
        New("ice",1,"#A4DBF9",80,0,new(.92,.03,.08)),
        New("sand",1,"#D8BE85",100,0,new(1.6,.9,.03)),
        New("clay",1,"#A66D55",100,0,new(1.7,.7,.02)),
        New("rubber",2,"#50545D",100,0,new(1.1,.9,.8)),
        New("cork",2,"#CBA16E",100,0,new(.25,.55,.18)),
        New("fabric",2,"#AB9AC0",100,0,new(.2,.8,.03)),
        New("leather",2,"#946444",100,0,new(.9,.65,.1)),
        New("slime",2,"#8CCB68",75,0,new(1.1,1.05,.05)),
        New("fog",3,"#BCD2E0",25,0,null),
        New("smoke",3,"#7F8490",48,0,null),
        New("acid",3,"#9BE64A",72,0,null),
        New("neon-blue",4,"#53BFFF",85,1,null),
        New("neon-red",4,"#FF5362",85,1,null)
    });
}
