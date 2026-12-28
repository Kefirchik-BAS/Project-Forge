using Avalonia.Controls;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    private Button? _dialogueTextButton;

    /// <summary>Offer synchronized text authoring only for a recognized existing two-branch graph.</summary>
    private void AddDialogueTextButton(WrapPanel toolbar)
    {
        _dialogueTextButton=MakeButton("DialogueExistingButton",OpenDialogueText);
        _dialogueTextButton.Name="GraphDialogueTextButton";
        ToolTip.SetTip(_dialogueTextButton,T("DialogueExistingButtonHint"));
        toolbar.Children.Add(_dialogueTextButton);
    }

    private void RefreshDialogueTextButton()
    {
        if(_dialogueTextButton is not null)_dialogueTextButton.IsVisible=_draft.DialogueText() is not null;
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
