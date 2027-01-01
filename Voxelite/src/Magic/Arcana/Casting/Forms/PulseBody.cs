using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// An echo pulse: a hoop facing its flight that leaves the staff's tip at <see cref="FieldFormsConfig.PulseSpeed"/> and
/// grows from <see cref="FieldFormsConfig.PulseStartRadius"/> to its full radius over the reading's reach, passing
/// through every block. Each mob inside the disk it sweeps is hit once for the cast's damage and traits and shoved along
/// its flight (a boss or a big mob keeps its feet). Each cell its disk crosses that holds a <c>shatters</c> block the
/// world generated breaks (<see cref="FormWorld.Shatter"/>); glass or ice a player placed stays, since the game knows
/// which cells a player placed (<see cref="Chunks.ChunkManager.IsPlayerPlaced"/>). A seeking ring bends toward the
/// nearest mob ahead; a bouncing one returns the missiles it meets. It lands where its reach ends.
/// </summary>
internal sealed class PulseBody : SpellBody
{
    private readonly HashSet<Mob> _hit = [];
    private readonly float _range;
    private readonly float _endRadius;
    private Vector3 _direction;
    private float _traveled;

    public PulseBody(FormCast cast)
        : base(cast, cast.Origin, cast.Direction * FieldFormsConfig.PulseSpeed, FieldFormsConfig.PulseStartRadius)
    {
        _direction = cast.Direction;
        _range = MathF.Max(4f, cast.Reading.Reach);
        _endRadius = MathF.Max(1f, cast.Reading.Size * FieldFormsConfig.PulseRadiusPerSize);
    }

    public override SpellBodyShape Shape => SpellBodyShape.Pulse;

    /// <summary>The ring's radius once it has flown <paramref name="traveled"/> of <paramref name="range"/> blocks.</summary>
    public static float RadiusAt(float traveled, float range, float endRadius) =>
        float.Lerp(FieldFormsConfig.PulseStartRadius, endRadius, Math.Clamp(traveled / MathF.Max(range, 1e-3f), 0f, 1f));

    /// <summary>
    /// Whether <paramref name="point"/> (a body <paramref name="halfExtent"/> across) lies in the disk a ring of
    /// <paramref name="radius"/> swept flying <paramref name="step"/> blocks from <paramref name="from"/> along the unit
    /// <paramref name="direction"/>.
    /// </summary>
    public static bool Sweeps(Vector3 from, Vector3 direction, float step, float radius, Vector3 point, float halfExtent)
    {
        var rel = point - from;
        var along = Vector3.Dot(rel, direction);
        var slack = FieldFormsConfig.PulseThickness * 0.5f + halfExtent;
        if (along < -slack || along > step + slack) return false;
        return (rel - direction * along).LengthSquared() <= (radius + halfExtent) * (radius + halfExtent);
    }

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        if (tuning.Seek > 0
            && Seeking.Nearest(world.Mobs, Position, FieldTraitsConfig.SeekReach * tuning.Seek, _direction) is { } prey)
            _direction = Seeking.Turn(_direction, prey.Position - Position, FieldFormsConfig.PulseSeekTurn * tuning.Seek * deltaTime);

        var from = Position;
        var step = FieldFormsConfig.PulseSpeed * deltaTime;
        _traveled += step;
        Position += _direction * step;
        Velocity = _direction * FieldFormsConfig.PulseSpeed;
        Radius = RadiusAt(_traveled, _range, _endRadius);

        foreach (var mob in SpellTargeting.Within(world.Mobs, from, Radius + step + 2f))
        {
            if (_hit.Contains(mob) || !Sweeps(from, _direction, step, Radius, mob.Position, mob.BodyHalfExtent)) continue;
            _hit.Add(mob);
            world.Hit(Cast, mob, Cast.Damage, from, _direction);
            if (!mob.IsMidAttack && !SpellGrip.Resists(mob)) mob.Shove(_direction, FieldFormsConfig.PulseShoveSpeed);
        }
        ShatterDisk();
        if (tuning.Bounces > 0) world.Missiles.ReturnWithin(Cast.Caster, Position, Radius);

        if (_traveled < _range) return true;
        world.Land(Cast, Position, Radius * 2f, _hit.Count > 0);
        return false;
    }

    // The cells the ring's disk passes, rim first, at most a few a step
    private void ShatterDisk()
    {
        var world = Cast.World;
        var across = MathF.Abs(_direction.Y) < 0.9f ? Vector3.UnitY : Vector3.UnitX;
        var u = Vector3.Normalize(Vector3.Cross(_direction, across));
        var v = Vector3.Cross(_direction, u);
        var broken = 0;
        for (var ring = Radius; ring > -0.3f && broken < FieldFormsConfig.PulseShattersPerStep; ring -= 0.6f)
        {
            var reach = MathF.Max(0f, ring);
            var points = reach < 0.3f ? 1 : Math.Clamp((int)(MathF.Tau * reach / 0.6f), 6, 48);
            for (var i = 0; i < points && broken < FieldFormsConfig.PulseShattersPerStep; i++)
            {
                var angle = MathF.Tau * i / points;
                var at = Position + (u * MathF.Cos(angle) + v * MathF.Sin(angle)) * reach;
                if (world.Shatters(at) && world.Shatter(at)) broken++;
            }
        }
    }
}
