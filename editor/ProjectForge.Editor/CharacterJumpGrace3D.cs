namespace ProjectForge.Editor;

/// <summary>Per-character, fixed-tick jump input memory; no wall-clock time or held-key repeat.</summary>
internal struct CharacterJumpGrace3D
{
    private int _bufferTicks,_coyoteTicks;
    internal bool HasPending=>_bufferTicks>0;
    internal int BufferTicks=>_bufferTicks;
    internal int CoyoteTicks=>_coyoteTicks;

    /// <summary>Consume one press on real support or within the configured support grace period.</summary>
    internal bool Advance(bool pressed,bool supported,bool eligible,int bufferMs,int coyoteMs)
    {
        if(pressed)_bufferTicks=1+Ticks(bufferMs);
        if(supported)_coyoteTicks=Ticks(coyoteMs);
        bool jump=_bufferTicks>0&&eligible&&(supported||_coyoteTicks>0);
        if(jump){_bufferTicks=_coyoteTicks=0;return true;}
        if(_bufferTicks>0)_bufferTicks--;
        if(!supported&&_coyoteTicks>0)_coyoteTicks--;
        return false;
    }

    /// <summary>Milliseconds round up to the nearest 60 Hz simulation tick.</summary>
    private static int Ticks(int milliseconds)=>(milliseconds*60+999)/1000;
}

/// <summary>Read-only diagnostics of authored timing and the live fixed-step input memory.</summary>
internal readonly record struct CharacterJumpGrace3DStatus(int BufferMs,int CoyoteMs,int BufferTicks,int CoyoteTicks,bool PressQueued);
