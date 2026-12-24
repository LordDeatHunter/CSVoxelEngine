using System;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Magic.Arcana.Casting.Forces;

namespace VoxelEngine.Magic.Arcana.Casting.Forms;

/// <summary>
/// Storm's form: a bolt that is there at once. It strikes the first mob or cell on the line from the staff's tip
/// within the reading's reach and jumps on from target to target (<see cref="ChainJumps"/>),
/// <see cref="FormFlightConfig.ChainBaseJumps"/> times plus one per point of the spell's <c>chain</c> trait, further
/// through water, wet mobs and metal. A bolt that lands in water jumps on from there as from a mob. The caster's own
/// shock for casting it while standing in water is the <c>chain</c> trait's, which storm's heart always carries. A
/// seeking bolt whose line meets no mob bends toward the nearest one near it, a phasing one strikes and jumps through
/// blocks, and a bouncing one glances off a solid block it meets (once per point) and goes on with what is left of its
/// reach.
/// </summary>
internal sealed class ChainForm : ISpellForm
{
    /// <summary>The trait whose strength adds jumps.</summary>
    public const string ChainTraitId = "chain";

    public string Id => "chain";

    /// <summary>How many times the bolt of <paramref name="reading"/> jumps on.</summary>
    public static int JumpsOf(SpellReading reading) => FormFlightConfig.ChainBaseJumps
                                                       + FormFlightConfig.ChainJumpsPerStrength * reading.StrengthOf(ChainTraitId);

    /// <summary>How far one jump of <paramref name="reading"/> reaches, before anything conducts it.</summary>
    public static float JumpReachOf(SpellReading reading) =>
        MathF.Max(FormFlightConfig.ChainMinJumpBlocks, reading.Reach * FormFlightConfig.ChainJumpReachShare);

    public void Cast(FormCast cast)
    {
        cast = cast.Turned(FormSight.DirectionOf(cast));
        var world = cast.World;
        var tuning = cast.Traits.Tuning;
        var jumps = JumpsOf(cast.Reading);
        var reach = JumpReachOf(cast.Reading);
        var from = cast.Origin;
        var direction = cast.Direction;
        var left = cast.Reading.Reach;
        var bounces = tuning.Bounces;
        var end = Strike(cast, from, direction, left, out var mob, out var cell);
        if (mob == null && tuning.Seek > 0 && Leaned(cast) is { } leaned)
        {
            direction = leaned;
            end = Strike(cast, from, direction, left, out mob, out cell);
        }
        while (true)
        {
            world.Launch(new ArcBody(cast, from, end));
            if (mob != null)
            {
                var struck = mob;
                ChainJumps.Run(cast, struck.SightOrigin, struck, ChainJumps.Conducts(world, struck), jumps, reach, cast.Damage,
                    () => world.Hit(cast, struck, cast.Damage, from, direction));
                world.Land(cast, end, 1f, struck: true);
                return;
            }
            if (cell is not { } landed)
            {
                world.Land(cast, end, 1f, struck: false);
                return;
            }
            world.Touch(cast, landed);
            left -= Vector3.Distance(from, end);
            var wet = world.InFluid(landed + new Vector3(0.5f));
            if (!wet && bounces > 0 && left > 0.5f && NormalOf(world, end, direction, landed) is { } normal)
            {
                bounces--;
                direction = BoltBody.Reflect(direction, normal);
                from = end + normal * 0.3f;
                end = Strike(cast, from, direction, left, out mob, out cell);
                continue;
            }
            world.Land(cast, end, 1f, struck: false);
            // Water carries it on to whatever stands in reach of where it landed
            if (wet) ChainJumps.Run(cast, end, null, conducts: true, jumps, reach, cast.Damage);
            return;
        }
    }

    // Where a line of the bolt ends: on the first mob or cell, through blocks to the first mob when it phases
    private static Vector3 Strike(FormCast cast, Vector3 from, Vector3 direction, float reach, out Mob? mob, out Vector3? cell)
    {
        var world = cast.World;
        if (cast.Traits.Tuning.Phase <= 0) return FormSight.Land(from, direction, reach, world.Chunks, world.Mobs, out mob, out cell);
        cell = null;
        mob = PhaseRay.Walk(world, from, direction, reach, out var end);
        return end;
    }

    // The aim of a seeking bolt turned onto the nearest mob within the seeking cone and its reach; null with none
    private static Vector3? Leaned(FormCast cast)
    {
        var reach = MathF.Min(cast.Reading.Reach, FieldTraitsConfig.SeekReach * cast.Traits.Tuning.Seek * 2f);
        if (Seeking.Nearest(cast.World.Mobs, cast.Origin, reach, cast.Direction) is not { } prey) return null;
        return Vector3.Normalize(prey.SightOrigin - cast.Origin);
    }

    // The face of `cell` the bolt entered it by: walked back from `end` in fine steps to the first point outside it;
    // where it came in over an edge, the face whose neighbor is open (a wall's face, not the joint between two of its
    // blocks)
    private static Vector3? NormalOf(FormWorld world, Vector3 end, Vector3 direction, Vector3 cell)
    {
        Vector3? found = null;
        for (var back = 0.02f; back <= 0.5f; back += 0.02f)
        {
            var (x, y, z) = (end - direction * back).BlockCell();
            foreach (var normal in (ReadOnlySpan<Vector3>)[
                         new Vector3(0f, MathF.Sign(y - cell.Y), 0f), new Vector3(MathF.Sign(x - cell.X), 0f, 0f),
                         new Vector3(0f, 0f, MathF.Sign(z - cell.Z))])
            {
                if (normal == Vector3.Zero) continue;
                found ??= normal;
                if (!world.IsSolidAt(cell + normal + new Vector3(0.5f))) return normal;
            }
        }
        return found;
    }
}
