using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringStagedQuest;
    /// <summary>Expose creation with existing-scene zones and free inputs; the wizard never saves the scene.</summary>
    private void AddStagedQuestButton(WrapPanel toolbar)
    {
        var button=MakeButton("ScriptStagedQuestTitle",OpenStagedQuest);
        button.Name="GraphStagedQuestButton";ToolTip.SetTip(button,T("ScriptStagedQuestHelp"));toolbar.Children.Add(button);
    }

    /// <summary>Check known project writers and the exact graph revision twice before publishing one compiled draft edit.</summary>
    private async void OpenStagedQuest()
    {
        if(_saving||_closePromptPending||_authoringStagedQuest)return;
        _authoringStagedQuest=true;var snapshot=_draft.Document;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var options=await new StagedQuestWindow(_scene,snapshot,report,catalog).ShowDialog<StagedQuestSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("ScriptStagedQuestUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(!options.ProjectKeysAvailable(report)){_status.Text=T(report.Incomplete?"ScriptMultiDialogueScanIncomplete":"ScriptMultiDialogueKeyUnavailable");return;}
            if(!options.SourcesAvailable(_scene,snapshot,catalog.Where(s=>s.SceneId!=_scene.SceneId).Select(s=>s.SceneId).ToHashSet()))
            {_status.Text=T("ScriptStagedQuestUnavailable");return;}
            TryEdit(()=>{_selected=_draft.AttachStagedQuest(_scene,options);_armed=null;Refresh();if(_selected is Guid id)FocusNode(id);_status.Text=T("ScriptStagedQuestApplied");});
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ProjectForge.VisualLogic.GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringStagedQuest=false;}
    }
}
