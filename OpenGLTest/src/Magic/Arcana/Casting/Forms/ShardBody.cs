using System;
using System.Numerics;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// One shard of a volley: it flies fast and nearly flat, deals its share of the cast's damage and the spell's traits
/// to the first mob its body touches and ends there, or sticks in the solid cell it hits (which the traits touch) for
/// <see cref="FormFlightConfig.ShardStickSeconds"/>, its view keeping the heading it flew in on.
/// </summary>
internal sealed class ShardBody(FormCast cast, Vector3 direction)
    : SpellBody(cast, cast.Origin, direction * FormFlightConfig.ShardSpeed, FormFlightConfig.ShardHalfExtent)
{
    private float _flown;
    private float _stuckFor = -1f;

    public override SpellBodyShape Shape => SpellBodyShape.Shard;

    public override bool Update(float deltaTime)
    {
        if (_stuckFor >= 0f)
        {
            _stuckFor += deltaTime;
            return _stuckFor < FormFlightConfig.ShardStickSeconds;
        }

        var world = Cast.World;
        var remaining = MathF.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var dt = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks / MathF.Max(Velocity.Length(), 1f));
            remaining -= dt;
            Velocity -= Vector3.UnitY * (FormFlightConfig.ShardGravity * dt);
            var heading = Vector3.Normalize(Velocity);
            var position = Position;
            var open = BodySweep.Move(ref position, Velocity * dt, FormFlightConfig.ShardHalfExtent * 0.5f, world.Chunks, out var cell);
            Position = position;
            if (!open)
            {
                world.Touch(Cast, cell);
                Velocity = heading * FormFlightConfig.HeadingScale;
                _stuckFor = 0f;
                return true;
            }
            if (FormTargets.FirstIn(world.Mobs, Position, FormFlightConfig.ShardHalfExtent) is { } mob)
            {
                world.Hit(Cast, mob, Cast.Damage * FormFlightConfig.ShardDamageShare, Position - heading, heading);
                world.Impact(Cast, Position, 0.7f);
                return false;
            }
            _flown += Velocity.Length() * dt;
            if (_flown >= Cast.Reading.Reach) return false;
        }
        return true;
    }
}
