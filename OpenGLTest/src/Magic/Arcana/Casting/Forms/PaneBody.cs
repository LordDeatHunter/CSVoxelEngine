using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// A mirror pane: an upright rectangle <see cref="FieldFormsConfig.PaneDistance"/> in front of the staff's tip (nearer
/// when a block stands closer), facing the aim. An enemy missile that reaches it from the front is returned toward
/// where it was launched (<see cref="MissileGrip.Return"/>) and cracks the pane; after
/// <see cref="FieldFormsConfig.PaneCracks"/> (more with bounce) it breaks with a landing. A mob that walks into it is
/// shoved back and takes the cast's damage and traits, at most once a <see cref="FieldFormsConfig.PaneHitGapSeconds"/>.
/// It lasts the reading's duration; a seeking pane walks forward along its facing. Its view sends the facing as its
/// velocity, scaled by one plus its cracks, and the shape is anchored, so a mirror draws it standing still and cracked.
/// </summary>
internal sealed class PaneBody : SpellBody
{
    private readonly Vector3 _facing;
    private readonly float _halfHeight;
    private readonly int _cracksToBreak;
    private readonly float _life;
    private readonly Dictionary<Mob, double> _hitAgainAt = [];
    private int _cracks;

    public PaneBody(FormCast cast)
        : base(cast, Stand(cast), Vector3.Zero, MathF.Max(0.8f, cast.Reading.Size * FieldFormsConfig.PaneHalfWidthPerSize))
    {
        var flat = cast.Direction with { Y = 0f };
        _facing = flat.LengthSquared() > 1e-4f ? Vector3.Normalize(flat) : Vector3.UnitX;
        _halfHeight = Radius * FieldFormsConfig.PaneHeightShare;
        _cracksToBreak = FieldFormsConfig.PaneCracks + FieldFormsConfig.PaneCracksPerBounce * cast.Traits.Tuning.Bounces;
        _life = MathF.Max(1f, cast.Reading.Duration);
    }

    public override SpellBodyShape Shape => SpellBodyShape.Pane;

    protected override Vector3 ShownVelocity => _facing * (1f + _cracks);

    protected override float LifeSeconds => _life + 0.5f;

    /// <summary>How many things it has returned.</summary>
    public int Cracks => _cracks;

    // In front of the tip along the aim, short of the first block in the way
    private static Vector3 Stand(FormCast cast)
    {
        var distance = FieldFormsConfig.PaneDistance;
        var flight = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, distance);
        if (flight.Resolve(cast.World.Chunks, null) == SpellFlight.HitCell)
            distance = MathF.Max(0.6f, Vector3.Distance(cast.Origin, flight.Position) - 0.3f);
        return cast.Origin + cast.Direction * distance;
    }

    /// <summary>
    /// Whether <paramref name="point"/> lies on a pane standing at <paramref name="center"/> facing
    /// <paramref name="facing"/> (a unit vector on the ground plane), <paramref name="halfWidth"/> by
    /// <paramref name="halfHeight"/>, within half of <paramref name="thickness"/> of its plane.
    /// </summary>
    public static bool Covers(Vector3 center, Vector3 facing, float halfWidth, float halfHeight, float thickness, Vector3 point)
    {
        var offset = point - center;
        if (MathF.Abs(Vector3.Dot(offset, facing)) > thickness * 0.5f) return false;
        var side = Vector3.Normalize(Vector3.Cross(Vector3.UnitY, facing));
        return MathF.Abs(Vector3.Dot(offset, side)) <= halfWidth && MathF.Abs(offset.Y) <= halfHeight;
    }

    public override bool Update(float deltaTime)
    {
        var world = Cast.World;
        if (Cast.Traits.Tuning.Seek > 0)
        {
            var next = Position + _facing * (FieldFormsConfig.PaneWalkSpeed * deltaTime);
            if (Cast.Traits.Tuning.Phase > 0 || !world.IsSolidAt(next)) Position = next;
        }

        ReturnMissiles();
        if (_cracks >= _cracksToBreak)
        {
            world.Land(Cast, Position, Radius * 2f, _hitAgainAt.Count > 0);
            return false;
        }
        BumpMobs();
        if (Age < _life) return true;
        world.Land(Cast, Position, Radius * 2f, _hitAgainAt.Count > 0);
        return false;
    }

    private void ReturnMissiles()
    {
        var world = Cast.World;
        var all = world.Missiles.All;
        for (var i = 0; i < all.Count && _cracks < _cracksToBreak; i++)
        {
            var missile = all[i];
            // Only from the front: coming against the facing
            if (Vector3.Dot(missile.Velocity, _facing) >= 0f) continue;
            var reach = FieldFormsConfig.PaneThickness + missile.Velocity.Length() * 0.06f;
            if (!Covers(Position, _facing, Radius, _halfHeight, reach, missile.Position)) continue;
            if (!world.Missiles.IsEnemy(missile)) continue;
            world.Missiles.Return(missile, Cast.Caster);
            _cracks++;
            world.Impact(Cast, missile.Position, 0.8f);
        }
    }

    private void BumpMobs()
    {
        var world = Cast.World;
        foreach (var mob in SpellTargeting.Within(world.Mobs, Position, Radius + 1.5f))
        {
            if (_hitAgainAt.TryGetValue(mob, out var again) && world.Now < again) continue;
            if (!Covers(Position, _facing, Radius + mob.BodyHalfExtent, _halfHeight + mob.BodyHalfHeight,
                    FieldFormsConfig.PaneThickness + mob.BodyHalfExtent * 2f, mob.Position)) continue;
            // Back the way it came at the pane: away from the face it touched
            var side = MathF.Sign(Vector3.Dot(mob.Position - Position, _facing));
            var away = _facing * (side == 0f ? 1f : side);
            world.Hit(Cast, mob, Cast.Damage, mob.Position - away, away);
            if (!mob.IsMidAttack && !SpellGrip.Resists(mob)) mob.Shove(away, FieldFormsConfig.PaneShoveSpeed);
            _hitAgainAt[mob] = world.Now + FieldFormsConfig.PaneHitGapSeconds;
        }
    }
}
