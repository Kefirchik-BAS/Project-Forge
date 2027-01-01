using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringHudPanel;
    private void AddHudPanelButton(WrapPanel toolbar)
    {
        var button=MakeButton("HudPanelTitle",OpenHudPanel);
        button.Name="GraphHudPanelButton";ToolTip.SetTip(button,T("HudPanelHelp"));toolbar.Children.Add(button);
    }

    /// <summary>Apply only to the same exact scene and draft; never save or overwrite another graph as a side effect.</summary>
    private async void OpenHudPanel()
    {
        if(_saving||_closePromptPending||_authoringHudPanel)return;
        var snapshot=_draft.Document;_authoringHudPanel=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var options=await new HudPanelWindow(_scene,snapshot).ShowDialog<HudPanelSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest||!options.SourcesAvailable(_scene,snapshot)){_status.Text=T("HudPanelUnavailable");return;}
            TryEdit(()=>{_selected=_draft.InsertHudPanel(_scene,options);_armed=null;Refresh();if(_selected is Guid id)FocusNode(id);_status.Text=T("HudPanelApplied");});
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringHudPanel=false;}
    }
}
