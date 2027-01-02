using System.Text;
using ProjectForge.Gameplay;
using ProjectForge.VisualLogic;

/// <summary>Portable persistence contract: no device, editor window, or project file is touched.</summary>
internal static class CheckpointSaveSmoke
{
    internal static void Run()
    {
        Guid project = Guid.NewGuid(), item = Guid.NewGuid();
        var save = new CheckpointSave
        {
            Format = CheckpointSaveCodec.Format, Version = CheckpointSaveCodec.Version,
            ProjectId = project, SceneId = Guid.NewGuid(), PlayerId = Guid.NewGuid(), ZoneId = Guid.NewGuid(),
            X = 47.25, Y = -12.5, Collected = [item], UsedHealing = [Guid.NewGuid()],
            Session = [new SavedSessionValue { Key = "Экспедиция.Этап", Value = 3 }]
        };
        static void Reject(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            throw new Exception("Invalid checkpoint accepted");
        }
        byte[] bytes = CheckpointSaveCodec.Encode(save, project);
        var decoded = CheckpointSaveCodec.Decode(bytes, project);
        if (decoded.SceneId != save.SceneId || decoded.X != save.X || decoded.Y != save.Y ||
            !decoded.Collected.SequenceEqual(save.Collected) || !decoded.UsedHealing.SequenceEqual(save.UsedHealing) ||
            decoded.Session.Single().Key != "Экспедиция.Этап" || decoded.Session.Single().Value != 3)
            throw new Exception("Checkpoint round trip");
        Reject(() => CheckpointSaveCodec.Decode(bytes, Guid.NewGuid()));
        Reject(() => CheckpointSaveCodec.Encode(save with { Version = 2 }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { Health = 83 }, project));
        var injured = save with { Version = CheckpointSaveCodec.HealthVersion, Health = 83 };
        if (CheckpointSaveCodec.Decode(CheckpointSaveCodec.Encode(injured,project),project).Health != 83 || decoded.Health.HasValue)
            throw new Exception("Checkpoint health round trip or legacy default");
        foreach (int bad in new[] { -1, 0, 101 }) Reject(() => CheckpointSaveCodec.Encode(injured with { Health = bad },project));
        Reject(() => CheckpointSaveCodec.Encode(save with { X = double.NaN }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { Y = -10001 }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { Collected = [item, item] }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { UsedHealing = [item] }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { Session = [save.Session[0], save.Session[0]] }, project));
        Reject(() => CheckpointSaveCodec.Encode(save with { Session = [new SavedSessionValue { Key = "../x", Value = 1 }] }, project));
        Reject(() => CheckpointSaveCodec.Decode(new byte[CheckpointSaveCodec.MaxBytes + 1], project));
        var json = Encoding.UTF8.GetString(bytes);
        var marker=new SavedWorldObject{SceneId=save.SceneId,EntityId=Guid.NewGuid(),X=-2.25,Y=30,Visible=false};
        var v3=injured with{Version=CheckpointSaveCodec.WorldVersion,WorldObjects=[marker]};
        var restoredWorld=CheckpointSaveCodec.Decode(CheckpointSaveCodec.Encode(v3,project),project);
        if(restoredWorld.WorldObjects?.Single()!=marker||restoredWorld.Health!=83||decoded.WorldObjects is not null||json.Contains("world_objects",StringComparison.Ordinal))
            throw new Exception("World state v3/legacy roundtrip");
        Reject(()=>CheckpointSaveCodec.Encode(save with{WorldObjects=[marker]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[marker,marker]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[marker with{X=10001}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[marker with{SceneId=Guid.Empty}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[marker with{EntityId=save.PlayerId}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[]},project));
        var posed=marker with{Pose=new(){RotationDegrees=37.5,ScaleX=1.5,ScaleY=.75},Encounter=new()
            {Signature=new string('a',64),OriginX=-100,OriginY=25,Mode=2,Outbound=false,RouteIndex=3}};
        var v4=v3 with{Version=CheckpointSaveCodec.WorldPoseVersion,WorldObjects=[posed,marker with{EntityId=Guid.NewGuid()}]};
        var decodedV4=CheckpointSaveCodec.Decode(CheckpointSaveCodec.Encode(v4,project),project);
        if(!decodedV4.WorldObjects!.SequenceEqual(v4.WorldObjects!))throw new Exception("Full pose/patrol v4 roundtrip");
        Reject(()=>CheckpointSaveCodec.Encode(v3 with{WorldObjects=[posed]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[marker]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[posed with{Pose=posed.Pose! with{ScaleX=0}}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[posed with{Pose=posed.Pose! with{RotationDegrees=double.MaxValue}}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[posed with{Encounter=posed.Encounter! with{RouteIndex=16}}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[posed with{Encounter=posed.Encounter! with{Signature="different"}}]},project));
        Reject(()=>CheckpointSaveCodec.Encode(v4 with{WorldObjects=[posed with{Pose=null}]},project));
        Reject(()=>CheckpointSaveCodec.Decode(Encoding.UTF8.GetBytes(json[..^1]+",\"world_objects\":null}"),project));

        Reject(() => CheckpointSaveCodec.Decode(Encoding.UTF8.GetBytes(json[..^1]+",\"health\":null}"),project));
        Reject(() => CheckpointSaveCodec.Decode(Encoding.UTF8.GetBytes(json.Replace("\"version\":1", "\"version\":1,\"version\":1")), project));
        Reject(() => CheckpointSaveCodec.Decode(Encoding.UTF8.GetBytes(json[..^1] + ",\"unknown\":true}"), project));
        Reject(() => CheckpointSaveCodec.Decode(Encoding.UTF8.GetBytes(json.Replace("\"x\":47.25,", "")), project));
        Reject(() => CheckpointSaveCodec.Decode(bytes.AsMemory(0, bytes.Length - 1), project));
        var session = GraphSessionState.FromValues(decoded.Session.Select(v => new KeyValuePair<string, int>(v.Key, v.Value)));
        if (session.Read("Экспедиция.Этап") != 3) throw new Exception("Saved session reconstruction");
        Reject(() => GraphSessionState.FromValues([new("A", 1), new("A", 2)]));

        // Max-length Unicode keys exercise the actual escaped JSON size, not merely a tiny ASCII fixture.
        var fullValues=Enumerable.Range(0,GraphSessionState.MaxKeys).Select(i=>new SavedSessionValue
        {
            Key=new string('Я',GraphSessionState.MaxKeyLength-4)+i.ToString("D4",System.Globalization.CultureInfo.InvariantCulture),
            Value=i==0?int.MinValue:i
        }).ToArray();
        var fullSave=save with { Session=fullValues };
        var fullDecoded=CheckpointSaveCodec.Decode(CheckpointSaveCodec.Encode(fullSave,project),project);
        var fullSession=GraphSessionState.FromValues(fullDecoded.Session.Select(v=>new KeyValuePair<string,int>(v.Key,v.Value)));
        if(fullSession.Count!=GraphSessionState.MaxKeys||!fullDecoded.Session.SequenceEqual(fullValues)||
           !fullSession.TryWrite(fullValues[0].Key,42)||fullSession.TryWrite("Overflow",1)||
           fullSession.Clone().Read(fullValues[0].Key)!=42)
            throw new Exception("Full session checkpoint or host update limit");
        var tooMany=fullValues.Append(new SavedSessionValue {Key="Overflow",Value=1}).ToArray();
        Reject(()=>CheckpointSaveCodec.Encode(save with {Session=tooMany},project));
        Reject(()=>GraphSessionState.FromValues(tooMany.Select(v=>new KeyValuePair<string,int>(v.Key,v.Value))));

        string root = Path.Combine(Path.GetTempPath(), "forge-save-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            var store = new CheckpointSaveStore(root, project);
            if (store.Exists() || Directory.EnumerateFileSystemEntries(root).Any())
                throw new Exception("Presence check wrote files");
            store.Save(save);
            if (!store.Exists() || !new CheckpointSaveStore(root, project).Load().Collected.SequenceEqual(save.Collected))
                throw new Exception("Save did not survive a fresh store");
            if (new CheckpointSaveStore(root, Guid.NewGuid()).Exists())
                throw new Exception("Checkpoint leaked across projects");
            var next = save with { X = 55 };
            store.Save(next);
            Reject(() => store.Save(save with { ZoneId = Guid.Empty }));
            if (store.Load().X != 55) throw new Exception("Failed save modified existing slot");
            var second = new CheckpointSaveStore(root, project, 2);
            var third = new CheckpointSaveStore(root, project, 3);
            if (second.Exists() || third.Exists()) throw new Exception("Unwritten slot visible");
            second.Save(save with { X = 66 });
            third.Save(save with { X = 77 });
            if (store.Load().X != 55 || second.Load().X != 66 || third.Load().X != 77)
                throw new Exception("Save slots are not isolated");
            foreach (int bad in new[] { 0, 4, int.MaxValue })
            {
                try { _ = new CheckpointSaveStore(root, project, bad); throw new Exception("Out of range slot accepted"); }
                catch (ArgumentException) { }
            }
            var automatic = CheckpointSaveStore.Autosave(root, project);
            if (automatic.Exists()) throw new Exception("Unwritten autosave visible");
            automatic.Save(save with { X = 88 });
            if (automatic.Load().X != 88 || store.Load().X != 55 || second.Load().X != 66 || third.Load().X != 77)
                throw new Exception("Autosave overwrote a manual slot");
            var folder = Path.Combine(root, "ProjectForge", "Saves", project.ToString("N"));
            if (Directory.GetFiles(folder).Length != 4) throw new Exception("Save left temporary files");
            var slot = Path.Combine(folder, "checkpoint.json");
            File.WriteAllText(slot, "{bad");
            Reject(() => store.Load());
            // A redirected slot must not be read or overwritten, even if it stays under the test root.
            if (OperatingSystem.IsLinux())
            {
                File.Delete(slot);
                var other = Path.Combine(root, "sentinel");
                File.WriteAllText(other, "untouched");
                File.CreateSymbolicLink(slot, other);
                Reject(() => store.Load());
                Reject(() => store.Save(next));
                if (File.ReadAllText(other) != "untouched") throw new Exception("Redirected target was modified");
            }
        }
        finally { Directory.Delete(root, true); }
    }
}
