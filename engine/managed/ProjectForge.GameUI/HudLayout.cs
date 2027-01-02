using System.Text.Json.Serialization;

namespace ProjectForge.GameUI;

/// <summary>Stable screen anchors; edges use inset offsets, center uses signed offsets.</summary>
public enum HudAnchor { TopLeft, TopRight, BottomLeft, BottomRight, Center }

/// <summary>Optional presentation focus; does not change graph visibility or persistent state.</summary>
public enum HudFocusPolicy { Independent, ModalPanelMember, HideWhileModal }

/// <summary>Supported read-only integer sources, independent of graph or renderer implementation.</summary>
public enum HudValueSource { Health, Collected, Goal, GraphInt, SessionInt, PlayerSpeedPercent, PlayerMoving, Fps, FrameTime, Cpu, Memory, SystemCpu, SystemMemoryPercent, SystemMemoryUsedMiB, NvidiaGpu, NvidiaVramUsedMiB, WorstFrameTime, UpdateTime, ViewTime }

/// <summary>Optional prefix binding: GraphInt takes a local UUID; SessionInt takes a literal shared key.</summary>
public sealed record HudBinding
{
    [JsonPropertyName("source")] public required HudValueSource Source { get; init; }
    [JsonPropertyName("variable_id")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public Guid? VariableId { get; init; }
    [JsonPropertyName("session_key")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? SessionKey { get; init; }
}

/// <summary>Optional text for an exact committed integer value, without executing graph actions.</summary>
public sealed record HudStateLabel([property:JsonPropertyName("value"),JsonRequired] int Value,
    [property:JsonPropertyName("text"),JsonRequired] string Text);

/// <summary>Stable reference to the original authored quest, rather than a copied rule.</summary>
public sealed record HudQuestReference([property:JsonPropertyName("scene_id"),JsonRequired] Guid SceneId,
    [property:JsonPropertyName("entry_id"),JsonRequired] Guid EntryId,
    [property:JsonPropertyName("state_key"),JsonRequired] string StateKey);

/// <summary>Version-one text element. All sizes are logical units at 960×540.</summary>
public record HudText
{
    [JsonPropertyName("id")] public required Guid Id { get; init; }
    [JsonPropertyName("text")] public required string Text { get; init; }
    [JsonPropertyName("anchor")] public required HudAnchor Anchor { get; init; }
    [JsonPropertyName("offset_x")] public required double OffsetX { get; init; }
    [JsonPropertyName("offset_y")] public required double OffsetY { get; init; }
    [JsonPropertyName("width")] public required double Width { get; init; }
    [JsonPropertyName("height")] public required double Height { get; init; }
    [JsonPropertyName("font_size")] public required double FontSize { get; init; }
    [JsonPropertyName("color")] public required string Color { get; init; }
    [JsonPropertyName("rotation")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public double Rotation { get; init; }
    [JsonPropertyName("hidden_at_start")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool HiddenAtStart { get; init; }
    [JsonPropertyName("screen")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Screen { get; init; }
    [JsonPropertyName("focus_policy")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public HudFocusPolicy FocusPolicy { get; init; }
    [JsonPropertyName("show_key")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? ShowKey { get; init; }
    [JsonPropertyName("show_value")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int ShowValue { get; init; }
    [JsonPropertyName("binding")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HudBinding? Binding { get; init; }
    [JsonPropertyName("state_labels")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HudStateLabel[]? StateLabels { get; init; }
    [JsonPropertyName("unknown_state_label")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? UnknownStateLabel { get; init; }
    [JsonPropertyName("state_gate_key")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StateGateKey { get; init; }
    [JsonPropertyName("state_gate_label")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? StateGateLabel { get; init; }
    [JsonPropertyName("quest_reference")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HudQuestReference? QuestReference { get; init; }
}

/// <summary>Authored screen button; input routing is provided by the presentation adapter.</summary>
public sealed record HudButton : HudText
{
    [JsonPropertyName("background")] public required string Background { get; init; }
    [JsonPropertyName("disabled_at_start")] [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool DisabledAtStart { get; init; }
}

/// <summary>Read-only integer meter with a literal label, finite range and opaque colors.</summary>
public sealed record HudMeter : HudText
{
    [JsonPropertyName("min")] public required int Minimum { get; init; }
    [JsonPropertyName("max")] public required int Maximum { get; init; }
    [JsonPropertyName("fill")] public required string Fill { get; init; }
    [JsonPropertyName("background")] public required string Background { get; init; }
}

/// <summary>Project-local picture; text, font and color define the fallback caption if decoding fails.</summary>
public sealed record HudImage : HudText
{
    [JsonPropertyName("asset_path")] public required string AssetPath { get; init; }
    [JsonPropertyName("stretch")] public bool Stretch { get; init; }
    [JsonPropertyName("nine_slice"),JsonIgnore(Condition=JsonIgnoreCondition.WhenWritingNull)]
    public HudNineSlice? NineSlice { get; init; }
}

/// <summary>Authored screen HUD. Independent of editor, renderer backend and file system.</summary>
public sealed record HudDocument
{
    [JsonPropertyName("version")] public required int Version { get; init; }
    [JsonPropertyName("texts")] public required HudText[] Texts { get; init; }
    [JsonPropertyName("buttons")] public HudButton[] Buttons { get; init; } = [];
    [JsonPropertyName("meters")] public HudMeter[] Meters { get; init; } = [];
    [JsonPropertyName("images")] public HudImage[] Images { get; init; } = [];
    public static HudDocument Empty => new() { Version = 1, Texts = [] };
}

/// <summary>Renderer-neutral screen rectangle and scaled font. The renderer adapter owns drawing.</summary>
public readonly record struct HudPlacement(HudText Element, double X, double Y, double Width, double Height, double FontSize);

/// <summary>Geometry warning for the exact HUD element. Clamping can be intentional; a warning is not an error.</summary>
public readonly record struct HudSizeIssue(Guid ElementId, bool InsetsClamped, bool RotationClipped);

/// <summary>Bounded, resolution-independent layout for static authored text.</summary>
public static class HudLayout
{
    // Several authored screens share one scene; quotas cover their combined elements, including hidden ones.
    public const int MaxTexts = 64, MaxButtons = 32, MaxMeters = 16, MaxImages = 32;
    public const double ReferenceWidth = 960, ReferenceHeight = 540;

    /// <summary>Rejects malformed documents before layout, saving, or runtime activation.</summary>
    public static void Validate(HudDocument document)
    {
        if (document.Version != 1 || document.Texts is null || document.Texts.Length > MaxTexts || document.Buttons is null || document.Buttons.Length > MaxButtons || document.Meters is null || document.Meters.Length > MaxMeters || document.Images is null || document.Images.Length > MaxImages || document.Texts.Any(x => x is HudButton or HudMeter or HudImage))
            throw new InvalidDataException("HUD document version or element limit is invalid.");
        var ids = new HashSet<Guid>();
        foreach (var item in document.Texts.Concat(document.Images).Concat(document.Meters).Concat(document.Buttons))
        {
            if (item is null || item.Screen is { } screen && (screen.Length > 60 || string.IsNullOrWhiteSpace(screen)) ||
                !Enum.IsDefined(item.FocusPolicy) || item.FocusPolicy == HudFocusPolicy.ModalPanelMember && string.IsNullOrWhiteSpace(item.Screen) ||
                item.ShowKey is { } show && (show.Length is 0 or > 48 || !show.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.')) ||
                item.Id == Guid.Empty || !ids.Add(item.Id) ||
                (item.Binding is null ? string.IsNullOrWhiteSpace(item.Text) : item.Text is null || item.Text.Length > 280) || item.Text.Length > 300 ||
                !InRange(item.Rotation, -180, 180) || !Enum.IsDefined(item.Anchor) || !InRange(item.Width, 32, ReferenceWidth) ||
                !InRange(item.Height, 16, ReferenceHeight) || !InRange(item.FontSize, 10, 64) ||
                !InRange(item.OffsetX, item.Anchor == HudAnchor.Center ? -ReferenceWidth : 0, ReferenceWidth) ||
                !InRange(item.OffsetY, item.Anchor == HudAnchor.Center ? -ReferenceHeight : 0, ReferenceHeight) ||
                (!IsColor(item.Color) || (item is HudButton button && (!IsColor(button.Background) || item.Binding is not null))) ||
                (item is HudImage picture && (picture.Binding is not null || !IsAssetPath(picture.AssetPath) || picture.NineSlice is {} margins && (picture.Stretch||!margins.IsValid()))) ||
                (item is HudMeter meter && (meter.Binding is null || meter.Minimum >= meter.Maximum || !IsColor(meter.Fill) || !IsColor(meter.Background))) ||
                (item.Binding is { } binding && !IsBindingValid(binding)) || !ValidStateLabels(item))
                throw new InvalidDataException("Invalid HUD element.");
        }
    }

    /// <summary>Only plain bound text may format a finite set of exact session states.</summary>
    private static bool ValidStateLabels(HudText item)
    {
        if(item.QuestReference is {} quest&&(item.GetType()!=typeof(HudText)||quest.SceneId==Guid.Empty||quest.EntryId==Guid.Empty||
            item.Binding?.Source!=HudValueSource.SessionInt||item.Binding.SessionKey!=quest.StateKey))return false;
        if(item.StateLabels is not {} labels)return item.UnknownStateLabel is null&&item.StateGateKey is null&&item.StateGateLabel is null;
        static bool Valid(string? text)=>text is {Length:>0 and <=280}&&!string.IsNullOrWhiteSpace(text)&&
            text.All(c=>!char.IsControl(c)||c is '\n' or '\r' or '\t');
        return item.GetType()==typeof(HudText)&&item.Binding?.Source==HudValueSource.SessionInt&&
            labels.Length is >=1 and <=16&&labels.All(label=>label is not null&&Valid(label.Text)&&item.Text.Length+label.Text.Length<=300)&&
            labels.Select(label=>label.Value).Distinct().Count()==labels.Length&&
            (item.UnknownStateLabel is null||Valid(item.UnknownStateLabel)&&item.Text.Length+item.UnknownStateLabel.Length<=300)&&
            (item.StateGateKey is null?item.StateGateLabel is null:item.StateGateKey.Length is >0 and <=48&&
                item.StateGateKey.All(c=>char.IsLetterOrDigit(c)||c is '_' or '-' or '.')&&
                Valid(item.StateGateLabel)&&item.Text.Length+item.StateGateLabel!.Length<=300);
    }

    /// <summary>Checks binding shape independently of the runtime graph and session providers.</summary>
    private static bool IsBindingValid(HudBinding binding) => binding.Source switch
    {
        HudValueSource.GraphInt => binding.VariableId is Guid id && id != Guid.Empty && binding.SessionKey is null,
        HudValueSource.SessionInt => binding.VariableId is null && binding.SessionKey is { Length: > 0 and <= 48 } key &&
            key.All(c => char.IsLetterOrDigit(c) || c is '_' or '-' or '.'),
        HudValueSource.Health or HudValueSource.Collected or HudValueSource.Goal or HudValueSource.PlayerSpeedPercent or HudValueSource.PlayerMoving or
        HudValueSource.Fps or HudValueSource.FrameTime or HudValueSource.Cpu or HudValueSource.Memory or
        HudValueSource.SystemCpu or HudValueSource.SystemMemoryPercent or HudValueSource.SystemMemoryUsedMiB or
        HudValueSource.NvidiaGpu or HudValueSource.NvidiaVramUsedMiB or HudValueSource.WorstFrameTime or HudValueSource.UpdateTime or HudValueSource.ViewTime => binding.VariableId is null && binding.SessionKey is null,
        _ => false
    };

    /// <summary>Checks an authored PNG/JPEG path without accessing a file system.</summary>
    public static bool IsAssetPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 240 ||
            !path.StartsWith("Assets/Sprites/", StringComparison.Ordinal) ||
            path.Any(c => char.IsControl(c) || c is ':' or '\\' or '*' or '?' or '"' or '<' or '>' or '|') ||
            path.Split('/').Any(s => s is "" or "." or ".." || s.EndsWith('.') || s.EndsWith(' '))) return false;
        return path.EndsWith(".png", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
            path.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>Sources sampled only for authored diagnostics rather than gameplay state.</summary>
    public static bool IsDiagnosticSource(HudValueSource source) => source is
        HudValueSource.Fps or HudValueSource.FrameTime or HudValueSource.Cpu or HudValueSource.Memory or
        HudValueSource.SystemCpu or HudValueSource.SystemMemoryPercent or HudValueSource.SystemMemoryUsedMiB or
        HudValueSource.NvidiaGpu or HudValueSource.NvidiaVramUsedMiB or HudValueSource.WorstFrameTime or HudValueSource.UpdateTime or HudValueSource.ViewTime;

    /// <summary>Sources requiring optional driver telemetry for NVIDIA device 0.</summary>
    public static bool IsGpuResourceSource(HudValueSource source) => source is HudValueSource.NvidiaGpu or HudValueSource.NvidiaVramUsedMiB;

    /// <summary>Sources requiring operating-system-wide resource counters.</summary>
    public static bool IsSystemResourceSource(HudValueSource source) => source is
        HudValueSource.SystemCpu or HudValueSource.SystemMemoryPercent or HudValueSource.SystemMemoryUsedMiB;

    /// <summary>Formats the latest integer value with a literal prefix; no expression or template evaluation.</summary>
    public static string DisplayText(HudText item, int? value,int? gateValue=null) => item.Binding is null ? item.Text :
        item.Text + (item.StateGateKey is not null&&gateValue!=1 ? (gateValue==0?item.StateGateLabel:item.UnknownStateLabel)??"—" : item.StateLabels is {} labels ? (value is int state?labels.FirstOrDefault(label=>label.Value==state)?.Text:null)??item.UnknownStateLabel??"—" : value is not int number ? "—" : item.Binding.Source is HudValueSource.FrameTime or HudValueSource.WorstFrameTime or HudValueSource.UpdateTime or HudValueSource.ViewTime
            ? (number / 10.0).ToString("F1", System.Globalization.CultureInfo.InvariantCulture)
            : number.ToString(System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>Clamps the current integer to the meter's normalized range without integer overflow.</summary>
    public static double MeterFraction(HudMeter meter, int? value) => value is int number && meter.Minimum < meter.Maximum
        ? Math.Clamp(((double)number - meter.Minimum) / ((double)meter.Maximum - meter.Minimum), 0, 1) : 0;

    /// <summary>Maps a bounded authored canvas to the current viewport, preserving aspect ratio and safe bounds.</summary>
    public static HudPlacement[] Arrange(HudDocument document, double viewportWidth, double viewportHeight)
    {
        Validate(document);
        if (!InRange(viewportWidth, 1, 100000) || !InRange(viewportHeight, 1, 100000)) return [];
        double scale = Math.Min(viewportWidth / ReferenceWidth, viewportHeight / ReferenceHeight);
        return document.Texts.Concat(document.Images).Concat(document.Meters).Concat(document.Buttons).Select(item =>
        {
            double width = item.Width * scale, height = item.Height * scale;
            double offsetX = item.OffsetX * scale, offsetY = item.OffsetY * scale;
            double x = item.Anchor switch
            {
                HudAnchor.TopRight or HudAnchor.BottomRight => viewportWidth - width - offsetX,
                HudAnchor.Center => (viewportWidth - width) / 2 + offsetX,
                _ => offsetX
            };
            double y = item.Anchor switch
            {
                HudAnchor.BottomLeft or HudAnchor.BottomRight => viewportHeight - height - offsetY,
                HudAnchor.Center => (viewportHeight - height) / 2 + offsetY,
                _ => offsetY
            };
            // Allow authoring near an edge, but never let a small viewport accidentally clip the whole control.
            return new HudPlacement(item, Math.Clamp(x, 0, Math.Max(0, viewportWidth - width)),
                Math.Clamp(y, 0, Math.Max(0, viewportHeight - height)), width, height, item.FontSize * scale);
        }).ToArray();
    }

    /// <summary>Report authored insets that the runtime has clamped and rotated bounds that cross the screen.
    /// The report uses the real runtime placement; it does not change authoring or rendering.</summary>
    public static HudSizeIssue[] InspectSize(HudDocument document, double viewportWidth, double viewportHeight)
    {
        const double epsilon = 1e-6;
        double scale = Math.Min(viewportWidth / ReferenceWidth, viewportHeight / ReferenceHeight);
        var issues = new List<HudSizeIssue>();
        foreach (var placement in Arrange(document, viewportWidth, viewportHeight))
        {
            var item = placement.Element;
            double offsetX = item.Anchor switch
            {
                HudAnchor.TopRight or HudAnchor.BottomRight => viewportWidth - placement.X - placement.Width,
                HudAnchor.Center => placement.X - (viewportWidth - placement.Width) / 2,
                _ => placement.X
            };
            double offsetY = item.Anchor switch
            {
                HudAnchor.BottomLeft or HudAnchor.BottomRight => viewportHeight - placement.Y - placement.Height,
                HudAnchor.Center => placement.Y - (viewportHeight - placement.Height) / 2,
                _ => placement.Y
            };
            bool clamped = Math.Abs(offsetX - item.OffsetX * scale) > epsilon ||
                Math.Abs(offsetY - item.OffsetY * scale) > epsilon;
            double angle = item.Rotation * Math.PI / 180;
            double c = Math.Abs(Math.Cos(angle)), sin = Math.Abs(Math.Sin(angle));
            double halfWidth = (placement.Width * c + placement.Height * sin) / 2;
            double halfHeight = (placement.Width * sin + placement.Height * c) / 2;
            double centerX = placement.X + placement.Width / 2, centerY = placement.Y + placement.Height / 2;
            bool clipped = centerX - halfWidth < -epsilon || centerY - halfHeight < -epsilon ||
                centerX + halfWidth > viewportWidth + epsilon || centerY + halfHeight > viewportHeight + epsilon;
            if (clamped || clipped) issues.Add(new(item.Id, clamped, clipped));
        }
        return issues.ToArray();
    }

    /// <summary>Validates an opaque RGB color for both text and button backgrounds.</summary>
    private static bool IsColor(string color) => color is { Length: 7 } && color[0] == '#' && color[1..].All(Uri.IsHexDigit);

    /// <summary>Finite numerical constraints for consistent serialization and layout.</summary>
    private static bool InRange(double value, double minimum, double maximum) =>
        double.IsFinite(value) && value >= minimum && value <= maximum;
}
