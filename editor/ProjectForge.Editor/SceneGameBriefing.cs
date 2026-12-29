using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional presentation for the player, independent of graph logic and HUD elements.</summary>
internal sealed record SceneGameBriefing(string Objective="",string Instructions="")
{
    private const string SettingsKey="forge.game.briefing";
    internal const int MaximumObjective=100,MaximumInstructions=360;
    internal bool HasContent=>Objective.Length>0||Instructions.Length>0;
    private static bool Valid(string text,int maximum,int lines)=>text.Length<=maximum&&text.Count(c=>c=='\n')<lines&&
        !text.Any(c=>c!='\n'&&(char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format||c is '\u2028' or '\u2029'));
    internal bool IsValid=>Valid(Objective,MaximumObjective,1)&&Valid(Instructions,MaximumInstructions,4);

    /// <summary>Optional old/malformed settings never invent an instruction or prevent gameplay.</summary>
    internal static SceneGameBriefing Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(SettingsKey,out var raw)||
            raw is not JsonElement {ValueKind:JsonValueKind.Object} json||json.EnumerateObject().Count()!=2||
            !json.TryGetProperty("objective",out var objective)||objective.ValueKind!=JsonValueKind.String||
            !json.TryGetProperty("instructions",out var instructions)||instructions.ValueKind!=JsonValueKind.String)return new();
        var result=new SceneGameBriefing((objective.GetString()??"").Trim(),(instructions.GetString()??"").Trim());
        return result.IsValid?result:new();
    }

    /// <summary>One reversible scene settings edit; empty values keep the historical direct-start behavior.</summary>
    internal ForgeSceneManifest Write(ForgeSceneManifest scene)
    {
        if(!IsValid)throw new InvalidDataException(EditorLocalization.Get("GameBriefingInvalid"));
        if(this==Read(scene))return scene;
        var settings=new Dictionary<string,object?>(scene.Settings??new());
        if(!HasContent)settings.Remove(SettingsKey);
        else settings[SettingsKey]=JsonSerializer.SerializeToElement(new{objective=Objective,instructions=Instructions});
        return scene with{Settings=settings};
    }

    internal string Describe()=>string.Join("\n",new[]{
        Objective.Length>0?EditorLocalization.Format("GameBriefingObjectiveText",Objective):"",
        Instructions.Length>0?EditorLocalization.Format("GameBriefingInstructionsText",Instructions):""}.Where(text=>text.Length>0));
}

/// <summary>Before starting the first world, require the exact scene(s) and presentation the player reviewed.</summary>
internal sealed record GameBriefingReview(Guid Startup,SceneGameBriefing Start,Guid? Resume,SceneGameBriefing? Saved)
{
    internal static GameBriefingReview Capture(ForgeSceneManifest start,ForgeSceneManifest? resume)=>new(start.SceneId,
        SceneGameBriefing.Read(start),resume?.SceneId,resume is null?null:SceneGameBriefing.Read(resume));

    internal void RequireCurrent(ForgeProjectManifest project,ForgeSceneManifest[] catalog)
    {
        var start=catalog.SingleOrDefault(scene=>scene.SceneId==Startup);
        if(project.DefaultScene!=Startup||start is null||SceneGameBriefing.Read(start)!=Start||
            Resume is Guid id&&(catalog.SingleOrDefault(scene=>scene.SceneId==id) is not {} saved||SceneGameBriefing.Read(saved)!=Saved))
            throw new InvalidDataException(EditorLocalization.Get("GameBriefingChanged"));
    }
}
