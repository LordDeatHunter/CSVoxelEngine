using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A hunger maw. For the reading's duration it flies from the staff's tip at <see cref="FieldFormsConfig.MawSpeed"/>,
/// turning toward the nearest food it senses: a mob a spell may hit (one it has not just bitten) or, failing that, a
/// wild plant (<see cref="IsPlant"/>). A mob it touches is bitten for the cast's damage and traits; a plant cell it
/// passes is grazed (touched by the traits, never broken). Every meal counts on the cast (<see cref="FormCast.Meals"/>,
/// which a devouring spell's hits grow with) and grows the maw. A solid cell stops it (it bounces with bounce, passes
/// with phase). When its time is up it bursts where it is if it ate; if it ate nothing it turns back and hunts its
/// own caster through anything, biting it for <see cref="FieldFormsConfig.MawStarvedBiteShare"/> of its damage.
/// </summary>
internal sealed class MawBody : SpellBody
{
    private readonly Dictionary<Mob, double> _biteAgainAt = [];
    private readonly HashSet<(int, int, int)> _grazed = [];
    private readonly float _hunt;
    private Vector3 _heading;
    private int _bounces;
    private bool _starved;
    private float _returned;

    public MawBody(FormCast cast)
        : base(cast, cast.Origin, cast.Direction * FieldFormsConfig.MawSpeed,
            MathF.Max(0.3f, cast.Reading.Size * FieldFormsConfig.MawRadiusPerSize))
    {
        _heading = cast.Direction;
        _hunt = MathF.Max(1f, cast.Reading.Duration);
        _bounces = cast.Traits.Tuning.Bounces;
    }

    public override SpellBodyShape Shape => SpellBodyShape.Maw;

    public override float MaxLifeSeconds => _hunt + FieldFormsConfig.MawReturnSeconds + 0.5f;

    /// <summary>Whether it ate nothing and turned back on its caster.</summary>
    public bool Starved => _starved;

    /// <summary>Whether a cell holding <paramref name="id"/> is a plant a maw may graze: a living one, which burns, is
    /// not solid and sways in the wind (grass, flowers, ferns, hanging vines). Rope, cobweb and other burnable things
    /// that are not alive do not sway and are never eaten.</summary>
    public static bool IsPlant(ushort id) =>
        id != 0 && BlockType.ById[id] is { Solid: false, Flammable: true, Fluid: false, Sway: true };

    public override bool Update(float deltaTime)
    {
        if (_starved) return HuntCaster(deltaTime);
        var world = Cast.World;
        if (Age >= _hunt)
        {
            if (Cast.Meals > 0)
            {
                world.Land(Cast, Position, Radius * 2f, true);
                return false;
            }
            _starved = true;
            return true;
        }

        if (Food() is { } food) _heading = Seeking.Turn(_heading, food - Position, FieldFormsConfig.MawTurnRate * deltaTime);
        var next = Position + _heading * (FieldFormsConfig.MawSpeed * deltaTime);
        if (Cast.Traits.Tuning.Phase <= 0 && world.IsSolidAt(next))
        {
            if (_bounces <= 0)
            {
                if (Cast.Meals > 0)
                {
                    world.Land(Cast, Position, Radius * 2f, true);
                    return false;
                }
                _starved = true;
                return true;
            }
            _bounces--;
            _heading = BounceOff(world, Position, _heading);
            next = Position;
        }
        Position = next;
        Velocity = _heading * FieldFormsConfig.MawSpeed;
        Bite();
        Graze();
        return true;
    }

    /// <summary>The way a body moving along <paramref name="heading"/> from <paramref name="at"/> leaves the solid cell
    /// in front of it: the heading with each blocked axis turned back.</summary>
    public static Vector3 BounceOff(FormWorld world, Vector3 at, Vector3 heading)
    {
        var turned = heading;
        for (var axis = 0; axis < 3; axis++)
        {
            var probe = at;
            var part = axis == 0 ? heading.X : axis == 1 ? heading.Y : heading.Z;
            if (MathF.Abs(part) < 1e-4f) continue;
            var step = MathF.Sign(part) * 0.6f;
            probe += axis == 0 ? new Vector3(step, 0f, 0f) : axis == 1 ? new Vector3(0f, step, 0f) : new Vector3(0f, 0f, step);
            if (!world.IsSolidAt(probe)) continue;
            turned = axis == 0 ? turned with { X = -turned.X } : axis == 1 ? turned with { Y = -turned.Y } : turned with { Z = -turned.Z };
        }
        return turned == heading ? -heading : Vector3.Normalize(turned);
    }

