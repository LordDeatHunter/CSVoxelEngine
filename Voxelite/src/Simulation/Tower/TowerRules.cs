using System;
using System.Collections.Generic;
using System.Numerics;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// The battle tower's lock rules, GL-free and state-free: when a skeleton pile wakes for a target, when a floor is awake
/// at all, when a floor's door may open, where a pile raises its skeletons, when a bound skeleton has strayed too far
/// from its tower and what a click on the roof altar comes to. <see cref="SkeletonPileManager"/> and <c>TowerManager</c> apply them.
/// </summary>
public static class TowerRules
{
    /// <summary>
    /// How many skeletons one tower may have alive at once with <paramref name="playersNear"/> players near it:
    /// <see cref="MobConfig.TowerLivingLimitBase"/> for one (or none), <see cref="MobConfig.TowerLivingLimitPerExtraPlayer"/>
    /// more for each further player, never past <see cref="MobConfig.TowerLivingLimitMax"/>.
    /// </summary>
    public static int LivingLimit(int playersNear) =>
        Math.Min(MobConfig.TowerLivingLimitMax,
            MobConfig.TowerLivingLimitBase + Math.Max(0, playersNear - 1) * MobConfig.TowerLivingLimitPerExtraPlayer);

    /// <summary>Whether a player whose eye is at <paramref name="eye"/> counts as near a tower centered on
    /// (<paramref name="centerX"/>, <paramref name="centerZ"/>) with <paramref name="outerRadius"/>: within
    /// <see cref="MobConfig.TowerPlayerNearMarginBlocks"/> of its outer wall horizontally, at any height.</summary>
    public static bool PlayerNear(Vector3 eye, int centerX, int centerZ, int outerRadius)
    {
        var reach = outerRadius + MobConfig.TowerPlayerNearMarginBlocks;
        var dx = eye.X - (centerX + 0.5f);
        var dz = eye.Z - (centerZ + 0.5f);
        return dx * dx + dz * dz <= reach * reach;
    }

    // The columns a pile raises its skeletons in, in order: its own, the four sides, then the diagonals
    private static readonly (int Dx, int Dz)[] SpawnColumns =
        [(0, 0), (1, 0), (-1, 0), (0, 1), (0, -1), (1, 1), (1, -1), (-1, 1), (-1, -1)];

    /// <summary>
    /// Whether a target whose eye is at <paramref name="eye"/> wakes the pile lying at <paramref name="pile"/>: its eye lies
    /// within <paramref name="radius"/> of the pile horizontally and inside the pile's floor band
    /// (above <paramref name="bottomY"/>, at most <paramref name="topY"/>), so a player on another floor never raises it.
    /// </summary>
    public static bool PileTriggers(Vector3 pile, int bottomY, int topY, Vector3 eye, float radius)
    {
        if (eye.Y <= bottomY || eye.Y > topY) return false;
        var dx = eye.X - pile.X;
        var dz = eye.Z - pile.Z;
        return dx * dx + dz * dz <= radius * radius;
    }

    /// <summary>
    /// Where the <paramref name="index"/>th of <paramref name="count"/> bone piles lies around the pile spot cell
    /// (<paramref name="x"/>, <paramref name="y"/>, <paramref name="z"/>): on the floor, at a free position (not on the
    /// block grid) along a spiral around the cell's center, each a golden angle from the last so they never line up,
    /// the whole spiral turned by a hash of the cell. A pure function, so a floor lays out the same piles every time.
    /// </summary>
    public static Vector3 PileSpot(int x, int y, int z, int index, int count)
    {
        var phase = (uint)(x * 73856093 ^ z * 19349663 ^ y * 83492791) % 1024u / 1024f * MathF.Tau;
        var angle = phase + index * 2.3999632f;
        var radius = count <= 1 ? 0f : MathF.Min(PileSpiralMax, PileSpiralStart + PileSpiralStep * MathF.Sqrt(index));
        return new Vector3(x + 0.5f + MathF.Cos(angle) * radius, y, z + 0.5f + MathF.Sin(angle) * radius);
    }

    private const float PileSpiralStart = 0.25f;
    private const float PileSpiralStep = 0.25f;
    private const float PileSpiralMax = 1.1f;

