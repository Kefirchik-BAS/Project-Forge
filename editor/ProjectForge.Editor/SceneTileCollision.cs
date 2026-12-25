using System.Security.Cryptography;
using System.Text;

namespace ProjectForge.Editor;

/// <summary>Build hidden static collision bodies only for merged regions, never one entity per decorative tile.</summary>
internal static class SceneTileCollision
{
    /// <summary>IDs are deterministic for the same geometry and cannot collide with authored scene IDs.</summary>
    internal static ForgeSceneEntity[] Build(SceneTileMap map, IReadOnlyList<ForgeSceneEntity> authored)
    {
        var used=authored.Select(e=>e.Id).ToHashSet();
        var result=new List<ForgeSceneEntity>(map.CollisionRects.Count);
        foreach(var rect in map.CollisionRects)
        {
            Guid id;
            int salt=0;
            do
            {
                string key=FormattableString.Invariant($"forge.tile.collider.v1/{rect.X}/{rect.Y}/{rect.Width}/{rect.Height}/{salt++}");
                id=new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0,16));
            } while(id==Guid.Empty||!used.Add(id));
            var name=FormattableString.Invariant($"TileMap2D [{rect.Center.X:0.##}, {rect.Center.Y:0.##}]");
            var entity=ForgeSceneTransform2D.Write(new ForgeSceneEntity {Id=id,Name=name,Enabled=true},
                new ForgeTransform2D(rect.Center.X,rect.Center.Y,0,1,1));
            result.Add(SceneBox2D.Write(entity,new SceneBox2D(rect.Width,rect.Height,Layer:map.CollisionLayer,CollidesWith:map.CollisionMask)));
        }
        return result.ToArray();
    }
}
