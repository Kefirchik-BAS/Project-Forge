using ProjectForge.VisualLogic;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    /// <summary>Author one read-only modal journal using original quest references from all scenes.</summary>
    private async Task OpenQuestJournalAsync()
    {
        if(_currentProject is not {} project||_currentScene is not {} scene||_switching||_saving||_confirming)return;
        _confirming=true;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            async Task<QuestJournalEntry[]> ReadEntries(ForgeSceneManifest[] levels,SceneGraphSource? local)
            {
                var graphs=new Dictionary<Guid,GraphDocument>();
                foreach(var level in levels)
                {
                    var snapshot=level.SceneId==acquired.SceneId?local:await ProjectService.ReadSceneGraphSourceAsync(project,level);
                    if(snapshot is not null)graphs[level.SceneId]=snapshot.Document;
                }
                return QuestJournalCatalog.Read(project,levels,graphs);
            }
            var entries=await ReadEntries(catalog,source);
            if(!Current())return;
            if(entries.Length==0){SetStatus(QuestJournalAuthoring.L("Нет распознанных заданий проекта.","No recognized project quests."));return;}
            bool editing=SceneHud.Elements(acquired).Any(t=>t.Screen==QuestJournalAuthoring.Screen);
            var existing=editing&&source is not null?QuestJournalAuthoring.Recognize(acquired,QuestJournalAuthoring.MakeDraft(acquired,catalog,source)):null;
            if(editing&&existing is null){SetStatus(QuestJournalAuthoring.L("Журнал изменён вручную. Настройте его в редакторе HUD и графе.","Journal was customized. Edit it in the HUD editor and graph."));return;}
            int max=existing is null?Math.Min(6,HudLayout.MaxTexts-SceneHud.Read(acquired).Texts.Length-1):
                Math.Min(6,HudLayout.MaxTexts-SceneHud.Read(acquired).Texts.Length+existing.Rows.Length+existing.Spare.Length);
            if(max<1){SetStatus(QuestJournalAuthoring.Unavailable().Message);return;}
            var choice=await new QuestJournalWindow(entries,QuestTurnInSettings.AvailableKeys(acquired,source?.Document),
                existing?.Rows.Select(t=>t.QuestReference!).ToHashSet(),existing?.Panel.Initial.ToggleKey,max).ShowDialog<QuestJournalChoice?>(this);
            if(choice is null||!Current())return;
            async Task<QuestJournalEntry[]?> ExactAsync()
            {
                if(!Current())return null;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                if(!Current()||latest?.Digest!=source?.Digest)return null;
                catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
                var actual=await ReadEntries(catalog,latest);
                var selected=choice.Entries.Select(e=>actual.SingleOrDefault(a=>a.Reference==e.Reference)).ToArray();
                return Current()&&selected.All(e=>e is not null)?selected.OfType<QuestJournalEntry>().ToArray():null;
            }
            var chosen=await ExactAsync();
            if(chosen is null){SetStatus(EditorLocalization.Get("InspectRepairStale"));return;}
            if(existing is not null&&existing.Rows.Select(t=>t.QuestReference).ToHashSet().SetEquals(chosen.Select(e=>e.Reference)))
            {SetStatus(QuestJournalAuthoring.L("Состав журнала не изменён.","Journal selection unchanged."));return;}
            var plan=existing is null?QuestJournalAuthoring.Create(acquired,choice with{Entries=chosen}):QuestJournalAuthoring.Edit(acquired,existing,choice with{Entries=chosen});
            var prepared=existing is null?QuestJournalAuthoring.Prepare(plan,catalog,source):QuestJournalAuthoring.PrepareEdit(plan,catalog,source!,existing);
            var prospective=plan.Scene;var proposed=prospective with{SourceRevision=scene.SourceRevision};bool staged=false;
            async Task<ForgeSceneManifest> SaveSceneAsync(){
                var current=await ExactAsync();
                if(current is null)throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var savedBefore=_savedScene;var selection=SelectedIds();CancelSpritePlacement();_currentScene=proposed;
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    {_currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext();}
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(_selectedEntityId);
                return prospective with{SourceRevision=_savedSceneRevision};
            }
            if(existing is not null&&ReferenceEquals(prepared.Draft.Document,prepared.Baseline))
            {
                QuestJournalAuthoring.RequireActions(prepared.Draft.Document,plan,catalog);
                _=await SaveSceneAsync();SetStatus(QuestJournalAuthoring.L("Состав журнала сохранён.","Journal selection saved."));RefreshOwnedParameters();return;
            }
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,SaveSceneAsync){ValidateBeforeSave=document=>QuestJournalAuthoring.RequireActions(document,plan,catalog)};
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,prepared.Draft,prepared.Baseline,prepared.Entry);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(QuestJournalAuthoring.L("Журнал сохранён.","Quest journal saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(QuestJournalAuthoring.L("Создать журнал заданий","Create quest journal"),error);}
        finally{_confirming=false;}
    }
}