    /// <summary>
    /// Whether a target whose eye is at <paramref name="eye"/> stands on the floor between <paramref name="bottomY"/>
    /// (the slab it stands on) and <paramref name="topY"/> of the tower centered at (<paramref name="centerX"/>,
    /// <paramref name="centerZ"/>): inside the footprint's <paramref name="outerRadius"/> horizontally and inside the
    /// floor's band, so a player on another floor or outside the tower is not on it.
    /// </summary>
    public static bool OnFloor(Vector3 eye, int centerX, int centerZ, int outerRadius, int bottomY, int topY)
    {
        if (eye.Y <= bottomY || eye.Y > topY) return false;
        var dx = eye.X - (centerX + 0.5f);
        var dz = eye.Z - (centerZ + 0.5f);
        return dx * dx + dz * dz <= outerRadius * outerRadius;
    }

    /// <summary>Whether floor <paramref name="floor"/>'s piles may wake: the ground floor always, a higher one only
    /// once the door below it is open.</summary>
    public static bool FloorAwake(int floor, bool previousDoorOpen) => floor == 0 || previousDoorOpen;

    /// <summary>
    /// Whether a chest standing at height <paramref name="y"/> in <paramref name="record"/>'s tower is still out of bounds:
    /// one on a floor that is not awake (<see cref="FloorAwake"/>), or one on the roof before the top floor's door is open.
    /// None is once the Skeleton King fell.
    /// </summary>
    public static bool ChestBarred(TowerRecord record, int y)
    {
        if (record.BossDefeated) return false;
        var floors = record.Floors;
        if (y > floors[^1].TopY) return !floors[^1].DoorOpen;
        var k = record.FloorOf(y);
        return !FloorAwake(k, k == 0 || floors[k - 1].DoorOpen);
    }

    /// <summary>
    /// Whether floor <paramref name="floor"/>'s door may open: the floor is awake, none of its piles has a wave left and
    /// none of its skeletons is <paramref name="alive"/> (living, owed back after a despawn, or pending a save restore).
    /// </summary>
    public static bool DoorMayOpen(int floor, bool previousDoorOpen, int pilesLeft, int alive) =>
        FloorAwake(floor, previousDoorOpen) && pilesLeft == 0 && alive == 0;

    /// <summary>
    /// The body centers of up to <paramref name="count"/> skeletons that rise at the cell (<paramref name="x"/>, <paramref name="y"/>,
    /// <paramref name="z"/>) when its own column is walled in: the cell's own column first, then the four sides, then the diagonals, keeping only
    /// the columns whose cells at <paramref name="y"/> and <paramref name="y"/> + 1 are open (<paramref name="isOpen"/>).
    /// </summary>
    public static List<Vector3> SpawnPoints(int x, int y, int z, int count, Func<int, int, int, bool> isOpen)
    {
        var points = new List<Vector3>(Math.Max(0, Math.Min(count, SpawnColumns.Length)));
        for (var i = 0; i < SpawnColumns.Length && points.Count < count; i++)
        {
            var cx = x + SpawnColumns[i].Dx;
            var cz = z + SpawnColumns[i].Dz;
            if (!isOpen(cx, y, cz) || !isOpen(cx, y + 1, cz)) continue;
            points.Add(new Vector3(cx + 0.5f, y + MobConfig.SkeletonHeight * 0.5f, cz + 0.5f));
        }
        return points;
    }

    /// <summary>
    /// What a right-click on <paramref name="record"/>'s altar comes to: a killed king's tower is silent for good, a
    /// waking or awake one says so, and otherwise the ritual may begin only once every floor's door is open.
    /// </summary>
    public static AltarVerdict AltarVerdictOf(TowerRecord record)
    {
        switch (record.AltarState)
        {
            case TowerAltarState.Defeated: return AltarVerdict.Defeated;
            case TowerAltarState.Awake: return AltarVerdict.Awake;
            case TowerAltarState.Ritual: return AltarVerdict.Stirring;
        }
        foreach (var floor in record.Floors)
            if (!floor.DoorOpen) return AltarVerdict.Sealed;
        return AltarVerdict.Begin;
    }

    /// <summary>Whether a tower whose altar is <paramref name="altar"/> should be collapsing into its ruin (BT-8): its
    /// Skeleton King was killed, its dome's end and the trembling after it have played out (<paramref name="dueToFall"/>) and
    /// its collapse is not <paramref name="done"/> yet.</summary>
    public static bool CollapseDue(TowerAltarState altar, bool dueToFall, bool done) =>
        altar == TowerAltarState.Defeated && dueToFall && !done;

    /// <summary>Whether a bound skeleton at <paramref name="position"/> strayed more than <paramref name="leash"/>
    /// blocks horizontally from its tower's center column.</summary>
    public static bool Strayed(Vector3 position, int centerX, int centerZ, float leash)
    {
        var dx = position.X - (centerX + 0.5f);
        var dz = position.Z - (centerZ + 0.5f);
        return dx * dx + dz * dz > leash * leash;
    }
}
