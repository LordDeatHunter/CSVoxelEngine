using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;

namespace VoxelEngine.Entities.Hazards;

/// <summary>
/// Reads the live cells for what would hurt one mob (<see cref="Mob.Harm"/>), GL-free and state-free: whether a body box
/// touches harm, what a walker finds in the next column, whether its way ahead is closed, and a flyer's velocity kept out
/// of harm. The same answer the hazards bill by, so what a mob avoids is exactly what would cost it health. Main thread.
/// </summary>
public static class HarmProbe
{
    // Keeps a box that ends exactly on a cell border out of the cell beyond it
    private const float Skin = 0.01f;

    /// <summary>Whether a body of <paramref name="body"/>'s size standing at <paramref name="feet"/> would be hurt there.</summary>
    public static bool Hurts(in HazardBody body, Vector3 feet, ChunkManager chunks) =>
        Hurts(body.Harm, feet, body.HalfWidth, body.Height, chunks);

    private static bool Hurts(MobHarm harm, Vector3 feet, float halfWidth, float height, ChunkManager chunks)
    {
        if (!harm.Any) return false;
        var min = new Vector3(feet.X - halfWidth + Skin, feet.Y + Skin, feet.Z - halfWidth + Skin);
        var max = new Vector3(feet.X + halfWidth - Skin, feet.Y + height - Skin, feet.Z + halfWidth - Skin);
        VoxelCoords.CellRange(min, max, out var minX, out var minY, out var minZ, out var maxX, out var maxY, out var maxZ);
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
        for (var y = minY; y <= maxY; y++)
            if (chunks.TryGetCell(x, y, z, out var id, out _) && harm.InCell(id))
                return true;
        return harm.Fire && ((chunks.Burning?.Touches(feet.X, feet.Y, feet.Z, halfWidth, height) ?? false)
                             || (chunks.Campfires?.Touches(feet.X, feet.Y, feet.Z, halfWidth, height) ?? false));
    }

    /// <summary>Whether the one cell at <paramref name="point"/> hurts a mob: its block, or a fire in it.</summary>
    public static bool HurtsAt(MobHarm harm, Vector3 point, ChunkManager chunks)
    {
        if (!harm.Any) return false;
        var (x, y, z) = point.BlockCell();
        if (chunks.TryGetCell(x, y, z, out var id, out _) && harm.InCell(id)) return true;
        return harm.Fire && ((chunks.Burning?.IsBurning(x, y, z) ?? false) || (chunks.Campfires?.IsBurning(x, y, z) ?? false));
    }

    /// <summary>Whether the cell at (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>) or the one over it
    /// would hurt an ordinary mob (<see cref="MobHarm.Ordinary"/>), or the ground under it burns or is a mire: no mob is
    /// spawned there.</summary>
    public static bool IsHarmfulGround(ChunkManager chunks, int x, int y, int z) =>
        Hurts(MobHarm.Ordinary, HazardBody.StandingIn(x, y, z), 0.4f, 2f, chunks)
        || BlockType.MireOf(chunks.GetBlockGlobal(x, y - 1, z)) != null;

    /// <summary>
    /// What a walker whose feet are in the cells at <paramref name="level"/> finds in the column at
    /// (<paramref name="x"/>, <paramref name="z"/>): a step up of one block, level ground, or a drop of at most
    /// <see cref="MobConfig.MobLedgeMaxDropBlocks"/>; water is ground at any of those heights (it breaks a fall, and a mob
    /// floats). Lava that does nothing to the mob is ground only flush with its feet, so it can always climb out again.
    /// </summary>
    public static Footing Under(MobHarm harm, float x, float z, int level, ChunkManager chunks)
    {
        var cx = MathUtils.FloorToInt(x);
        var cz = MathUtils.FloorToInt(z);
        if (!chunks.TryGetCell(cx, level, cz, out var id, out _)) return new Footing(FootingKind.Drop, level);
        if (BlockType.IsSolid(id))
        {
            if (harm.InCell(id)) return new Footing(FootingKind.Harmful, level + 1);
            if (!chunks.TryGetCell(cx, level + 1, cz, out var above, out _) || BlockType.IsSolid(above))
                return new Footing(FootingKind.Wall, level);
            return new Footing(harm.InCell(above) ? FootingKind.Harmful : FootingKind.Open, level + 1);
        }
        if (harm.InCell(id)) return new Footing(FootingKind.Harmful, level);
        if (BlockType.HoldsFluid(id)) return new Footing(FootingKind.Open, level);

        for (var drop = 0; drop <= (int)MobConfig.MobLedgeMaxDropBlocks; drop++)
        {
            var y = level - 1 - drop;
            if (!chunks.TryGetCell(cx, y, cz, out id, out _)) return new Footing(FootingKind.Drop, level);
            if (BlockType.IsSolid(id)) return new Footing(harm.InCell(id) ? FootingKind.Harmful : FootingKind.Open, level - drop);
            if (harm.InCell(id)) return new Footing(FootingKind.Harmful, y);
            if (!BlockType.HoldsFluid(id)) continue;
            return BurningFluid.Is(id) && drop > 0
                ? new Footing(FootingKind.Drop, level)
                : new Footing(FootingKind.Open, y);
        }
        return new Footing(FootingKind.Drop, level);
    }

