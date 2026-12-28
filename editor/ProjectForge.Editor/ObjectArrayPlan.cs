using System.Globalization;
using System.Text.Json;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Rows and columns include the original at (0,0); preview lists only new objects.</summary>
internal sealed record ObjectArrayRequest(string Rows, string Columns, string StepX, string StepY);
internal sealed record ObjectArrayRow(int Row, int Column, ForgeSceneEntity Source, ForgeTransform2D Pose, string Name)
{
    public override string ToString() => $"[{Row + 1},{Column + 1}] {Name} · X {Pose.PositionX:G17} / Y {Pose.PositionY:G17}";
}
internal sealed record ObjectArrayReview(ObjectArrayRow[] Rows, string? Error)
{
    internal bool CanApply => Error is null && Rows.Length > 0;
}

/// <summary>Conservative bounded layout for ordinary 2D objects; never mutates the selected originals.</summary>
internal static class ObjectArrayPlan
{
    internal const int MaximumNewObjects = 256;
    private const int MaximumSceneObjects = 2048;

    /// <summary>Require complete branches, known copyable components and local joint endpoints.</summary>
    internal static string? CheckSources(ForgeSceneManifest scene, IReadOnlySet<Guid> selected, IReadOnlySet<Guid> graphReferences)
    {
        if (selected.Count == 0 || selected.Count > MaximumNewObjects ||
            scene.Entities.Length >= MaximumSceneObjects) return "ObjectArrayLimit";
        var sources = scene.Entities.Where(entity => selected.Contains(entity.Id)).ToArray();
        if (sources.Length != selected.Count || sources.Select(entity => entity.Id).Distinct().Count() != selected.Count)
            return "ObjectArrayStale";
        if (graphReferences.Overlaps(selected) ||
            GridErasePolicy.GraphReferences(JsonSerializer.SerializeToUtf8Bytes(scene.Settings)).Overlaps(selected))
            return "ObjectArrayBindings";
        if (scene.Entities.Any(entity => !selected.Contains(entity.Id) && entity.ParentId is Guid parent && selected.Contains(parent)))
            return "ObjectArrayBranch";
        foreach (var source in sources)
        {
            if (source.ParentId is Guid parent && !selected.Contains(parent)) return "ObjectArrayBranch";
            if (source.PrefabInstance is not null || source.Components.Any(component => component.TypeId is not
                ("forge.transform2d" or "forge.sprite2d" or SceneSpriteRegion.TypeId or SceneSpritePresentation.TypeId or
                 SceneSpriteAnimation.TypeId or SceneMaterials.TypeId or SceneBox2D.TypeId or SceneDistanceJoint2D.TypeId or
                 SceneLighting2D.TypeId or SceneShadow2D.TypeId or SceneParticleEmitter.TypeId)))
                return "ObjectArrayUnsupported";
            if (source.Components.Select(c => c.TypeId).Distinct(StringComparer.Ordinal).Count() != source.Components.Length ||
                !InspectorTransformRules.IsValid(ForgeSceneTransform2D.Read(source))) return "ObjectArrayBounds";
        }
        try
        {
            foreach (var source in sources)
                if (SceneBox2D.Read(source) is { } box && (box.TriggerAction != 0 || box.TargetScene.HasValue))
                    return "ObjectArrayBindings";
            foreach (var entity in scene.Entities)
                if (SceneDistanceJoint2D.Read(entity) is { } joint && selected.Contains(entity.Id) != selected.Contains(joint.Target))
                    return "ObjectArrayExternalJoint";
            SceneDistanceJoint2D.ValidateScene(scene.Entities);
        }
        catch (InvalidDataException) { return "ObjectArrayExternalJoint"; }
        return null;
    }

    /// <summary>Review the exact positions and names, without clipping coordinates or skipping objects.</summary>
    internal static ObjectArrayReview Review(ForgeSceneManifest scene, IReadOnlySet<Guid> selected,
        ObjectArrayRequest request, string? sourceError)
    {
        if (sourceError is not null) return new([], sourceError);
        if (!int.TryParse(request.Rows, NumberStyles.None, CultureInfo.InvariantCulture, out int rows) ||
            !int.TryParse(request.Columns, NumberStyles.None, CultureInfo.InvariantCulture, out int columns) ||
            !double.TryParse(request.StepX.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double dx) ||
            !double.TryParse(request.StepY.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double dy) ||
            rows is < 1 or > 32 || columns is < 1 or > 32 || rows * columns < 2 ||
            !double.IsFinite(dx) || !double.IsFinite(dy) || Math.Abs(dx) > 20000 || Math.Abs(dy) > 20000 ||
            columns > 1 && dx == 0 || rows > 1 && dy == 0)
            return new([], "ObjectArrayInput");
        int count = (rows * columns - 1) * selected.Count;
        if (count > MaximumNewObjects || scene.Entities.Length + count > MaximumSceneObjects)
            return new([], "ObjectArrayLimit");
        var sources = scene.Entities.Where(entity => selected.Contains(entity.Id)).ToArray();
        var result = new List<ObjectArrayRow>(count);
        for (int r = 0; r < rows; r++)
        for (int c = 0; c < columns; c++)
        {
            if (r == 0 && c == 0) continue;
            foreach (var source in sources)
            {
                var old = ForgeSceneTransform2D.Read(source);
                var pose = old with { PositionX = old.PositionX + c * dx, PositionY = old.PositionY + r * dy };
                var name = source.Name + $" [{r + 1},{c + 1}]";
                if (!InspectorTransformRules.IsValid(pose) || !GroupRenamePlan.ValidName(name)) return new([], "ObjectArrayBounds");
                result.Add(new(r, c, source, pose, name));
            }
        }
        if (result.Count != count) return new([], "ObjectArrayStale");
        // The entire new authored scene must remain within its real renderer/physics budgets,
        // including disabled objects, rather than producing a draft that fails ordinary Save.
        bool Exceeds(string type, int limit) =>
            scene.Entities.Count(entity => entity.Components.Any(c => c.TypeId == type)) +
            result.Count(row => row.Source.Components.Any(c => c.TypeId == type)) > limit;
        if (Exceeds(SceneDistanceJoint2D.TypeId, SceneDistanceJoint2D.Limit)) return new([], "ObjectArrayLimit");
        if (Exceeds(SceneLighting2D.TypeId, SceneLighting2D.Limit)) return new([], "LightLimit");
        if (Exceeds(SceneShadow2D.TypeId, SceneShadow2D.Limit)) return new([], "ShadowLimit");
        if (Exceeds(SceneParticleEmitter.TypeId, ParticleSimulation.EmitterLimit)) return new([], "ParticleLimit");
        return new(result.ToArray(), null);
    }

    /// <summary>Each array cell has an independent complete identity map for parents and joint endpoints.</summary>
    internal static ForgeSceneEntity[] Create(ObjectArrayReview review)
    {
        if (!review.CanApply) return [];
        var result = new List<ForgeSceneEntity>(review.Rows.Length);
        foreach (var cell in review.Rows.GroupBy(row => (row.Row, row.Column)))
        {
            var ids = cell.ToDictionary(row => row.Source.Id, _ => Guid.NewGuid());
            foreach (var row in cell)
            {
                var source = row.Source;
                var copy = ForgeSceneTransform2D.Write(source with
                {
                    Id = ids[source.Id], Name = row.Name,
                    ParentId = source.ParentId is Guid parent ? ids[parent] : null
                }, row.Pose);
                result.Add(SceneDistanceJoint2D.RemapCopy(copy, ids));
            }
        }
        return result.ToArray();
    }
}
