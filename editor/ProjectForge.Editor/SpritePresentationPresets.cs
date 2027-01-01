using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Partial sprite presentation presets: null means leave the exact corresponding inspector draft untouched.</summary>
internal static class SpritePresentationPresets
{
    internal sealed record Entry(string Id,int Category,int? Opacity=null,int? X=null,int? Y=null,int? Layer=null,
        int? Offset=null,bool? FlipX=null,bool? FlipY=null,int? Tint=null,int? Blend=null)
    {
        public override string ToString()=>EditorLocalization.Get("SpriteShelf-"+Id);
        internal string Description=>EditorLocalization.Get("SpriteShelfHelp-"+Id);
    }

    internal static IReadOnlyList<Entry> All {get;}=Array.AsReadOnly(new Entry[]{
        new("sky",1,X:0,Y:0,Layer:-100),
        new("far",1,X:25,Y:25,Layer:-40),
        new("middle",1,X:55,Y:55,Layer:-20),
        new("world",1,X:100,Y:100,Layer:0),
        new("foreground",1,X:135,Y:135,Layer:20),
        new("fixed",1,X:0,Y:0,Layer:100),
        new("side-scroll",1,X:35,Y:100),
        new("ghost",2,Opacity:35,Tint:0xC4E8FF,Blend:0),
        new("shadow",2,Opacity:45,Tint:0x000000,Blend:0),
        new("night",2,Tint:0x526B99,Blend:0),
        new("silhouette",2,Opacity:100,Tint:0x000000,Blend:0),
        new("plain",2,Opacity:100,Tint:0xFFFFFF,Blend:0),
        new("warm-light",3,Opacity:80,Tint:0xFF9345,Blend:1),
        new("cool-light",3,Opacity:80,Tint:0x65DAFF,Blend:1),
        new("mirror-x",4,FlipX:true),
        new("mirror-y",4,FlipY:true)
    });

    /// <summary>Preserve the exact raw strings and control values for fields outside the chosen profile.</summary>
    internal sealed record Draft(string? Opacity,string? X,string? Y,string? Layer,string? Offset,
        bool? MirrorX,bool? MirrorY,string? Tint,int Blend)
    {
        internal Draft With(Entry p)
        {
            static string? Number(int? value,string? old)=>value?.ToString(CultureInfo.InvariantCulture)??old;
            return new(Number(p.Opacity,Opacity),Number(p.X,X),Number(p.Y,Y),Number(p.Layer,Layer),Number(p.Offset,Offset),
                p.FlipX??MirrorX,p.FlipY??MirrorY,
                p.Tint?.ToString("X6",CultureInfo.InvariantCulture)??Tint,p.Blend??Blend);
        }

        /// <summary>Parse using the same invariant integers, tint parser, bounds and mirror flags as the existing apply action.</summary>
        internal bool TryRead(out SceneSpritePresentation result)
        {
            result=default;
            static bool Parse(string? s,out int value)=>int.TryParse(s,NumberStyles.Integer,CultureInfo.InvariantCulture,out value);
            if(!Parse(Opacity,out int opacity)||!Parse(X,out int x)||!Parse(Y,out int y)||
                !Parse(Layer,out int layer)||!Parse(Offset,out int offset)||!SceneSpritePresentation.TryParseTint(Tint,out int tint))return false;
            result=new(opacity,x,y,layer,offset,(MirrorX==true?1:0)|(MirrorY==true?2:0),tint,Blend);
            return result.IsValid;
        }
    }

    /// <summary>Direct edits to these three authored values detach the linked material in the existing inspector.</summary>
    internal static bool Detaches(SceneSpritePresentation authored,SceneSpritePresentation proposed) =>
        authored.OpacityPercent!=proposed.OpacityPercent||authored.TintRgb!=proposed.TintRgb||
        authored.BlendMode!=proposed.BlendMode;
}
