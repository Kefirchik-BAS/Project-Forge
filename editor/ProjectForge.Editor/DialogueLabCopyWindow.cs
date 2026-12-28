using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace ProjectForge.Editor;

/// <summary>Bounded authored strings for the two-choice starter. The existing HUD and graph remain editable.</summary>
internal sealed record DialogueLabCopy(string Speaker, string Welcome, string LeftChoice, string RightChoice,
    string LeftLine, string RightLine, string LeftEnding, string RightEnding,bool Proximity=false,string? InteractionKey=null)
{
    internal const int SpeakerLimit = 48;
    internal const int ChoiceLimit = 20;
    internal const int LineLimit = 180;

    /// <summary>Use the current editor language only when constructing a new draft.</summary>
    internal static DialogueLabCopy Default()
    {
        string T(string key) => EditorLocalization.Get(key);
        return new(T("DialogueLabGuide"), T("DialogueLabWelcome"), T("DialogueCopyLeftDefault"),
            T("DialogueCopyRightDefault"), T("DialogueLabCrystalLine"), T("DialogueLabBeaconLine"),
            T("DialogueLabCrystalEnding"), T("DialogueLabBeaconEnding"));
    }

    /// <summary>Reject empty, oversized, hidden control and malformed UTF-16 values before project creation.</summary>
    internal bool IsValid => Plain(Speaker, SpeakerLimit, false) && Plain(LeftChoice, ChoiceLimit, false) &&
        Plain(RightChoice, ChoiceLimit, false) && !string.Equals(LeftChoice.Trim(), RightChoice.Trim(), StringComparison.OrdinalIgnoreCase) &&
        Plain(Welcome, LineLimit, true) && Plain(LeftLine, LineLimit, true) && Plain(RightLine, LineLimit, true) &&
        Plain(LeftEnding, LineLimit, true) && Plain(RightEnding, LineLimit, true)&&
        (InteractionKey is null||Proximity&&DialogueInteractionSettings.StarterKeys().Contains(InteractionKey,StringComparer.Ordinal));

    private static bool Plain(string? text, int limit, bool multiline)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > limit || text.Count(ch => ch == '\n') > (multiline ? 2 : 0)) return false;
        for (int i = 0; i < text.Length; ++i)
        {
            char ch = text[i];
            if (ch == '\n' && multiline) continue;
            if (char.IsControl(ch) || char.GetUnicodeCategory(ch) == System.Globalization.UnicodeCategory.Format) return false;
            if (char.IsHighSurrogate(ch))
            {
                if (++i >= text.Length || !char.IsLowSurrogate(text[i])) return false;
            }
            else if (char.IsLowSurrogate(ch)) return false;
        }
        return true;
    }

    /// <summary>Resolve the exact strings used by both authored HUD and graph reset/choice/ending nodes.</summary>
    internal string Resolve(string key)
    {
        string T(string label) => EditorLocalization.Get(label);
        return key switch
        {
            "DialogueLabGuide" => Speaker,
            "DialogueLabWelcome" => Welcome,
            "DialogueLabChooseCrystal" => LeftChoice + " (1)",
            "DialogueLabChooseBeacon" => RightChoice + " (2)",
            "DialogueLabCrystalSelected" => "✓ " + LeftChoice,
            "DialogueLabBeaconSelected" => "✓ " + RightChoice,
            "DialogueLabCrystalOther" => LeftChoice,
            "DialogueLabBeaconOther" => RightChoice,
            "DialogueLabCrystalLine" => LeftLine,
            "DialogueLabBeaconLine" => RightLine,
            "DialogueLabCrystalEnding" => LeftEnding,
            "DialogueLabBeaconEnding" => RightEnding,
            _ => T(key)
        };
    }
}

