using System.Globalization;
using System.Text.Json;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>Scene-local player-facing text belongs to one exact registered graph event, entry and physical binding.</summary>
internal sealed record GameInputBinding(Guid EventId,Guid EntryId,string Kind,string Key)
{
    internal bool Pressed=>Kind==GraphNodeTypes.KeyDown;
}

internal sealed record GameInputLabel(Guid EventId,Guid EntryId,string Kind,string Key,string Text)
{
    internal GameInputBinding Binding=>new(EventId,EntryId,Kind,Key);
}

internal static class GameInputLabels
{
    private const string SettingsKey="forge.game.inputLabels";
    internal const int MaximumLabels=64,MaximumText=80;

    /// <summary>Only the compiler-supported unique registered key events are candidates; no action semantics are inferred.</summary>
    internal static GameInputBinding[] Bindings(GraphDocument? graph)
    {
        if(graph is null||graph.Events is null||graph.Nodes is null||graph.Events.Length>MaximumLabels||graph.Nodes.Length>GraphCompiler.MaxGraphNodes)return [];
        var candidates=new List<GameInputBinding>();
        foreach(var entry in graph.Events)
        {
            if(entry.EventTypeId is not(GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp)||entry.Id==Guid.Empty||entry.EntryNodeId==Guid.Empty)continue;
            var nodes=graph.Nodes.Where(n=>n.Id==entry.EntryNodeId).ToArray();
            if(nodes.Length!=1||nodes[0].NodeTypeId!=entry.EventTypeId||
                graph.Events.Count(e=>e.Id==entry.Id)!=1||graph.Events.Count(e=>e.EntryNodeId==entry.EntryNodeId)!=1)continue;
            string key=SceneGraphDraft.ReadValue(nodes[0],"key");
            if(GraphInputKeys.IsSupported(key))candidates.Add(new(entry.Id,entry.EntryNodeId,entry.EventTypeId,key));
        }
        // Distinct exact owners can contribute separate labels to a common physical input.
        if(!GraphEventOwnership.TryRead(graph,out var owners))owners.Clear();
        var keyOrder=GraphInputKeys.All.ToArray();
        return candidates.Where(binding=>!candidates.Any(other=>other.EntryId!=binding.EntryId&&other.Kind==binding.Kind&&other.Key==binding.Key&&
            GraphEventOwnership.Conflicts(owners,owners.TryGetValue(binding.EntryId,out var owner)?owner:null,other.EntryId)))
            .OrderByDescending(binding=>binding.Pressed).ThenBy(binding=>Array.IndexOf(keyOrder,binding.Key)).ToArray();
    }

    internal static bool ValidText(string text)=>text.Length is >0 and <=MaximumText&&text==text.Trim()&&
        !text.Any(c=>char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format||c is '\u2028' or '\u2029');

    /// <summary>Old scenes and malformed settings fall back to unlabeled controls, never to a guessed binding.</summary>
    internal static GameInputLabel[] Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(SettingsKey,out var raw)||
            raw is not JsonElement {ValueKind:JsonValueKind.Array} json||json.GetArrayLength()>MaximumLabels)return [];
        var labels=new List<GameInputLabel>();
        try
        {
            foreach(var entry in json.EnumerateArray())
            {
                if(entry.ValueKind!=JsonValueKind.Object||entry.EnumerateObject().Count()!=5||
                    !entry.TryGetProperty("EventId",out var eventValue)||!eventValue.TryGetGuid(out var eventId)||eventId==Guid.Empty||
                    !entry.TryGetProperty("EntryId",out var nodeValue)||!nodeValue.TryGetGuid(out var nodeId)||nodeId==Guid.Empty||
                    !entry.TryGetProperty("Kind",out var kindValue)||kindValue.GetString() is not (GraphNodeTypes.KeyDown or GraphNodeTypes.KeyUp)||
                    !entry.TryGetProperty("Key",out var keyValue)||keyValue.GetString() is not {} key||!GraphInputKeys.IsSupported(key)||
                    !entry.TryGetProperty("Text",out var textValue)||textValue.GetString() is not {} text||!ValidText(text))return [];
                labels.Add(new(eventId,nodeId,kindValue.GetString()!,key,text));
            }
        }
        catch(InvalidOperationException){return [];}
        return labels.Select(label=>label.EventId).Distinct().Count()==labels.Count&&
            labels.Select(label=>label.EntryId).Distinct().Count()==labels.Count?labels.ToArray():[];
    }

    internal static GameInputLabel[] Resolve(ForgeSceneManifest scene,GraphDocument? graph)
    {
        var bindings=Bindings(graph).ToHashSet();
        return Read(scene).Where(label=>bindings.Contains(label.Binding)).ToArray();
    }

    internal static IReadOnlyDictionary<(string Key,bool Pressed),string> ForHelp(ForgeSceneManifest scene,GraphDocument? graph)=>
        Resolve(scene,graph).GroupBy(label=>(label.Key,label.Binding.Pressed))
            .ToDictionary(group=>group.Key,group=>string.Join(" · ",group.Select(label=>label.Text).Distinct(StringComparer.Ordinal)));

    /// <summary>Write a complete explicitly reviewed label set; no graph or other scene setting is changed.</summary>
    internal static ForgeSceneManifest Write(ForgeSceneManifest scene,GraphDocument graph,GameInputLabel[] labels)
    {
        var bindings=Bindings(graph).ToHashSet();
        if(labels.Length>MaximumLabels||labels.Any(label=>!bindings.Contains(label.Binding)||!ValidText(label.Text))||
            labels.Select(label=>label.Binding).Distinct().Count()!=labels.Length)
            throw new InvalidDataException(EditorLocalization.Get("GameInputLabelsInvalid"));
        var prior=Read(scene);
        if(prior.SequenceEqual(labels)&&((scene.Settings?.ContainsKey(SettingsKey)==true)==(labels.Length>0)))return scene;
        var settings=new Dictionary<string,object?>(scene.Settings??new());
        if(labels.Length==0)settings.Remove(SettingsKey);
        else settings[SettingsKey]=JsonSerializer.SerializeToElement(labels.Select(label=>new{label.EventId,label.EntryId,label.Kind,label.Key,label.Text}).ToArray());
        return scene with{Settings=settings};
    }
}
