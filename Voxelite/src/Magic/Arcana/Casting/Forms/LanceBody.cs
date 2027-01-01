using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A lance in flight: straight, in short sub-steps, through every mob in its way (each takes the cast's damage and
/// traits once) until its reach is spent or a solid cell stops it, which the traits then touch. A seeking lance bends
/// toward the nearest mob ahead (<see cref="Steering"/>), a bouncing one glances off the block it meets once per point
/// of <see cref="FormTuning.Bounces"/> and flies on with what is left of its reach, and a phasing one passes through
/// blocks, shattering the glass and ice the world generated on its way.
/// </summary>
internal sealed class LanceBody(FormCast cast)
    : SpellBody(cast, cast.Origin, cast.Direction * FormFlightConfig.LanceSpeed,
        MathF.Max(FormFlightConfig.LanceHalfExtent, cast.Reading.Size * 0.5f))
{
    private readonly HashSet<Mob> _pierced = [];
    private Vector3 _heading = cast.Direction;
    private int _bounces = cast.Traits.Tuning.Bounces;
    private float _flown;

    public override SpellBodyShape Shape => SpellBodyShape.Lance;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        var remaining = FormFlightConfig.LanceSpeed * MathF.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var step = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks);
            remaining -= step;
            _heading = Steering.Toward(world, Position, _heading, tuning.Seek, step);
            var position = Position;
            Vector3 cell = default, normal = default;
            var open = true;
            if (tuning.Phase > 0)
            {
                position += _heading * step;
                if (world.Shatters(position)) world.Shatter(position);
            }
            else open = BodySweep.Move(ref position, _heading * step, FormFlightConfig.LanceHalfExtent * 0.5f, world.Chunks,
                out cell, out normal);
            Position = position;
            Pierce();
            _flown += step;
            if (!open)
            {
                world.Touch(Cast, cell);
                if (_bounces <= 0 || normal == Vector3.Zero || _flown >= Cast.Reading.Reach) return End();
                _bounces--;
                _heading = BoltBody.Reflect(_heading, normal);
                world.Impact(Cast, Position, 1.1f);
            }
            if (_flown >= Cast.Reading.Reach) return End();
        }
        Velocity = _heading * FormFlightConfig.LanceSpeed;
        return true;
    }

    // Every mob the lance's body overlaps that it has not pierced yet
    private void Pierce()
    {
        var world = Cast.World;
        while (FormTargets.FirstIn(world.Mobs, Position, Radius, _pierced) is { } mob)
        {
            _pierced.Add(mob);
            world.Hit(Cast, mob, Cast.Damage, Position - _heading, _heading);
            world.Impact(Cast, Position, 1.4f);
        }
    }

    private bool End()
    {
        Cast.World.Land(Cast, Position, 1f, _pierced.Count > 0);
        return false;
    }
}
