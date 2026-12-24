using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A boulder in flight: it falls under its gravity in short sub-steps and lands on the first mob its body touches or
/// the first solid cell that stops it. The mob it lands on takes the cast's whole damage, every other mob within its
/// splash a share of it, and all of them the spell's traits; a cell it lands on is touched by the traits. It breaks
/// nothing.
/// </summary>
internal sealed class BoulderBody(FormCast cast, Vector3 velocity, float gravity)
    : SpellBody(cast, cast.Origin, velocity, MathF.Max(0.15f, cast.Reading.Size * CircleCastConfig.BoulderRadiusPerSize))
{
    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var half = new Vector3(Radius * 0.5f);
        var remaining = Math.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var dt = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks / MathF.Max(Velocity.Length(), 1f));
            remaining -= dt;
            Velocity -= Vector3.UnitY * (gravity * dt);
            var movement = Velocity * dt;

            var next = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, world.Chunks, out var hitX);
            next = BoxSweep.MoveOnAxis(next, movement.Z, 2, half, world.Chunks, out var hitZ);
            next = BoxSweep.MoveOnAxis(next, movement.Y, 1, half, world.Chunks, out var hitY);
            Position = next;
            if (hitX || hitY || hitZ)
            {
                var axis = hitY ? 1 : hitX ? 0 : 2;
                var sign = MathF.Sign(axis == 1 ? movement.Y : axis == 0 ? movement.X : movement.Z);
                var probe = BoxSweep.OffsetAxis(Position, axis, sign * (half.X + BoxSweep.StepSize));
                Land(null, new Vector3(MathF.Floor(probe.X), MathF.Floor(probe.Y), MathF.Floor(probe.Z)));
                return false;
            }

            if (ThrownProjectile.FindMobHit(Position, Radius, world.Mobs) is not { } mob) continue;
            Land(mob, null);
            return false;
        }
        return true;
    }

    private void Land(Mob? struck, Vector3? cell)
    {
        var world = Cast.World;
        var direction = Velocity.LengthSquared() > 1e-6f ? Vector3.Normalize(Velocity) : -Vector3.UnitY;
        if (struck != null) world.Hit(Cast, struck, Cast.Damage, Position - direction, direction);
        if (cell is { } touched) world.Touch(Cast, touched);

        var splash = Radius * CircleCastConfig.BoulderSplashPerRadius;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, splash, struck))
        {
            var away = mob.Position - Position;
            world.Hit(Cast, mob, Cast.Damage * CircleCastConfig.BoulderSplashShare, Position,
                away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : direction);
        }
        world.Impact(Cast, Position, MathF.Max(1f, Radius * 4f));
    }
}
