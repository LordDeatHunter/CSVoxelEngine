using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.TowerMobs;

namespace VoxelEngine.Simulation.Tower;

/// <summary>
/// Raises a tower floor's skeletons from its bone piles. Every pile holds exactly one skeleton and lies at a free
/// position on the floor: it wakes when a non-immune target stands within <see cref="MobConfig.SkeletonPileTriggerBlocks"/>
/// on its floor (<see cref="TowerRules.PileTriggers"/>), raises its skeleton bound to the floor and is then gone. A pile
/// raises only while its tower has room under <see cref="TowerRules.LivingLimit"/> (the caller's count of the tower's
/// living skeletons against the players near it), so it waits for kills while the tower is full, and still has to be
/// beaten before its floor opens. A pile a chest has alarmed (<see cref="PileState.Alarmed"/>) raises at once, past its
/// trigger range (the tower's limit and the hard cap still hold). A pile in an unloaded chunk freezes. A skeleton the
/// floor is owed (despawned or strayed) lies as a pile where it stood (<see cref="TowerFloorState.OwedPiles"/>) and rises
/// from there the same way, so a floor's skeletons always show as piles until they rise. It writes no block. Main thread,
/// authoritative worlds only.
/// </summary>
public sealed class SkeletonPileManager
{
    /// <summary>
    /// Ticks the piles of <paramref name="floor"/> against <paramref name="targets"/>, raising the skeletons of the piles
    /// that wake through <paramref name="skeletons"/>, at most <paramref name="room"/> of them (taken off it). Returns how
    /// many skeletons rose, so the caller counts them as living in the same frame.
    /// </summary>
    public int Update(TowerFloorState floor, ChunkManager chunks, SkeletonManager skeletons,
        IReadOnlyList<IMobTarget> targets, ref int room)
    {
        var total = 0;
        foreach (var pile in floor.Piles)
        {
            if (room <= 0) return total;
            if (pile.Raised || !Wakes(floor, pile.Spot, pile.Alarmed, chunks, targets)) continue;
            if (!Raise(floor, pile.Spot, chunks, skeletons)) continue;
            pile.Alarmed = false;
            pile.Raised = true;
            room--;
            total++;
        }

        var owed = floor.OwedPiles;
        for (var i = owed.Count - 1; i >= 0 && room > 0; i--)
        {
            if (!Wakes(floor, owed[i], false, chunks, targets) || !Raise(floor, owed[i], chunks, skeletons))
                continue;
            owed.RemoveAt(i);
            room--;
            total++;
        }
        return total;
    }

    // Whether the pile at spot is in a loaded chunk and woken, by a chest alarm or by a non-immune target in range
    private static bool Wakes(TowerFloorState floor, Vector3 spot, bool alarmed, ChunkManager chunks,
        IReadOnlyList<IMobTarget> targets)
    {
        var (x, y, z) = CellOf(spot);
        if (chunks.ChunkAt(x, y, z) == null) return false;
        if (alarmed) return true;
        for (var t = 0; t < targets.Count; t++)
        {
            var target = targets[t];
            if (target.IsImmune) continue;
            if (TowerRules.PileTriggers(spot, floor.BottomY, floor.TopY, target.Eye, MobConfig.SkeletonPileTriggerBlocks))
                return true;
        }
        return false;
    }

    // Raises one skeleton at the pile's spot, bound to the floor, or at the nearest open column when the spot is walled
    // in; false when the hard cap refuses it or no column is open
    private static bool Raise(TowerFloorState floor, Vector3 spot, ChunkManager chunks, SkeletonManager skeletons)
    {
        var (x, y, z) = CellOf(spot);
        bool IsOpen(int cx, int cy, int cz) => chunks.TryGetCell(cx, cy, cz, out var id, out _) && !BlockType.IsSolid(id);
        var at = new Vector3(spot.X, y + MobConfig.SkeletonHeight * 0.5f, spot.Z);
        if (!IsOpen(x, y, z) || !IsOpen(x, y + 1, z))
        {
            var points = TowerRules.SpawnPoints(x, y, z, 1, IsOpen);
            if (points.Count > 0)
            {
                at = points[0];
                return Spawn();
            }

            // Nothing open beside it either: a pile lying under the floor's own slab (a save kept eight of them in the
            // headroom of the floor below) rises through it, at the first free two cells over the pile in the floor's band
            var standing = FirstOpenAbove(x, y, z, floor.TopY, IsOpen);
            if (standing < 0) return false;
            at.Y = standing + MobConfig.SkeletonHeight * 0.5f;
        }
        return Spawn();

        bool Spawn()
        {
            var skeleton = skeletons.Spawn(at);
            if (skeleton == null) return false;
            skeleton.RollChampion(Random.Shared);
            skeleton.Floor = floor.Ref;
            return true;
        }
    }

    // The lowest y over (x, y, z), up to topY, with two open cells to stand in, or -1
    private static int FirstOpenAbove(int x, int y, int z, int topY, Func<int, int, int, bool> isOpen)
    {
        for (var cy = y + 1; cy < topY; cy++)
            if (isOpen(x, cy, z) && isOpen(x, cy + 1, z)) return cy;
        return -1;
    }

    // How far over a pile spot its cell is read. An owed pile lies at a body's feet, which collision leaves a rounding
    // error under the floor's top (38.998943 over a slab at 38); floored as is, that names the slab, whose columns are
    // all solid, so the pile could never rise and its floor's door stayed sealed for good.
    private const float FeetTolerance = 0.01f;

    // The cell a pile spot lies in: the air cell over the floor it rests on
    private static (int X, int Y, int Z) CellOf(Vector3 spot) =>
        ((int)MathF.Floor(spot.X), (int)MathF.Floor(spot.Y + FeetTolerance), (int)MathF.Floor(spot.Z));
}
