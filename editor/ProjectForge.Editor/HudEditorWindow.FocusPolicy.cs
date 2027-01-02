using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;
internal sealed partial class HudEditorWindow
{
    private readonly ComboBox _focusPolicy=new(){Name="HudFocusPolicy",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBox _focusScreen=new(){Name="HudFocusScreen",MaxLength=60};
    private readonly ComboBox _focusScreenChoices=new(){Name="HudFocusScreenChoices",HorizontalAlignment=HorizontalAlignment.Stretch};
    private readonly TextBlock _focusHint=new(){Name="HudFocusPolicyHint",TextWrapping=TextWrapping.Wrap,FontSize=11};
    private readonly string? _screenGroup;
    private bool _focusLoading;
    private static string[] FocusPolicyLabels()=>[ProjectItems.L("Независимый элемент","Independent element"),ProjectItems.L("Элемент модального окна","Modal panel member"),ProjectItems.L("Скрывать при модальном окне","Hide while modal")];
    private Control BuildFocusPolicyFields()
    {
        string L(string ru,string en)=>ProjectItems.L(ru,en);
        _focusPolicy.ItemsSource=FocusPolicyLabels();
        string focusLabel=L("Фокус интерфейса","Interface focus");
        string screenLabel=L("Группа экрана (точное имя)","Screen group (exact name)");
        ToolTip.SetTip(_focusPolicy,L("Независимый HUD не скрывается автоматически. Элементы модального окна образуют точную группу; скрываемые элементы убираются при показе модального окна.","Independent HUD is not automatically hidden. Modal members belong to an exact group; hide-while-modal elements are hidden while a modal panel is active."));
        ToolTip.SetTip(_focusScreen,L("Имя объединяет элементы одной панели. Оно не изменяет начальную видимость и условия общего ключа.","The name groups panel elements. It does not change initial visibility or shared-key conditions."));
        ToolTip.SetTip(_focusScreenChoices,L("Выберите уже существующую группу или введите новое точное имя.","Choose an existing group or enter a new exact name."));
        Avalonia.Automation.AutomationProperties.SetName(_focusPolicy,focusLabel);Avalonia.Automation.AutomationProperties.SetName(_focusScreen,screenLabel);
        _focusScreen.PlaceholderText=L("Пусто — без группы","Blank — no group");
        _focusPolicy.SelectionChanged+=(_,_)=>RefreshFocusHint();
        _focusScreen.PropertyChanged+=(_,args)=>
        {
            if(args.Property!=TextBox.TextProperty)return;
            if(!_focusLoading&&_focusScreenChoices.SelectedItem is string current&&current!=_focusScreen.Text)
                _focusScreenChoices.SelectedIndex=-1;
            RefreshFocusHint();
        };
        _focusScreenChoices.SelectionChanged+=(_,_)=>{if(!_focusLoading&&_screenGroup is null&&_focusScreenChoices.SelectedItem is string group)_focusScreen.Text=group;};
        return StudioDialog.Section(focusLabel,new StackPanel{Spacing=4,Children={new TextBlock{Text=focusLabel,FontSize=11},_focusPolicy,new TextBlock{Text=screenLabel,FontSize=11},_focusScreenChoices,_focusScreen,_focusHint}});
    }
    private void RefreshFocusFields(HudText? item)
    {
        _focusLoading=true;
        try
        {
            var groups=Items.Select(e=>e.Screen).OfType<string>().Distinct(StringComparer.Ordinal).Order(StringComparer.OrdinalIgnoreCase).ThenBy(x=>x,StringComparer.Ordinal).ToArray();
            _focusScreenChoices.ItemsSource=groups;
            _focusPolicy.IsEnabled=item is not null;
            _focusPolicy.SelectedIndex=item is null?-1:(int)item.FocusPolicy;
            _focusScreen.Text=item is null?"":_screenGroup??item.Screen??"";
            _focusScreen.IsEnabled=item is not null;_focusScreen.IsReadOnly=_screenGroup is not null;
            _focusScreenChoices.IsVisible=_screenGroup is null&&groups.Length>0;
            _focusScreenChoices.IsEnabled=item is not null&&_screenGroup is null;
            _focusScreenChoices.SelectedIndex=Array.FindIndex(groups,g=>g==_focusScreen.Text);
        }
        finally{_focusLoading=false;}
        RefreshFocusHint();
    }
    private void RefreshFocusHint()
    {
        string L(string ru,string en)=>ProjectItems.L(ru,en);
        _focusHint.Text=_focusPolicy.SelectedIndex switch
        {
            (int)HudFocusPolicy.ModalPanelMember=>string.IsNullOrWhiteSpace(_screenGroup??_focusScreen.Text)?L("Для модальной панели требуется имя группы.","A modal panel needs a group name."):L("Элементы с этим режимом в одной группе образуют модальную панель. Скрытие применяется при игре, а не в обычном редакторском предпросмотре.","Elements with this policy in the same group form a modal panel. Focus hiding is applied during play, not the ordinary authoring preview."),
            (int)HudFocusPolicy.HideWhileModal=>L("Скрывается при показе модального окна. Например, обычные подсказки взаимодействия.","Hidden while a modal panel is active. For example, ordinary interaction prompts."),
            (int)HudFocusPolicy.Independent=>L("Сохраняет собственные условия видимости независимо от модальных панелей.","Retains its own visibility conditions independently of modal panels."),_=>""
        };
    }
    private bool TryReadFocusPolicy(out HudFocusPolicy policy,out string? group)
    {
        policy=(HudFocusPolicy)_focusPolicy.SelectedIndex;group=_screenGroup??_focusScreen.Text;
        if(string.IsNullOrWhiteSpace(group))group=null;
        if(!Enum.IsDefined(policy)||group is {Length:>60}||policy==HudFocusPolicy.ModalPanelMember&&group is null)
        {
            _status.Text=ProjectItems.L("Выберите режим фокуса. Для модального элемента задайте имя группы экрана.","Choose a focus policy. A modal member requires a screen group name.");return false;
        }
        return true;
    }
    // Same exact local reversible snapshot contract as group layout; parent scene publishes one ordinary Undo.
    private void CommitFocusChange(HudDocument candidate,int selection)
    {
        _layoutBefore=_draft;_layoutAfter=candidate;_draft=candidate;Refresh(selection);
    }
}
