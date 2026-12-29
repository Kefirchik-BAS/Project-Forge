using System.Buffers.Binary;
using System.Text.Json;
using ProjectForge.Editor;
using ProjectForge.VisualLogic;

/// <summary>Graph command routing, bounds, and actual optional native silent scene playback.</summary>
internal static class SceneAudioSmoke
{
    internal static void Run()
    {
        const string asset = "Assets/Audio/clip-Тест.wav";
        GraphNode Node(string type, params (string Key, object Value)[] props) => new()
        {
            Id = Guid.NewGuid(), NodeTypeId = type, NodeVersion = 1,
            Position = new() { X = 0, Y = 0 }, Ports = GraphNodeTypes.Ports(type),
            Properties = props.ToDictionary(p => p.Key, p => JsonSerializer.SerializeToElement(p.Value))
        };
        GraphEvent Entry(GraphNode node) => new()
        {
            Id = Guid.NewGuid(), Name = node.NodeTypeId, EntryNodeId = node.Id, EventTypeId = node.NodeTypeId, PayloadParameters = []
        };
        GraphConnection Wire(GraphNode from, GraphNode to) => new()
        { Id = Guid.NewGuid(), FromNodeId = from.Id, FromPortId = "out", ToNodeId = to.Id, ToPortId = "in" };
        var start = Node(GraphNodeTypes.Start);
        var play = Node(GraphNodeTypes.PlayAudio, ("asset_path", asset), ("volume", 65));
        var key = Node(GraphNodeTypes.KeyDown, ("key", "Space"));
        var stop = Node(GraphNodeTypes.StopAudio, ("asset_path", asset));
        var end = Node(GraphNodeTypes.End);
        var graph = new GraphDocument
        {
            Format = "forge-graph", SchemaVersion = 1, GraphId = Guid.NewGuid(), Name = "Audio",
            Variables = [], Functions = [], ExposedParameters = [], Events = [Entry(start), Entry(key)],
            Nodes = [start, play, key, stop, end],
            Connections = [Wire(start, play), Wire(play, end), Wire(key, stop), Wire(stop, end)]
        };
        var compiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(graph)));
        var instance = compiled.Instantiate();
        var command = instance.Start().Commands.Single();
        if (command.Kind != GraphGameCommandKind.PlayAudio || command.AudioAsset != asset ||
            command.Value != 65 || command.LoopAudio || !compiled.AudioAssets.SequenceEqual(new[] { asset }))
            throw new Exception("Graph audio play command");
        var stopCommand = instance.KeyChanged("Space", true, GraphCompiler.MaxNodes).Commands.Single();
        if (stopCommand.Kind != GraphGameCommandKind.StopAudio || stopCommand.AudioAsset != asset)
            throw new Exception("Graph audio stop command");
        foreach (var bad in new[] { "../clip.wav", "Assets/Audio/../clip.wav", "Assets/Audio/a:b.wav",
            "Assets/Audio/CON.wav", "Assets/Audio/COM1.wav", "Assets/Audio/a\\b.wav", "Assets/Audio/ x.wav", "Assets/Audio/a.mp3" })
        {
            var broken = play with { Properties = new(play.Properties) { ["asset_path"] = JsonSerializer.SerializeToElement(bad) } };
            try
            {
                _ = GraphCompiler.Compile(graph with { Nodes = [start, broken, key, stop, end] });
                throw new Exception("Unsafe audio path accepted: " + bad);
            }
            catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
        }
        var loud = play with { Properties = new(play.Properties) { ["volume"] = JsonSerializer.SerializeToElement(101) } };
        try
        {
            _ = GraphCompiler.Compile(graph with { Nodes = [start, loud, key, stop, end] });
            throw new Exception("Unsafe audio volume accepted");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_TYPE") { }

        // Old graph properties omit loop and remain valid; new graphs publish an explicit flag.
        var looping = play with { Properties = new(play.Properties) { ["loop"] = JsonSerializer.SerializeToElement(true) } };
        var volume = Node(GraphNodeTypes.SetAudioVolume, ("asset_path", asset), ("volume", 20));
        var loopGraph = graph with { Nodes = [start, looping, key, stop, end, volume],
            Connections = [Wire(start, looping), Wire(looping, volume), Wire(volume, end), Wire(key, stop), Wire(stop, end)] };
        var loopCommands = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(loopGraph))).Instantiate().Start().Commands;
        if (loopCommands.Length != 2 || !loopCommands[0].LoopAudio || loopCommands[1].Kind != GraphGameCommandKind.SetAudioVolume ||
            loopCommands[1].Value != 20 || loopCommands[1].AudioAsset != asset)
            throw new Exception("Graph loop or volume command");
        var badLoop = looping with { Properties = new(looping.Properties) { ["loop"] = JsonSerializer.SerializeToElement("yes") } };
        try
        {
            _ = GraphCompiler.Compile(loopGraph with { Nodes = [start, badLoop, key, stop, end, volume] });
            throw new Exception("Non-Boolean loop accepted");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_TYPE") { }
        var badVolume = volume with { Properties = new(volume.Properties) { ["volume"] = JsonSerializer.SerializeToElement(-1) } };
        try
        {
            _ = GraphCompiler.Compile(loopGraph with { Nodes = [start, looping, key, stop, end, badVolume] });
            throw new Exception("Negative audio gain accepted");
        }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_TYPE") { }

        var surfaceId = Guid.NewGuid();
        var surface = Node(GraphNodeTypes.PlayMaterialAudio, ("entity_id", surfaceId));
        var surfaceGraph = graph with { Nodes = [start, surface, key, stop, end],
            Connections = [Wire(start, surface), Wire(surface, end), Wire(key, stop), Wire(stop, end)] };
        var surfaceCompiled = GraphCompiler.Compile(GraphJson.Parse(GraphJson.Serialize(surfaceGraph)), sceneEntities: new HashSet<Guid> { surfaceId });
        var surfaceCommand = surfaceCompiled.Instantiate().Start().Commands.Single();
        if (surfaceCommand.Kind != GraphGameCommandKind.PlayMaterialAudio || surfaceCommand.EntityId != surfaceId ||
            surfaceCommand.AudioAsset is not null || !surfaceCompiled.MaterialAudioTargets.SequenceEqual([surfaceId]))
            throw new Exception("Material audio command/target");
        try { _ = GraphCompiler.Compile(surfaceGraph, sceneEntities: new HashSet<Guid>()); throw new Exception("Missing material sound target accepted"); }
        catch (GraphDiagnosticException error) when (error.Code == "GRAPH_REFERENCE") { }
        try
        {
            _ = GraphCompiler.Compile(surfaceGraph with { Nodes = [start, surface with { Properties = new(surface.Properties) { ["asset_path"] = JsonSerializer.SerializeToElement(asset) } }, key, stop, end] });
            throw new Exception("Material audio action accepted arbitrary path");
        }
        catch (GraphDiagnosticException) { }
        if (!ProjectAudioAssets.GraphClipPaths(surfaceCompiled, [asset]).SequenceEqual([asset]))
            throw new Exception("Surface sound and graph clip were not deduplicated");
        try { _ = ProjectAudioAssets.GraphClipPaths(surfaceCompiled, Enumerable.Range(0, 16).Select(i => $"Assets/Audio/surface{i}.wav")); throw new Exception("Combined audio limit ignored"); }
        catch (InvalidDataException) { }
        try { _ = ProjectAudioAssets.GraphClipPaths(surfaceCompiled, [asset.ToUpperInvariant().Replace("ASSETS/AUDIO/", "Assets/Audio/")]); throw new Exception("Ambiguous material audio case accepted"); }
        catch (InvalidDataException) { }

        string directory = Path.Combine(Path.GetTempPath(), "forge-scene-audio-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            try { ProjectAudioAssets.ValidateGraphClips(directory, compiled); throw new Exception("Missing graph clip accepted"); }
            catch (InvalidDataException) { }
            var parent = ProjectAudioAssets.AudioDirectory(directory, true)!;
            // Silence-only RIFF fixture, 4,800 mono frames; no audible output.
            byte[] data = new byte[44 + 9600];
            "RIFF"u8.CopyTo(data);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), (uint)data.Length - 8);
            "WAVEfmt "u8.CopyTo(data.AsSpan(8));
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(16), 16);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(20), 1);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(22), 1);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(24), 48000);
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(28), 96000);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(32), 2);
            BinaryPrimitives.WriteUInt16LittleEndian(data.AsSpan(34), 16);
            "data"u8.CopyTo(data.AsSpan(36));
            BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(40), 9600);
            File.WriteAllBytes(Path.Combine(parent, Path.GetFileName(asset)), data);
            ProjectAudioAssets.ValidateGraphClips(directory, compiled);

            ProjectAudioAssets.ValidateGraphClips(directory, surfaceCompiled, [asset]);
            try { ProjectAudioAssets.ValidateGraphClips(directory, surfaceCompiled, ["Assets/Audio/missing-surface.wav"]); throw new Exception("Missing surface clip accepted"); }
            catch (InvalidDataException) { }
            if (Environment.GetEnvironmentVariable("FORGE_TEST_AUDIO") != "1") return;
            using (var materialAudio = SceneAudioPlayback.Open(directory, surfaceCompiled, silent: true,
                materialVoices: new Dictionary<Guid, SceneMaterialVoice> { [surfaceId] = new(asset, 35), [Guid.NewGuid()] = new("Assets/Audio/unused.wav", 10) },masterVolume:50)
                ?? throw new Exception("Material silent backend unavailable"))
            {
                materialAudio.Apply(surfaceCommand with { EntityId = Guid.NewGuid() });
                if (materialAudio.Inspect(asset) is not { Playing: false }) throw new Exception("Unknown material target played");
                materialAudio.Apply(surfaceCommand);
                void Gain(SceneAudioPlayback playback,int authored,float effective)
                {
                    if(playback.InspectGain(asset) is not {} gain||gain.Authored!=authored||Math.Abs(gain.Effective-effective)>0.00001f)
                        throw new Exception("Master/material gain did not reach silent adapter");
                }
                Gain(materialAudio,35,.175f);
                materialAudio.SetMasterVolume(0);Gain(materialAudio,35,0);
                materialAudio.SetMasterVolume(100);Gain(materialAudio,35,.35f);
                materialAudio.AdvanceSilent(1024);
                if (materialAudio.Inspect(asset) is not { Playing: true, Frame: > 0 }) throw new Exception("Material clip did not play");
                materialAudio.SetPaused(true);
                materialAudio.AdvanceSilent(1024);
                if (materialAudio.Inspect(asset) is not { Playing: false }) throw new Exception("Material sound did not pause");
                materialAudio.SetPaused(false); materialAudio.AdvanceSilent(10240);
                if (materialAudio.Inspect(asset) is not { Playing: false, Ended: true }) throw new Exception("Material clip did not stop as one shot");
            }
            using var audio = SceneAudioPlayback.Open(directory, compiled, silent: true,masterVolume:0)
                ?? throw new Exception("Scene silent backend unavailable");
            void ExpectGain(int authored,float effective)
            {
                if(audio.InspectGain(asset) is not {} gain||gain.Authored!=authored||Math.Abs(gain.Effective-effective)>0.00001f)
                    throw new Exception("Authored/master gain did not reach silent adapter");
            }
            ExpectGain(100,0); // A newly created muted world applies gain before Start can play.
            audio.Apply(command);ExpectGain(65,0);
            audio.AdvanceSilent(512);var muted=audio.Inspect(asset)??throw new Exception("Muted voice missing");
            audio.SetMasterVolume(50);ExpectGain(65,.325f);
            if(audio.Inspect(asset) is not {} unmuted||unmuted.Frame!=muted.Frame||!unmuted.Playing)
                throw new Exception("Master gain restarted or paused voice");
            audio.SetMasterVolume(0);audio.Apply(loopCommands[1]);ExpectGain(20,0);
            audio.SetMasterVolume(80);ExpectGain(20,.16f);
            audio.Apply(command);ExpectGain(65,.52f);
            audio.AdvanceSilent(1024);
            var active = audio.Inspect(asset) ?? throw new Exception("Scene voice missing");
            if (!active.Playing || active.Frame == 0) throw new Exception("Scene voice did not advance");
            audio.SetPaused(true);
            audio.SetMasterVolume(25);ExpectGain(65,.1625f);
            audio.AdvanceSilent(1024);
            if (audio.Inspect(asset) is not { Playing: false } paused || paused.Frame != active.Frame)
                throw new Exception("Paused scene audio advanced");
            audio.SetPaused(false);
            if (audio.Inspect(asset) is not { Playing: true }) throw new Exception("Scene audio did not resume");
            audio.SetPaused(true);
            audio.Apply(stopCommand);
            audio.SetPaused(false);
            if (audio.Inspect(asset) is not { Playing: false, Frame: 0 }) throw new Exception("Stopped audio resumed");
            audio.Apply(command);
            audio.AdvanceSilent(1024);
            audio.Apply(command);
            if (audio.Inspect(asset) is not { Playing: true, Frame: 0 }) throw new Exception("Repeated play did not rewind");
            audio.Apply(loopCommands[0]);
            audio.AdvanceSilent(10240);
            if (audio.Inspect(asset) is not { Playing: true, Ended: false } loopState)
                throw new Exception("Loop did not survive clip length");
            audio.Apply(loopCommands[1]);ExpectGain(20,.05f);
            if (audio.Inspect(asset) is not { Playing: true } gainState || gainState.Frame != loopState.Frame)
                throw new Exception("Volume change restarted voice");
            audio.Apply(command); // Legacy one-shot must explicitly reset the previous loop flag.
            audio.AdvanceSilent(10240);
            if (audio.Inspect(asset) is not { Playing: false, Ended: true })
                throw new Exception("One-shot reused the previous loop flag");
            audio.Apply(loopCommands[1]);
            if (audio.Inspect(asset) is not { Playing: false })
                throw new Exception("Volume unexpectedly started an ended voice");
        }
        finally { Directory.Delete(directory, true); }
    }
}
