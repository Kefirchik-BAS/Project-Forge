using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using ProjectForge.VisualLogic;

namespace ProjectForge.Editor;

internal sealed partial class GraphEditorWindow
{
    /// <summary>Open a compact workspace settings dialog without modifying the graph.</summary>
    private async Task<GraphWorkspacePreferences?> EditWorkspaceAsync()
    {
        var dialog = new Window { Title = T("GraphWorkspaceSettings"), Width = 480, Height = 610,
            MinHeight = 430, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Spacing = 8, Margin = new Thickness(14) };
        dialog.Content = new ScrollViewer { Content = body };
        var categories = new CheckBox[PaletteCategories.Length - 2];
        body.Children.Add(Label(T("GraphVisibleCategories"), true));
        for (int i = 0; i < categories.Length; i++)
        {
            categories[i] = new CheckBox { Content = T(PaletteCategories[i + 1]), IsChecked = !_workspace.HiddenCategories.Contains(i + 1) };
            body.Children.Add(categories[i]);
        }
        var favorites = _workspace.Favorites.ToHashSet(StringComparer.Ordinal);
        var layouts = _workspace.PortLayouts.ToDictionary(p => p.Key, p => p.Value.ToArray());
        var types = SceneGraphDraft.Types.Select(t => new PaletteChoice(t, T(PaletteCategories[PaletteCategory(t)]) + " · " + NodeLabel(t))).ToArray();
        var typePicker = new ComboBox { ItemsSource = types, HorizontalAlignment = HorizontalAlignment.Stretch };
        var favorite = new CheckBox { Content = T("GraphFavorite") };
        var ports = new ListBox { Height = 85 };
        var side = new ComboBox { ItemsSource = GraphWorkspacePreferences.Sides.Select(s => new PortSide(s, T("GraphSide" + s))).ToArray(),
            HorizontalAlignment = HorizontalAlignment.Stretch };
        var up = new Button { Content = "↑" };
        var down = new Button { Content = "↓" };
        var reset = new Button { Content = T("GraphResetPorts") };
        body.Children.Add(Label(T("GraphNodeType"), true)); body.Children.Add(typePicker); body.Children.Add(favorite);
        body.Children.Add(Label(T("GraphPortLayout"), true)); body.Children.Add(ports); body.Children.Add(side);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        actions.Children.Add(up); actions.Children.Add(down); actions.Children.Add(reset); body.Children.Add(actions);
        string? active = null;
        List<string> current = [];
        bool changing = false;
        void ShowPorts(int index)
        {
            changing = true;
            ports.ItemsSource = current.Select(item =>
            {
                var parts = item.Split(':');
                return new PortSide(item, PortLabel(parts[0]) + " · " + T("GraphSide" + parts[1]));
            }).ToArray();
            ports.SelectedIndex = index >= 0 && index < current.Count ? index : current.Count > 0 ? 0 : -1;
            var selected = ports.SelectedIndex;
            side.SelectedIndex = selected >= 0 ? Array.IndexOf(GraphWorkspacePreferences.Sides, current[selected].Split(':')[1]) : -1;
            side.IsEnabled = up.IsEnabled = down.IsEnabled = selected >= 0;
            changing = false;
        }
        void StorePorts()
        {
            if (active is not null) layouts[active] = current.ToArray();
        }
        typePicker.SelectionChanged += (_, _) =>
        {
            if (changing || typePicker.SelectedItem is not PaletteChoice selected) return;
            StorePorts(); active = selected.Type;
            changing = true; favorite.IsChecked = favorites.Contains(active); changing = false;
            current = (layouts.TryGetValue(active, out var saved) && GraphWorkspacePreferences.ValidLayout(active, saved)
                ? saved : new GraphWorkspacePreferences().Layout(active)).ToList();
            ShowPorts(0);
        };
        favorite.IsCheckedChanged += (_, _) =>
        {
            if (changing || active is null) return;
            if (favorite.IsChecked == true) favorites.Add(active); else favorites.Remove(active);
        };
        ports.SelectionChanged += (_, _) => { if (!changing) ShowSide(); };
        void ShowSide()
        {
            changing = true;
            int index = ports.SelectedIndex;
            side.SelectedIndex = index >= 0 && index < current.Count ? Array.IndexOf(GraphWorkspacePreferences.Sides, current[index].Split(':')[1]) : -1;
            side.IsEnabled = up.IsEnabled = down.IsEnabled = index >= 0;
            changing = false;
        }
        side.SelectionChanged += (_, _) =>
        {
            int index = ports.SelectedIndex;
            if (changing || index < 0 || index >= current.Count || side.SelectedItem is not PortSide chosen) return;
            current[index] = current[index].Split(':')[0] + ":" + chosen.Key;
            StorePorts(); ShowPorts(index);
        };
        void Move(int delta)
        {
            int index = ports.SelectedIndex, next = index + delta;
            if (index < 0 || next < 0 || next >= current.Count) return;
            (current[index], current[next]) = (current[next], current[index]);
            StorePorts(); ShowPorts(next);
        }
        up.Click += (_, _) => Move(-1); down.Click += (_, _) => Move(1);
        reset.Click += (_, _) =>
        {
            if (active is null) return;
            layouts.Remove(active); current = new GraphWorkspacePreferences().Layout(active).ToList(); ShowPorts(0);
        };
        var save = new Button { Content = T("ButtonSave"), HorizontalAlignment = HorizontalAlignment.Right };
        save.Click += (_, _) =>
        {
            dialog.Close(new GraphWorkspacePreferences
            {
                HiddenCategories = Enumerable.Range(1, categories.Length).Where(i => categories[i - 1].IsChecked != true).ToArray(),
                Favorites = favorites.OrderBy(x => x, StringComparer.Ordinal).ToArray(), PortLayouts = layouts
            });
        };
        body.Children.Add(save);
        typePicker.SelectedIndex = Math.Max(0, Array.FindIndex(types, t => t.Type == (_selected is Guid id ? _draft.Find(id)?.NodeTypeId : null)));
        return await dialog.ShowDialog<GraphWorkspacePreferences?>(this);
    }

