using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen;

namespace VoxelEngine.Particles;

/// <summary>
/// The canopy a chop shakes loose: the leaf cells above and around the wood cell an axe hit, a bounded
/// box read once per hit, thinned to a few evenly spread cells so a thick crown shakes a handful of
/// leaves, never hundreds. GL-free: the caller supplies what counts as a leaf, and feeds the cells to
/// <see cref="LeafParticleSystem.BurstCells"/>.
/// </summary>
public static class TreeShudder
{
    /// <summary>
    /// A blow on the tree wood at <paramref name="woodCell"/> (an axe hit, a javelin biting into the trunk) shakes some of
    /// the canopy above and around it loose: <see cref="Gather"/> over <paramref name="chunks"/>' leaves with the
    /// <c>ParticleConfig.TreeShudder*</c> box, burst into <paramref name="leaves"/>. <paramref name="cells"/> and
    /// <paramref name="picked"/> are the caller's scratch lists, so a blow allocates nothing.
    /// </summary>
    public static void ShakeCanopy(Vector3 woodCell, ChunkManager chunks, LeafParticleSystem leaves, List<Vector3> cells,
        List<(Vector3 Cell, ushort Id)> picked)
    {
        Gather(woodCell, (x, y, z) => TreeGenerator.IsLeaf(chunks.GetBlockGlobal(x, y, z)), cells,
            ParticleConfig.TreeShudderCells, ParticleConfig.TreeShudderReachBlocks, ParticleConfig.TreeShudderHeightBlocks);
        picked.Clear();
        foreach (var cell in cells)
            picked.Add((cell, chunks.GetBlockGlobal((int)cell.X, (int)cell.Y, (int)cell.Z)));
        leaves.BurstCells(picked, ParticleConfig.TreeShudderCells * ParticleConfig.TreeShudderLeavesPerCell,
            columns: chunks.ColumnSource);
    }

    /// <summary>
    /// Fills <paramref name="into"/> (cleared first) with up to <paramref name="maxCells"/> leaf cells
    /// found within <paramref name="reach"/> blocks sideways of <paramref name="woodCell"/> and from its
    /// level up <paramref name="height"/> blocks, spread evenly through the ones found.
    /// </summary>
    public static void Gather(Vector3 woodCell, Func<int, int, int, bool> isLeaf, List<Vector3> into,
        int maxCells, int reach, int height)
    {
        into.Clear();
        if (maxCells <= 0) return;
        int cx = (int)MathF.Floor(woodCell.X), cy = (int)MathF.Floor(woodCell.Y), cz = (int)MathF.Floor(woodCell.Z);
        for (var dy = 0; dy <= height; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
            if (isLeaf(cx + dx, cy + dy, cz + dz))
                into.Add(new Vector3(cx + dx, cy + dy, cz + dz));

        // Thin to evenly spaced picks through the scan order, in place (a pick's index is never below its slot)
        var count = into.Count;
        if (count <= maxCells) return;
        for (var i = 0; i < maxCells; i++)
            into[i] = into[(int)((long)i * count / maxCells)];
        into.RemoveRange(maxCells, count - maxCells);
    }
}
