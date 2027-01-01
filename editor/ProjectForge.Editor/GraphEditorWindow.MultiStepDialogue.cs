using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringMultiDialogue;

    /// <summary>Always offer authoring for existing scenes, including explicit guidance when prerequisites are missing.</summary>
    private void AddMultiStepDialogueButton(WrapPanel toolbar)
    {
        var button=MakeButton("ScriptMultiDialogueTitle",OpenMultiStepDialogue);
        button.Name="GraphMultiDialogueButton";
        ToolTip.SetTip(button,T("ScriptMultiDialogueHelp"));
        toolbar.Children.Add(button);
    }

    /// <summary>Confirm exact scene and graph sources; compile a single isolated draft after explicit Apply.</summary>
    private async void OpenMultiStepDialogue()
    {
        if(_saving||_closePromptPending||_authoringMultiDialogue)return;
        var snapshot=_draft.Document;_authoringMultiDialogue=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            var report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            var options=await new MultiStepDialogueWindow(_scene,snapshot,report).ShowDialog<MultiStepDialogueSettings?>(this);
            if(options is null||!Current())return;
            // Do not infer free keys from an old catalogue. Re-observe known writers and manifest defaults before insertion.
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest){_status.Text=T("ScriptMultiDialogueUnavailable");return;}
            catalog=await new ProjectService().LoadSceneCatalogAsync(_project,_scene);
            report=await ProjectService.ReadProjectSharedKeysAsync(_project,_scene,snapshot,catalog);
            if(!Current())return;
            if(!MultiStepDialogueWindow.KeyAvailable(report,options.StateKey))
            {
                _status.Text=T(report.Incomplete?"ScriptMultiDialogueScanIncomplete":"ScriptMultiDialogueKeyUnavailable");return;
            }
            TryEdit(()=>{
                _selected=_draft.AttachMultiStepDialogue(_scene,options);_armed=null;Refresh();
                if(_selected is Guid id)FocusNode(id);
                _status.Text=T("ScriptMultiDialogueApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or ProjectForge.VisualLogic.GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringMultiDialogue=false;}
    }
}
