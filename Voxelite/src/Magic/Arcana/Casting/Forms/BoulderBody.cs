using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A boulder in flight: it falls under its gravity in short sub-steps and lands on the first mob its body touches or
/// the first solid cell that stops it. The mob it lands on takes the cast's whole damage, every other mob within its
/// splash a share of it, and all of them the spell's traits; a cell it lands on is touched by the traits. It breaks
/// nothing. A bouncing boulder rebounds off a block (once per point of <see cref="FormTuning.Bounces"/>, keeping
/// <see cref="FieldTraitsConfig.BounceKeep"/> of its speed); a seeking one that lands on the ground rolls after the
/// nearest mob for a while before it bursts; a phasing one falls through blocks and bursts where its arc comes down
/// to the height it was aimed at.
/// </summary>
internal sealed class BoulderBody(FormCast cast, Vector3 velocity, float gravity)
    : SpellBody(cast, cast.Origin, velocity, MathF.Max(0.15f, cast.Reading.Size * CircleCastConfig.BoulderRadiusPerSize))
{
    private int _bounces = cast.Traits.Tuning.Bounces;
    private float _rolled = -1f;

    public override bool Update(float deltaTime)
    {
        if (_rolled >= 0f) return Roll(deltaTime);
        var world = Cast.World;
        var phases = Cast.Traits.Tuning.Phase > 0;
        var half = new Vector3(Radius * 0.5f);
        var remaining = Math.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var dt = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks / MathF.Max(Velocity.Length(), 1f));
            remaining -= dt;
            Velocity -= Vector3.UnitY * (gravity * dt);
            var movement = Velocity * dt;

            if (phases)
            {
                Position += movement;
                if (world.Shatters(Position)) world.Shatter(Position);
                if (Velocity.Y < 0f && Position.Y <= Cast.Target.Y)
                {
                    Land(null, null);
                    return false;
                }
            }
            else
            {
                var next = BoxSweep.MoveOnAxis(Position, movement.X, 0, half, world.Chunks, out var hitX);
                next = BoxSweep.MoveOnAxis(next, movement.Z, 2, half, world.Chunks, out var hitZ);
                next = BoxSweep.MoveOnAxis(next, movement.Y, 1, half, world.Chunks, out var hitY);
                Position = next;
                if (hitX || hitY || hitZ)
                {
                    var axis = hitY ? 1 : hitX ? 0 : 2;
                    var sign = MathF.Sign(axis == 1 ? movement.Y : axis == 0 ? movement.X : movement.Z);
                    var probe = BoxSweep.OffsetAxis(Position, axis, sign * (half.X + BoxSweep.StepSize));
                    var cell = new Vector3(MathF.Floor(probe.X), MathF.Floor(probe.Y), MathF.Floor(probe.Z));
                    if (_bounces > 0)
                    {
                        _bounces--;
                        world.Touch(Cast, cell);
                        Velocity = Rebound(Velocity, axis);
                        world.Impact(Cast, Position, MathF.Max(1f, Radius * 2f));
                        continue;
                    }
                    if (hitY && sign < 0 && Cast.Traits.Tuning.Seek > 0)
                    {
                        world.Touch(Cast, cell);
                        _rolled = 0f;
                        return true;
                    }
                    Land(null, cell);
                    return false;
                }
            }

            if (ThrownProjectile.FindMobHit(Position, Radius, world.Mobs) is not { } mob) continue;
            Land(mob, null);
            return false;
        }
        return true;
    }

    /// <summary>A velocity rebounding off a face across <paramref name="axis"/>: that part turned back, all of it
    /// kept to <see cref="FieldTraitsConfig.BounceKeep"/>.</summary>
    public static Vector3 Rebound(Vector3 velocity, int axis)
    {
        var turned = axis switch
        {
            0 => velocity with { X = -velocity.X },
            1 => velocity with { Y = -velocity.Y },
            _ => velocity with { Z = -velocity.Z },
        };
        return turned * FieldTraitsConfig.BounceKeep;
    }

    // On the ground, after the nearest mob, until it touches one or its time is up
    private bool Roll(float deltaTime)
    {
        var world = Cast.World;
        _rolled += deltaTime;
        var seek = Cast.Traits.Tuning.Seek;
        var prey = Seeking.Nearest(world.Mobs, Position, FieldTraitsConfig.SeekReach * seek);
        if (prey == null || _rolled > FieldTraitsConfig.SeekRollSeconds)
        {
            Land(null, null);
            return false;
        }
        var way = (prey.Position - Position) with { Y = 0f };
        if (way.LengthSquared() > 1e-4f) way = Vector3.Normalize(way);
        Velocity = way * FieldTraitsConfig.SeekRollSpeed;
        var half = new Vector3(Radius * 0.5f);
        var next = BoxSweep.MoveOnAxis(Position, Velocity.X * deltaTime, 0, half, world.Chunks, out _);
        next = BoxSweep.MoveOnAxis(next, Velocity.Z * deltaTime, 2, half, world.Chunks, out _);
        // Down onto the ground it rolls over
        Position = BoxSweep.MoveOnAxis(next, -gravity * 0.05f, 1, half, world.Chunks, out _);
        if (ThrownProjectile.FindMobHit(Position, Radius, world.Mobs) is not { } mob) return true;
        Land(mob, null);
        return false;
    }

    private void Land(Mob? struck, Vector3? cell)
    {
        var world = Cast.World;
        var direction = Velocity.LengthSquared() > 1e-6f ? Vector3.Normalize(Velocity) : -Vector3.UnitY;
        var hit = struck != null && world.Hit(Cast, struck, Cast.Damage, Position - direction, direction);
        if (cell is { } touched) world.Touch(Cast, touched);

        var splash = Radius * CircleCastConfig.BoulderSplashPerRadius;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, splash, struck))
        {
            var away = mob.Position - Position;
            hit |= world.Hit(Cast, mob, Cast.Damage * CircleCastConfig.BoulderSplashShare, Position,
                away.LengthSquared() > 1e-6f ? Vector3.Normalize(away) : direction);
        }
        world.Land(Cast, Position, MathF.Max(1f, Radius * 4f), hit);
    }
}
