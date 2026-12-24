using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A slam field: a ring of the reading's size on the ground. For <see cref="FieldFormsConfig.SlamRiseSeconds"/> every
/// mob standing in it (within <see cref="FieldFormsConfig.SlamHeightBlocks"/> above it) is lifted, the higher for each
/// point of lift; they hang for a beat (a share of the reading's duration); then every mob in the ring takes the cast's
/// damage and traits and the lifted ones are thrown down, the harder for heavy. Bosses and big mobs keep their feet
/// (<see cref="SpellGrip"/>) but still take the slam. The ring centers on a mob with stuck metal near the aimed spot,
/// or with seek on the nearest mob there, and returns missiles over it while it bounces; a phasing ring is laid under
/// the first mob behind the wall the aim meets (<see cref="PhaseRay.TargetOf"/>).
/// </summary>
internal sealed class SlamBody : SpellBody
{
    private readonly HashSet<Mob> _held = [];
    private readonly float _rise;
    private readonly float _hang;
    private bool _thrown;

    public SlamBody(FormCast cast)
        : base(cast, Center(cast), Vector3.Zero, MathF.Max(1.5f, cast.Reading.Size * FieldFormsConfig.SlamRadiusPerSize))
    {
        _rise = FieldFormsConfig.SlamRiseSeconds;
        _hang = MathF.Max(0.2f, cast.Reading.Duration * FieldFormsConfig.SlamHangPerDuration);
    }

    public override SpellBodyShape Shape => SpellBodyShape.Slam;

    /// <summary>Seconds from the cast to the throw.</summary>
    public float ThrowAt => _rise + _hang;

    /// <summary>Whether <paramref name="mob"/> stands in a ring of <paramref name="radius"/> lying on <paramref name="center"/>.</summary>
    public static bool Holds(Vector3 center, float radius, Mob mob)
    {
        var flat = (mob.Position - center) with { Y = 0f };
        var reach = radius + mob.BodyHalfExtent;
        var above = mob.Position.Y - center.Y;
        return flat.LengthSquared() <= reach * reach && above >= -1f && above <= FieldFormsConfig.SlamHeightBlocks;
    }

    // Where the ring lies: under a mob that draws gravity near the aimed spot, else (seeking) under the nearest mob
    // there, else under the aimed spot itself
    private static Vector3 Center(FormCast cast)
    {
        var world = cast.World;
        var at = PhaseRay.TargetOf(cast);
        foreach (var mob in SpellTargeting.Within(world.Mobs, at, FieldFormsConfig.SlamMetalReach))
        {
            if (!StuckMetal.Has(mob)) continue;
            at = mob.Position;
            break;
        }
        if (at == cast.Target && cast.Traits.Tuning.Seek > 0
            && Seeking.Nearest(world.Mobs, at, FieldTraitsConfig.SeekReach * cast.Traits.Tuning.Seek) is { } prey)
            at = prey.Position;
        return world.GroundUnder(at, FieldFormsConfig.SlamGroundSearchBlocks);
    }

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        if (tuning.Bounces > 0) world.Missiles.ReturnWithin(Cast.Caster, Position + Vector3.UnitY * 1.5f, Radius);

        if (_thrown) return Age < ThrowAt + FieldFormsConfig.SlamAfterSeconds;
        if (Age < _rise)
        {
            var rise = FieldFormsConfig.SlamRiseSpeed * (1f + FieldFormsConfig.SlamRisePerLift * tuning.Lift);
            foreach (var mob in SpellTargeting.Within(world.Mobs, Position, Radius + FieldFormsConfig.SlamHeightBlocks + 1f))
                if (Holds(Position, Radius, mob) && SpellGrip.Lift(mob, rise)) _held.Add(mob);
            return true;
        }
        if (Age < ThrowAt)
        {
            // Hanging: each tick's fall undone
            foreach (var mob in _held)
                if (SpellGrip.CanTouch(mob)) SpellGrip.Lift(mob, BodyMotion.Gravity * deltaTime);
            return true;
        }
        Throw();
        return true;
    }

    private void Throw()
    {
        _thrown = true;
        var world = Cast.World;
        var struck = false;
        var throwSpeed = FieldFormsConfig.SlamThrowSpeed * Cast.Traits.Tuning.Gravity;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, Radius + FieldFormsConfig.SlamHeightBlocks + 2f))
        {
            if (!_held.Contains(mob) && !Holds(Position, Radius, mob)) continue;
            struck |= world.Hit(Cast, mob, Cast.Damage, mob.Position + Vector3.UnitY, -Vector3.UnitY);
            // After the hit, so the throw wins over any lift its traits gave
            if (_held.Contains(mob) && SpellGrip.CanTouch(mob)) SpellGrip.Lift(mob, -throwSpeed);
        }
        world.Land(Cast, Position, Radius * 2f, struck);
    }
}