    // The nearest mob it may bite within its sense, else the nearest wild plant cell around it
    private Vector3? Food()
    {
        var world = Cast.World;
        var sense = FieldFormsConfig.MawSenseBlocks + FieldFormsConfig.MawSensePerSeek * Cast.Traits.Tuning.Seek;
        Mob? prey = null;
        var best = sense * sense;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, sense))
        {
            if (mob.IsKept || (_biteAgainAt.TryGetValue(mob, out var again) && world.Now < again)) continue;
            var distance = Vector3.DistanceSquared(mob.Position, Position);
            if (distance >= best) continue;
            best = distance;
            prey = mob;
        }
        if (prey != null) return prey.Position;

        var cx = (int)MathF.Floor(Position.X);
        var cy = (int)MathF.Floor(Position.Y);
        var cz = (int)MathF.Floor(Position.Z);
        Vector3? plant = null;
        var nearest = float.MaxValue;
        for (var dx = -2; dx <= 2; dx++)
        for (var dy = -2; dy <= 1; dy++)
        for (var dz = -2; dz <= 2; dz++)
        {
            if (_grazed.Contains((cx + dx, cy + dy, cz + dz))) continue;
            if (!world.Chunks.TryGetCell(cx + dx, cy + dy, cz + dz, out var id, out _) || !IsPlant(id)) continue;
            var center = new Vector3(cx + dx + 0.5f, cy + dy + 0.5f, cz + dz + 0.5f);
            var distance = Vector3.DistanceSquared(center, Position);
            if (distance >= nearest) continue;
            nearest = distance;
            plant = center;
        }
        return plant;
    }

    private void Bite()
    {
        var world = Cast.World;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, Radius + 2f))
        {
            if (!mob.OverlapsBox(Position, Radius)) continue;
            if (_biteAgainAt.TryGetValue(mob, out var again) && world.Now < again) continue;
            if (!world.Hit(Cast, mob, Cast.Damage, Position - _heading, _heading)) continue;
            _biteAgainAt[mob] = world.Now + FieldFormsConfig.MawBiteGapSeconds;
            Feed();
            world.Impact(Cast, mob.Position, MathF.Max(1.2f, Radius * 2f));
        }
    }

    private void Graze()
    {
        var world = Cast.World;
        var cell = ((int)MathF.Floor(Position.X), (int)MathF.Floor(Position.Y), (int)MathF.Floor(Position.Z));
        if (_grazed.Contains(cell) || !world.Chunks.TryGetCell(cell.Item1, cell.Item2, cell.Item3, out var id, out _)
            || !IsPlant(id)) return;
        _grazed.Add(cell);
        Feed();
        world.Touch(Cast, new Vector3(cell.Item1, cell.Item2, cell.Item3));
    }

    private void Feed()
    {
        Cast.Meals++;
        Radius = MathF.Min(FieldFormsConfig.MawMaxRadius, Radius + FieldFormsConfig.MawGrowthPerMeal);
    }

    // Starved: through anything, at the caster's chest, and a bite when it gets there
    private bool HuntCaster(float deltaTime)
    {
        var world = Cast.World;
        _returned += deltaTime;
        if (_returned > FieldFormsConfig.MawReturnSeconds) return false;
        var chest = Cast.Caster.Eye - Vector3.UnitY * 0.5f;
        var to = chest - Position;
        if (to.LengthSquared() < 0.8f)
        {
            world.HurtCaster(Cast, Math.Max(1, (int)MathF.Round(Cast.Damage * FieldFormsConfig.MawStarvedBiteShare)), Position);
            world.Impact(Cast, Position, MathF.Max(1.2f, Radius * 2f));
            return false;
        }
        _heading = Seeking.Turn(_heading, to, FieldFormsConfig.MawTurnRate * 2f * deltaTime);
        Velocity = _heading * FieldFormsConfig.MawReturnSpeed;
        Position += Velocity * deltaTime;
        return true;
    }
}
