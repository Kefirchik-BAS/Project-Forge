using Avalonia.Controls;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private bool _authoringHudPanel;
    private Button? _hudPanelEditButton;
    private void AddHudPanelButton(WrapPanel toolbar, WrapPanel creation)
    {
        var button=MakeButton("HudPanelTitle",OpenHudPanel);
        button.Name="GraphHudPanelButton";ToolTip.SetTip(button,T("HudPanelHelp"));creation.Children.Add(button);
        _hudPanelEditButton=MakeButton("HudPanelEditTitle",OpenHudPanelEdit);
        _hudPanelEditButton.Name="GraphHudPanelEditButton";ToolTip.SetTip(_hudPanelEditButton,T("HudPanelEditHelp"));toolbar.Children.Add(_hudPanelEditButton);
    }

    private void RefreshHudPanelEditButton()
    {
        if(_hudPanelEditButton is not null)_hudPanelEditButton.IsVisible=_draft.HudPanelEdits(_scene).Length!=0;
    }

    private async void OpenHudPanel()=>await OpenHudPanelCore(null);

    private async void OpenHudPanelEdit()
    {
        if(_saving||_closePromptPending||_authoringHudPanel)return;
        var edits=_draft.HudPanelEdits(_scene);
        var edit=_selected is Guid id?edits.SingleOrDefault(e=>e.Nodes.Contains(id)):null;
        if(edit is null&&edits.Length==1)edit=edits[0];
        if(edit is null){_status.Text=T("HudPanelEditChoose");return;}
        await OpenHudPanelCore(edit);
    }

    /// <summary>Apply only to the same exact scene and draft; never save or overwrite another graph as a side effect.</summary>
    private async Task OpenHudPanelCore(HudPanelEdit? edit)
    {
        if(_saving||_closePromptPending||_authoringHudPanel)return;
        var snapshot=_draft.Document;if(edit is not null&&!ReferenceEquals(edit.Source,snapshot))return;
        _authoringHudPanel=true;
        bool Current()=>IsVisible&&!_saving&&!_closePromptPending&&ReferenceEquals(snapshot,_draft.Document);
        try
        {
            var options=await new HudPanelWindow(_scene,snapshot,edit?.Initial).ShowDialog<HudPanelSettings?>(this);
            if(options is null||!Current())return;
            await ProjectService.VerifyGraphAuthoringSourcesAsync(_project,_scene);
            var current=await ProjectService.ReadSceneGraphSourceAsync(_project,_scene);
            if(!Current()||current?.Digest!=_digest||(edit is null&&!options.SourcesAvailable(_scene,snapshot))){_status.Text=T("HudPanelUnavailable");return;}
            TryEdit(()=>{
                if(edit is null)_selected=_draft.InsertHudPanel(_scene,options);
                else
                {
                    if(!_draft.EditHudPanel(_scene,edit,options.InitiallyVisible)){_status.Text=T("HudPanelEditNoChange");return;}
                    if(_selected is not Guid selected||!edit.Nodes.Contains(selected))_selected=edit.Entry;
                }
                _armed=null;Refresh();if(_selected is Guid id)FocusNode(id);
                _status.Text=T(edit is null?"HudPanelApplied":"HudPanelEditApplied");
            });
        }
        catch(Exception error)when(error is IOException or InvalidOperationException or InvalidDataException or UnauthorizedAccessException or System.Text.Json.JsonException or GraphDiagnosticException or ArgumentException)
        {if(Current())_status.Text=error.Message;}
        finally{_authoringHudPanel=false;}
    }
}
