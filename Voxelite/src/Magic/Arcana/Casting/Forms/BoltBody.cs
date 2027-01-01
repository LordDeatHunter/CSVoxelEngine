using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A bolt in flight: straight from where the cast left, by the flight and stop rules every spell bolt has
/// (<see cref="SpellProjectile"/>: a solid cell, the first non-air cell its center enters, a mob's body, or its
/// range). Where it lands it deals the cast's damage and applies its traits. A bouncing bolt glances off a block it
/// meets (once per point of <see cref="FormTuning.Bounces"/>) and flies on with what is left of its range; a seeking one
/// curves toward the nearest mob ahead; a phasing one passes through blocks (<see cref="PhaseRay"/>).
/// </summary>
internal sealed class BoltBody : SpellBody
{
    private SpellProjectile _flight;
    private float _left;
    private int _bounces;

    public BoltBody(FormCast cast, float range)
        : base(cast, cast.Origin, cast.Direction * SpellConfig.ProjectileSpeed, CircleCastConfig.PlainBoltRadius)
    {
        _flight = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, range);
        _left = range;
        _bounces = cast.Traits.Tuning.Bounces;
    }

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        if (tuning.Seek > 0) Steer(deltaTime, tuning.Seek);
        if (tuning.Phase > 0) return Phase(deltaTime);

        var flight = _flight.Update(deltaTime, world.Chunks, world.Mobs);
        Position = _flight.Position;
        switch (flight)
        {
            case SpellFlight.Flying:
                return true;
            case SpellFlight.HitMob:
                var struck = world.Hit(Cast, _flight.HitMob!, Cast.Damage, _flight.Origin, _flight.Direction);
                world.Land(Cast, Position, 1f, struck);
                return false;
            case SpellFlight.HitCell:
                world.Touch(Cast, _flight.ImpactCell);
                if (_bounces > 0 && Bounce()) return true;
                world.Land(Cast, Position, 1f, false);
                return false;
            default:
                world.Land(Cast, Position, 1f, false);
                return false;
        }
    }

    /// <summary>The unit direction <paramref name="direction"/> mirrored off a face whose unit normal is
    /// <paramref name="normal"/>.</summary>
    public static Vector3 Reflect(Vector3 direction, Vector3 normal) =>
        Vector3.Normalize(direction - 2f * Vector3.Dot(direction, normal) * normal);

    // Off the face it hit, on with what is left of its range
    private bool Bounce()
    {
        var left = _left - _flight.Traveled;
        if (left <= 0.5f || _flight.ImpactNormal == Vector3.Zero) return false;
        _bounces--;
        var direction = Reflect(_flight.Direction, _flight.ImpactNormal);
        Restart(Position + _flight.ImpactNormal * 0.2f, direction, left);
        Cast.World.Impact(Cast, Position, 0.6f);
        return true;
    }

    // A little each step toward the nearest mob ahead
    private void Steer(float deltaTime, int seek)
    {
        if (Seeking.Nearest(Cast.World.Mobs, Position, FieldTraitsConfig.SeekReach * seek, _flight.Direction) is not { } prey) return;
        var turned = Seeking.Turn(_flight.Direction, prey.Position - Position, FieldTraitsConfig.SeekTurnRate * seek * deltaTime);
        if (Vector3.DistanceSquared(turned, _flight.Direction) < 1e-8f) return;
        Restart(Position, turned, _left - _flight.Traveled);
    }

    // Through blocks to the first mob, shattering generated glass and ice
    private bool Phase(float deltaTime)
    {
        var world = Cast.World;
        var step = MathF.Min(SpellConfig.ProjectileSpeed * deltaTime, _left);
        var mob = PhaseRay.Walk(world, Position, _flight.Direction, step, out var end);
        Position = end;
        _left -= step;
        if (mob != null)
        {
            var struck = world.Hit(Cast, mob, Cast.Damage, Position - _flight.Direction, _flight.Direction);
            world.Land(Cast, Position, 1f, struck);
            return false;
        }
        Restart(Position, _flight.Direction, _left);
        if (_left > 0f) return true;
        world.Land(Cast, Position, 1f, false);
        return false;
    }

    private void Restart(Vector3 from, Vector3 direction, float range)
    {
        _left = MathF.Max(0f, range);
        _flight = new SpellProjectile(from, direction, SpellConfig.ProjectileSpeed, _left);
        Position = from;
        Velocity = direction * SpellConfig.ProjectileSpeed;
    }
}
