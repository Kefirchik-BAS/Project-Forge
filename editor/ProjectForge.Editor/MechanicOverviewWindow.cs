using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using System.Globalization;

namespace ProjectForge.Editor;

/// <summary>Read-only projection of the authored 2D mechanics supported by the catalog, not preset provenance or live runtime state.</summary>
internal sealed record MechanicOverviewRow(string Title, string Detail);

internal static class MechanicOverview
{
    private static string T(string key) => EditorLocalization.Get(key);
    private static string F(string key, params object[] values) => EditorLocalization.Format(key, values);
    private static string Number(double value) => value.ToString("G", CultureInfo.CurrentCulture);

    /// <summary>List each configured component once, preserving custom values; never import, replace or apply anything.</summary>
    internal static MechanicOverviewRow[] Describe(ForgeSceneManifest scene, ForgeSceneEntity entity)
    {
        var rows = new List<MechanicOverviewRow>(6);
        void Add(string title, string detail) => rows.Add(new(T(title), detail));
        var player = ScenePlayer.Read(scene);
        if (player.Id == entity.Id) Add("PresetPlayer", F("PresetOverviewSpeed", Number(player.Speed)));
        if (SceneBox2D.Read(entity) is { } box)
        {
            string title = box.IsTrigger ? "PresetOverviewTrigger" : box.Platformer ? "PresetOverviewPlatformBody" :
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
            Add(title, string.Join(" · ", details));
        }
        if (SceneDecorBehaviour.Read(entity) is { } decor)
        {
            var preset = MechanicPreset.All.Single(p => decor.Mode == "tile_route"
                ? p.Id == (decor.RoundTrip ? "TilePatrol" : "TileRoute") : p.DecorMode == decor.Mode);
            string detail = F("PresetOverviewParameter", T(preset.Primary!.Label), Number(decor.Rate));
            if (decor.Mode == "tile_route")
                detail += " · " + F("PresetOverviewRouteGoal", decor.TargetCellX, decor.TargetCellY, decor.Padding);
            else if (preset.Secondary is { } secondary)
                detail += " · " + F("PresetOverviewParameter", T(secondary.Label), Number(decor.Amplitude));
            rows.Add(new(preset.Title, detail));
        }
        var camera = SceneCamera.Read(scene);
        if (camera.Target == entity.Id)
            Add("PresetFollowCamera", F("PresetOverviewCamera", Number(camera.Zoom * 100), Number(camera.Profile.HalfLife)));
        if (SceneLighting2D.Read(entity) is { } light)
            Add(light.ConeDegrees == 360 ? "PresetPointLight" : "PresetConeLight",
                F("PresetOverviewLight", light.Radius, light.Intensity, light.ConeDegrees, light.Rgb.ToString("X6")));
        if (SceneParticleEmitter.Read(entity) is { } particles)
            Add("PresetOverviewParticles", F("PresetOverviewParticleValues", particles.Rate, particles.LifetimeTicks, particles.Size));
        return rows.ToArray();
    }
}

/// <summary>Inspect the exact captured object settings; closing the dialog cannot make a scene edit.</summary>
internal sealed class MechanicOverviewWindow : Window
{
    internal MechanicOverviewWindow(ForgeSceneEntity entity, IReadOnlyList<MechanicOverviewRow> rows)
    {
        Title = EditorLocalization.Get("PresetOverviewTitle");
        Width = 590; Height = 470; MinWidth = 390; MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), RowDefinitions = new RowDefinitions("Auto,*,Auto"), RowSpacing = 10 };
        var intro = new StackPanel { Spacing = 5 };
        intro.Children.Add(new TextBlock { Text = entity.Name, FontSize = 20, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
        intro.Children.Add(new TextBlock { Text = EditorLocalization.Get(entity.Enabled ? "PresetOverviewHint" : "PresetOverviewDisabled"), TextWrapping = TextWrapping.Wrap });
        grid.Children.Add(intro);
        var list = new StackPanel { Name = "MechanicOverviewRows", Spacing = 12 };
        if (rows.Count == 0) list.Children.Add(new TextBlock { Text = EditorLocalization.Get("PresetOverviewEmpty"), TextWrapping = TextWrapping.Wrap });
        foreach (var row in rows)
        {
            var card = new StackPanel { Spacing = 4 };
            card.Children.Add(new TextBlock { Name = "MechanicOverviewRowTitle", Text = row.Title, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap });
            card.Children.Add(new TextBlock { Name = "MechanicOverviewRowDetail", Text = row.Detail, Opacity = .85, TextWrapping = TextWrapping.Wrap });
            list.Children.Add(card);
        }
        var scroll = new ScrollViewer { Content = list };
        Grid.SetRow(scroll, 1); grid.Children.Add(scroll);
        var close = new Button { Name = "MechanicOverviewClose", Content = EditorLocalization.Get("PresetOverviewClose"), HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => Close();
        Grid.SetRow(close, 2); grid.Children.Add(close);
        Content = grid;
    }
}
