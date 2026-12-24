using System;
using System.Collections.Generic;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A lance in flight: straight, in short sub-steps, through every mob in its way (each takes the cast's damage and
/// traits once) until its reach is spent or a solid cell stops it, which the traits then touch.
/// </summary>
internal sealed class LanceBody(FormCast cast)
    : SpellBody(cast, cast.Origin, cast.Direction * FormFlightConfig.LanceSpeed,
        MathF.Max(FormFlightConfig.LanceHalfExtent, cast.Reading.Size * 0.5f))
{
    private readonly HashSet<Mob> _pierced = [];
    private float _flown;

    public override SpellBodyShape Shape => SpellBodyShape.Lance;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var direction = Cast.Direction;
        var remaining = FormFlightConfig.LanceSpeed * MathF.Max(0f, deltaTime);
        while (remaining > 0f)
        {
            var step = MathF.Min(remaining, SpellConfig.ProjectileMaxStepBlocks);
            remaining -= step;
            var position = Position;
            var open = BodySweep.Move(ref position, direction * step, FormFlightConfig.LanceHalfExtent * 0.5f, world.Chunks, out var cell);
            Position = position;
            while (FormTargets.FirstIn(world.Mobs, Position, Radius, _pierced) is { } mob)
            {
                _pierced.Add(mob);
                world.Hit(Cast, mob, Cast.Damage, Position - direction, direction);
                world.Impact(Cast, Position, 0.8f);
            }
            if (!open)
            {
                world.Touch(Cast, cell);
                world.Land(Cast, Position, 1f, _pierced.Count > 0);
                return false;
            }
            _flown += step;
            if (_flown < Cast.Reading.Reach) continue;
            world.Land(Cast, Position, 1f, _pierced.Count > 0);
            return false;
        }
        return true;
    }
}
