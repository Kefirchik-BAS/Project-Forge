using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringStagedQuest;
    private Button? _stagedQuestEditButton;
    /// <summary>Expose creation with existing-scene zones and free inputs; the wizard never saves the scene.</summary>
    private void AddStagedQuestButton(WrapPanel toolbar, WrapPanel creation)
    {
        var button=MakeButton("ScriptStagedQuestTitle",OpenStagedQuest);
        button.Name="GraphStagedQuestButton";ToolTip.SetTip(button,T("ScriptStagedQuestHelp"));creation.Children.Add(button);
        _stagedQuestEditButton=MakeButton("ScriptStagedQuestEditTitle",OpenStagedQuestEdit);
        _stagedQuestEditButton.Name="GraphStagedQuestEditButton";ToolTip.SetTip(_stagedQuestEditButton,T("ScriptStagedQuestEditHelp"));toolbar.Children.Add(_stagedQuestEditButton);
    }

    private void RefreshStagedQuestEditButton()
    {
        if(_stagedQuestEditButton is not null)_stagedQuestEditButton.IsVisible=_draft.StagedQuestEdits(_scene).Length>0;
    }

    private async void OpenStagedQuest()=>await OpenStagedQuestCoreAsync(null);

    private async void OpenStagedQuestEdit()
    {
        if(_saving||_closePromptPending||_authoringStagedQuest)return;
        var shapes=_draft.StagedQuestEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(x=>x.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptStagedQuestEditChoose");return;}
        await OpenStagedQuestCoreAsync(shape);
    }

    /// <summary>Check known project writers and the exact graph revision twice before publishing one compiled draft edit.</summary>
    private async Task OpenStagedQuestCoreAsync(StagedQuestEditShape? edit)
    {
        if(_saving||_closePromptPending||_authoringStagedQuest)return;
        var snapshot=_draft.Document;if(edit is not null&&!ReferenceEquals(edit.Source,snapshot))return;
        _authoringStagedQuest=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        bool ProjectAvailable(StagedQuestSettings options,ProjectSharedKeyReport report)=>edit is null?options.ProjectKeysAvailable(report):
            edit.Accepts(options)&&MultiStepDialogueWindow.KeyAvailable(report,options.StateKey,_scene.SceneId,edit.Stages.Length);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var options=await new StagedQuestWindow(_scene,snapshot,report,catalog,edit).ShowDialog<StagedQuestSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("ScriptStagedQuestUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(!ProjectAvailable(options,report)){_status.Text=T(report.Incomplete?"ScriptMultiDialogueScanIncomplete":"ScriptMultiDialogueKeyUnavailable");return;}
            if(!options.SourcesAvailable(_scene,edit?.Remaining??snapshot,catalog.Where(s=>s.SceneId!=_scene.SceneId).Select(s=>s.SceneId).ToHashSet()))
            {_status.Text=T("ScriptStagedQuestUnavailable");return;}
            TryEdit(()=>{
                if(edit is null)_selected=_draft.AttachStagedQuest(_scene,options);
                else
                {
                    if(!_draft.ApplyStagedQuestEdit(_scene,edit,options)){_status.Text=T("ScriptStagedQuestEditNoChange");return;}
                    if(_selected is not Guid selected||!edit.Nodes.Contains(selected))_selected=edit.Entry;
                }
                _armed=null;Refresh();if(_selected is Guid id)FocusNode(id);
                _status.Text=T(edit is null?"ScriptStagedQuestApplied":"ScriptStagedQuestEditApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ProjectForge.VisualLogic.GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringStagedQuest=false;}
    }
}
