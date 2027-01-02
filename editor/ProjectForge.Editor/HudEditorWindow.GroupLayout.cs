using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.GameUI;

namespace ProjectForge.Editor;

internal sealed partial class HudEditorWindow
{
    private readonly ComboBox _layoutMode = new() { Name = "HudGroupLayoutMode", Width = 180 };
    private readonly TextBlock _layoutSelection = new() { Name = "HudGroupLayoutSelection", VerticalAlignment = VerticalAlignment.Center };
    private Button? _layoutApply, _layoutUndo, _layoutRedo, _layoutPresets;
    private WrapPanel? _layoutCommands;
    private HudDocument? _layoutBefore, _layoutAfter;

    /// <summary>Keep the group command in the preview toolbar instead of burying it in single-element properties.</summary>
    private Control BuildGroupLayoutTools()
    {
        string[] labels = ["Left", "CenterX", "Right", "Top", "CenterY", "Bottom",
            "GapX", "GapY", "MatchWidth", "MatchHeight", "MatchSize", "StartHide", "StartShow", "StartDisable", "StartEnable"];
        _layoutMode.ItemsSource = labels.Select(key => T("HudGroupMode" + key)).ToArray();
        _layoutMode.SelectedIndex = 0;
        ToolTip.SetTip(_layoutMode, T("HudGroupLayoutHint"));
        _layoutApply = Button("HudGroupLayoutApply", ApplyGroupLayout); _layoutApply.Name = "HudGroupLayoutApply";
        _layoutUndo = Button("HudGroupLayoutUndo", UndoGroupLayout); _layoutUndo.Name = "HudGroupLayoutUndo";
        _layoutUndo.Content=ProjectItems.L("Отменить правку","Undo edit");
        _layoutRedo = Button("GraphRedo", RedoGroupLayout); _layoutRedo.Name = "HudGroupLayoutRedo";
        _layoutPresets=Button("HudArrangeShort",async()=>await ApplyGroupPresetAsync());_layoutPresets.Name="HudArrangeOpen";
        ToolTip.SetTip(_layoutPresets,T("HudArrangeHelp"));
        ToolTip.SetTip(_layoutApply, T("HudGroupLayoutHint"));
        ToolTip.SetTip(_layoutUndo, ProjectItems.L("Отменить последнюю точную правку HUD.", "Undo the last exact HUD edit."));
        ToolTip.SetTip(_layoutRedo, ProjectItems.L("Повторить отменённую правку HUD.", "Redo the undone HUD edit."));
        _layoutMode.SelectionChanged += (_, _) => RefreshGroupLayoutTools();
        // Reserve the same real preview geometry with or without a group. Hiding only the ink
        // avoids shifting captured pointers, anchored elements or the exact layout-undo coordinates.
        _layoutCommands = new WrapPanel { Name="HudStudioGroupCommands", Opacity=0, IsHitTestVisible=false,
            Children = { _layoutMode, _layoutApply, _layoutUndo, _layoutRedo, _layoutPresets } };
        return new StackPanel { Spacing=3, Children={_layoutSelection,_layoutCommands} };
    }

