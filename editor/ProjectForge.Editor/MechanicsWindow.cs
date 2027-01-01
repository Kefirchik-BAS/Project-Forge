using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input;
using Avalonia.Media;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Catalog entries map to implemented scene components and bounded particle settings.</summary>
internal sealed record MechanicPreset(string Id, string Category, string Kind, double Value = 0, double Extra = 0,
    ParticleEmitterSettings? Particles = null)
{
    internal static readonly MechanicPreset[] All =
    [
        new("Player", "Gameplay", "player", 180),
        new("TopDownPlayer", "Gameplay", "playerbody", 180, 40),
        new("PlatformPlayer", "Gameplay", "playerbody", 180, 6),
        new("Pickup", "Gameplay", "trigger", 1),
        new("Loot", "Gameplay", "scripttrigger", 1),
        new("PersistentPickup", "Gameplay", "scripttrigger", 0),
        new("Level", "Gameplay", "scripttrigger", 0),
        new("Interact", "Gameplay", "scripttrigger", 0),
        new("TriggerBounds", "Gameplay", "triggerbounds", 64, 48),
        new("Damage", "Gameplay", "trigger", 4, 25),
        new("Heal", "Gameplay", "trigger", 5, 25),
        new("Checkpoint", "Gameplay", "trigger", 6),
        new("Finish", "Gameplay", "trigger", 3),
        new("ObjectiveGate", "Gameplay", "scripttrigger", 0),
        new("CompositeGate", "Gameplay", "scripttrigger", 0),
        new("QuestTurnIn", "Gameplay", "scripttrigger", 0),
        new("RepeatableExchange", "Gameplay", "scripttrigger", 0),
        new("TwoResourceCrafting", "Gameplay", "scripttrigger", 0),
        new("StorageTransfer", "Gameplay", "scripttrigger", 0),
        new("SharedSwitch", "Gameplay", "scripttrigger", 0),
        new("ProgressZone", "Gameplay", "scripttrigger", 0),
        new("TimedActivation", "Gameplay", "scripttrigger", 0),
        new("StagedConversation", "Gameplay", "scripttrigger", 0),
        new("BranchConversation", "Gameplay", "scripttrigger", 0),
        new("ChoicePortal", "Gameplay", "scripttrigger", 0),
        new("LockedPortal", "Gameplay", "scripttrigger", 0),
        new("Portal", "Gameplay", "portal", 7),
        new("Rotate", "Behaviour", "decor", 90),
        new("Bob", "Behaviour", "decor", 1, 24),
        new("Orbit", "Behaviour", "decor", 90, 100),
        new("Move", "Behaviour", "decor", 90),
        new("Patrol", "Behaviour", "decor", 70, 120),
        new("Chase", "Behaviour", "decor", 90, 180),
        new("Encounter", "Behaviour", "decor", 70, 120),
        new("TileRoute", "Behaviour", "route", 90, 8),
        new("TilePatrol", "Behaviour", "route", 90, 8),
        new("SolidCollider", "Physics", "physics", 64, 48),
        new("DynamicBody", "Physics", "physics", 48, 48),
        new("OneWayPlatform", "Physics", "physics", 120, 18),
        new("MovingPlatformX", "Physics", "physics", 120, 2),
        new("MovingPlatformY", "Physics", "physics", -80, 2),
        new("DistanceJoint", "Physics", "joint"),
        new("SpringJoint", "Physics", "joint"),
        new("FollowCamera", "View", "camera", 100, .25),
        new("PointLight", "View", "light", 180, 90),
        new("ConeLight", "View", "light", 240, 90),
        new("Fire", "Particles", "particles", Particles: new(75, 55, 75, -90, 45, -35, 7, 0xFFB32C, 2, 0xA72B13, ParticleShape.Circle)),
        new("Smoke", "Particles", "particles", Particles: new(22, 140, 35, -90, 55, -15, 13, 0x888C94, 24, 0x424651, ParticleShape.Circle)),
        new("Sparks", "Particles", "particles", Particles: new(0, 40, 260, -90, 160, 340, 4, 0xFFF19B, 1, 0xF86D22, ParticleShape.Diamond)),
        new("Magic", "Particles", "particles", Particles: new(42, 85, 65, -90, 180, -40, 6, 0xB979FF, 2, 0x4EC9FF, ParticleShape.Diamond))
    ];

    internal string Title => EditorLocalization.Get("Preset" + Id);
    internal string DescriptionKey => "PresetDetail" + Id;
    internal string? DecorMode => Id switch
    {
        "Rotate" => "rotate", "Bob" => "bob", "Orbit" => "orbit", "Move" => "input_move",
        "Patrol" => "patrol", "Chase" => "chase", "Encounter" => "encounter", _ => null
    };

    /// <summary>Build a ready behaviour while preserving advanced settings of an existing matching encounter.</summary>
    internal SceneDecorBehaviour CreateDecoration(double value,double extra,SceneDecorBehaviour? previous=null)
    {
        var settings=new SceneDecorBehaviour(DecorMode??throw new InvalidOperationException(),value,extra);
        if(settings.Mode=="encounter")
            settings=previous is {Mode:"encounter"} encounter?encounter with{Rate=value,Amplitude=extra}:
                settings with{ApproachSpeed=100,DetectionRadius=180,StopDistance=24};
        return settings;
    }

    // The catalog exposes the same ranges enforced by scene/runtime contracts, with units in the labels.
    internal MechanicParameter? Primary => Id switch
    {
        "Player" or "TopDownPlayer" or "PlatformPlayer" => new("PresetPlayerSpeed", 1, 10000),
        "FollowCamera" => new("PresetCameraZoom", 15, 400),
        "PointLight" or "ConeLight" => new("PresetLightRadius", 16, 2000, true),
        "Damage" or "Heal" => new("PresetAmount", 1, 100, true),
        "Rotate" or "Orbit" => new("PresetDegrees", -720, 720),
        "Bob" => new("PresetFrequency", .1, 5),
        "Move" or "Patrol" or "Chase" or "Encounter" or "TileRoute" or "TilePatrol" => new("PresetMoveSpeed", 1, 1000),
        "SolidCollider" or "DynamicBody" or "OneWayPlatform" or "TriggerBounds" => new("PresetColliderWidth", .1, 20000),
        "MovingPlatformX" => new("PresetTravelX", -10000, 10000),
        "MovingPlatformY" => new("PresetTravelY", -10000, 10000),
        _ => null
    };
    internal MechanicParameter? Secondary => Id switch
    {
        "Bob" => new("PresetAmplitude", 1, 500),
        "TopDownPlayer" => new("PresetPlayerBodySize", .1, 20000),
        "PlatformPlayer" => new("PresetJumpSpeed", .1, 30),
        "FollowCamera" => new("PresetCameraHalfLife", 0, 5),
        "PointLight" or "ConeLight" => new("PresetLightIntensity", 0, 100, true),
        "Orbit" => new("PresetRadius", 1, 500),
        "Patrol" or "Encounter" => new("PresetPatrolDistance", 1, 500),
        "Chase" => new("PresetDetectionRadius", 1, 500),
        "TileRoute" or "TilePatrol" => new("DecorTileRoutePaddingLabel", 0, 16, true),
        "SolidCollider" or "DynamicBody" or "OneWayPlatform" or "TriggerBounds" => new("PresetColliderHeight", .1, 20000),
        "MovingPlatformX" or "MovingPlatformY" => new("PresetTravelSeconds", .1, 600),
        _ => null
    };

    /// <summary>Returns current settings for the same authored mechanic; other choices retain their safe defaults.</summary>
    internal (double Value, double Extra, bool Existing) Initial(ForgeSceneManifest? scene, ForgeSceneEntity? entity)
    {
        var player = ScenePlayer.Read(scene);
        if (entity is not null)
        {
            if (Id == "Player" && player.Id == entity.Id) return (player.Speed, 0, true);
            if (Kind == "playerbody" && player.Id == entity.Id)
            {
                if (SceneBox2D.Read(entity) is { } playerBody && PlayerBodyPresetFor(playerBody) == Id)
                    return (player.Speed, Id == "TopDownPlayer" ? playerBody.Width : playerBody.JumpSpeed, true);
                return (player.Speed, Extra, true);
            }
            var camera = SceneCamera.Read(scene);
            if (Id == "FollowCamera" && camera.Target == entity.Id)
                return (camera.Zoom * 100, camera.Profile.HalfLife, true);
            if (Kind == "light" && SceneLighting2D.Read(entity) is { } light && MatchesLight(light))
                return (light.Radius, light.Intensity, true);
            if (Kind == "physics" && SceneBox2D.Read(entity) is { } physics && PhysicsPresetFor(physics) == Id)
                return Id switch
                {
                    "MovingPlatformX" => (physics.TravelX, physics.TravelSeconds, true),
                    "MovingPlatformY" => (physics.TravelY, physics.TravelSeconds, true),
                    _ => (physics.Width, physics.Height, true)
                };
            if(Kind=="triggerbounds"&&SceneTriggerZone2D.Read(entity) is {} independent)
                return (independent.Width,independent.Height,true);
            if (Kind == "triggerbounds" && SceneBox2D.Read(entity) is { } zone && RectangularTrigger(zone))
                return (zone.Width, zone.Height, true);
            if (Kind == "trigger" && SceneBox2D.Read(entity) is { IsTrigger: true } box && box.TriggerAction == (int)Value)
                return (Primary is not null ? box.TriggerAmount : Value, 0, true);
            if (DecorMode is { } mode && SceneDecorBehaviour.Read(entity) is { } decor && decor.Mode == mode)
                return (decor.Rate, decor.Amplitude, true);
            if (Kind == "route" && SceneDecorBehaviour.Read(entity) is { Mode: "tile_route" } route && route.RoundTrip == (Id == "TilePatrol"))
                return (route.Rate, route.Padding, true);
        }
        // Health presets store the action code in Value and the actual default amount in Extra.
        return (Id is "Damage" or "Heal" ? Extra : Value, Secondary is not null ? Extra : 0, false);
    }

    /// <summary>Checks only exposed numeric fields; hidden action codes and defaults never become editable inputs.</summary>
    internal bool TryValues(string? value, string? extra, out double primary, out double secondary, out string? invalid)
    {
        primary = Value; secondary = 0; invalid = null;
        if (Primary is { } p && !p.TryRead(value, out primary)) { invalid = p.Label; return false; }
        if (Secondary is { } s && !s.TryRead(extra, out secondary)) { invalid = s.Label; return false; }
        if (Id is "MovingPlatformX" or "MovingPlatformY" && !SceneBox2D.ValidRoute(
                Id == "MovingPlatformX" ? primary : 0, Id == "MovingPlatformY" ? primary : 0, secondary))
        { invalid = "PresetTravelLimit"; return false; }
        return true;
    }

    /// <summary>Returns the precise reason a mechanic cannot be applied, without changing the selected scene.</summary>
    internal string? Unavailable(ForgeSceneManifest? scene, ForgeSceneEntity? entity, bool locked, bool multiple, bool portalAvailable = false)
    {
        if (multiple) return "PresetSelectSingle";
        if (scene is null || entity is null) return "PresetSelectObject";
        if (locked) return "PresetLocked";
        var player = ScenePlayer.Read(scene);
        var box = SceneBox2D.Read(entity);
        if(SceneTriggerZone2D.Read(entity) is {} independent)
        {
            if(Kind=="triggerbounds")return player.Id==entity.Id?"PresetTriggerConflict":null;
            if(Kind is "trigger" or "portal" || Kind=="scripttrigger"&&!GuidedMechanicScript.SupportsIndependentZone(this))
                return "PresetIndependentZoneNativeConflict";
            if(Kind=="scripttrigger")
                return player.Id==entity.Id||!entity.Enabled||SceneDecorBehaviour.Read(entity) is not null||
                    scene.Entities.FirstOrDefault(e=>e.Id==player.Id&&e.Enabled) is not {} actor||
                    SceneBox2D.Read(actor) is not {} body||!body.CanCollide(independent.SensorShape())?"ScriptObjectiveIneligible":
                    Id is "LockedPortal" or "ChoicePortal"&&!portalAvailable?"PresetPortalNoScenes":null;
        }
        if (Id == "PersistentPickup" && !CollectibleScriptSettings.SupportsEntity(entity, allowMissingCollider: true))
            return "ScriptCollectibleIneligible";
        if ((Id is "ObjectiveGate" or "CompositeGate" or "ChoicePortal") && !ObjectiveGateSettings.SupportsEntity(entity, allowMissingCollider: true))
            return "ScriptObjectiveIneligible";
        if ((Id is "LockedPortal" or "ChoicePortal") && !portalAvailable) return "PresetPortalNoScenes";
        if ((Id is "QuestTurnIn" or "RepeatableExchange" or "TwoResourceCrafting" or "StorageTransfer" or "SharedSwitch" or "ProgressZone" or "TimedActivation" or "StagedConversation" or "BranchConversation" or "LockedPortal") && !QuestTurnInSettings.SupportsEntity(entity,allowMissingCollider:true))
            return "ScriptObjectiveIneligible";
        if (Kind is "trigger" or "scripttrigger" or "portal" && (player.Id == entity.Id || box is { Dynamic: true }))
            return "PresetTriggerConflict";
        if (Kind is "trigger" or "scripttrigger" or "portal" && box is { } existingBox &&
            (existingBox.Moving || existingBox.OneWay || Kind != "portal" && (existingBox.TargetScene.HasValue || existingBox.TriggerAction == 7)))
            return "PresetProtectedTriggerShape";
        if (Kind is "trigger" or "scripttrigger" or "portal" && SceneDecorBehaviour.Read(entity) is not null)
            return "PresetPhysicsDecor";
        // A catalog conversion must not silently retire or invalidate another object's authored physical link.
        if (Kind is "trigger" or "scripttrigger" or "portal" && box is { IsTrigger: false } &&
            (SceneDistanceJoint2D.Read(entity).HasValue || scene.Entities.Any(e => SceneDistanceJoint2D.Read(e)?.Target == entity.Id)))
            return "PresetJointProtectedBody";
        if (Kind == "triggerbounds")
        {
            // Bounds are independent of trigger action or graph ownership; never convert a solid or a complex mask.
            if (player.Id == entity.Id || box is { Dynamic: true }) return "PresetTriggerConflict";
            if (box is { } shape && !RectangularTrigger(shape)) return "PresetTriggerBoundsProtected";
            if (SceneDecorBehaviour.Read(entity) is not null) return "PresetPhysicsDecor";
        }
        if (Kind == "portal")
        {
            if (entity.PrefabInstance is not null) return "InspectRepairProtected";
            if (!portalAvailable) return "PresetPortalNoScenes";
        }
        if (Kind == "player")
        {
            if (!entity.Enabled) return "PresetPlayerDisabled";
            if (box is { IsTrigger: true } || box is { Moving: true } || box is { OneWay: true }) return "PresetPlayerColliderConflict";
            if (SceneDecorBehaviour.Read(entity) is not null) return "PresetPhysicsDecor";
        }
        if (Kind == "particles" && SceneParticleEmitter.Read(entity) is null &&
            scene.Entities.Count(e => SceneParticleEmitter.Read(e).HasValue) >= ParticleSimulation.EmitterLimit)
            return "ParticleLimit";
        if (Kind is "decor" or "route" && (box is not null || player.Id == entity.Id)) return "PresetConflict";
        if (Kind == "route" && !entity.Enabled) return "PresetRouteDisabled";
        if (Kind == "playerbody")
        {
            if (player.Id is { } existing && existing != entity.Id) return "PresetPlayerExists";
            if (!entity.Enabled) return "PresetPlayerDisabled";
            if (box is { } playerBody && (player.Id != entity.Id || PlayerBodyPresetFor(playerBody) != Id))
                return "PresetColliderExists";
            if (SceneDecorBehaviour.Read(entity) is not null) return "PresetPhysicsDecor";
        }
        if (Kind == "physics")
        {
            // Only the same rectangular physical kind is editable; never reinterpret masks, triggers or diagonal routes.
            if (box is { } physical && PhysicsPresetFor(physical) != Id) return "PresetColliderExists";
            if (player.Id == entity.Id) return "PresetPhysicsPlayer";
            if (SceneDecorBehaviour.Read(entity) is not null) return "PresetPhysicsDecor";
            if (Id == "OneWayPlatform" && ForgeSceneTransform2D.Read(entity).RotationDegrees % 360 != 0)
                return "PresetPhysicsOneWayRotation";
        }
        if (Kind == "joint")
        {
            if (box is not { IsTrigger: false }) return "PresetJointBodyRequired";
            var joint = SceneDistanceJoint2D.Read(entity);
            if (joint is { } existingJoint && existingJoint.Spring != (Id == "SpringJoint"))
                return "PresetJointKindConflict";
            if (!scene.Entities.Any(e => SceneDistanceJoint2D.Compatible(entity, e))) return "JointNoTargets";
            if (!joint.HasValue && scene.Entities.Count(e => SceneDistanceJoint2D.Read(e).HasValue) >= SceneDistanceJoint2D.Limit)
                return "PresetJointBudget";
        }
        if (Kind == "camera")
        {
            if (SceneCamera.Read(scene).Target is { } target && target != entity.Id) return "PresetCameraExists";
            if (!entity.Enabled) return "PresetCameraDisabled";
        }
        if (Kind == "light")
        {
            if (SceneLighting2D.Read(entity) is { } light)
            {
                if (!MatchesLight(light)) return "PresetLightExists";
            }
            else if (scene.Entities.Count(e => SceneLighting2D.Read(e).HasValue) >= SceneLighting2D.Limit)
                return "LightLimit";
        }
        if (Id is "Orbit" or "Chase" or "Encounter" && player.Id is null) return "PresetNeedsPlayer";
        return null;
    }

    /// <summary>Describe a replacement of an existing authored mechanic, requiring a separate explicit choice.</summary>
    internal string? ReplacementWarning(ForgeSceneManifest? scene, ForgeSceneEntity? entity)
    {
        if (scene is null || entity is null) return null;
        if (Kind == "player" && ScenePlayer.Read(scene).Id is { } player && player != entity.Id &&
            scene.Entities.FirstOrDefault(e => e.Id == player) is { } previous)
            return EditorLocalization.Format("PresetReplacePlayer", previous.Name, entity.Name);
        if(Kind=="scripttrigger"&&SceneTriggerZone2D.Read(entity).HasValue&&GuidedMechanicScript.SupportsIndependentZone(this))return null;
        if (Kind is "trigger" or "scripttrigger" or "portal" && SceneBox2D.Read(entity) is { } box)
        {
            if (!box.IsTrigger) return EditorLocalization.Get("PresetReplaceSolid");
            if (box.TriggerAction != (int)Value) return EditorLocalization.Get("PresetReplaceTrigger");
        }
        if (Kind == "decor" && SceneDecorBehaviour.Read(entity) is { } decor && decor.Mode != DecorMode)
            return EditorLocalization.Get("PresetReplaceDecor");
        if (Kind == "route" && SceneDecorBehaviour.Read(entity) is { } route &&
            (route.Mode != "tile_route" || route.RoundTrip != (Id == "TilePatrol")))
            return EditorLocalization.Get("PresetReplaceDecor");
        if (Kind == "particles" && SceneParticleEmitter.Read(entity) is not null)
            return EditorLocalization.Get("PresetReplaceParticles");
        return null;
    }

    /// <summary>Only a stationary rectangular trigger can be resized here; its action, masks and links are never converted.</summary>
    internal static bool RectangularTrigger(SceneBox2D box) =>
        box.IsTrigger && box.Mask is null && !box.Dynamic && !box.Platformer && !box.OneWay && !box.Moving;

    /// <summary>Set trigger bounds only, preserving action, destination, center and collision filters.</summary>
    internal SceneBox2D CreateTriggerBounds(double width, double height, SceneBox2D? existing = null)
    {
        if (Kind != "triggerbounds" || Primary?.Accepts(width) != true || Secondary?.Accepts(height) != true)
            throw new ArgumentOutOfRangeException(nameof(width));
        if (existing is { } box)
        {
            if (!RectangularTrigger(box)) throw new InvalidOperationException(EditorLocalization.Get("PresetTriggerBoundsProtected"));
            return box with { Width = width, Height = height };
        }
        return new SceneBox2D(width, height, IsTrigger: true);
    }

    /// <summary>Recognize a compatible rectangular collider by authored shape and motion, never by preset provenance.</summary>
    internal static string? PhysicsPresetFor(SceneBox2D box)
    {
        if (box.Mask is not null || box.IsTrigger || box.Platformer || box.TargetScene.HasValue) return null;
        if (box.Dynamic) return "DynamicBody";
        if (box.OneWay) return "OneWayPlatform";
        if (!box.Moving) return "SolidCollider";
        if (box.TravelY == 0) return "MovingPlatformX";
        if (box.TravelX == 0) return "MovingPlatformY";
        return null;
    }

    /// <summary>Builds a new collider or tunes a matching rectangle without replacing other authored settings.</summary>
    internal SceneBox2D CreateCollider(double value, double extra, SceneBox2D? existing = null)
    {
        if (Kind != "physics" || Primary?.Accepts(value) != true || Secondary?.Accepts(extra) != true)
            throw new ArgumentOutOfRangeException(nameof(value));
        if (existing is { } box)
        {
            if (PhysicsPresetFor(box) != Id) throw new InvalidOperationException(EditorLocalization.Get("PresetColliderExists"));
            return Id switch
            {
                "MovingPlatformX" when SceneBox2D.ValidRoute(value, 0, extra) => box with { TravelX = value, TravelSeconds = extra },
                "MovingPlatformY" when SceneBox2D.ValidRoute(0, value, extra) => box with { TravelY = value, TravelSeconds = extra },
                "SolidCollider" or "DynamicBody" or "OneWayPlatform" => box with { Width = value, Height = extra },
                _ => throw new ArgumentOutOfRangeException(nameof(value))
            };
        }
        return Id switch
        {
            "SolidCollider" => new(value, extra),
            "DynamicBody" => new(value, extra, Dynamic: true),
            "OneWayPlatform" => new(value, extra, OneWay: true),
            "MovingPlatformX" when SceneBox2D.ValidRoute(value, 0, extra) =>
                new(120, 18, TravelX: value, TravelSeconds: extra),
            "MovingPlatformY" when SceneBox2D.ValidRoute(0, value, extra) =>
                new(120, 18, TravelY: value, TravelSeconds: extra),
            _ => throw new ArgumentOutOfRangeException(nameof(value))
        };
    }

    /// <summary>Recognize a compatible authored player body without converting a shape or control mode.</summary>
    internal static string? PlayerBodyPresetFor(SceneBox2D box)
    {
        if (box.Mask is not null || box.IsTrigger || box.OneWay || box.Moving || box.TargetScene.HasValue) return null;
        if (box.Dynamic && box.Platformer) return "PlatformPlayer";
        if (!box.Dynamic && !box.Platformer && box.Width == box.Height) return "TopDownPlayer";
        return null;
    }

    /// <summary>Adds or tunes a compatible player body while preserving all unrelated authored physics settings.</summary>
    internal SceneBox2D CreatePlayerCollider(double speed, double extra, SceneBox2D? existing = null)
    {
        if (Kind != "playerbody" || Primary?.Accepts(speed) != true || Secondary?.Accepts(extra) != true)
            throw new ArgumentOutOfRangeException(nameof(speed));
        if (existing is { } box)
        {
            if (PlayerBodyPresetFor(box) != Id) throw new InvalidOperationException(EditorLocalization.Get("PresetColliderExists"));
            return Id switch
            {
                "TopDownPlayer" => box with { Width = extra, Height = extra },
                "PlatformPlayer" => box with { JumpSpeed = extra },
                _ => throw new InvalidOperationException()
            };
        }
        return Id switch
        {
            "TopDownPlayer" => new(extra, extra),
            "PlatformPlayer" => new(40, 44, Dynamic: true, FixedRotation: true, Platformer: true, JumpSpeed: extra),
            _ => throw new InvalidOperationException()
        };
    }

    /// <summary>Only the same radial or directed light kind can reuse its authored numerical parameters.</summary>
    private bool MatchesLight(PointLight2D light) => Id switch
    {
        "PointLight" => light.ConeDegrees == 360,
        "ConeLight" => light.ConeDegrees < 360,
        _ => false
    };

    /// <summary>Create a warm light, or adjust a matching existing light without changing its tint, color or angle.</summary>
    internal PointLight2D CreateLight(double radius, double intensity, PointLight2D? existing = null)
    {
        if (Kind != "light" || Primary?.Accepts(radius) != true || Secondary?.Accepts(intensity) != true)
            throw new ArgumentOutOfRangeException(nameof(radius));
        if (existing is { } light)
        {
            if (!MatchesLight(light)) throw new InvalidOperationException(EditorLocalization.Get("PresetLightExists"));
            return light with { Radius = (int)radius, Intensity = (int)intensity };
        }
        return PointLight2D.Default with { Radius = (int)radius, Intensity = (int)intensity,
            ConeDegrees = Id == "ConeLight" ? 60 : 360 };
    }

    /// <summary>Searches identifiers, titles, categories, descriptions and parameter labels in both supported languages.</summary>
    internal bool Matches(string query) => Id.Contains(query, StringComparison.OrdinalIgnoreCase) ||
        EditorLocalization.DialogContains("Preset" + Id, query) ||
        EditorLocalization.DialogContains("Preset" + Category, query) ||
        EditorLocalization.DialogContains(DescriptionKey, query) ||
        Primary is { } p && EditorLocalization.DialogContains(p.Label, query) ||
        Secondary is { } s && EditorLocalization.DialogContains(s.Label, query);

    public override string ToString() => Title;
}

