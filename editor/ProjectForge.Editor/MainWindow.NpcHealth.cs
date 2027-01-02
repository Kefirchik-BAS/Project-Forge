using Avalonia.Interactivity;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

public partial class MainWindow
{
    private async void OnNpcHealthClick(object? sender,RoutedEventArgs args)
    {
        if(TryInspectorHeaderTarget(out var scene,out var npc))await OpenNpcHealthAsync(scene,npc);
    }

    /// <summary>Configure NPC health, preserving object identities and the existing gameplay contact.</summary>
    private async Task OpenNpcHealthAsync(ForgeSceneManifest scene,ForgeSceneEntity npc)
    {
        if(_currentProject is not {} project||!ReferenceEquals(scene,_currentScene)||_selectedEntityId!=npc.Id||
            _fixedObjects.Contains(npc.Id)||_hiddenObjects.Contains(npc.Id)||ProtectedSelection()||_groupSelection.Length>1||
            _switching||_saving||_confirming||_dragEntityId.HasValue)return;
        string L(string ru,string en)=>ProjectItems.L(ru,en);
        _confirming=true;bool openGraph=false,defeatEvent=false;
        try
        {
            var acquired=scene with{SourceRevision=_savedSceneRevision};
            bool Current()=>ReferenceEquals(project,_currentProject)&&ReferenceEquals(scene,_currentScene)&&acquired.SourceRevision==_savedSceneRevision&&
                _selectedEntityId==npc.Id&&_groupSelection.Length<=1&&!_fixedObjects.Contains(npc.Id)&&!_hiddenObjects.Contains(npc.Id)&&!_switching&&!_saving;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
            var source=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
            if(!Current())return;
            var old=SceneNpcHealth2D.Read(npc);
            var edit=await new BreakableWindow(npc,NpcHealthAuthoring.Reason(acquired,npc,source?.Document),
                NpcHealthAuthoring.HasLatchReference(source?.Document,npc.Id),npcHealth:true).ShowDialog<BreakableEdit?>(this);
            if(edit is null||!Current())return;
            SceneNpcHealth2D? settings=edit.Settings is {} h?new SceneNpcHealth2D(h.Durability):null;
            defeatEvent=edit.OpenDestroyedEvent;
            if(old==settings){openGraph=edit.OpenGraph&&old.HasValue;return;}
            async Task<bool> ExactAsync()
            {
                if(!Current())return false;
                await ProjectService.VerifyGraphAuthoringSourcesAsync(project,acquired);
                var latest=await ProjectService.ReadSceneGraphSourceAsync(project,acquired);
                return Current()&&latest?.Digest==source?.Digest;
            }
            if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
            if(!settings.HasValue&&NpcHealthAuthoring.HasLatchReference(source?.Document,npc.Id))
                throw new InvalidOperationException(L("Сначала уберите зависимые условия и события NPC из графа.","Remove dependent NPC graph conditions and events first."));
            if(settings.HasValue&&NpcHealthAuthoring.Reason(acquired,npc,source?.Document) is string reason)throw new InvalidOperationException(reason);
            var entities=scene.Entities.Select(e=>e.Id==npc.Id?SceneNpcHealth2D.Write(e,settings):e).ToArray();
            SceneNpcHealth2D.ValidateScene(entities,ScenePlayer.Read(scene).Id);ProjectService.ValidateLinkedPrefabScene(entities);
            var prospective=acquired with{Entities=entities};var proposed=scene with{Entities=entities};
            var catalog=await _projectService.LoadSceneCatalogAsync(project,acquired);
            var prepared=!old.HasValue&&settings.HasValue?NpcHealthAuthoring.Prepare(acquired,prospective,catalog,source,npc):null;
            if(!Current())return;
            if(prepared is null)
            {
                RememberScene();_currentScene=proposed;RefreshHierarchy(npc.Id);
                SetStatus(settings.HasValue?L("Здоровье NPC настроено. Сохраните сцену.","NPC health configured. Save the scene."):L("Здоровье NPC отключено.","NPC health removed."));
                openGraph=edit.OpenGraph&&settings.HasValue;return;
            }
            // Existing contact changes with the scene, using the same staged save as NPC reputation.
            bool staged=false;
            var pending=new GraphEditorWindow.PendingSceneSave(prospective,async()=>{
                if(!await ExactAsync())throw new InvalidOperationException(EditorLocalization.Get("InspectRepairStale"));
                var savedBefore=_savedScene;var selection=SelectedIds();CancelSpritePlacement();_currentScene=proposed;
                if(!await SaveCurrentAsync()||!ReferenceEquals(proposed,_currentScene)||!ReferenceEquals(project,_currentProject))
                {
                    if(ReferenceEquals(project,_currentProject)&&ReferenceEquals(proposed,_currentScene)&&ReferenceEquals(savedBefore,_savedScene))
                    {_currentScene=scene;UpdateWindowTitle();RefreshFirstProjectGuideContext();}
                    throw new InvalidOperationException(EditorLocalization.Get("GraphSceneWriteFailed"));
                }
                _history.Record((scene,selection));UpdateHistoryMenu();staged=true;RefreshHierarchy(npc.Id);
                return prospective with{SourceRevision=_savedSceneRevision};
            }){ValidateBeforeSave=document=>NpcHealthAuthoring.RequireGuard(document,prospective,npc.Id,prepared.Entry)};
            Guid focus=prepared.Entry;
            if(defeatEvent)
            {
                double y=Math.Min(99500,prepared.Draft.Document.Nodes.Select(n=>n.Position.Y).DefaultIfEmpty(0).Max()+360);
                focus=prepared.Draft.EnsureBreakableEvent(prospective,npc.Id,40,y,400);
            }
            var session=new GraphEditorWindow.GraphSession{Pending=pending};
            session.Tabs[prospective.SceneId]=new GraphEditorWindow.GraphTab(prospective,source,prepared.Draft,prepared.Baseline,focus);
            var graph=new GraphEditorWindow(project,prospective,source,catalog,allowSceneSwitch:false,session:session);
            if(await graph.ShowDialog<bool>(this))SetStatus(L("Здоровье NPC и контакт сохранены.","NPC health and contact saved."));
            else if(staged)SetStatus(EditorLocalization.Get("PresetGuidedGraphPending"));
            RefreshOwnedParameters();
        }
        catch(Exception error){ReportError(L("Здоровье NPC","NPC health"),error);}
        finally
        {
            _confirming=false;
            if(openGraph&&ReferenceEquals(project,_currentProject)&&_selectedEntityId==npc.Id&&
                _currentScene?.Entities.Any(e=>e.Id==npc.Id&&SceneNpcHealth2D.Read(e).HasValue)==true)
                await ShowSceneGraphAsync(initialObject:npc.Id,initialBreakableEvent:defeatEvent);
        }
    }
}