    private sealed record PortSide(string Key, string Label)
    {
        public override string ToString() => Label;
    }

    /// <summary>Collect parameters for an editable recipe before inserting any nodes.</summary>
    private async Task<(int Index, string Message, string Variable, int Threshold)?> SelectRecipeAsync()
    {
        var dialog = new Window { Title = T("GraphRecipes"), Width = 420, Height = 390,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var body = new StackPanel { Margin = new Thickness(14), Spacing = 8 };
        dialog.Content = body;
        var picker = new ComboBox { ItemsSource = new[] { T("GraphRecipeKey"), T("GraphRecipeTimer"), T("GraphRecipeCounter") },
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var message = new TextBox { Text = T("GraphDefaultMessage"), MaxLength = 280 };
        var variable = new TextBox { Text = T("GraphCounter"), MaxLength = 80 };
        var threshold = new TextBox { Text = "3" };
        var counter = new StackPanel { Spacing = 4 };
        counter.Children.Add(Label(T("GraphVariableName"))); counter.Children.Add(variable);
        counter.Children.Add(Label(T("GraphRecipeThreshold"))); counter.Children.Add(threshold);
        counter.IsVisible = false;
        picker.SelectionChanged += (_, _) => counter.IsVisible = picker.SelectedIndex == 2;
        var error = Label(""); error.TextWrapping = Avalonia.Media.TextWrapping.Wrap;
        var insert = new Button { Content = T("GraphAddNode"), HorizontalAlignment = HorizontalAlignment.Right };
        insert.Click += (_, _) =>
        {
            string msg = message.Text?.Trim() ?? "", name = variable.Text?.Trim() ?? "";
            if (msg.Length == 0 || (picker.SelectedIndex == 2 && (name.Length == 0 ||
                !int.TryParse(threshold.Text, out int limit) || limit is < 1 or > 1000000)))
            { error.Text = T("GraphRecipeInvalid"); return; }
            int.TryParse(threshold.Text, out int value);
            dialog.Close(((int, string, string, int)?)(picker.SelectedIndex, msg, name, picker.SelectedIndex == 2 ? value : 1));
        };
        body.Children.Add(picker); body.Children.Add(Label(T("GraphMessage"))); body.Children.Add(message);
        body.Children.Add(counter); body.Children.Add(error); body.Children.Add(insert);
        return await dialog.ShowDialog<(int, string, string, int)?>(this);
    }
}