    /// <summary>
    /// Whether the way of a walker along the horizontal <paramref name="direction"/> is closed to it: the column
    /// <paramref name="distance"/> blocks from its middle hurts it or is a drop it does not take, or its body would touch
    /// harm on the way there. A long drop is open when the target (its eye <paramref name="targetEye"/>, or none) stands
    /// below, unless lava waits at the bottom. Harm never closes the way of a body that stands in some already: it may
    /// leave any way it likes.
    /// </summary>
    public static bool IsClosed(in HazardBody body, Vector3 direction, float distance, ChunkManager chunks, Vector3? targetEye)
    {
        direction.Y = 0f;
        if (direction.LengthSquared() < 1e-8f) return false;
        direction = Vector3.Normalize(direction);

        var level = body.LevelIn(chunks);
        var lead = body.Feet + direction * distance;
        var footing = Under(body.Harm, lead.X, lead.Z, level, chunks);
        if (footing.Kind == FootingKind.Drop)
        {
            var below = targetEye is { } eye && LedgeProbe.TargetBelow(body.Feet.Y, eye.Y - Camera.EyeHeight);
            return !LedgeProbe.IsSafe((int)MobConfig.MobLedgeMaxDropBlocks + 1, below) || FallsIntoHarm(body.Harm, lead, level, chunks);
        }

        var ahead = body.Feet + direction * MathF.Max(0f, distance - body.HalfWidth);
        if (footing.Kind == FootingKind.Open) ahead.Y = footing.Level;
        return (footing.Kind == FootingKind.Harmful || Hurts(body, ahead, chunks)) && !Hurts(body, body.Feet, chunks);
    }

    // Whether the first thing a body dropping down the column meets is lava (whoever it is: nobody climbs out of a pit of
    // it) or a cell that hurts it. Cells that are not loaded say nothing.
    private static bool FallsIntoHarm(MobHarm harm, Vector3 at, int level, ChunkManager chunks)
    {
        var x = MathUtils.FloorToInt(at.X);
        var z = MathUtils.FloorToInt(at.Z);
        for (var y = level; y > level - HazardConfig.DropScanBlocks; y--)
        {
            if (!chunks.TryGetCell(x, y, z, out var id, out _)) return false;
            if (BurningFluid.Is(id) || harm.InCell(id)) return true;
            if (BlockType.IsSolid(id) || BlockType.IsFluid(id)) return false;
        }
        return false;
    }

    /// <summary>
    /// A flyer's or a swimmer's <paramref name="desired"/> velocity kept out of harm, the way
    /// <see cref="FlightSteering.AvoidSolids"/> keeps it out of blocks: each component that would carry the body into some
    /// within <see cref="MobConfig.MobFlightProbeBlocks"/> is dropped, and it climbs at <paramref name="climbSpeed"/> to get
    /// over it. A body already in harm rises out of it and goes where it likes.
    /// </summary>
    public static Vector3 AvoidInFlight(in HazardBody body, Vector3 desired, float climbSpeed, ChunkManager chunks)
    {
        if (!body.Harm.Any || desired.LengthSquared() < 1e-6f) return desired;

        // One test of everything the three below could reach settles nearly every frame
        const float probe = MobConfig.MobFlightProbeBlocks;
        var reach = body.Feet - new Vector3(0f, probe, 0f);
        if (!Hurts(body.Harm, reach, body.HalfWidth + probe, body.Height + 2f * probe, chunks)) return desired;
        if (Hurts(body, body.Feet, chunks))
        {
            desired.Y = MathF.Max(desired.Y, climbSpeed);
            return desired;
        }

        var side = false;
        if (Meets(body, 0, desired.X, chunks))
        {
            desired.X = 0f;
            side = true;
        }
        if (Meets(body, 2, desired.Z, chunks))
        {
            desired.Z = 0f;
            side = true;
        }
        if (side) desired.Y = MathF.Max(desired.Y, climbSpeed);
        if (Meets(body, 1, desired.Y, chunks)) desired.Y = 0f;
        return desired;
    }

    private static bool Meets(in HazardBody body, int axis, float component, ChunkManager chunks) =>
        MathF.Abs(component) > 1e-4f
        && Hurts(body, BoxSweep.OffsetAxis(body.Feet, axis, MathF.Sign(component) * MobConfig.MobFlightProbeBlocks), chunks);
}
