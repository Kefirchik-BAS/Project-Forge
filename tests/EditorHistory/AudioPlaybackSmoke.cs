using ProjectForge.Audio;

internal static class AudioPlaybackSmoke
{
    /// <summary>Exercises the actual native ABI in silent mode; no playback device or generated sound.</summary>
    internal static void Run()
    {
        if (Environment.GetEnvironmentVariable("FORGE_TEST_AUDIO") != "1") return;
        if (!AudioPlayback.TryOpen(true, out var playback) || playback is null || !playback.IsSilent)
            throw new Exception("Silent native audio backend unavailable");
        using (playback)
        {
            ulong voice = playback.Add(new PcmClip(new short[4800], 1, 48000));
            playback.SetVolume(voice, 0.5f);
            playback.Play(voice);
            playback.AdvanceSilent(1024);
            var state = playback.State(voice);
            if (!state.Playing || state.Frame == 0) throw new Exception("Audio cursor");
            playback.Pause(voice);
            playback.AdvanceSilent(1024);
            if (playback.State(voice).Playing) throw new Exception("Audio pause");
            playback.Stop(voice);
            playback.SetLoop(voice, true);
            playback.Play(voice);
            playback.AdvanceSilent(10000);
            if (!playback.State(voice).Playing || playback.State(voice).Ended) throw new Exception("Audio loop");
            playback.Release(voice);
        }
    }
}
