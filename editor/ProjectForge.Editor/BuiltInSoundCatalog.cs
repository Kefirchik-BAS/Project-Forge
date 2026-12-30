using System.Buffers.Binary;
using ProjectForge.Audio;

namespace ProjectForge.Editor;

/// <summary>Original, offline, short non-musical game effects; no samples, downloads or native generator.</summary>
internal static class BuiltInSoundCatalog
{
    internal enum Category { Interface, Interaction, Movement, Environment, Status, Mechanisms }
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
        new("Metal",Category.Environment,510,67,14),new("Wood",Category.Environment,210,71,15),
        new("Focus",Category.Interface,65,73,16),new("Notice",Category.Interface,310,79,17),
        new("MenuOpen",Category.Interface,225,83,18),new("MenuClose",Category.Interface,200,89,19),
        new("Drop",Category.Interaction,300,97,20),new("Latch",Category.Interaction,240,101,21),
        new("Chest",Category.Interaction,540,103,22),new("Equip",Category.Interaction,290,107,23),
        new("GrassFoot",Category.Movement,240,109,24),new("GravelFoot",Category.Movement,260,113,25),
        new("Cloth",Category.Movement,340,127,26),new("Swish",Category.Movement,280,131,27),
        new("StoneImpact",Category.Environment,390,137,28),new("GlassImpact",Category.Environment,470,139,29),
        new("Rain",Category.Environment,1100,149,30),new("Thunder",Category.Environment,1500,151,31),
        new("Charge",Category.Status,600,157,32),new("PoisonHiss",Category.Status,740,163,33),
        new("FreezeCrack",Category.Status,390,167,34),new("ShieldHit",Category.Status,430,173,35),
        new("Heal",Category.Status,520,179,36),new("StunBuzz",Category.Status,480,181,37),
        new("SpeedRush",Category.Status,470,191,38),new("SleepBreath",Category.Status,1100,193,39),
        new("ButtonPress",Category.Mechanisms,115,197,40),new("Lever",Category.Mechanisms,320,199,41),
        new("MotorStart",Category.Mechanisms,850,211,42),new("MotorStop",Category.Mechanisms,850,223,43),
        new("Servo",Category.Mechanisms,440,227,44),new("Conveyor",Category.Mechanisms,1000,229,45),
        new("Hydraulic",Category.Mechanisms,670,233,46),new("WarningPulse",Category.Mechanisms,620,239,47)
    });
    internal static string NameKey(Entry entry)=>"ReadySound"+entry.Id;
    internal static string CategoryKey(Category value)=>"ReadySoundCategory"+value;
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
                12=>220+130*Math.Sin(p*20),13=>65,14=>840-40*p,15=>190-90*p,
                16=>1500-600*p,17=>850-300*p,18=>280+650*p,19=>700-480*p,
                20=>210-125*p,21=>480-170*p,22=>145+90*p,23=>420-280*p,
                24=>110-45*p,25=>195-105*p,26=>115+95*p,27=>200+180*Math.Sin(Math.PI*p),
                28=>130-60*p,29=>1650-220*p,30=>90,31=>55-20*p,
                32=>95+660*p*p,33=>100,34=>920-440*p,35=>280+30*Math.Cos(p*21),
                36=>210+90*p,37=>170+55*Math.Sin(p*29),38=>65+160*Math.Sin(Math.PI*p),39=>60,
                40=>350-220*p,41=>145-65*p,42=>45+180*p,43=>225-180*p,
                44=>120+210*Math.Sin(Math.PI*p),45=>94,46=>65+50*p,47=>450,_=>190-90*p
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
                15=>(.42*tone+.52*low+.26*edge)*Math.Exp(-p*7),
                // Short UI gestures, mechanical transients, textured steps and weather; no melodic material.
                16=>(.36*tone+.20*edge)*Math.Exp(-p*8),
                17=>(.24*tone+.27*edge+.23*low)*Math.Exp(-p*2.9)*(0.55+.45*Math.Cos(p*31)),
                18=>(.29*tone+.31*edge)*Math.Sin(Math.PI*p)*Math.Exp(-p*1.6),
                19=>(.34*tone+.35*low)*Math.Sin(Math.PI*p)*Math.Exp(-p*2),
                20=>(.56*low+.21*tone+.28*edge)*(Math.Exp(-p*11)+.34*Math.Exp(-Math.Abs(p-.42)*30)),
                21=>(.4*edge+.24*low+.25*tone)*(Math.Exp(-p*16)+.45*Math.Exp(-Math.Abs(p-.57)*38)),
                22=>(.43*slower+.27*edge+.23*Math.Sin(phase*1.13))*Math.Sin(Math.PI*p)+.19*edge*Math.Exp(-Math.Abs(p-.79)*36),
                23=>(.45*low+.41*edge+.12*tone)*Math.Sin(Math.PI*p)*(.5+.5*Math.Cos(p*21)),
                24=>(.42*low+.37*edge+.18*slower)*Math.Sin(Math.PI*p)*(.65+.35*Math.Sin(p*44)),
                25=>(.53*edge+.29*low+.18*tone)*Math.Exp(-p*4)*(.4+.6*Math.Abs(Math.Sin(p*38))),
                26=>(.43*low+.36*edge)*Math.Sin(Math.PI*p)*Math.Sin(Math.PI*p),
                27=>(.63*edge+.34*low+.08*tone)*Math.Pow(Math.Sin(Math.PI*p),2),
                28=>(.39*tone+.42*low+.25*edge)*Math.Exp(-p*5.8),
                29=>(.27*tone+.21*Math.Sin(phase*1.37)+.15*Math.Sin(phase*2.03)+.26*edge)*Math.Exp(-p*4.8),
                30=>(.48*edge+.34*low)*(.55+.45*Math.Abs(Math.Sin(p*89)))*Math.Sin(Math.PI*p),
                31=>(.79*slower+.40*low+.09*tone)*Math.Sin(Math.PI*p)*(.65+.35*Math.Cos(p*16)),
                // Original non-musical status textures and mechanical sounds. Their envelopes and filtered noise differ.
                32=>(.26*tone+.19*Math.Sin(phase*1.72)+.23*edge)*Math.Pow(Math.Sin(Math.PI*p),1.25)*(.35+.65*p),
                33=>(.68*edge+.20*low)*Math.Sin(Math.PI*p)*(.6+.4*Math.Abs(Math.Sin(p*46))),
                34=>(.42*edge+.32*tone+.12*Math.Sin(phase*2.35))*(Math.Exp(-p*13)+.34*Math.Exp(-Math.Abs(p-.28)*48)+.18*Math.Exp(-Math.Abs(p-.57)*46)),
                35=>(.35*tone+.28*Math.Sin(phase*1.48)+.26*edge)*Math.Exp(-p*5.2)*(.72+.28*Math.Cos(p*32)),
                36=>(.31*tone+.46*low+.13*edge)*Math.Pow(Math.Sin(Math.PI*p),2),
                37=>(.35*tone+.24*Math.Sin(phase*2.08)+.25*edge)*Math.Sin(Math.PI*p)*(.55+.45*Math.Abs(Math.Sin(p*31))),
                38=>(.68*edge+.28*low+.08*tone)*Math.Pow(Math.Sin(Math.PI*p),2),
                39=>(.56*slower+.48*low+.12*edge)*Math.Pow(Math.Sin(Math.PI*p),1.5),
                40=>(.62*edge+.22*low+.22*tone)*(Math.Exp(-p*18)+.30*Math.Exp(-Math.Abs(p-.62)*42)),
                41=>(.40*low+.33*edge+.19*tone)*(Math.Exp(-p*12)+.55*Math.Exp(-Math.Abs(p-.70)*29)),
                42=>(.42*slower+.30*tone+.11*Math.Sin(phase*2)+.18*edge)*(.3+.7*p)*Math.Sin(Math.PI*p),
                43=>(.45*low+.32*tone+.11*Math.Sin(phase*2))*Math.Sin(Math.PI*p)*(1-.65*p),
                44=>(.33*tone+.22*Math.Sin(phase*1.96)+.25*edge)*Math.Sin(Math.PI*p)*(.5+.5*Math.Abs(Math.Sin(p*53))),
                45=>(.45*low+.35*edge+.19*tone)*Math.Sin(Math.PI*p)*(.55+.45*Math.Abs(Math.Sin(p*59))),
                46=>(.62*low+.40*edge+.15*slower)*Math.Sin(Math.PI*p)*(1-.4*p),
                47=>(.45*tone+.15*Math.Sin(phase*2.03)+.1*edge)*Math.Min(1,Math.Max(0,Math.Sin(p*3*Math.PI))+.16)*Math.Sin(Math.PI*p),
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
