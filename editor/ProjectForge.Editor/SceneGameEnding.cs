using System.Globalization;
using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>Optional presentation only: true game outcome is still decided by existing gameplay/graph rules.</summary>
internal sealed record SceneGameEnding(string Win="",string Lose="")
{
    private const string SettingsKey="forge.game.endingText";
    internal const int MaximumLength=180;
    internal static bool Valid(string text)=>text.Length<=MaximumLength&&text.Count(c=>c=='\n')<=1&&
        !text.Any(c=>c!='\n'&&(char.IsControl(c)||char.GetUnicodeCategory(c)==UnicodeCategory.Format||c is '\u2028' or '\u2029'));
    internal bool IsValid=>Valid(Win)&&Valid(Lose);

    /// <summary>Missing or malformed settings preserve the localized standard game messages.</summary>
    internal static SceneGameEnding Read(ForgeSceneManifest scene)
    {
        if(scene.Settings is null||!scene.Settings.TryGetValue(SettingsKey,out var raw)||
            raw is not JsonElement {ValueKind:JsonValueKind.Object} json||json.EnumerateObject().Count()!=2||
            !json.TryGetProperty("win",out var win)||win.ValueKind!=JsonValueKind.String||
            !json.TryGetProperty("lose",out var lose)||lose.ValueKind!=JsonValueKind.String)return new();
        var result=new SceneGameEnding(win.GetString()??"",lose.GetString()??"");
        return result.IsValid?result:new();
    }

    /// <summary>One immutable scene settings change; empty captions remove the optional setting.</summary>
    internal ForgeSceneManifest Write(ForgeSceneManifest scene)
    {
        if(!IsValid)throw new InvalidDataException(EditorLocalization.Get("GameEndingInvalid"));
        if(this==Read(scene))return scene;
        var settings=new Dictionary<string,object?>(scene.Settings??new());
        if(Win.Length==0&&Lose.Length==0)settings.Remove(SettingsKey);
        else settings[SettingsKey]=JsonSerializer.SerializeToElement(new{win=Win,lose=Lose});
        return scene with{Settings=settings};
    }
}
