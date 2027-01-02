using Avalonia.Controls;
using Avalonia.Layout;

namespace ProjectForge.Editor;

/// <summary>Optional authoring suggestions; choosing one only copies the exact literal into a draft field.</summary>
internal sealed class SessionKeyPicker : ComboBox
{
    protected override Type StyleKeyOverride => typeof(ComboBox);
    private sealed record Choice(SceneSessionKeyUsage Usage, string Caption)
    {
        public override string ToString() => Caption;
    }

    /// <summary>Offers scene-local authored references; manually entered keys remain supported.</summary>
    internal SessionKeyPicker(string name, TextBox input)
    {
        Name=name;
        HorizontalAlignment=HorizontalAlignment.Stretch;
        ToolTip.SetTip(this,EditorLocalization.Get("SessionKeyCatalogHelp"));
        SelectionChanged+=(_,_)=>
        {
            if(SelectedItem is not Choice choice || !IsEnabled) return;
            input.Text=choice.Usage.Key;
            // Return to the neutral prompt so the same key can be selected again after manual editing.
            SelectedIndex=-1;
        };
    }

    /// <summary>Replace all suggestions without selecting or changing the input; usage is authored, not runtime.</summary>
    internal void RefreshKeys(SceneSessionKeyUsage[] keys, bool enabled=true)
    {
        SelectedIndex=-1;
        ItemsSource=keys.Select(u=>new Choice(u,string.Format(EditorLocalization.Get("SessionKeyCatalogRow"),
            u.DisplayCaption,u.GraphReads,u.GraphWrites,u.HudReads,u.BehaviourReads,u.BehaviourWrites)+(u.InitialValue is int value?" · "+EditorLocalization.Format("SessionDefaultValue",value):""))).ToArray();
        IsEnabled=enabled && keys.Length>0;
        PlaceholderText=EditorLocalization.Get(keys.Length==0?"SessionKeyCatalogEmpty":"SessionKeyCatalogPick");
    }
}
