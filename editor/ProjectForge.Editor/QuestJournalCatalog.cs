using ProjectForge.GameUI;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

/// <summary>One exact existing quest. State ownership comes from the recognized graph, not the HUD caption.</summary>
internal sealed record QuestJournalEntry(Guid SceneId,Guid Entry,string State,string Title,string[] Goals,bool RequiresAcceptance,string SceneName)
{
    internal HudQuestReference Reference=>new(SceneId,Entry,State);
    public override string ToString()=>Title+" · "+SceneName;
}
internal sealed record QuestJournalChoice(QuestJournalEntry[] Entries,string? ToggleKey);

/// <summary>Resolve stable references from the actual launch catalog. No quest rule, counter or save state is copied.</summary>
internal static class QuestJournalCatalog
{
    internal static QuestJournalEntry[] Read(ForgeProjectManifest project,ForgeSceneManifest[] catalog,Dictionary<Guid,GraphDocument> graphs)
    {
        if(!catalog.Any(scene=>ProjectQuestEdit.Screens(scene).Length>0))return [];
        var items=ProjectItems.List(project);
        var usages=catalog.SelectMany(scene=>SceneSessionKeyCatalog.Collect(graphs.GetValueOrDefault(scene.SceneId),SceneHud.Read(scene),scene.Entities)).ToArray();
        bool Owns(string key,int expected)=>usages.Where(u=>u.Key==key).Sum(u=>u.GraphWrites)==expected&&
            usages.Where(u=>u.Key==key).All(u=>u.BehaviourWrites==0);
        var entries=new List<QuestJournalEntry>();
        foreach(var scene in catalog)
        {
            var graph=graphs.GetValueOrDefault(scene.SceneId);
            foreach(string screen in ProjectQuestEdit.Screens(scene))
            {
                if(ProjectQuestEdit.Recognize(scene,graph,screen,items) is not {} shape||
                   !Owns(shape.State,shape.Goals.Length+1)||
                   shape.RequiresAcceptance&&!Owns(ProjectQuestSettings.AcceptanceFlag(shape.State),1))continue;
                entries.Add(new(scene.SceneId,shape.Entry,shape.State,shape.Title.Length>0?shape.Title:shape.State,
                    shape.Goals.Select(g=>g.Text).ToArray(),shape.RequiresAcceptance,scene.Name));
            }
        }
        return entries.GroupBy(e=>e.State,StringComparer.Ordinal).Where(g=>g.Count()==1).Select(g=>g.Single())
            .OrderBy(e=>e.SceneName,StringComparer.CurrentCultureIgnoreCase).ThenBy(e=>e.Title,StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
    internal static string L(string ru,string en)=>ProjectItems.L(ru,en);
    private static string Trim(string text,int maximum)
    {
        text=new string(text.Select(c=>char.IsControl(c)?' ':c).ToArray()).Trim();
        if(text.Length<=maximum)return text;
        int n=maximum-1;if(char.IsHighSurrogate(text[n-1]))n--;
        return text[..n]+"…";
    }
    /// <summary>Build a read-only display from the exact authored title, goals and current persistent value.</summary>
    internal static HudText Format(HudText text,QuestJournalEntry entry)
    {
        var labels=entry.Goals.Select((goal,index)=>new HudStateLabel(index,L("Цель ","Goal ")+(index+1)+"/"+entry.Goals.Length+" · "+Trim(goal,160)))
            .Concat([new(entry.Goals.Length,L("Цели выполнены · получить награду","Objectives complete · claim reward")),
                new(entry.Goals.Length+1,L("Задание завершено","Quest complete"))]).ToArray();
        return text with{Text=Trim(entry.Title,55)+"\n",Binding=new(){Source=HudValueSource.SessionInt,SessionKey=entry.State},StateLabels=labels,
            UnknownStateLabel=L("Неизвестный этап","Unknown stage"),StateGateKey=entry.RequiresAcceptance?ProjectQuestSettings.AcceptanceFlag(entry.State):null,
            StateGateLabel=entry.RequiresAcceptance?L("Задание ещё не принято","Quest not accepted"):null,QuestReference=entry.Reference};
    }
    internal static HudDocument Resolve(HudDocument hud,QuestJournalEntry[] entries)
    {
        if(!hud.Texts.Any(t=>t.QuestReference is not null))return hud;
        var actual=entries.ToDictionary(e=>e.Reference);
        var result=hud with{Texts=hud.Texts.Select(t=>t.QuestReference is not {} reference?t:
            actual.TryGetValue(reference,out var entry)?Format(t,entry):
            t with{Text=L("Задание недоступно: ","Quest unavailable: ")+Trim(reference.StateKey,48),Binding=null,
                StateLabels=null,UnknownStateLabel=null,StateGateKey=null,StateGateLabel=null,QuestReference=null}).ToArray()};
        HudLayout.Validate(result);return result;
    }
}
