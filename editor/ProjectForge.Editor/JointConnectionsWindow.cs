using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>One incoming authored constraint, owned by a different object of the same captured scene.</summary>
internal sealed record IncomingJointConnection(Guid Owner, string OwnerName, bool Enabled, SceneDistanceJoint2D Joint)
{
    internal string KindKey => Joint.Spring ? "PresetSpringJoint" : "PresetDistanceJoint";
    internal string Title => OwnerName + " · " + Owner.ToString("N")[..8];
    /// <summary>Search exact identities, names and the joint kind in either editor language.</summary>
    internal bool Matches(string query) => OwnerName.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Owner.ToString("D").Contains(query, StringComparison.OrdinalIgnoreCase) ||
        Owner.ToString("N").Contains(query, StringComparison.OrdinalIgnoreCase) ||
        EditorLocalization.DialogContains(KindKey, query);

    /// <summary>Capture owners only once; disabled bodies remain visible as authored dependencies.</summary>
    internal static IncomingJointConnection[] Capture(ForgeSceneManifest scene, Guid target) =>
        scene.Entities.Where(e => e.Id != target)
            .Select(e => (Entity:e, Joint:SceneDistanceJoint2D.Read(e)))
            .Where(item => item.Joint is { } joint && joint.Target == target)
            .Select(item => new IncomingJointConnection(item.Entity.Id, item.Entity.Name, item.Entity.Enabled, item.Joint!.Value))
            .OrderBy(item => item.OwnerName, StringComparer.CurrentCultureIgnoreCase).ThenBy(item => item.Owner)
            .ToArray();
}

/// <summary>Browse incoming links without changing the catalog or scene. Explicit selection returns an owner UUID only.</summary>
internal sealed class JointConnectionsWindow : Window
{
    internal const int VisibleLimit = 256;
    private static string T(string key) => EditorLocalization.Get(key);
    private static string F(string key, params object[] values) => EditorLocalization.Format(key, values);
    private static string Number(double value) => value.ToString("G", CultureInfo.CurrentCulture);

    internal JointConnectionsWindow(ForgeSceneEntity target, IReadOnlyList<IncomingJointConnection> connections, bool dirtyDraft)
    {
        Title = T("PresetIncomingJointTitle"); Width = 860; Height = 565; MinWidth = 620; MinHeight = 420;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var search = new TextBox { Name = "JointConnectionSearch", PlaceholderText = T("PresetIncomingJointSearch"), MaxLength = 100 };
        var count = new TextBlock { Name = "JointConnectionCount", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        var consent = new CheckBox { Name = "JointConnectionDiscardDraft", IsVisible = dirtyDraft,
            Content = new TextBlock { Text = T("PresetIncomingJointDiscard"), TextWrapping = TextWrapping.Wrap } };
        var header = new StackPanel { Spacing = 6, Children =
        {
            new TextBlock { Text = target.Name, FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
            new TextBlock { Text = T("PresetIncomingJointHint"), TextWrapping = TextWrapping.Wrap }
        }};
        var rows = new ListBox { Name = "JointConnectionRows" };
        rows.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<IncomingJointConnection>((row, _) =>
            new StackPanel { Spacing = 3, Children =
            {
                new TextBlock { Text = row?.Title ?? "", FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap },
                new TextBlock { Text = row is null ? "" : T(row.KindKey) + (!row.Enabled ? " · " + T("JointDisabled") : ""),
                    Opacity = .8, TextWrapping = TextWrapping.Wrap }
            }});
        var detail = new TextBox { Name = "JointConnectionDetail", IsReadOnly = true, AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,MinHeight=200 };
        var selectedTitle=new TextBlock{Name="StudioJointConnectionSelected",FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
        var select = new Button { Name = "JointConnectionSelect", Content = T("PresetIncomingJointSelect"), IsEnabled = false };
        select.Classes.Add("primary");
        var close = new Button { Name = "JointConnectionClose", Content = T("PresetOverviewClose"),IsCancel=true };
        var actions = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
            Spacing = 8, Children = { close, select } };
        var footer = new StackPanel{Spacing=8,Children={consent,actions}};
        Content=StudioAssetCatalog.Build(this,Title,header,search,search,rows,count,selectedTitle,detail,footer,"StudioJointConnections");

        /// <summary>Only a selected, still filtered owner and explicit discard consent may leave the catalog.</summary>
        bool CanSelect() => rows.SelectedItem is IncomingJointConnection row && rows.Items.Contains(row) &&
            connections.Any(connection => connection.Owner == row.Owner) && (!dirtyDraft || consent.IsChecked == true);

        /// <summary>Display full UUID and authored settings; the runtime may suspend a link if either endpoint is disabled.</summary>
        void ShowSelection()
        {
            select.IsEnabled = CanSelect();
            if (rows.SelectedItem is not IncomingJointConnection row)
            { selectedTitle.Text=T("StudioJointConnectionChoose");detail.Text = ""; return; }
            selectedTitle.Text=row.OwnerName+" → "+target.Name;
            var joint = row.Joint;
            detail.Text = row.OwnerName + "\n" + row.Owner.ToString("D") + "\n\n" + T(row.KindKey) + "\n" +
                F("PresetIncomingJointLength", Number(joint.Length)) + "\n" +
                F("PresetIncomingJointAnchors", Number(joint.AnchorX), Number(joint.AnchorY),
                    Number(joint.TargetAnchorX), Number(joint.TargetAnchorY)) + "\n" +
                (joint.Spring ? F("PresetOverviewJointSpring", Number(joint.Hertz), Number(joint.Damping)) + "\n" : "") +
                T(joint.CollideConnected ? "JointCollide" : "PresetIncomingJointNoCollision") +
                (!row.Enabled || !target.Enabled ? "\n" + T("PresetIncomingJointDisabled") : "");
        }

        /// <summary>Filter all captured owners, materialize only a bounded result, and never select an owner automatically.</summary>
        void Filter()
        {
            Guid? previous = (rows.SelectedItem as IncomingJointConnection)?.Owner;
            string query = search.Text?.Trim() ?? "";
            var matches = connections.Where(row => row.Matches(query)).ToArray();
            var shown = matches.Take(VisibleLimit).ToArray();
            rows.ItemsSource = shown;
            rows.SelectedItem = shown.FirstOrDefault(row => row.Owner == previous);
            count.Text = F("PresetIncomingJointCount", shown.Length, matches.Length, connections.Count) +
                (shown.Length < matches.Length ? " · " + T("DependencyRefine") : "");
            ShowSelection();
        }
        search.TextChanged += (_, _) => Filter();
        rows.SelectionChanged += (_, _) => ShowSelection();
        consent.IsCheckedChanged += (_, _) => ShowSelection();
        select.Click += (_, _) => { if (CanSelect() && rows.SelectedItem is IncomingJointConnection row) Close(row.Owner); };
        close.Click += (_, _) => Close();
        Opened += (_, _) => search.Focus();
        Filter();
    }
}
