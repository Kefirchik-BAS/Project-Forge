using System.Buffers.Binary;
using ProjectForge.Audio;

namespace ProjectForge.Editor;

/// <summary>Original, offline, short non-musical game effects; no samples, downloads or native generator.</summary>
internal static class BuiltInSoundCatalog
{
    internal enum Category { Interface, Interaction, Movement, Environment }
    internal sealed record Entry(string Id,Category Group,int Milliseconds,int Seed,int Style);
    internal const int SampleRate=24000;
    internal static readonly IReadOnlyList<Entry> Entries=Array.AsReadOnly(new Entry[]
    {
        new("Click",Category.Interface,85,11,0),new("Confirm",Category.Interface,180,13,1),
        new("Cancel",Category.Interface,160,17,2),new("Error",Category.Interface,260,19,3),
        new("Pickup",Category.Interaction,250,23,4),new("Switch",Category.Interaction,130,29,5),
        new("Door",Category.Interaction,410,31,6),new("Unlock",Category.Interaction,280,37,7),
        new("StepSoft",Category.Movement,180,41,8),new("StepHard",Category.Movement,150,43,9),
        new("Jump",Category.Movement,200,47,10),new("Land",Category.Movement,250,53,11),
        new("Water",Category.Environment,420,59,12),new("Wind",Category.Environment,900,61,13),
        new("Metal",Category.Environment,510,67,14),new("Wood",Category.Environment,210,71,15)
    });
    internal static string Name(Entry entry)=>EditorLocalization.Get("ReadySound"+entry.Id);
    internal static string CategoryName(Category value)=>EditorLocalization.Get("ReadySoundCategory"+value);
    /// <summary>Produce deterministic mono PCM with short fades and bounded amplitude; useful for preview and export.</summary>
    internal static PcmClip Create(Entry entry)
    {
        if(!Entries.Contains(entry))throw new ArgumentException("Unknown built-in sound.",nameof(entry));
        var samples=new short[SampleRate*entry.Milliseconds/1000];
        uint state=(uint)entry.Seed;double low=0,slower=0,phase=0;
        for(int i=0;i<samples.Length;i++)
        {
            double t=(double)i/SampleRate,p=(double)i/(samples.Length-1);
            state^=state<<13;state^=state>>17;state^=state<<5;
            double noise=state/(double)uint.MaxValue*2-1;
            low+=(noise-low)*.16;slower+=(noise-slower)*.025;
            double frequency=entry.Style switch
            {
                0=>1050-500*p,1=>480+530*p,2=>560-320*p,3=>130+30*Math.Sin(p*12),
                4=>650+950*p,5=>230-140*p,6=>125-65*p,7=>730-300*p,
                8=>90-30*p,9=>145-65*p,10=>180+460*p,11=>95-60*p,
                12=>220+130*Math.Sin(p*20),13=>65,14=>840-40*p,_=>190-90*p
            };
            phase+=2*Math.PI*frequency/SampleRate;
            double tone=Math.Sin(phase),edge=noise-low;
            double value=entry.Style switch
            {
                0=>(.52*tone+.25*edge)*Math.Exp(-p*9),
                1=>.55*(tone+.16*Math.Sin(phase*2))*Math.Exp(-p*2.7),
                2=>.5*(tone+.2*low)*Math.Exp(-p*3.6),
                3=>.42*(tone+.24*Math.Sin(phase*2.1))*(.55+.45*Math.Cos(p*26)),
                4=>.45*(tone+.24*Math.Sin(phase*2.5))*Math.Exp(-p*3),
                5=>(.45*low+.3*edge+.25*tone)*Math.Exp(-p*6),
                6=>(.42*slower+.38*low+.17*tone)*(.28+.72*Math.Sin(Math.PI*p)),
                7=>(.48*tone+.25*edge)*Math.Exp(-p*4),
                8=>(.78*low+.24*slower+.17*tone)*Math.Exp(-p*4),
                9=>(.56*edge+.18*low+.32*tone)*Math.Exp(-p*6),
                10=>(.48*tone+.25*edge)*Math.Sin(Math.PI*p),
                11=>(.45*tone+.55*low+.22*edge)*Math.Exp(-p*5),
                12=>(.6*low+.2*edge+.22*tone)*Math.Exp(-p*2.2)*(.6+.4*Math.Sin(p*29)),
                13=>(.85*slower+.36*low)*Math.Sin(Math.PI*p),
                14=>(.37*tone+.20*Math.Sin(phase*1.49)+.13*Math.Sin(phase*2.19)+.13*edge)*Math.Exp(-p*4.2),
                _=>(.42*tone+.52*low+.26*edge)*Math.Exp(-p*7)
            };
            // Fade from and to exact zero, avoiding discontinuities and keeping ample headroom.
            double fade=Math.Min(1,Math.Min(t/.004,(samples.Length-1-i)/(SampleRate*.012)));
            samples[i]=(short)Math.Round(Math.Clamp(value*fade,-.85,.85)*short.MaxValue);
        }
        return new(samples,1,SampleRate);
    }
    /// <summary>Encode the exact preview samples as ordinary validated little-endian PCM16 WAV.</summary>
    internal static byte[] Encode(Entry entry)
    {
        var pcm=Create(entry);var bytes=new byte[44+pcm.Samples.Length*2];
        "RIFF"u8.CopyTo(bytes);BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4),(uint)(bytes.Length-8));
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16),16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20),1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22),1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24),SampleRate);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28),SampleRate*2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32),2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34),16);
        "data"u8.CopyTo(bytes.AsSpan(36));BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40),(uint)(bytes.Length-44));
        for(int i=0;i<pcm.Samples.Length;i++)BinaryPrimitives.WriteInt16LittleEndian(bytes.AsSpan(44+i*2),pcm.Samples[i]);
        return bytes;
    }
}
