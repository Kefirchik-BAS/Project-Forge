using System.Text.Json;

namespace ProjectForge.Editor;

/// <summary>One authored distance constraint owned by its first entity, with a scene-local second entity.</summary>
internal readonly record struct SceneDistanceJoint2D(Guid Target, double AnchorX = 0, double AnchorY = 0,
    double TargetAnchorX = 0, double TargetAnchorY = 0, double Length = 100, bool Spring = false,
    double Hertz = 4, double Damping = .7, bool CollideConnected = false)
{
    internal const string TypeId = "forge.physics2d.distance_joint";
    internal const int Limit = 4096;

    /// <summary>Validates authored world-unit anchors and length using the preview's 50 units/metre.</summary>
    internal bool IsValid => Target != Guid.Empty && AnchorX is >= -50000 and <= 50000 &&
        AnchorY is >= -50000 and <= 50000 && TargetAnchorX is >= -50000 and <= 50000 &&
        TargetAnchorY is >= -50000 and <= 50000 && Length is >= 1 and <= 50000 &&
        Hertz is >= 0 and <= 30 && (!Spring || Hertz >= .1) && Damping is >= 0 and <= 1;

    /// <summary>Strictly reads the same versioned component from authoring and JSON.</summary>
    internal static SceneDistanceJoint2D? Read(ForgeSceneEntity entity)
    {
        var c = entity.Components.FirstOrDefault(x => x.TypeId == TypeId);
        if (c is null) return null;
        if (c.SchemaVersion != 1 || c.Data.Count != 10)
            throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
        string? text = c.Data.GetValueOrDefault("target") switch
        {
            string str => str,
            JsonElement { ValueKind: JsonValueKind.String } element => element.GetString(),
            _ => null
        };
        if (!Guid.TryParseExact(text, "D", out var target)) throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
        double Number(string key) => c.Data.GetValueOrDefault(key) switch
        {
            double d => d, float f => f, int i => i, long l => l,
            JsonElement { ValueKind: JsonValueKind.Number } j when j.TryGetDouble(out var number) => number,
            _ => double.NaN
        };
        bool Flag(string key) => c.Data.GetValueOrDefault(key) switch
        {
            bool b => b,
            JsonElement { ValueKind: JsonValueKind.True } => true,
            JsonElement { ValueKind: JsonValueKind.False } => false,
            _ => throw new InvalidDataException(EditorLocalization.Get("JointInvalid"))
        };
        var result = new SceneDistanceJoint2D(target, Number("anchor_x"), Number("anchor_y"), Number("target_anchor_x"),
            Number("target_anchor_y"), Number("length"), Flag("spring"), Number("hertz"), Number("damping"), Flag("collide_connected"));
        if (!result.IsValid || result.Target == entity.Id) throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
        return result;
    }

    /// <summary>Replaces or removes one component; no mutation of the input snapshot.</summary>
    internal static ForgeSceneEntity Write(ForgeSceneEntity entity, SceneDistanceJoint2D? joint)
    {
        var components = entity.Components.Where(c => c.TypeId != TypeId).ToList();
        if (joint is { } value)
        {
            if (!value.IsValid || value.Target == entity.Id) throw new InvalidDataException(EditorLocalization.Get("JointInvalid"));
            components.Add(new ForgeSceneComponent { TypeId = TypeId, SchemaVersion = 1, Data = new Dictionary<string, object?>
            {
                ["target"] = value.Target.ToString("D"), ["anchor_x"] = value.AnchorX, ["anchor_y"] = value.AnchorY,
                ["target_anchor_x"] = value.TargetAnchorX, ["target_anchor_y"] = value.TargetAnchorY,
                ["length"] = value.Length, ["spring"] = value.Spring, ["hertz"] = value.Hertz,
                ["damping"] = value.Damping, ["collide_connected"] = value.CollideConnected
            } });
        }
        return entity with { Components = components.ToArray() };
    }

    /// <summary>Both endpoints require non-trigger bodies and at least one must be dynamic.</summary>
    internal static bool Compatible(ForgeSceneEntity source, ForgeSceneEntity target) =>
        source.Id != target.Id && SceneBox2D.Read(source) is { IsTrigger: false } a &&
        SceneBox2D.Read(target) is { IsTrigger: false } b && (a.Dynamic && !a.Moving || b.Dynamic && !b.Moving);

    /// <summary>Rejects dangling links, invalid bodies and excessive constraints instead of silently ignoring them.</summary>
    internal static void ValidateScene(ForgeSceneEntity[] entities)
    {
        var byId = entities.ToDictionary(e => e.Id);
        int count = 0;
        foreach (var e in entities)
        {
            if (Read(e) is not { } joint) continue;
            if (++count > Limit || !byId.TryGetValue(joint.Target, out var target) || !Compatible(e,target))
                throw new InvalidDataException(EditorLocalization.Format("JointInvalidObject", e.Name));
        }
    }

    private const byte SolidBody=1,DynamicBody=2;

    /// <summary>Project only facts needed by the original endpoint compatibility rule after strict body validation.</summary>
    internal static byte ValidatedBodyFlags(SceneBox2D? body)=>body is {IsTrigger:false} value?
        (byte)(SolidBody|(value.Dynamic&&!value.Moving?DynamicBody:0)): (byte)0;

    /// <summary>Validate exact links in authored order using the already strictly checked same-call body and joint facts.</summary>
    internal static void ValidateReviewedScene(ForgeSceneEntity[] entities,byte[] bodies,
        List<(int Source,SceneDistanceJoint2D Joint)>? joints)
    {
        if(joints is null)return;
        var byId=new Dictionary<Guid,int>(entities.Length);
        for(int i=0;i<entities.Length;i++)byId.Add(entities[i].Id,i);
        int count=0;
        foreach(var (source,joint) in joints)
        {
            byte a=bodies[source];
            if(++count>Limit||!byId.TryGetValue(joint.Target,out int target)||source==target||
                (a&SolidBody)==0||(bodies[target]&SolidBody)==0||((a|bodies[target])&DynamicBody)==0)
                throw new InvalidDataException(EditorLocalization.Format("JointInvalidObject",entities[source].Name));
        }
    }

    /// <summary>Retires links to deleted or incompatible bodies during the same undoable editor action.</summary>
    internal static ForgeSceneEntity[] Prune(ForgeSceneEntity[] entities)
    {
        var byId = entities.ToDictionary(e => e.Id);
        return entities.Select(e => Read(e) is { } joint &&
            (!byId.TryGetValue(joint.Target, out var target) || !Compatible(e,target)) ? Write(e,null) : e).ToArray();
    }

    /// <summary>Only copied endpoints can be linked; copying one body never binds it to an original entity.</summary>
    internal static ForgeSceneEntity RemapCopy(ForgeSceneEntity copy, IReadOnlyDictionary<Guid,Guid> ids)
    {
        if (Read(copy) is not { } joint) return copy;
        return Write(copy, ids.TryGetValue(joint.Target, out var target) ? joint with { Target = target } : null);
    }
}
