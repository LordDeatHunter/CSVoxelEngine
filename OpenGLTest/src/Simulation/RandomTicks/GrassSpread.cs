using System;

namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// <c>randomTick.behavior: "grassSpread"</c>. A grass cell whose own top is covered
/// (<see cref="RandomTickCells.IsTopCovered"/>: a full cube, a bottom slab, anything solid whose box fills the
/// cell's top face) dies back to its <c>becomes</c> block (dirt), as in Minecraft, so grass under a placed
/// block or a floor turns to dirt over time. Otherwise it turns one random eligible cell of its
/// 18-neighborhood (<see cref="Offsets"/>: the face and edge neighbors, never the eight corner diagonals)
/// into itself: a cell holding its <c>target</c> block (dirt) whose own top is not covered. A plant, a top
/// slab, a beam or air over the dirt leaves it exposed. Unloaded neighbors are never eligible and an
/// unloaded cell above the grass itself skips the tick. There is no light gate: a cave's dirt only greens
/// along a chain of exposed dirt reaching grass.
/// </summary>
internal sealed class GrassSpread : IRandomTickBehavior
{
    /// <summary>The 18-neighborhood: every offset in the 3x3x3 cube with one or two nonzero axes.</summary>
    internal static readonly (int X, int Y, int Z)[] Offsets = BuildOffsets();

    public void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state)
    {
        var covered = cells.IsTopCovered(x, y, z, out var loaded);
        if (!loaded) return;
        if (covered)
        {
            cells.Replace(x, y, z, type.RandomTickBecomesId, 0);
            return;
        }

        Span<int> eligible = stackalloc int[Offsets.Length];
        var count = 0;
        for (var i = 0; i < Offsets.Length; i++)
        {
            var (dx, dy, dz) = Offsets[i];
            int nx = x + dx, ny = y + dy, nz = z + dz;
            if (!cells.TryGetCell(nx, ny, nz, out var id, out _) || id != type.RandomTickTargetId) continue;
            if (cells.IsTopCovered(nx, ny, nz, out var neighborLoaded) || !neighborLoaded) continue;
            eligible[count++] = i;
        }
        if (count == 0) return;

        var (ox, oy, oz) = Offsets[eligible[cells.Random.Next(count)]];
        cells.Replace(x + ox, y + oy, z + oz, type.Id, 0);
    }

    private static (int, int, int)[] BuildOffsets()
    {
        var offsets = new (int, int, int)[18];
        var n = 0;
        for (var dx = -1; dx <= 1; dx++)
        for (var dy = -1; dy <= 1; dy++)
        for (var dz = -1; dz <= 1; dz++)
        {
            var nonzero = (dx != 0 ? 1 : 0) + (dy != 0 ? 1 : 0) + (dz != 0 ? 1 : 0);
            if (nonzero is 1 or 2) offsets[n++] = (dx, dy, dz);
        }
        return offsets;
    }
}