/// <summary>One finite numeric input with explicit editor/runtime limits.</summary>
internal sealed record MechanicParameter(string Label, double Minimum, double Maximum, bool Integral = false)
{
    internal bool TryRead(string? text, out double value) =>
        double.TryParse(text?.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value) &&
        Accepts(value);

    /// <summary>Checks already parsed values at the authoring boundary.</summary>
    internal bool Accepts(double value) => double.IsFinite(value) && value >= Minimum && value <= Maximum &&
        (!Integral || value == Math.Truncate(value));
}

/// <summary>Browse implemented presets and adjust their parameters before applying to a selected object.</summary>
internal sealed class MechanicsWindow : Window
{
    private static string T(string key) => EditorLocalization.Get(key);
    internal abstract record Selection;
    internal sealed record ApplyPreset(MechanicPreset Preset, double Value, double Extra, bool ReplacementConfirmed) : Selection;
    internal sealed record ConfigureScriptPreset(MechanicPreset Preset,bool ReplacementConfirmed) : Selection;
    internal sealed record EditExistingParticles(ParticleEmitterSettings Settings) : Selection;
    internal sealed record SelectJointOwner(Guid Owner) : Selection;
    internal sealed record OpenObjectLogic(GraphEditorWindow.ObjectScriptStart Start,Guid? Entry=null,string? Digest=null) : Selection;
    internal sealed record LogicLink(Guid Entry,string Caption,string Detail);
    internal sealed record ObjectLogicSnapshot(string? Digest,LogicLink[] Links);