    /// <summary>Update controls only on actual group/preview/authoring state changes.</summary>
    private void RefreshGroupLayoutTools()
    {
        if (_layoutApply is null || _layoutUndo is null || _layoutRedo is null) return;
        var selection=_manipulation.LayoutSelection();int count=selection.Count;
        _hudReanchor.IsEnabled=_list.SelectedIndex>=0&&count<=1&&!_manipulation.GestureActive;
        _layoutSelection.Text = count > 1 ? EditorLocalization.Format("HudGroupLayoutCount", count) : T("HudGroupLayoutSelect");
        if (count > 1 && _layoutMode.SelectedIndex is >=8 and <=10 && _list.SelectedIndex >= 0)
        {
            var lead = Items[_list.SelectedIndex];
            _layoutSelection.Text = EditorLocalization.Format("HudGroupSizeLead", count,
                lead.Width.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture),
                lead.Height.ToString("0.##", System.Globalization.CultureInfo.CurrentCulture));
        }
        _layoutMode.IsEnabled = count > 1 && !_manipulation.GestureActive;
        if(_layoutPresets is not null)_layoutPresets.IsEnabled=_layoutMode.IsEnabled;
        bool onlyButtons=_layoutMode.SelectedIndex is not (13 or 14)||Items.Where(item=>selection.Contains(item.Id)).All(item=>item is HudButton);
        _layoutApply.IsEnabled = _layoutMode.IsEnabled && _layoutMode.SelectedIndex >= 0 &&
            (_layoutMode.SelectedIndex is not (6 or 7) || count >= 3)&&onlyButtons;
        _layoutUndo.IsEnabled = !_manipulation.GestureActive && _layoutBefore is not null && ReferenceEquals(_layoutAfter, _draft);
        _layoutRedo.IsEnabled = !_manipulation.GestureActive && _layoutAfter is not null && ReferenceEquals(_layoutBefore, _draft);
        if(_layoutCommands is {} commands)
        {
            bool show=count>1||_layoutUndo.IsEnabled||_layoutRedo.IsEnabled;
            commands.Opacity=show?1:0;
            commands.IsHitTestVisible=show;
        }
    }

    /// <summary>Apply a single layout or initial-state operation to the exact selected group, retaining a local reversible snapshot.</summary>
    private void ApplyGroupLayout()
    {
        if (_layoutApply?.IsEnabled != true || _manipulation.GestureActive || !Apply()) return;
        var selected = _manipulation.LayoutSelection();
        try
        {
            int mode=_layoutMode.SelectedIndex;
            var candidate=mode>=11?ChangeGroupInitialState(selected,mode):HudGroupLayout.Arrange(_draft, selected, (HudGroupLayout.Mode)mode,
                _manipulation.Bounds.Width, _manipulation.Bounds.Height, _manipulation.Selected?.Invoke());
            if (ReferenceEquals(candidate, _draft)) { _status.Text = T("HudGroupLayoutNoChange"); return; }
            _layoutBefore = _draft; _layoutAfter = candidate; _draft = candidate;
            Refresh(_list.SelectedIndex);
            _status.Text=T(mode>=11?"HudGroupInitialDone":mode>=8?"HudGroupSizeDone":"HudGroupLayoutDone");
        }
        catch (InvalidOperationException error) { _status.Text = error.Message; }
    }

    /// <summary>Apply launch visibility/availability to the exact selected authored identities.</summary>
    private HudDocument ChangeGroupInitialState(IReadOnlySet<Guid> selected,int mode)
    {
        if(mode is <11 or >14||selected.Count<2)throw new InvalidOperationException(T("HudGroupLayoutSelect"));
        var items=Items;
        if(items.Count(v=>selected.Contains(v.Id))!=selected.Count||
            (mode>=13&&items.Any(v=>selected.Contains(v.Id)&&v is not HudButton)))
            throw new InvalidOperationException(T("HudGroupInitialButtonsOnly"));
        var changed=items.Select(item=>!selected.Contains(item.Id)?item:mode switch
        {
            11=>item with {HiddenAtStart=true},
            12=>item with {HiddenAtStart=false},
            13 when item is HudButton button=>button with {DisabledAtStart=true},
            14 when item is HudButton button=>button with {DisabledAtStart=false},
            _=>item
        }).ToArray();
        if(items.SequenceEqual(changed))return _draft;
        var candidate=WithItems(changed);HudLayout.Validate(candidate);return candidate;
    }

    /// <summary>Undo only the last exact layout, never discard pending property edits or a subsequent authored change.</summary>
    private void UndoGroupLayout()
    {
        if (_layoutUndo?.IsEnabled != true || _manipulation.GestureActive || !Apply()) return;
        if (_layoutBefore is null || !ReferenceEquals(_layoutAfter, _draft))
        { _status.Text = T("HudGroupLayoutUndoUnavailable"); return; }
        RestoreHudSnapshot(_layoutBefore);
        _status.Text = T("Undone");
    }

    /// <summary>Redo the exact snapshot, never re-run a placement operation with a different viewport or selection.</summary>
    private void RedoGroupLayout()
    {
        if (_layoutRedo?.IsEnabled != true || _manipulation.GestureActive || !Apply() ||
            _layoutAfter is null || !ReferenceEquals(_layoutBefore, _draft)) return;
        RestoreHudSnapshot(_layoutAfter);
        _status.Text = T("Redone");
    }

    private void RestoreHudSnapshot(HudDocument snapshot)
    {
        int priorIndex=_list.SelectedIndex;
        Guid? selected=priorIndex>=0&&priorIndex<Items.Length?Items[priorIndex].Id:null;
        _draft=snapshot;
        int index=selected is Guid id?Array.FindIndex(Items,x=>x.Id==id):-1;
        Refresh(index<0?priorIndex:index);
    }
}
