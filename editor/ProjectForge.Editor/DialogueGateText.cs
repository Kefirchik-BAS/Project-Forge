namespace ProjectForge.Editor;

/// <summary>Canonical, locale-stable labels used by the dialogue compiler and its exact editor recognizer.</summary>
internal static class DialogueGateText
{
    internal static string Label(DialoguePlan.Answer answer)=>answer.Text+(answer.Requirement is null?"":" *");
    internal static string Failure(string caption,string requirement)
    {
        string warning="\nТребуется / Requires: "+requirement;
        int maximum=300-warning.Length;
        if(caption.Length>maximum)
        {
            int length=Math.Max(0,maximum-1);
            // Do not truncate a surrogate pair in authored international text.
            if(length>0&&char.IsHighSurrogate(caption[length-1]))length--;
            caption=caption[..length]+"…";
        }
        return caption+warning;
    }

    internal static string ObjectCaption(DialoguePlan.Page page)=>(page.Speaker.Length>0?page.Speaker+" · ":"")+page.Line;
}
