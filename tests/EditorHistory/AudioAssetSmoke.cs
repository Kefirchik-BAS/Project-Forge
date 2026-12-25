using ProjectForge.Audio;
using ProjectForge.Editor;
using System.Buffers.Binary;

/// <summary>Silence-only WAV fixture: metadata/container checks, not audio creation for playback.</summary>
internal static class AudioAssetSmoke
{
    private static byte[] Container()
    {
        var bytes = new byte[48];
        "RIFF"u8.CopyTo(bytes);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), 40);
        "WAVEfmt "u8.CopyTo(bytes.AsSpan(8));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(16), 16);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(20), 1);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(22), 1);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(24), 8000);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(28), 16000);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(32), 2);
        BinaryPrimitives.WriteUInt16LittleEndian(bytes.AsSpan(34), 16);
        "data"u8.CopyTo(bytes.AsSpan(36));
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(40), 4);
        return bytes;
    }

    internal static async Task RunAsync()
    {
        var bytes = Container();
        var info = WaveClip.Read(new MemoryStream(bytes));
        if (info.Channels != 1 || info.SampleRate != 8000 || info.DataOffset != 44 || info.Frames != 2)
            throw new Exception("WAV header metadata");
        foreach (int offset in new[] { 0, 4, 8, 16, 20, 22, 24, 28, 32, 34, 36, 40 })
        {
            var broken = (byte[])bytes.Clone();
            broken[offset] = 255;
            try { _ = WaveClip.Read(new MemoryStream(broken)); throw new Exception("Invalid WAV accepted at " + offset); }
            catch (InvalidDataException) { }
        }
        var temp = Path.Combine(Path.GetTempPath(), "forge-audio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temp);
        try
        {
            var source = Path.Combine(temp, "fixture.wav");
            File.WriteAllBytes(source, bytes);
            var project = Path.Combine(temp, "project"); Directory.CreateDirectory(project);
            var first = await ProjectAudioAssets.ImportAsync(project, source);
            var second = await ProjectAudioAssets.ImportAsync(project, source);
            if (first.RelativePath == second.RelativePath || ProjectAudioAssets.List(project).Length != 2 ||
                !File.ReadAllBytes(Path.Combine(project, first.RelativePath)).SequenceEqual(bytes))
                throw new Exception("WAV non-overwriting import");
            var template = Path.Combine(temp, "copy"); Directory.CreateDirectory(template);
            ProjectAudioAssets.CopyTemplate(project, template);
            if (ProjectAudioAssets.List(template).Length != 2) throw new Exception("WAV template copy");
            File.WriteAllBytes(source, new byte[48]);
            try { await ProjectAudioAssets.ImportAsync(project, source); throw new Exception("Invalid audio imported"); }
            catch (InvalidDataException) { }
            if (ProjectAudioAssets.List(project).Length != 2) throw new Exception("Invalid import changed catalog");
        }
        finally { Directory.Delete(temp, true); }
    }
}
