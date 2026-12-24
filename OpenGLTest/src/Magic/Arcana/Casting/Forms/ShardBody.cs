using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// One shard of a volley: it flies fast and nearly flat, deals its share of the cast's damage and the spell's traits
/// to the first mob its body touches and ends there, or sticks in the solid cell it hits (which the traits touch) for
/// <see cref="FormFlightConfig.ShardStickSeconds"/>, its view keeping the heading it flew in on. A seeking shard bends
/// toward the nearest mob ahead, a bouncing one glances off blocks (once per point) before it sticks, and a phasing one
/// passes through them. The volley lands once, when its last shard ends (<see cref="SharedLanding"/>).
/// </summary>
internal sealed class ShardBody(FormCast cast, Vector3 direction, SharedLanding landing)
    : SpellBody(cast, cast.Origin, direction * FormFlightConfig.ShardSpeed, FormFlightConfig.ShardHalfExtent)
{
    private int _bounces = cast.Traits.Tuning.Bounces;
    private float _flown;
    private float _stuckFor = -1f;

    public override SpellBodyShape Shape => SpellBodyShape.Shard;

    public override bool Update(float deltaTime)
    {
        if (_stuckFor >= 0f)
        {
            _stuckFor += deltaTime;
            if (_stuckFor < FormFlightConfig.ShardStickSeconds) return true;
            landing.Ended(Position, false);
            return false;
        }

        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        var remaining = MathF.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var speed = MathF.Max(Velocity.Length(), 1f);
            var dt = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks / speed);
            remaining -= dt;
            Velocity -= Vector3.UnitY * (FormFlightConfig.ShardGravity * dt);
            Velocity = Steering.Toward(world, Position, Vector3.Normalize(Velocity), tuning.Seek, Velocity.Length() * dt)
                       * Velocity.Length();
            var heading = Vector3.Normalize(Velocity);
            var position = Position;
            Vector3 cell = default, normal = default;
            var open = true;
            if (tuning.Phase > 0)
            {
                position += Velocity * dt;
                if (world.Shatters(position)) world.Shatter(position);
            }
            else open = BodySweep.Move(ref position, Velocity * dt, FormFlightConfig.ShardHalfExtent * 0.5f, world.Chunks,
                out cell, out normal);
            Position = position;
            if (!open)
            {
                world.Touch(Cast, cell);
                if (_bounces > 0 && normal != Vector3.Zero)
                {
                    _bounces--;
                    Velocity = BoltBody.Reflect(heading, normal) * (Velocity.Length() * FieldTraitsConfig.BounceKeep);
                    world.Impact(Cast, Position, 0.9f);
                    continue;
                }
                Velocity = heading * FormFlightConfig.HeadingScale;
                _stuckFor = 0f;
                return true;
            }
            if (FormTargets.FirstIn(world.Mobs, Position, FormFlightConfig.ShardHalfExtent) is { } mob)
            {
                world.Hit(Cast, mob, Cast.Damage * FormFlightConfig.ShardDamageShare, Position - heading, heading);
                world.Impact(Cast, Position, 1.1f);
                landing.Ended(Position, true);
                return false;
            }
            _flown += Velocity.Length() * dt;
            if (_flown < Cast.Reading.Reach) continue;
            landing.Ended(Position, false);
            return false;
        }
        return true;
    }
}
