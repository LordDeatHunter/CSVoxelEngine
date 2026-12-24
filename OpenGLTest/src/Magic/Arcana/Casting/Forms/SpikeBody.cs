using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// One ice spike: it stands on the ground where the run raised it, pierces every mob in it that the run has not
/// pierced yet (the cast's damage and traits), touches the ground it broke through, and shatters after its stand.
/// </summary>
internal sealed class SpikeBody(FormCast cast, Vector3 foot, Vector3 heading, float height, float standSeconds,
    HashSet<Mob> struck)
    : SpellBody(cast, foot, heading * FormFlightConfig.HeadingScale, height * 0.5f)
{
    private bool _touched;

    public override SpellBodyShape Shape => SpellBodyShape.Spike;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var center = Position + Vector3.UnitY * (height * 0.5f);
        var half = MathF.Max(FormFlightConfig.SpikeMinHitHalf, height * FormFlightConfig.SpikeHitShare);
        while (FormTargets.FirstIn(world.Mobs, center, half, struck) is { } mob)
        {
            struck.Add(mob);
            world.Hit(Cast, mob, Cast.Damage, Position, Vector3.Normalize(heading + Vector3.UnitY));
        }
        if (!_touched)
        {
            _touched = true;
            world.Touch(Cast, new Vector3(MathF.Floor(Position.X), MathF.Floor(Position.Y - 0.5f), MathF.Floor(Position.Z)));
        }
        if (Age < standSeconds) return true;
        world.Impact(Cast, Position + Vector3.UnitY * (height * 0.55f), MathF.Max(0.8f, height * 0.7f));
        return false;
    }
}
