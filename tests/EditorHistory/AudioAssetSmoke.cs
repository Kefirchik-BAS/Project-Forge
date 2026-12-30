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

            // Every ready effect is original deterministic PCM with identical preview/export payload.
            if(BuiltInSoundCatalog.Entries.Count!=48||BuiltInSoundCatalog.Entries.Select(e=>e.Id).Distinct().Count()!=48||
                BuiltInSoundCatalog.Entries.Select(e=>e.Group).Distinct().Count()!=6||BuiltInSoundCatalog.Entries.GroupBy(e=>e.Group).Any(g=>g.Count()!=8))
                throw new Exception("Ready sound catalogue");
            var hashes=new HashSet<string>();
            foreach(var entry in BuiltInSoundCatalog.Entries)
            {
                var clip=BuiltInSoundCatalog.Create(entry);var wave=BuiltInSoundCatalog.Encode(entry);
                var metadata=WaveClip.Read(new MemoryStream(wave));
                if(metadata.Channels!=1||metadata.SampleRate!=BuiltInSoundCatalog.SampleRate||
                    metadata.Frames!=clip.Samples.Length||clip.Samples[0]!=0||clip.Samples[^1]!=0||
                    !clip.Samples.Any(sample=>Math.Abs((int)sample)>1000)||
                    !wave.SequenceEqual(BuiltInSoundCatalog.Encode(entry))||
                    !hashes.Add(Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(wave))))
                    throw new Exception("Ready sound PCM: "+entry.Id);
                for(int sample=0;sample<clip.Samples.Length;sample++)
                    if(BinaryPrimitives.ReadInt16LittleEndian(wave.AsSpan(44+sample*2))!=clip.Samples[sample])
                        throw new Exception("Ready preview differs from WAV.");
            }
            if(ProjectAudioAssets.List(project).Length!=2)throw new Exception("Ready browsing wrote assets.");
            var effect=BuiltInSoundCatalog.Entries[0];
            var ready=await ProjectAudioAssets.ImportReadyAsync(project,effect);
            var duplicate=await ProjectAudioAssets.ImportReadyAsync(project,effect);
            var imported=ProjectAudioAssets.ReadForPlayback(project,ready.RelativePath);
            if(ready.RelativePath==duplicate.RelativePath||ProjectAudioAssets.List(project).Length!=4||
                !imported.Samples.SequenceEqual(BuiltInSoundCatalog.Create(effect).Samples)||
                !File.ReadAllBytes(Path.Combine(project,ready.RelativePath)).SequenceEqual(BuiltInSoundCatalog.Encode(effect)))
                throw new Exception("Ready sound import did not preserve bytes or existing files.");
        }
        finally { Directory.Delete(temp, true); }
    }
}
