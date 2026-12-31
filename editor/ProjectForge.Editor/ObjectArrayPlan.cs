using System.Globalization;
using System.Text.Json;
using ProjectForge.Gameplay;

namespace ProjectForge.Editor;

/// <summary>Placement shapes share the same copy validation and per-cell identity remapping.</summary>
internal enum ObjectArrayPattern { Grid, Border, Checkerboard, Staggered, Line, Ring }

/// <summary>Rows/columns or count include the original; ring radius uses StepX. Preview lists only new objects.</summary>
internal sealed record ObjectArrayRequest(string Rows, string Columns, string StepX, string StepY,
    ObjectArrayPattern Pattern = ObjectArrayPattern.Grid);
internal readonly record struct ObjectArrayCell(int Row,int Column,double X,double Y);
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

    /// <summary>Generate deterministic offsets around the unchanged first group; disabled inputs are ignored.</summary>
    internal static ObjectArrayCell[]? Cells(ObjectArrayRequest request)
    {
        bool linear=request.Pattern is ObjectArrayPattern.Line or ObjectArrayPattern.Ring;
        bool ring=request.Pattern==ObjectArrayPattern.Ring;
        if(!Enum.IsDefined(request.Pattern))return null;
        int rows=1;
        double dy=0;
        bool Parse(string input,out double value)=>double.TryParse(input.Replace(',', '.'),NumberStyles.Float,
            CultureInfo.InvariantCulture,out value)&&double.IsFinite(value)&&Math.Abs(value)<=20000;
        if((!linear&&(!int.TryParse(request.Rows,NumberStyles.None,CultureInfo.InvariantCulture,out rows)||rows is <1 or >32))||
            !int.TryParse(request.Columns,NumberStyles.None,CultureInfo.InvariantCulture,out int columns)||columns is <1 or >32||
            !Parse(request.StepX,out double dx)||(!ring&&!Parse(request.StepY,out dy)))return null;
        if(ring)
        {
            if(columns<2||dx<=0)return null;
            // Original is at the rightmost point of the ring; translations keep each branch's orientation.
            var ringCells=Enumerable.Range(1,columns-1).Select(c=>
            {
                double angle=2*Math.PI*c/columns;
                return new ObjectArrayCell(0,c,Math.Round(dx*(Math.Cos(angle)-1),9),Math.Round(dx*Math.Sin(angle),9));
            }).ToArray();
            return ringCells.Any(cell=>cell.X==0&&cell.Y==0)||
                ringCells.Select(cell=>(cell.X,cell.Y)).Distinct().Count()!=ringCells.Length?null:ringCells;
        }
        if(request.Pattern==ObjectArrayPattern.Line)
        {
            if(columns<2||(dx==0&&dy==0))return null;
            return Enumerable.Range(1,columns-1).Select(c=>new ObjectArrayCell(0,c,c*dx,c*dy)).ToArray();
        }
        if(rows*columns<2||columns>1&&dx==0||rows>1&&dy==0||
            request.Pattern==ObjectArrayPattern.Staggered&&rows>1&&dx==0)return null;
        var cells=new List<ObjectArrayCell>(rows*columns-1);
        for(int r=0;r<rows;r++)
        for(int c=0;c<columns;c++)
        {
            if(r==0&&c==0)continue;
            if(request.Pattern==ObjectArrayPattern.Border&&r>0&&r<rows-1&&c>0&&c<columns-1)continue;
            if(request.Pattern==ObjectArrayPattern.Checkerboard&&(r+c)%2!=0)continue;
            double offset=request.Pattern==ObjectArrayPattern.Staggered&&r%2!=0?dx/2:0;
            cells.Add(new(r,c,c*dx+offset,r*dy));
        }
        return cells.Count>0?cells.ToArray():null;
    }

    /// <summary>Review the exact positions and names, without clipping coordinates or skipping objects.</summary>
    internal static ObjectArrayReview Review(ForgeSceneManifest scene, IReadOnlySet<Guid> selected,
        ObjectArrayRequest request, string? sourceError)
    {
        if (sourceError is not null) return new([], sourceError);
        var cells=Cells(request);
        if(cells is null)return new([],"ObjectArrayInput");
        int count=cells.Length*selected.Count;
        if (count > MaximumNewObjects || scene.Entities.Length + count > MaximumSceneObjects)
            return new([], "ObjectArrayLimit");
        var sources = scene.Entities.Where(entity => selected.Contains(entity.Id)).ToArray();
        var result = new List<ObjectArrayRow>(count);
        foreach(var cell in cells)
        foreach (var source in sources)
        {
            var old = ForgeSceneTransform2D.Read(source);
            var pose = old with { PositionX = old.PositionX + cell.X, PositionY = old.PositionY + cell.Y };
            var name = source.Name + $" [{cell.Row + 1},{cell.Column + 1}]";
            if (!InspectorTransformRules.IsValid(pose) || !GroupRenamePlan.ValidName(name)) return new([], "ObjectArrayBounds");
            result.Add(new(cell.Row, cell.Column, source, pose, name));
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
