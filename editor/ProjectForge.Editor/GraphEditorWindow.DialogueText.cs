using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _dialogueTextButton;
    private Button? _dialogueProximityButton;
    private Button? _dialogueInteractionButton;

    /// <summary>Offer synchronized text authoring only for a recognized existing two-branch graph.</summary>
    private void AddDialogueTextButton(WrapPanel toolbar, WrapPanel creation)
    {
        _dialogueTextButton=MakeButton("DialogueExistingButton",OpenDialogueText);
        _dialogueTextButton.Name="GraphDialogueTextButton";
        ToolTip.SetTip(_dialogueTextButton,T("DialogueExistingButtonHint"));
        toolbar.Children.Add(_dialogueTextButton);
        _dialogueProximityButton=MakeButton("DialogueProximityButton",OpenDialogueProximity);
        _dialogueProximityButton.Name="GraphDialogueProximityButton";
        ToolTip.SetTip(_dialogueProximityButton,T("DialogueProximityHelp"));toolbar.Children.Add(_dialogueProximityButton);
        _dialogueInteractionButton=MakeButton("DialogueInteractionButton",OpenDialogueInteraction);
        _dialogueInteractionButton.Name="GraphDialogueInteractionButton";
        ToolTip.SetTip(_dialogueInteractionButton,T("DialogueInteractionHelp"));toolbar.Children.Add(_dialogueInteractionButton);
        AddMultiStepDialogueButton(toolbar,creation);
        AddStagedQuestButton(toolbar,creation);
        AddStageHudButton(toolbar,creation);
        AddHudPanelButton(toolbar,creation);
        AddEncounterAnimationButton(creation);
        AddStagedConversationTextButton(toolbar);
        AddBranchConversationEditButton(toolbar);
        AddChoicePortalEditButton(toolbar);
        AddTimedActivationEditButton(toolbar);
        AddProgressZoneEditButton(toolbar);
        AddCompositeGateEditButton(toolbar);
        AddQuestTurnInEditButton(toolbar);
        AddCollectionDeliveryEditButton(toolbar);
        AddCraftingEditButton(toolbar);
        AddStorageTransferEditButton(toolbar);
        AddMissionHudEditButton(toolbar);
        AddCollectibleEditButton(toolbar);
        AddObjectiveGateEditButton(toolbar);
        AddLockedPortalEditButton(toolbar);
        AddCollectionPortalEditButton(toolbar);
        AddSwitchPuzzleEditButton(toolbar);
    }

    private void RefreshDialogueTextButton()
    {
        RefreshStagedConversationTextButton();
        RefreshBranchConversationEditButton();
        RefreshMultiStepDialogueEditButton();
        RefreshStagedQuestEditButton();
        RefreshStageHudEditButton();
        RefreshHudPanelEditButton();
        RefreshChoicePortalEditButton();
        RefreshTimedActivationEditButton();
        RefreshProgressZoneEditButton();
        RefreshCompositeGateEditButton();
        RefreshQuestTurnInEditButton();
        RefreshCollectionDeliveryEditButton();
        RefreshCraftingEditButton();
        RefreshStorageTransferEditButton();
        RefreshMissionHudEditButton();
        RefreshCollectibleEditButton();
        RefreshObjectiveGateEditButton();
        RefreshLockedPortalEditButton();
        RefreshCollectionPortalEditButton();
        RefreshSwitchPuzzleEditButton();
        var shape=_draft.DialogueText();
        if(_dialogueTextButton is not null)_dialogueTextButton.IsVisible=shape is not null;
        if(_dialogueProximityButton is not null)_dialogueProximityButton.IsVisible=shape is not null&&!shape.Topology.Zone.HasValue;
        if(_dialogueInteractionButton is not null)_dialogueInteractionButton.IsVisible=shape?.Topology.Zone.HasValue==true;
    }

    /// <summary>Opt-in only for an existing global two-branch dialogue; no scene or graph write until the normal Save.</summary>
    private async void OpenDialogueProximity()
    {
        if(_saving||_draft.DialogueText() is not { } shape||shape.Topology.Zone.HasValue)return;
        try
        {
            var result=await new DialogueProximityWindow(_scene,shape.Source,shape.Initial).ShowDialog<DialogueProximitySettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{_selected=_draft.InsertDialogueProximity(_scene,shape,result);_armed=null;Refresh();if(_selected is Guid id)FocusNode(id);_status.Text=T("DialogueProximityApplied");});
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }

    /// <summary>Configure a new or existing explicit dialogue input; one graph draft edit and the normal Save.</summary>
    private async void OpenDialogueInteraction()
    {
        if(_saving||_draft.DialogueText() is not { } shape||!shape.Topology.Zone.HasValue)return;
        try
        {
            var result=await new DialogueInteractionWindow(_scene,shape).ShowDialog<DialogueInteractionSettings?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>{
                if(_draft.InsertDialogueInteraction(_scene,shape,result) is not Guid entry)return;
                _selected=entry;_armed=null;Refresh();FocusNode(entry);_status.Text=EditorLocalization.Format("DialogueInteractionApplied",result.Key);
            });
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }

    /// <summary>Modal preview closes without writes; apply one checked graph draft and use the standard guarded Save.</summary>
    private async void OpenDialogueText()
    {
        if(_saving||_draft.DialogueText() is not { } shape)return;
        try
        {
            var result=await new DialogueExistingTextWindow(shape).ShowDialog<DialogueGraphText?>(this);
            if(result is null||!IsVisible||_saving)return;
            TryEdit(()=>
            {
                if(!_draft.ApplyDialogueText(shape,result))return;
                _armed=null;Refresh();_status.Text=T("DialogueExistingApplied");
            });
        }
        catch(InvalidOperationException error){_status.Text=error.Message;}
    }
}
