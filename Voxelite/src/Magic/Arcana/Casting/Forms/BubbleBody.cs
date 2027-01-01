using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;
using VoxelEngine.Status;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A time bubble: a dome of the reading's size on the ground at the aimed spot. Every mob inside crawls under
/// <see cref="FieldFormsConfig.BubbleEffect"/> (refreshed while it stays) and takes the cast's damage and traits once,
/// when it first enters; every enemy missile inside keeps only <see cref="FieldFormsConfig.BubbleMissileShare"/> of its
/// speed and is held up against its fall, and leaves at its old speed once out of the dome or when the dome ends. A
/// bouncing bubble returns the missiles that reach it instead; a seeking one drifts after the nearest mob; a phasing one
/// is set down on the first mob behind the wall the aim meets (<see cref="PhaseRay.TargetOf"/>). Players are
/// never slowed. It ends after the reading's duration with a landing.
/// </summary>
internal sealed class BubbleBody : SpellBody
{
    private readonly float _life;
    private readonly HashSet<Mob> _touched = [];
    private readonly Dictionary<ThrownProjectile, Vector3> _slowed = new(ReferenceEqualityComparer.Instance);

    public BubbleBody(FormCast cast)
        : base(cast, cast.World.GroundUnder(PhaseRay.TargetOf(cast), FieldFormsConfig.SlamGroundSearchBlocks), Vector3.Zero,
            MathF.Max(1.5f, cast.Reading.Size * FieldFormsConfig.BubbleRadiusPerSize))
    {
        _life = MathF.Max(1f, cast.Reading.Duration);
    }

    public override SpellBodyShape Shape => SpellBodyShape.Bubble;

    public override float MaxLifeSeconds => _life + 0.5f;

    /// <summary>Whether <paramref name="point"/> lies inside a dome of <paramref name="radius"/> standing on
    /// <paramref name="center"/> (the half above the ground, and a block of slack below it).</summary>
    public static bool Holds(Vector3 center, float radius, Vector3 point) =>
        point.Y >= center.Y - 1f && Vector3.DistanceSquared(point, center) <= radius * radius;

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        var tuning = Cast.Traits.Tuning;
        if (tuning.Seek > 0
            && Seeking.Nearest(world.Mobs, Position, FieldTraitsConfig.SeekReach * tuning.Seek) is { } prey
            && Vector3.DistanceSquared(prey.Position with { Y = Position.Y }, Position) > 0.25f)
        {
            var way = Vector3.Normalize((prey.Position - Position) with { Y = 0f });
            Position = world.GroundUnder(Position + way * (FieldFormsConfig.BubbleSeekSpeed * deltaTime) + Vector3.UnitY,
                FieldFormsConfig.SlamGroundSearchBlocks);
        }

        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, Radius + 1.5f))
        {
            if (!Holds(Position, Radius + mob.BodyHalfExtent, mob.Position)) continue;
            StatusEffects.Apply(mob, FieldFormsConfig.BubbleEffect);
            if (!_touched.Add(mob)) continue;
            var inward = Position - mob.Position;
            world.Hit(Cast, mob, Cast.Damage, Position,
                inward.LengthSquared() > 1e-4f ? Vector3.Normalize(inward) : Vector3.UnitY);
        }

        if (tuning.Bounces > 0) world.Missiles.ReturnWithin(Cast.Caster, Position, Radius);
        else SlowMissiles();

        if (Age < _life) return true;
        ReleaseMissiles();
        world.Land(Cast, Position, Radius * 2f, _touched.Count > 0);
        return false;
    }

    private void SlowMissiles()
    {
        var missiles = Cast.World.Missiles;
        var all = missiles.All;
        for (var i = 0; i < all.Count; i++)
        {
            var missile = all[i];
            var inside = Holds(Position, Radius, missile.Position);
            if (_slowed.TryGetValue(missile, out var speed))
            {
                // Held to its crawl (its fall undone), or given its speed back once it is out
                missile.Redirect(inside && !missile.Landed ? speed * FieldFormsConfig.BubbleMissileShare : speed);
                if (!inside || missile.Landed || missile.IsExpired) _slowed.Remove(missile);
                continue;
            }
            if (!inside || !missiles.IsEnemy(missile)) continue;
            _slowed[missile] = missile.Velocity;
            missile.Redirect(missile.Velocity * FieldFormsConfig.BubbleMissileShare);
        }
        // A missile that ended inside leaves the list too
        if (_slowed.Count == 0) return;
        List<ThrownProjectile>? gone = null;
        foreach (var missile in _slowed.Keys)
            if (missile.Landed || missile.IsExpired) (gone ??= []).Add(missile);
        if (gone != null) foreach (var missile in gone) _slowed.Remove(missile);
    }

    private void ReleaseMissiles()
    {
        foreach (var (missile, speed) in _slowed) missile.Redirect(speed);
        _slowed.Clear();
    }
}
