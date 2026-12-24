using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Traits;

/// <summary>
/// The swirl a pulling spell leaves where it lands: for its seconds it draws every mob (<see cref="SpellGrip.Draw"/>),
/// drop and enemy missile within its radius toward its point, then it ends and lets them go. Drawn as a small
/// singularity in the spell's own strip.
/// </summary>
internal sealed class PullSwirlBody(FormCast cast, Vector3 at, float radius, float seconds)
    : SpellBody(cast, at, Vector3.Zero, 0.3f)
{
    public override SpellBodyShape Shape => SpellBodyShape.Singularity;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, radius))
            SpellGrip.Draw(mob, Position, FieldTraitsConfig.PullSwirlSpeed);
        var drops = world.Drops;
        for (var i = 0; i < drops.Count; i++)
        {
            var to = Position - drops[i].Position;
            if (to.LengthSquared() > radius * radius || to.LengthSquared() < 0.04f) continue;
            drops[i].Push(Vector3.Normalize(to) * (FieldTraitsConfig.PullSwirlSpeed * 2f * deltaTime));
        }
        world.Missiles.DrawWithin(Position, radius, 3f * deltaTime);
        return Age < MathF.Max(0.2f, seconds);
    }
}
