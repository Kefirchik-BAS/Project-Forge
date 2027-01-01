using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Read-only projection of the authored 2D mechanics supported by the catalog, not preset provenance or live runtime state.</summary>
internal sealed record MechanicOverviewRow(string Title, string Detail, string? PresetId = null, string? ActionId = null)
{
    internal string? NavigationId => PresetId ?? ActionId;
}

internal static class MechanicOverview
{
    // An authored emitter has no reliable preset provenance: edit its actual settings, not a presumed template.
    internal const string EditParticlesAction = "edit:authored-particles";
    internal const string IncomingJointsAction = "browse:incoming-joints";
    private static string T(string key) => EditorLocalization.Get(key);
    private static string F(string key, params object[] values) => EditorLocalization.Format(key, values);
    private static string Number(double value) => value.ToString("G", CultureInfo.CurrentCulture);

    /// <summary>List each configured component once, preserving custom values; never import, replace or apply anything.</summary>
    internal static MechanicOverviewRow[] Describe(ForgeSceneManifest scene, ForgeSceneEntity entity)
    {
        var rows = new List<MechanicOverviewRow>(6);
        void Add(string title, string detail, string? presetId = null) => rows.Add(new(T(title), detail, presetId));
        var player = ScenePlayer.Read(scene);
        if (player.Id == entity.Id) Add("PresetPlayer", F("PresetOverviewSpeed", Number(player.Speed)), "Player");
        if (SceneBox2D.Read(entity) is { } box)
        {
            string? playerBodyPreset = player.Id == entity.Id ? MechanicPreset.PlayerBodyPresetFor(box) : null;
            string title = box.IsTrigger ? "PresetOverviewTrigger" : box.Platformer ? "PresetOverviewPlatformBody" :
                playerBodyPreset == "TopDownPlayer" ? "PresetOverviewTopDownBody" :
                box.Dynamic ? "PresetDynamicBody" : box.OneWay ? "PresetOneWayPlatform" :
                box.Moving ? "PresetOverviewMoving" : "PresetSolidCollider";
            var details = new List<string> { F("PresetOverviewShape", Number(box.Width), Number(box.Height),
                T(box.Mask is null ? "PresetOverviewRectangle" : "PresetOverviewMask")) };
            if (box.IsTrigger)
            {
                string[] actions = ["ZoneLog", "ZonePickup", "ZoneDanger", "ZoneFinish", "ZoneDamage", "ZoneHeal", "ZoneCheckpoint", "ZonePortal"];
                details.Add(T(actions[box.TriggerAction]));
                if (box.TriggerAction is 4 or 5) details.Add(F("PresetOverviewHealth", box.TriggerAmount));
                if (box.TriggerAction == 7 && box.TargetScene is Guid target)
                    details.Add(F("PresetOverviewPortal", target.ToString("D")));
            }
            if (box.Platformer) details.Add(F("PresetOverviewJump", Number(box.JumpSpeed)));
            if (box.Moving) details.Add(F("PresetOverviewTravel", Number(box.TravelX), Number(box.TravelY), Number(box.TravelSeconds)));
            // Health and portal actions retain their specialized navigation; other rectangular triggers expose bounds.
            Add(title, string.Join(" · ", details), box.IsTrigger ? box.TriggerAction switch
            { 4 => "Damage", 5 => "Heal", 7 => "Portal", _ => MechanicPreset.RectangularTrigger(box) ? "TriggerBounds" : null } : player.Id == entity.Id ? playerBodyPreset : MechanicPreset.PhysicsPresetFor(box));
        }
        if(SceneTriggerZone2D.Read(entity) is {} zone)
            Add("TriggerZoneHeading",F("PresetOverviewShape",Number(zone.Width),Number(zone.Height),T("PresetOverviewRectangle")),"TriggerBounds");
        if (SceneDistanceJoint2D.Read(entity) is { } joint)
        {
            string targetName = scene.Entities.FirstOrDefault(e => e.Id == joint.Target)?.Name ?? joint.Target.ToString("D");
            string detail = F("PresetOverviewJoint", targetName, joint.Target.ToString("D"), Number(joint.Length));
            if (joint.Spring) detail += " · " + F("PresetOverviewJointSpring", Number(joint.Hertz), Number(joint.Damping));
            Add(joint.Spring ? "PresetSpringJoint" : "PresetDistanceJoint", detail, joint.Spring ? "SpringJoint" : "DistanceJoint");
        }
        if (SceneDecorBehaviour.Read(entity) is { Mode: "session_rotate" } session)
            Add("DecorSessionRotate", F("DecorSessionOverview", session.SpeedKey, session.AngleKey));
        else if (SceneDecorBehaviour.Read(entity) is { } decor)
        {
            var preset = MechanicPreset.All.Single(p => decor.Mode == "tile_route"
                ? p.Id == (decor.RoundTrip ? "TilePatrol" : "TileRoute") : p.DecorMode == decor.Mode);
            string detail = F("PresetOverviewParameter", T(preset.Primary!.Label), Number(decor.Rate));
            if (decor.Mode == "tile_route")
                detail += " · " + F("PresetOverviewRouteGoal", decor.TargetCellX, decor.TargetCellY, decor.Padding);
            else if(decor.Mode=="encounter"&&EncounterPatrolRoute.TryParse(decor.Route,out var patrolPoints)&&patrolPoints.Length>0)
                detail+=" · "+F("DecorRouteSummary",patrolPoints.Length,T(decor.RoutePingPong?"DecorRoutePingPong":"DecorRouteLoop"));
            else if (preset.Secondary is { } secondary)
                detail += " · " + F("PresetOverviewParameter", T(secondary.Label), Number(decor.Amplitude));
            if(decor.Mode=="encounter")
                detail+=" · "+F("DecorEncounterOverview",Number(decor.ApproachSpeed),Number(decor.DetectionRadius),Number(decor.StopDistance),
                    decor.ActivationKey==""?T("HudPanelNone"):decor.ActivationKey,decor.StateKey==""?T("HudPanelNone"):decor.StateKey);
            rows.Add(new(preset.Title, detail, preset.Id));
        }
        var camera = SceneCamera.Read(scene);
        if (camera.Target == entity.Id)
            Add("PresetFollowCamera", F("PresetOverviewCamera", Number(camera.Zoom * 100), Number(camera.Profile.HalfLife)), "FollowCamera");
        if (SceneLighting2D.Read(entity) is { } light)
            Add(light.ConeDegrees == 360 ? "PresetPointLight" : "PresetConeLight",
                F("PresetOverviewLight", light.Radius, light.Intensity, light.ConeDegrees, light.Rgb.ToString("X6")),
                light.ConeDegrees == 360 ? "PointLight" : "ConeLight");
        if (SceneParticleEmitter.Read(entity) is { } particles)
            rows.Add(new(T("PresetOverviewParticles"), F("PresetOverviewParticleValues", particles.Rate,
                particles.LifetimeTicks, particles.Size), ActionId: EditParticlesAction));
        return rows.ToArray();
    }
}