    internal MechanicsWindow(ForgeSceneManifest? scene, ForgeSceneEntity? entity, bool locked, bool multiple, MechanicFavorites favorites, bool portalAvailable = false, string? projectPath = null, ObjectLogicSnapshot? objectLogic = null)
    {
        Title = T("MechanicsTitle"); Width = 830; Height = 610; MinWidth = 640; MinHeight = 480;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        var grid = new Grid { Margin = new Thickness(16), ColumnDefinitions = new ColumnDefinitions("275,6,*"), ColumnSpacing = 5,
            RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 12 };
        grid.ColumnDefinitions[0].MinWidth=215;
        grid.ColumnDefinitions[2].MinWidth=285;
        var divider=new GridSplitter { Name="MechanicDivider", ResizeDirection=GridResizeDirection.Columns,
            ResizeBehavior=GridResizeBehavior.PreviousAndNext, HorizontalAlignment=HorizontalAlignment.Stretch, VerticalAlignment=VerticalAlignment.Stretch };
        Grid.SetColumn(divider,1);grid.Children.Add(divider);
        var left = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto,Auto,Auto,*"), RowSpacing = 8 };
        var profilePath=MechanicProfile.Location(projectPath);
        var profile=MechanicProfile.Load(profilePath);
        var suggested=profile.Resolve();
        var configure=new Button { Name="ConfigureMechanicProfile",Content=T("PackTitle"),HorizontalAlignment=HorizontalAlignment.Stretch };
        ToolTip.SetTip(configure,T("PackIntro"));
        Grid.SetRow(configure,5); left.Children.Add(configure);
        string[] categoryKeys = ["All", "Gameplay", "Behaviour", "Physics", "Particles", "View", "Favorites"];
        if(suggested.Count>0) categoryKeys=[..categoryKeys,"Suggested"];
        var categories = new ComboBox { Name = "MechanicCategories", ItemsSource = categoryKeys.Select(x => T("Preset" + x)).ToArray(),
            SelectedIndex = suggested.Count>0 ? categoryKeys.Length-1 : 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var search = new TextBox { Name = "MechanicSearch", PlaceholderText = T("PresetSearch"), MaxLength = 100 };
        ToolTip.SetTip(search, T("PresetSearchHelp")+" · Ctrl+F");
        KeyDown+=(_,e)=>{
            if(e.Key==Key.F&&e.KeyModifiers==KeyModifiers.Control)
            {search.Focus();search.SelectAll();e.Handled=true;}
        };
        search.KeyDown+=(_,e)=>{
            if(e.Key==Key.Escape&&!string.IsNullOrEmpty(search.Text)){search.Text="";e.Handled=true;}
        };
        // The modal captures immutable authored state; evaluate compatibility lazily once, independently of numeric drafts.
        bool canFilter = scene is not null && entity is not null && !locked && !multiple;
        Dictionary<string, (string? Blocked, string? Replace)>? availability = null;
        Dictionary<string, (string? Blocked, string? Replace)> Availability() => availability ??=
            canFilter ? MechanicPreset.All.ToDictionary(p => p.Id, p =>
            {
                string? blocked = p.Unavailable(scene, entity, locked, multiple, portalAvailable);
                return (blocked, blocked is null ? p.ReplacementWarning(scene, entity) : null);
            }, StringComparer.Ordinal) : new Dictionary<string, (string?, string?)>(StringComparer.Ordinal);
        HashSet<string>? compatibleIds = null;
        HashSet<string> CompatibleIds() => compatibleIds ??= Availability().Where(p => p.Value.Blocked is null && p.Value.Replace is null)
            .Select(p => p.Key).ToHashSet(StringComparer.Ordinal);
        int CompatibilityRank(MechanicPreset preset)
        {
            if (!canFilter || !Availability().TryGetValue(preset.Id, out var state)) return 0;
            return state.Blocked is not null ? 2 : state.Replace is not null ? 1 : 0;
        }
        var compatibleOnly = new CheckBox { Name = "MechanicCompatibleOnly", IsEnabled = canFilter, IsChecked = false,
            Content = new TextBlock { Text = T("PresetCompatibleOnly"), TextWrapping = TextWrapping.Wrap } };
        ToolTip.SetTip(compatibleOnly, T("PresetCompatibleHelp"));
        var filterHint = new TextBlock { Name = "MechanicCompatibleHint", Text = T("PresetCompatibleDraftBlocked"),
            TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold, IsVisible = false };
        var compatibility = new StackPanel { Spacing = 3 };
        compatibility.Children.Add(compatibleOnly); compatibility.Children.Add(filterHint);
        var count = new TextBlock { Name = "MechanicCount", Opacity = .8 };
        var assignments = scene is not null && entity is not null && !multiple ? MechanicOverview.Describe(scene, entity) : [];
        // A catalog item is already assigned only when the exact, read-only component description has its stable preset ID.
        // Initial() can also carry mixed player values, so it must not be used as evidence of assignment.
        var assignedPresetIds=assignments.Where(row=>row.PresetId is not null)
            .Select(row=>row.PresetId!).ToHashSet(StringComparer.Ordinal);
        var overview = new Button { Name = "MechanicOverview", HorizontalContentAlignment = HorizontalAlignment.Left,
            HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = scene is not null && entity is not null && !multiple,
            Content = scene is not null && entity is not null && !multiple
                ? EditorLocalization.Format("PresetOverviewButton", assignments.Length) : T("PresetOverviewNoSelection") };
        ToolTip.SetTip(overview, T("PresetOverviewHelp"));
        var assigned = new StackPanel { Name = "MechanicStudioAssigned", Spacing = 3, Children = { overview } };
        var assignedLinks = new List<(Button Button, string Id)>();
        // Show the actual authored components before the catalog; the full overview still exposes every row.
        // Never infer that a preset was applied merely because a component resembles the preset.
        var initialOverviewActions = AllowedOverviewActions();
        foreach (var row in assignments.Take(2))
        {
            string caption = "✓ " + row.Title;
            if (row.NavigationId is { } id && initialOverviewActions.Contains(id))
            {
                var shortcut = new Button { Name = "MechanicStudioAssignedOpen", Tag = id, Padding = new Thickness(6, 3),
                    HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                    Content = new TextBlock { Text = caption, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis } };
                ToolTip.SetTip(shortcut, row.Detail + "\n" + T("StudioMechanicAttachedHelp"));
                Avalonia.Automation.AutomationProperties.SetName(shortcut, row.Title);
                assigned.Children.Add(shortcut); assignedLinks.Add((shortcut, id));
            }
            else
            {
                var label = new TextBlock { Text = caption, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis,
                    Foreground = Brush.Parse("#9BE2CA"), Margin = new Thickness(6, 2) };
                ToolTip.SetTip(label, row.Detail); assigned.Children.Add(label);
            }
        }
        // The native component catalog and visual object scripts are separate authoring surfaces,
        // but the same selected object can be carried between them without a search or a scene edit.
        var logic = new Button {Name="MechanicStudioObjectLogic",Content="⚡ "+(objectLogic is null?T("StudioMechanicObjectLogic"):
            EditorLocalization.Format("StudioMechanicObjectLogicCount",objectLogic.Links.Length)),
            IsVisible=scene is not null&&entity is not null&&!multiple&&!string.IsNullOrWhiteSpace(projectPath),
            IsEnabled=!locked,HorizontalAlignment=HorizontalAlignment.Stretch,HorizontalContentAlignment=HorizontalAlignment.Left};
        ToolTip.SetTip(logic,T("StudioMechanicObjectLogicHelp"));
        var logicMenu=new ContextMenu();
        // Explicit owner metadata provides the real authored events, including independent scripts.
        // Show only a compact set here; the object navigator always lists every event and link.
        var ruleRoutes=new List<(MenuItem Item,LogicLink Link)>();
        if(objectLogic?.Digest is not null)
        {
            foreach(var link in objectLogic.Links.Take(8))
            {
                var item=new MenuItem {Name="MechanicStudioAttachedRule",Tag=link.Entry,Header="⚡ "+link.Caption};
                ToolTip.SetTip(item,link.Detail);logicMenu.Items.Add(item);ruleRoutes.Add((item,link));
            }
            if(ruleRoutes.Count>0)logicMenu.Items.Add(new Separator());
        }
        var logicRoutes=new List<(MenuItem Item,GraphEditorWindow.ObjectScriptStart Start)>();
        void AddLogicRoute(string name,string label,GraphEditorWindow.ObjectScriptStart start)
        {
            var item=new MenuItem {Name=name,Header=T(label)};
            logicMenu.Items.Add(item);logicRoutes.Add((item,start));
        }
        AddLogicRoute("MechanicStudioBrowseLogic","StudioMechanicOpenLogic",GraphEditorWindow.ObjectScriptStart.Browse);
        AddLogicRoute("MechanicStudioReadyRules","InspectorLogicReadyRules",GraphEditorWindow.ObjectScriptStart.Recipes);
        AddLogicRoute("MechanicStudioReadyMechanics","InspectorLogicMechanics",GraphEditorWindow.ObjectScriptStart.Mechanics);
        AddLogicRoute("MechanicStudioReadyScripts","ObjScriptReadyDirect",GraphEditorWindow.ObjectScriptStart.ReadyLibrary);
        logic.ContextMenu=logicMenu;assigned.Children.Add(logic);
        logic.Click+=(_,_)=>{if(logic.IsEnabled)logicMenu.Open(logic);};
        var list = new ListBox { Name = "MechanicList" };
        list.ItemTemplate = new Avalonia.Controls.Templates.FuncDataTemplate<MechanicPreset>((preset, _) =>
        {
            if(preset is null)return new Border();
            var card=new StackPanel {Spacing=2};
            var heading=new TextBlock {Text=(favorites.Contains(preset.Id)?"★ ":"")+preset.Title,
                FontWeight=FontWeight.SemiBold,TextWrapping=TextWrapping.Wrap};
            if(assignedPresetIds.Contains(preset.Id))
            {
                var headingRow=new Grid {ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={heading}};
                var marker=new TextBlock {Name="MechanicStudioAttachedBadge",Tag=preset.Id,
                    Text=T("StudioPresetAttached"),FontSize=10,Foreground=Brush.Parse("#9BE2CA"),
                    VerticalAlignment=VerticalAlignment.Top,TextWrapping=TextWrapping.NoWrap};
                ToolTip.SetTip(marker,T("StudioPresetAttachedHelp"));
                Grid.SetColumn(marker,1);headingRow.Children.Add(marker);card.Children.Add(headingRow);
            }
            else card.Children.Add(heading);
            // The context labels and filter use the same exact captured authored state.
            var categoryLabel = new TextBlock { Text = T("Preset" + preset.Category), FontSize = 11,
                TextWrapping = TextWrapping.Wrap, Foreground = Brush.Parse("#B4C1D3") };
            card.Children.Add(categoryLabel);
            if (canFilter && Availability().TryGetValue(preset.Id, out var state))
            {
                string label = state.Blocked is not null ? "StudioPresetBlocked" : state.Replace is not null ? "StudioPresetReplace" : "StudioPresetReady";
                var badge = new TextBlock { Name = "MechanicAvailabilityBadge", Tag = preset.Id, Text = (state.Blocked is not null ? "· " :
                    state.Replace is not null ? "△ " : "✓ ") + T(label), FontSize = 11, TextWrapping = TextWrapping.Wrap,
                    Foreground = Brush.Parse(state.Blocked is not null ? "#B4C1D3" : state.Replace is not null ? "#FFC070" : "#9BE2CA") };
                ToolTip.SetTip(badge, state.Blocked is not null ? T(state.Blocked) : state.Replace ?? T("PresetCompatibleHelp"));
                card.Children.Add(badge);
            }
            return card;
        });
        left.Children.Add(search); Grid.SetRow(categories, 1); left.Children.Add(categories);
        Grid.SetRow(compatibility, 2); left.Children.Add(compatibility); Grid.SetRow(count, 3); left.Children.Add(count);
        Grid.SetRow(assigned, 4); left.Children.Add(assigned); Grid.SetRow(list, 6); left.Children.Add(list);
        var context = StudioDialog.Section(!multiple && entity is not null
            ? EditorLocalization.Format("StudioMechanicForObject", entity.Name) : T("StudioMechanicCatalog"), left);
        context.Name = "MechanicStudioContext";
        ToolTip.SetTip(context, entity is not null && !multiple ? entity.Name + " [" + entity.Id.ToString("D") + "]" : T("MechanicsTitle"));
        grid.Children.Add(context);
        var right = new StackPanel { Spacing = 10 };
        var title = new TextBlock { Name = "MechanicTitle", FontSize = 22, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
        var description = new TextBlock { Name = "MechanicDescription", TextWrapping = TextWrapping.Wrap };
        var favorite = new Button { Name = "MechanicFavorite", Content = T("PresetAddFavorite"), IsEnabled = false };
        ToolTip.SetTip(favorite, T("PresetFavoriteHelp"));
        var favoriteStatus = new TextBlock { Name = "MechanicPreferenceStatus", TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.Gold, IsVisible = false };
        var valueLabel = new TextBlock { Name = "MechanicValueLabel", TextWrapping = TextWrapping.Wrap };
        var value = new TextBox { Name = "MechanicValue", MaxLength = 40 };
        var extraLabel = new TextBlock { Name = "MechanicExtraLabel", TextWrapping = TextWrapping.Wrap };
        var extra = new TextBox { Name = "MechanicExtra", MaxLength = 40 };
        var origin = new TextBlock { Name = "MechanicOrigin", TextWrapping = TextWrapping.Wrap, Opacity = .8 };
        var remember = new Button { Name = "MechanicRememberDefaults", Content = T("PresetRememberDefaults"), IsEnabled = false };
        var forget = new Button { Name = "MechanicForgetDefaults", Content = T("PresetForgetDefaults"), IsEnabled = false };
        var restore = new Button { Name = "MechanicRestoreDraft", Content = T("PresetRestoreDraft"), IsEnabled = false };
        ToolTip.SetTip(restore, T("PresetRestoreDraftHelp"));
        ToolTip.SetTip(remember, T("PresetRememberDefaultsHelp"));
        ToolTip.SetTip(forget, T("PresetForgetDefaultsHelp"));
        var defaultsButtons = new WrapPanel { Orientation = Orientation.Horizontal };
        remember.Margin = new Thickness(0,0,8,4); forget.Margin = new Thickness(0,0,8,4); restore.Margin = new Thickness(0,0,0,4);
        defaultsButtons.Children.Add(remember); defaultsButtons.Children.Add(forget); defaultsButtons.Children.Add(restore);
        var warning = new TextBlock { Name = "MechanicReplacementWarning", TextWrapping = TextWrapping.Wrap, Foreground = Brushes.Gold, IsVisible = false };
        var confirm = new CheckBox { Name = "MechanicReplacementConfirm", Content = T("PresetConfirmReplacement"), IsVisible = false };
        var status = new TextBlock { Name = "MechanicStatus", TextWrapping = TextWrapping.Wrap };
        var apply = new Button { Name = "MechanicApply", Content = T("PresetApply"), IsEnabled = false };
        var guided=new Button{Name="MechanicGuidedScript",Content=T("PresetGuidedConfigure"),IsVisible=false,IsEnabled=false};
        ToolTip.SetTip(guided,T("PresetGuidedHelp"));guided.Classes.Add("primary");
        var cancel = new Button { Content = T("Cancel") };
        var footer = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Spacing = 10 };
        footer.Children.Add(guided);footer.Children.Add(apply); footer.Children.Add(cancel); Grid.SetRow(footer, 1); Grid.SetColumnSpan(footer, 3); grid.Children.Add(footer);
        apply.Classes.Add("primary");
        var summaryPanel=new StackPanel {Spacing=7};
        var selectedState=new TextBlock {Name="MechanicStudioSelectedState",Text="✓ "+T("StudioPresetAttached"),
            Foreground=Brush.Parse("#9BE2CA"),FontSize=12,IsVisible=false,VerticalAlignment=VerticalAlignment.Center};
        ToolTip.SetTip(selectedState,T("StudioPresetAttachedHelp"));
        if(!multiple&&entity is not null)
        {
            bool duplicate=scene?.Entities.Count(other=>other.Name==entity.Name)>1;
            var targetLabel=new TextBlock {Name="MechanicStudioTarget",
                Text=entity.Name+(duplicate?"  ["+entity.Id.ToString("N")[..8]+"]":""),
                Foreground=Brush.Parse("#FFC070"),TextWrapping=TextWrapping.NoWrap,
                TextTrimming=TextTrimming.CharacterEllipsis,VerticalAlignment=VerticalAlignment.Center};
            ToolTip.SetTip(targetLabel,entity.Name+" ["+entity.Id.ToString("D")+"]");
            var targetRow=new Grid {ColumnDefinitions=new("*,Auto"),ColumnSpacing=6,Children={targetLabel}};
            Grid.SetColumn(selectedState,1);targetRow.Children.Add(selectedState);summaryPanel.Children.Add(targetRow);
        }
        summaryPanel.Children.Add(title);summaryPanel.Children.Add(description);
        summaryPanel.Children.Add(favorite);summaryPanel.Children.Add(favoriteStatus);
        right.Children.Add(new Border {Background=Brush.Parse("#1D2330"),CornerRadius=new CornerRadius(6),
            BorderBrush=Brush.Parse("#303947"),BorderThickness=new Thickness(1),Padding=new Thickness(12),Child=summaryPanel});
        var primaryField = new StackPanel { Spacing = 3, Children = { valueLabel, value } };
        var secondaryField = new StackPanel { Spacing = 3, Children = { extraLabel, extra } };
        var valuesGrid = new Grid { ColumnDefinitions = new("*,*"), ColumnSpacing = 8, Children = { primaryField, secondaryField } };
        Grid.SetColumn(secondaryField, 1);
        var parameters = StudioDialog.Section(T("StudioMechanicParameters"),
            new StackPanel { Spacing = 6, Children = { origin, valuesGrid, defaultsButtons } });
        parameters.Name = "MechanicStudioParameters";
        right.Children.Add(parameters); right.Children.Add(warning); right.Children.Add(confirm); right.Children.Add(status);
        var scroll = new ScrollViewer { Content = right }; Grid.SetColumn(scroll, 2); grid.Children.Add(scroll);
        MechanicPreset? current = null;
        bool updating = false;
        var authoredEntity = multiple ? null : entity;

        /// <summary>Resolve the draft source: matching authored values, then personal values, then the built-in preset.</summary>
        (double Value, double Extra, string Source) DraftValues(MechanicPreset preset)
        {
            var initial = preset.Initial(scene, authoredEntity);
            if (initial.Existing)
            {
                bool mixedPlayer = preset.Kind == "playerbody" && (authoredEntity is null ||
                    SceneBox2D.Read(authoredEntity) is not { } body || MechanicPreset.PlayerBodyPresetFor(body) != preset.Id);
                return (initial.Value, initial.Extra, mixedPlayer ? "PresetMixedPlayerValues" : "PresetCurrentValues");
            }
            return favorites.TryGetDefaults(preset.Id, out double savedValue, out double savedExtra)
                ? (savedValue, savedExtra, "PresetPersonalValues") : (initial.Value, initial.Extra, "PresetDefaultValues");
        }

        /// <summary>Fill the numeric draft without applying a mechanic or persisting preferences.</summary>
        void LoadDraft(MechanicPreset preset)
        {
            var initial = DraftValues(preset);
            value.Text = initial.Value.ToString(CultureInfo.InvariantCulture);
            extra.Text = initial.Extra.ToString(CultureInfo.InvariantCulture);
            origin.Text = T(initial.Source);
        }

        /// <summary>Compare the actual draft fields to their source, even before a pending TextChanged notification.</summary>
        bool DraftDiffers(MechanicPreset preset)
        {
            if (preset.Primary is null) return false;
            var initial = DraftValues(preset);
            return !preset.TryValues(value.Text, extra.Text, out double v, out double x, out _) ||
                v != initial.Value || (preset.Secondary is not null && x != initial.Extra);
        }

        /// <summary>Updates availability while typing, before the dialog can close or the scene can change.</summary>
        void Validate()
        {
            if (updating) return;
            apply.IsEnabled = guided.IsEnabled = false;
            guided.IsVisible=current is {Kind:"scripttrigger"} script&&GuidedMechanicScript.Recipe(script.Id).HasValue;
            bool hasGuided=guided.IsVisible&&projectPath is not null;
            // For a new author, attaching the functional script is the primary action, not an inert collider.
            apply.Content = T(hasGuided ? "PresetGuidedColliderOnly" : current?.Kind switch { "particles" => "PresetConfigureParticles", "route" => "PresetConfigureRoute", "joint" => "PresetConfigureJoint", "portal" => "PresetConfigurePortal", _ => "PresetApply" });
            if(hasGuided)apply.Classes.Remove("primary");
            else if(!apply.Classes.Contains("primary"))apply.Classes.Add("primary");
            remember.IsEnabled = current is { Primary: not null } candidate &&
                candidate.TryValues(value.Text, extra.Text, out _, out _, out _);
            forget.IsEnabled = current is not null && favorites.TryGetDefaults(current.Id, out _, out _);
            restore.IsEnabled = false;
            if (current is not { } p) { status.Text = ""; return; }
            restore.IsEnabled = DraftDiffers(p);
            if (!restore.IsEnabled && confirm.IsChecked != true) filterHint.IsVisible = false;
            string? reason = p.Unavailable(scene, entity, locked, multiple, portalAvailable);
            if (reason is not null) { status.Text = T(reason); status.Foreground = Brushes.Gold; return; }
            if (!p.TryValues(value.Text, extra.Text, out _, out _, out string? invalid))
            { status.Text = EditorLocalization.Format("PresetParameterInvalid", T(invalid!)); status.Foreground = Brushes.Gold; return; }
            if (warning.IsVisible && confirm.IsChecked != true)
            { status.Text = T("PresetConfirmReplacementFirst"); status.Foreground = Brushes.Gold; return; }
            status.Text = EditorLocalization.Format("PresetTarget", entity!.Name); status.Foreground = Brushes.LightGreen;
            apply.IsEnabled = true;
            guided.IsEnabled=guided.IsVisible&&projectPath is not null;
        }

        /// <summary>Favorite changes are independent of whether the selected mechanic can apply to this object.</summary>
        void RefreshFavorite()
        {
            favorite.IsEnabled = current is not null;
            string label = T(current is not null && favorites.Contains(current.Id) ? "PresetRemoveFavorite" : "PresetAddFavorite");
            favorite.Content = label;
            Avalonia.Automation.AutomationProperties.SetName(favorite, label);
        }

        /// <summary>Only a different selection resets inputs; filtering the same result preserves draft values.</summary>
        void Select(MechanicPreset? p)
        {
            if (p is not null && ReferenceEquals(current, p)) { RefreshFavorite(); Validate(); return; }
            updating = true; current = p; filterHint.IsVisible = false;
            selectedState.IsVisible=p is not null&&assignedPresetIds.Contains(p.Id);
            foreach(var (button,id) in assignedLinks)
            {
                bool active=p?.Id==id;
                if(active) {button.BorderBrush=Brush.Parse("#FFC678");button.Background=Brush.Parse("#40362B");}
                else {button.ClearValue(Button.BorderBrushProperty);button.ClearValue(Button.BackgroundProperty);}
            }
            string? replacement = p?.Unavailable(scene, entity, locked, multiple, portalAvailable) is null ? p?.ReplacementWarning(scene, entity) : null;
            warning.Text = replacement ?? "";
            warning.IsVisible = confirm.IsVisible = replacement is not null;
            confirm.IsChecked = false;
            title.Text = p?.Title ?? T(categories.SelectedIndex == 6 && favorites.Count == 0 ? "PresetFavoritesEmpty" : "PresetNoResults"); description.Text = p is null ? "" : T(p.DescriptionKey);
            valueLabel.IsVisible = value.IsVisible = p?.Primary is not null;
            extraLabel.IsVisible = extra.IsVisible = p?.Secondary is not null;
            origin.IsVisible = false;
            defaultsButtons.IsVisible = p?.Primary is not null;
            parameters.IsVisible = p?.Primary is not null;
            secondaryField.IsVisible = p?.Secondary is not null;
            Grid.SetColumnSpan(primaryField, p?.Secondary is null ? 2 : 1);
            if (p is not null)
            {
                valueLabel.Text = p.Primary is { } primary ? T(primary.Label) : "";
                extraLabel.Text = p.Secondary is { } secondary ? T(secondary.Label) : "";
                LoadDraft(p);
                origin.IsVisible = p.Primary is not null;
            }
            updating = false; RefreshFavorite(); Validate();
        }

        /// <summary>Update category/search intersection, retaining an existing selection by stable preset identity.</summary>
        void Filter(MechanicPreset? preferred = null)
        {
            string query = search.Text?.Trim() ?? "";
            int category = Math.Max(0, categories.SelectedIndex);
            string key = categoryKeys[category];
            var results = MechanicPreset.All.Where(p => (category == 0 || p.Category == key ||
                key == "Favorites" && favorites.Contains(p.Id) || key=="Suggested" && suggested.Contains(p.Id)) && p.Matches(query) &&
                (compatibleOnly.IsChecked != true || CompatibleIds().Contains(p.Id))).OrderBy(CompatibilityRank).ToArray();
            var retain = results.FirstOrDefault(p => p == preferred) ?? results.FirstOrDefault(p => p == current) ?? results.FirstOrDefault();
            updating = true; list.ItemsSource = results; list.SelectedItem = retain; updating = false;
            count.Text = EditorLocalization.Format("PresetCount", results.Length, MechanicPreset.All.Length);
            Select(retain);
        }
        list.SelectionChanged += (_, _) => { if (!updating) Select(list.SelectedItem as MechanicPreset); };
        categories.SelectionChanged += (_, _) => { if (!updating) Filter(); };
        search.TextChanged += (_, _) => { if (!updating) Filter(); };
        /// <summary>Filter compatible choices without discarding a hidden draft or confirmed replacement.</summary>
        void ChangeCompatibilityFilter()
        {
            if (updating) return;
            if (compatibleOnly.IsChecked == true && (!canFilter || current is { } selected &&
                !CompatibleIds().Contains(selected.Id) && (DraftDiffers(selected) || confirm.IsChecked == true)))
            {
                updating = true; compatibleOnly.IsChecked = false; updating = false;
                Validate(); // A pending text event must not leave the recovery button disabled.
                filterHint.IsVisible = canFilter;
                return;
            }
            filterHint.IsVisible = false;
            Filter();
        }
        compatibleOnly.IsCheckedChanged += (_, _) => ChangeCompatibilityFilter();
        /// <summary>Only the exact compatible authored component is eligible for direct navigation.</summary>
        HashSet<string> AllowedOverviewActions()
        {
            var allowed = MechanicPreset.All.Where(p => (p.Primary is not null || p.Kind is "joint" or "portal") &&
                assignments.Any(row => row.PresetId == p.Id) && p.Unavailable(scene, entity, locked, multiple, portalAvailable) is null &&
                p.ReplacementWarning(scene, entity) is null).Select(p => p.Id).ToHashSet(StringComparer.Ordinal);
            if (!locked && !multiple && entity is not null && SceneParticleEmitter.Read(entity).HasValue)
                allowed.Add(MechanicOverview.EditParticlesAction);
            return allowed;
        }

        bool OverviewDraftDirty() => (current is { } selected && DraftDiffers(selected)) || confirm.IsChecked == true;

        /// <summary>Use the same existing authoring route for inline and full-overview selection.</summary>
        async Task NavigateOverviewAsync(string id)
        {
            if (entity is null || scene is null || multiple || !AllowedOverviewActions().Contains(id) || current?.Id == id) return;
            if (id == MechanicOverview.EditParticlesAction)
            {
                if (locked || SceneParticleEmitter.Read(entity) is not { } initialParticles) return;
                // Keep the catalog and its draft intact if the specialized editor is cancelled or unchanged.
                var edited = await new ParticleEmitterWindow(initialParticles).ShowDialog<ParticleEmitterSettings?>(this);
                if (edited is { } settings && settings.IsValid && settings != initialParticles)
                    Close(new EditExistingParticles(settings));
                return;
            }
            var preset = MechanicPreset.All.Single(p => p.Id == id);
            updating = true;
            categories.SelectedIndex = Array.IndexOf(categoryKeys, preset.Category);
            search.Text = "";
            updating = false;
            Filter(preset);
        }

        /// <summary>Navigate to a compatible current component without applying or silently losing the existing draft.</summary>
        async Task OpenOverviewAsync()
        {
            if (!overview.IsEnabled || entity is null || scene is null || multiple) return;
            var allowed = AllowedOverviewActions();
            var incoming = IncomingJointConnection.Capture(scene, entity.Id);
            bool dirtyDraft = OverviewDraftDirty();
            var id = await new MechanicOverviewWindow(entity, assignments, allowed, current?.Id, dirtyDraft,
                incoming.Length).ShowDialog<string?>(this);
            if (id == MechanicOverview.IncomingJointsAction)
            {
                if (incoming.Length == 0) return;
                // Browsing is non-destructive; only leaving the catalog to select an owner requires discard consent.
                var owner = await new JointConnectionsWindow(entity, incoming, dirtyDraft).ShowDialog<Guid?>(this);
                if (owner.HasValue && incoming.Any(row => row.Owner == owner.Value)) Close(new SelectJointOwner(owner.Value));
                return;
            }
            if (id is not null && allowed.Contains(id)) await NavigateOverviewAsync(id);
        }

        foreach (var link in assignedLinks)
            link.Button.Click += async (_, _) =>
            {
                if (current?.Id == link.Id) return;
                // Keep a pending numeric edit or replacement confirmation until the existing overview obtains consent.
                if (OverviewDraftDirty()) await OpenOverviewAsync();
                else await NavigateOverviewAsync(link.Id);
            };
        /// <summary>Leave the component catalog only after expressly discarding a changed draft.</summary>
        async Task OpenLogicAsync(GraphEditorWindow.ObjectScriptStart start,Guid? entry=null,string? digest=null)
        {
            if(!logic.IsVisible||!logic.IsEnabled||scene is null||entity is null||multiple||locked)return;
            if(OverviewDraftDirty())
            {
                var review=new Window {Name="MechanicStudioLogicDiscard",Title=T("StudioMechanicDiscardTitle"),
                    Width=460,Height=180,MinWidth=380,MinHeight=160,WindowStartupLocation=WindowStartupLocation.CenterOwner};
                var keep=new Button {Name="MechanicStudioKeepDraft",Content=T("StudioMechanicKeepDraft")};
                keep.Classes.Add("primary");keep.Click+=(_,_)=>review.Close(false);
                var discard=new Button {Name="MechanicStudioDiscardAndOpen",Content=T("StudioProjectDiscardAndOpen")};
                discard.Click+=(_,_)=>review.Close(true);
                review.Content=new StackPanel {Margin=new Thickness(14),Spacing=12,Children={
                    new TextBlock {Text=T("StudioMechanicDiscardHelp"),TextWrapping=TextWrapping.Wrap},
                    new WrapPanel {HorizontalAlignment=HorizontalAlignment.Right,Children={keep,discard}}}};
                review.Opened+=(_,_)=>keep.Focus();
                if(!await review.ShowDialog<bool>(this))return;
            }
            Close(new OpenObjectLogic(start,entry,digest));
        }
        foreach(var route in logicRoutes)
            route.Item.Click+=async (_,_)=>await OpenLogicAsync(route.Start);
        foreach(var route in ruleRoutes)
            route.Item.Click+=async (_,_)=>await OpenLogicAsync(GraphEditorWindow.ObjectScriptStart.Browse,route.Link.Entry,objectLogic!.Digest);
        configure.Click+=async (_,_)=>{
            var result=await new MechanicProfileWindow(profile,profilePath).ShowDialog<MechanicProfile?>(this);
            if(result is null) return;
            profile=result;
            suggested=profile.Resolve();
            updating=true;
            categoryKeys=categoryKeys.Where(k=>k!="Suggested").ToArray();
            if(suggested.Count>0) categoryKeys=[..categoryKeys,"Suggested"];
            categories.ItemsSource=categoryKeys.Select(x=>T("Preset"+x)).ToArray();
            categories.SelectedIndex=suggested.Count>0 ? categoryKeys.Length-1 : 0;
            search.Text="";
            updating=false;
            Filter();
        };
        overview.Click += async (_, _) => await OpenOverviewAsync();
        value.TextChanged += (_, _) => Validate(); extra.TextChanged += (_, _) => Validate();
        confirm.IsCheckedChanged += (_, _) => Validate();
        /// <summary>Save editor preferences, never scene data. Keep the current session on a write failure.</summary>
        void SavePreferences()
        {
            favoriteStatus.IsVisible = !favorites.TrySave();
            favoriteStatus.Text = favoriteStatus.IsVisible ? T("PresetPreferenceSaveFailed") : "";
        }
        favorite.Click += (_, _) =>
        {
            if (current is not { } p || !favorites.Toggle(p.Id)) return;
            SavePreferences(); Filter();
        };
        remember.Click += (_, _) =>
        {
            if (current is not { Primary: not null } p ||
                !p.TryValues(value.Text, extra.Text, out double v, out double x, out _) ||
                !favorites.RememberDefaults(p.Id, v, x)) { Validate(); return; }
            SavePreferences();
            origin.Text = T(DraftValues(p).Source);
            Validate();
        };
        forget.Click += (_, _) =>
        {
            if (current is not { } p || !favorites.ForgetDefaults(p.Id)) return;
            SavePreferences();
            origin.Text = T(DraftValues(p).Source);
            Validate();
        };
        restore.Click += (_, _) =>
        {
            if (current is not { Primary: not null } p || !restore.IsEnabled) return;
            updating = true;
            LoadDraft(p);
            confirm.IsChecked = false;
            filterHint.IsVisible = false;
            updating = false;
            Validate();
        };
        guided.Click+=(_,_)=>{
            if(current is not {Kind:"scripttrigger"} p||!ReferenceEquals(list.SelectedItem,p)||projectPath is null||
                GuidedMechanicScript.Recipe(p.Id) is null||p.Unavailable(scene,entity,locked,multiple,portalAvailable) is not null||
                p.ReplacementWarning(scene,entity) is not null&&confirm.IsChecked!=true||!p.TryValues(value.Text,extra.Text,out _,out _,out _))
            {Validate();return;}
            int category=categories.SelectedIndex;
            if(category<0||category>=categoryKeys.Length||!(category==0||p.Category==categoryKeys[category]||
                categoryKeys[category]=="Favorites"&&favorites.Contains(p.Id)||categoryKeys[category]=="Suggested"&&suggested.Contains(p.Id))||
                !p.Matches(search.Text?.Trim()??"")||compatibleOnly.IsChecked==true&&!CompatibleIds().Contains(p.Id)){Filter();return;}
            Close(new ConfigureScriptPreset(p,confirm.IsChecked==true));
        };
        apply.Click += (_, _) =>
        {
            if (current is not { } p || p.Unavailable(scene, entity, locked, multiple, portalAvailable) is not null ||
                p.ReplacementWarning(scene, entity) is not null && confirm.IsChecked != true ||
                !p.TryValues(value.Text, extra.Text, out double v, out double x, out _)) { Validate(); return; }
            Close(new ApplyPreset(p, v, x, confirm.IsChecked == true));
        };
        cancel.Click += (_, _) => Close();
        Content = grid; Filter();
    }
}
