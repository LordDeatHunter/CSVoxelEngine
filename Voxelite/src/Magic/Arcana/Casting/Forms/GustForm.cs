using System;
using System.Numerics;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Air's form: a wide, short blast from the staff's tip. At once every mob in its cone that nothing solid hides takes
/// the cast's damage and traits and is thrown away from the caster (less at the far end, less for a big mob, not at
/// all for a boss), every drop and every arrow in flight in the cone is blown along, and the cell its middle reaches
/// is touched. What is seen of it are a few crescents of wind that fly out over the cone (<see cref="GustBody"/>);
/// the grass they pass over bends with them. A seeking gust leans onto the nearest mob near its aim, a phasing one
/// reaches the mobs behind blocks, and a bouncing one sends the enemy arrows and spells in its cone back where they
/// came from. It lands at the end of its middle.
/// </summary>
internal sealed class GustForm : ISpellForm
{
    public string Id => "gust";

    public System.Collections.Generic.IReadOnlyDictionary<string, string> Verbs => SpellForms.TurnsMissilesBack;

    /// <summary>The cone's half angle in radians for <paramref name="reading"/>: wider with its size.</summary>
    public static float HalfAngle(SpellReading reading) => MathF.Min(FormFlightConfig.GustMaxHalfAngle,
        FormFlightConfig.GustHalfAngle + FormFlightConfig.GustHalfAnglePerSize * reading.Size);

    public void Cast(FormCast cast)
    {
        cast = cast.Turned(FormSight.DirectionOf(cast));
        var world = cast.World;
        var reach = cast.Reading.Reach;
        var half = HalfAngle(cast.Reading);
        cast = cast.Turned(Leaned(cast, reach, half));
        var cos = MathF.Cos(half);
        var tuning = cast.Traits.Tuning;
        var struck = false;
        var mobs = world.Mobs;
        for (var i = 0; i < mobs.Count; i++)
        {
            var mob = mobs[i];
            if (!FormTargets.IsTarget(mob) || !InCone(cast, mob.Position, mob.BodyHalfExtent, reach, cos, out var distance)) continue;
            if (tuning.Phase <= 0 && !world.ClearWay(cast.Origin, mob.Position)) continue;
            if (!world.Hit(cast, mob, cast.Damage, cast.Origin, cast.Direction)) continue;
            struck = true;
            var away = FormTargets.Flat(mob.Position - cast.Origin, FormTargets.Flat(cast.Direction, Vector3.UnitX));
            FormTargets.Shove(mob, Vector3.Normalize(away + Vector3.UnitY * FormFlightConfig.GustLift),
                FormFlightConfig.GustShoveSpeed * Fade(distance, reach) * cast.Traits.Tuning.Knockback);
        }

        var drops = world.Drops;
        for (var i = 0; i < drops.Count; i++)
            if (InCone(cast, drops[i].Position, 0f, reach, cos, out var distance))
                drops[i].Push(Vector3.Normalize(cast.Direction + Vector3.UnitY * FormFlightConfig.GustLift)
                              * (FormFlightConfig.GustDropPush * Fade(distance, reach)));
        var arrows = world.Projectiles;
        for (var i = 0; i < arrows.Count; i++)
            if (InCone(cast, arrows[i].Position, 0f, reach, cos, out var distance))
                arrows[i].Push(cast.Direction * (FormFlightConfig.GustArrowPush * Fade(distance, reach)));
        if (tuning.Bounces > 0) world.Missiles.ReturnWithin(cast.Caster, cast.Origin + cast.Direction * (reach * 0.5f), reach * 0.5f);

        var axis = new SpellProjectile(cast.Origin, cast.Direction, SpellConfig.ProjectileSpeed, reach);
        if (axis.Resolve(world.Chunks, null) == SpellFlight.HitCell) world.Touch(cast, axis.ImpactCell);
        var end = tuning.Phase > 0 ? cast.Origin + cast.Direction * reach : axis.Position;
        if (tuning.Phase > 0) PhaseRay.Walk(world, cast.Origin, cast.Direction, reach, out _);

        // The crescents fan over the cone: one down the middle, the others to its sides
        cast.Direction.BillboardBasis(out var right, out _);
        for (var i = 0; i < FormFlightConfig.GustCrescents; i++)
        {
            var turn = FormFlightConfig.GustCrescents == 1 ? 0f : (i / (FormFlightConfig.GustCrescents - 1f) - 0.5f) * half * 1.2f;
            var direction = Vector3.Normalize(cast.Direction + right * MathF.Tan(turn));
            world.Launch(new GustBody(cast, direction, reach, reach * MathF.Tan(half) * 0.5f));
        }
        world.Land(cast, end, MathF.Min(FormFlightConfig.GustLandSize, reach * MathF.Tan(half)), struck);
    }

    // The way a seeking gust blows: its aim turned toward the nearest mob within a little more than its cone
    private static Vector3 Leaned(FormCast cast, float reach, float half)
    {
        var seek = cast.Traits.Tuning.Seek;
        if (seek <= 0 || Seeking.Nearest(cast.World.Mobs, cast.Origin, reach, cast.Direction) is not { } prey)
            return cast.Direction;
        return Seeking.Turn(cast.Direction, prey.SightOrigin - cast.Origin, half + FieldTraitsConfig.SeekAimTurn * seek);
    }

    // Whether a point (a body of `extent` around it) lies in the cast's cone, and how far from the staff
    private static bool InCone(FormCast cast, Vector3 point, float extent, float reach, float cos, out float distance)
    {
        var to = point - cast.Origin;
        distance = to.Length();
        if (distance > reach + extent) return false;
        return distance <= MathF.Max(extent, 0.5f) || Vector3.Dot(to / distance, cast.Direction) >= cos;
    }

    // The blast is strongest at the staff and keeps a share at the end of its reach
    private static float Fade(float distance, float reach) =>
        MathUtils.Lerp(1f, FormFlightConfig.GustFarShare, MathUtils.Clamp01(distance / MathF.Max(reach, 1f)));
}
