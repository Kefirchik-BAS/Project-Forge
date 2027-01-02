using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringMultiDialogue;
    private Button? _multiDialogueEditButton;

    /// <summary>Always offer authoring for existing scenes, including explicit guidance when prerequisites are missing.</summary>
    private void AddMultiStepDialogueButton(WrapPanel toolbar, WrapPanel creation)
    {
        var button=MakeButton("ScriptMultiDialogueTitle",OpenMultiStepDialogue);
        button.Name="GraphMultiDialogueButton";
        ToolTip.SetTip(button,T("ScriptMultiDialogueHelp"));
        creation.Children.Add(button);
        _multiDialogueEditButton=MakeButton("ScriptMultiDialogueEditTitle",OpenMultiStepDialogueEdit);
        _multiDialogueEditButton.Name="GraphMultiDialogueEditButton";
        ToolTip.SetTip(_multiDialogueEditButton,T("ScriptMultiDialogueEditHelp"));
        toolbar.Children.Add(_multiDialogueEditButton);
    }

    private void RefreshMultiStepDialogueEditButton()
    {
        if(_multiDialogueEditButton is not null)_multiDialogueEditButton.IsVisible=_draft.MultiStepDialogueEdits(_scene).Length!=0;
    }

    private async void OpenMultiStepDialogueEdit()
    {
        if(_saving||_closePromptPending||_authoringMultiDialogue)return;
        var shapes=_draft.MultiStepDialogueEdits(_scene);
        var shape=_selected is Guid id?shapes.SingleOrDefault(item=>item.Nodes.Contains(id)):null;
        if(shape is null&&shapes.Length==1)shape=shapes[0];
        if(shape is null){_status.Text=T("ScriptMultiDialogueEditChoose");return;}
        await OpenMultiStepDialogueCoreAsync(shape);
    }

    private async void OpenMultiStepDialogue()=>await OpenMultiStepDialogueCoreAsync(null);

    /// <summary>Confirm exact scene and graph sources; compile one isolated draft after explicit Apply.</summary>
    private async Task OpenMultiStepDialogueCoreAsync(MultiStepDialogueEditShape? edit)
    {
        if(_saving||_closePromptPending||_authoringMultiDialogue)return;
        var snapshot=_draft.Document;if(edit is not null&&!ReferenceEquals(edit.Source,snapshot))return;_authoringMultiDialogue=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var options=await new MultiStepDialogueWindow(_scene,snapshot,report,edit).ShowDialog<MultiStepDialogueSettings?>(this);
            if(options is null||!Current())return;
            // Do not infer free keys from an old catalogue. Re-observe known writers and manifest defaults before insertion.
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("ScriptMultiDialogueUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(!MultiStepDialogueWindow.KeyAvailable(report,options.StateKey,edit is null?null:_scene.SceneId,edit?.Stages.Sum(stage=>stage.Destinations.Length)??0))
            {
                _status.Text=T(report.Incomplete?"ScriptMultiDialogueScanIncomplete":"ScriptMultiDialogueKeyUnavailable");return;
            }
            TryEdit(()=>{
                if(edit is null)_selected=_draft.AttachMultiStepDialogue(_scene,options);
                else
                {
                    if(!_draft.ApplyMultiStepDialogueEdit(_scene,edit,options))
                    {_status.Text=T("ScriptMultiDialogueEditNoChange");return;}
                    if(_selected is not Guid selected||!edit.Nodes.Contains(selected))_selected=edit.Entry;
                }
                _armed=null;Refresh();
                if(_selected is Guid id)FocusNode(id);
                _status.Text=T(edit is null?"ScriptMultiDialogueApplied":"ScriptMultiDialogueEditApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ProjectForge.VisualLogic.GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringMultiDialogue=false;}
    }
}