/// <summary>Inspect the exact captured object settings; closing the dialog cannot make a scene edit.</summary>
internal sealed class MechanicOverviewWindow : Window
{
    internal MechanicOverviewWindow(ForgeSceneEntity entity, IReadOnlyList<MechanicOverviewRow> rows,
        IReadOnlySet<string> allowedActions, string? currentPreset, bool dirtyDraft, int incomingJoints = 0)
    {
        Title = EditorLocalization.Get("PresetOverviewTitle");
        Width=820;Height=570;MinWidth=600;MinHeight=400;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(12), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 8 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new TextBlock { Text = entity.Name+" · "+entity.Id.ToString("D"), FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Get(entity.Enabled ? "PresetOverviewHint" : "PresetOverviewDisabled"), TextWrapping = TextWrapping.Wrap });
        // This only permits navigation away from the editor draft; the selected scene is never written here.
        var consent = new CheckBox { Name = "MechanicOverviewDiscardDraft", IsVisible = dirtyDraft &&
            rows.Any(row => row.NavigationId is { } id && id != currentPreset && allowedActions.Contains(id)),
            Content = new TextBlock { Text = EditorLocalization.Get("PresetOverviewDiscardDraft"), TextWrapping = TextWrapping.Wrap } };
        bool hasPreset = rows.Any(row => row.PresetId is { } id && allowedActions.Contains(id));
        bool canEditParticles = allowedActions.Contains(MechanicOverview.EditParticlesAction);
        if (hasPreset || canEditParticles)
            intro.Children.Add(new TextBlock { Text = EditorLocalization.Get(hasPreset
                    ? canEditParticles ? "PresetOverviewCombinedHelp" : "PresetOverviewNavigateHelp" : "PresetOverviewEditParticlesHelp"),
                TextWrapping = TextWrapping.Wrap, Opacity = .85 });
        intro.Children.Add(consent);
        grid.Children.Add(StudioAssetCatalog.Surface(intro));
        var list = new StackPanel { Name = "MechanicOverviewRows", Spacing = 7 };
        var search=new TextBox{Name="MechanicOverviewSearch",PlaceholderText=EditorLocalization.Get("MechanicOverviewSearch"),MaxLength=128};
        var availableOnly=new CheckBox{Name="MechanicOverviewAvailableOnly",Content=EditorLocalization.Get("MechanicOverviewAvailableOnly")};
        var count=new TextBlock{Name="MechanicOverviewCount",FontSize=11,Opacity=.8};
        var cards=new List<(Control Card,MechanicOverviewRow Row)>();
        var links = new List<(Button Button, string Preset)>();
        bool CanNavigate(string id) => allowedActions.Contains(id) && (!dirtyDraft || id == currentPreset || consent.IsChecked == true);
        consent.IsCheckedChanged += (_, _) =>
        {
            foreach (var link in links) link.Button.IsEnabled = CanNavigate(link.Preset);
        };
        if (rows.Count == 0) list.Children.Add(new TextBlock { Text = EditorLocalization.Get("PresetOverviewEmpty"), TextWrapping = TextWrapping.Wrap });
        foreach (var row in rows)
        {
            var card = new StackPanel { Spacing = 4 };
            card.Children.Add(new TextBlock { Name = "MechanicOverviewRowTitle", Text = row.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            card.Children.Add(new TextBlock { Name = "MechanicOverviewRowDetail", Text = row.Detail, Opacity = .85, TextWrapping = TextWrapping.Wrap });
            if (row.NavigationId is { } id && allowedActions.Contains(id))
            {
                var line = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 10 };
                line.Children.Add(card);
                bool directEdit = row.ActionId is not null;
                var link = new Button { Name = directEdit ? "MechanicOverviewEditParticles" : "MechanicOverviewNavigate", Tag = id,
                    Content = EditorLocalization.Get(directEdit ? "PresetOverviewEditParticles" : "PresetOverviewNavigate"), IsEnabled = CanNavigate(id),
                    VerticalAlignment = VerticalAlignment.Center };
                Avalonia.Automation.AutomationProperties.SetName(link, EditorLocalization.Format(directEdit ? "PresetOverviewEditParticlesName" : "PresetOverviewNavigateName", row.Title));
                link.Click += (_, _) => { if (CanNavigate(id)) Close(id); };
                Grid.SetColumn(link, 1); line.Children.Add(link);var surface=StudioAssetCatalog.Surface(line);list.Children.Add(surface);cards.Add((surface,row));
                links.Add((link, id));
            }
            else{var surface=StudioAssetCatalog.Surface(card);list.Children.Add(surface);cards.Add((surface,row));}
        }
        if (incomingJoints > 0)
        {
            var browse = new Button { Name = "MechanicOverviewIncomingJoints",
                Content = EditorLocalization.Format("PresetIncomingJointButton", incomingJoints),
                HorizontalAlignment = HorizontalAlignment.Left };
            ToolTip.SetTip(browse, EditorLocalization.Get("PresetIncomingJointHint"));
            browse.Click += (_, _) => Close(MechanicOverview.IncomingJointsAction);
            list.Children.Add(browse);
        }
        var filter=new StackPanel{Spacing=5,Children={search,availableOnly,count}};
        var listing=new Grid{RowDefinitions=new("Auto,*"),RowSpacing=6,Children={filter}};
        var scroll=new ScrollViewer{Content=list};
        Grid.SetRow(scroll,1);listing.Children.Add(scroll);
        Grid.SetRow(listing,1);grid.Children.Add(listing);
        /// <summary>Filter the captured actual mechanics without changing the editable object or consent.</summary>
        void Refresh()
        {
            string query=search.Text?.Trim()??"";
            foreach(var (card,row) in cards)
                card.IsVisible=(availableOnly.IsChecked!=true||row.NavigationId is {} id&&allowedActions.Contains(id))&&
                    (row.Title.Contains(query,StringComparison.OrdinalIgnoreCase)||row.Detail.Contains(query,StringComparison.OrdinalIgnoreCase));
            count.Text=EditorLocalization.Format("MechanicOverviewCount",cards.Count(x=>x.Card.IsVisible),rows.Count);
        }
        search.TextChanged+=(_,_)=>Refresh();
        availableOnly.IsCheckedChanged+=(_,_)=>Refresh();Refresh();
        var close = new Button { Name = "MechanicOverviewClose", Content = EditorLocalization.Get("PresetOverviewClose"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        Grid.SetRow(close, 2); grid.Children.Add(close);
        Content = grid;
    }
}