/// <summary>Author the dialogue before any project files are created. Cancelling returns no draft.</summary>
internal sealed class DialogueLabCopyWindow : Window
{
    internal DialogueLabCopyWindow(DialogueLabCopy initial)
    {
        string T(string key) => EditorLocalization.Get(key);
        Title = T("DialogueCopyTitle"); Width = 690; Height = 680; MinWidth = 440; MinHeight = 400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var fields = new StackPanel { Spacing = 8 };
        var intro = new TextBlock { Text = T("DialogueCopyHelp"), TextWrapping = TextWrapping.Wrap, Opacity = .85 };
        fields.Children.Add(intro);
        var proximity=new CheckBox{Name="DialogueCopyProximity",Content=T("DialogueProximityCreate"),IsChecked=initial.Proximity};
        fields.Children.Add(proximity);fields.Children.Add(new TextBlock{Text=T("DialogueProximityCreateHelp"),TextWrapping=TextWrapping.Wrap,Opacity=.8});
        var keyOptions=new[]{T("DialogueInteractionAutomatic")}.Concat(DialogueInteractionSettings.StarterKeys()).ToArray();
        var key=new ComboBox{Name="DialogueCopyInteractionKey",ItemsSource=keyOptions,SelectedIndex=initial.InteractionKey is string selected?Array.IndexOf(keyOptions,selected):0,
            HorizontalAlignment=HorizontalAlignment.Stretch};
        var keyPanel=new StackPanel{Spacing=4,IsVisible=initial.Proximity,Children={new TextBlock{Text=T("DialogueInteractionOpeningMode"),FontWeight=FontWeight.SemiBold},key}};
        fields.Children.Add(keyPanel);
        TextBox Input(string name, string label, string value, int limit, bool multiline = false)
        {
            var box = new TextBox { Name = name, Text = value, MaxLength = limit, AcceptsReturn = multiline,
                TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = multiline ? 74 : 32 };
            fields.Children.Add(new TextBlock { Text = T(label) + " · " + limit.ToString(), FontWeight = FontWeight.SemiBold });
            fields.Children.Add(box);
            return box;
        }
        var speaker = Input("DialogueCopySpeaker", "DialogueCopySpeakerLabel", initial.Speaker, DialogueLabCopy.SpeakerLimit);
        var welcome = Input("DialogueCopyWelcome", "DialogueCopyWelcomeLabel", initial.Welcome, DialogueLabCopy.LineLimit, true);
        var left = Input("DialogueCopyLeftChoice", "DialogueCopyLeftChoiceLabel", initial.LeftChoice, DialogueLabCopy.ChoiceLimit);
        var leftLine = Input("DialogueCopyLeftLine", "DialogueCopyLeftLineLabel", initial.LeftLine, DialogueLabCopy.LineLimit, true);
        var leftEnd = Input("DialogueCopyLeftEnding", "DialogueCopyLeftEndingLabel", initial.LeftEnding, DialogueLabCopy.LineLimit, true);
        var right = Input("DialogueCopyRightChoice", "DialogueCopyRightChoiceLabel", initial.RightChoice, DialogueLabCopy.ChoiceLimit);
        var rightLine = Input("DialogueCopyRightLine", "DialogueCopyRightLineLabel", initial.RightLine, DialogueLabCopy.LineLimit, true);
        var rightEnd = Input("DialogueCopyRightEnding", "DialogueCopyRightEndingLabel", initial.RightEnding, DialogueLabCopy.LineLimit, true);
        var status = new TextBlock { Name = "DialogueCopyStatus", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold };
        var reset = new Button { Name = "DialogueCopyReset", Content = T("DialogueCopyResetLabel") };
        var cancel = new Button { Name = "DialogueCopyCancel", Content = T("Cancel") };
        var create = new Button { Name = "DialogueCopyCreate", Content = T("DialogueCopyCreateLabel") };
        var footerButtons = new WrapPanel { Orientation = Orientation.Horizontal };
        foreach (var b in new[] { reset, cancel, create }) { b.Margin = new Thickness(0,0,8,4); footerButtons.Children.Add(b); }
        var footer = new StackPanel { Spacing = 6, Children = { status, footerButtons } };
        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new("*,Auto"), RowSpacing = 12 };
        grid.Children.Add(new ScrollViewer { Content = fields });
        Grid.SetRow(footer, 1); grid.Children.Add(footer); Content = grid;
        // Normalize platform line endings without changing author-visible whitespace within a line.
        string Value(TextBox box) => (box.Text ?? "").Replace("\r\n", "\n").Trim();
        DialogueLabCopy Draft() => new(Value(speaker), Value(welcome), Value(left), Value(right),
            Value(leftLine), Value(rightLine), Value(leftEnd), Value(rightEnd),proximity.IsChecked==true,
            proximity.IsChecked==true&&key.SelectedIndex>0?key.SelectedItem as string:null);
        void Validate()
        {
            create.IsEnabled = Draft().IsValid;
            status.IsVisible = !create.IsEnabled;
            status.Text = T("DialogueCopyInvalid");
        }
        foreach (var input in new[] { speaker, welcome, left, right, leftLine, rightLine, leftEnd, rightEnd })
            input.TextChanged += (_, _) => Validate();
        proximity.IsCheckedChanged+=(_,_)=>{keyPanel.IsVisible=proximity.IsChecked==true;Validate();};
        key.SelectionChanged+=(_,_)=>Validate();
        reset.Click += (_, _) =>
        {
            var sample = DialogueLabCopy.Default();
            proximity.IsChecked=sample.Proximity;key.SelectedIndex=0;speaker.Text = sample.Speaker; welcome.Text = sample.Welcome;
            left.Text = sample.LeftChoice; right.Text = sample.RightChoice;
            leftLine.Text = sample.LeftLine; rightLine.Text = sample.RightLine;
            leftEnd.Text = sample.LeftEnding; rightEnd.Text = sample.RightEnding;
            Validate();
        };
        cancel.Click += (_, _) => Close();
        create.Click += (_, _) => { var draft = Draft(); if (draft.IsValid) Close(draft); else Validate(); };
        Opened += (_, _) => speaker.Focus();
        Validate();
    }
}
