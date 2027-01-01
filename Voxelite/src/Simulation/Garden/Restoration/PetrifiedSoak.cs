using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Garden.Puzzles;

namespace VoxelEngine.Simulation.Garden.Restoration;

/// <summary>Whether a drop is a petrified thing turning back in restoring water. One rule for the side that restores it and
/// for every side that shows it, read off what both hold: the drop, the cells and the puzzles.</summary>
internal static class PetrifiedSoak
{
    // A drop bobs on the water, so the fluid is looked for a little under it
    private const float Draft = 0.2f;

    /// <summary>The <paramref name="form"/> the soaking <paramref name="drop"/> returns to and the <paramref name="cell"/> of
    /// water it lies in; false for anything else, a key no room waits for included.</summary>
    internal static bool TryFind(ItemDrop drop, ChunkManager chunks, GardenPuzzles puzzles,
        [NotNullWhen(true)] out PetrifiedForm? form, out (int X, int Y, int Z) cell)
    {
        cell = default;
        form = ItemRegistry.TryGet(drop.BlockId)?.Petrified;
        if (form == null || drop.IsStuck) return false;
        cell = (drop.Position - new Vector3(0f, ItemDrop.HalfExtent + Draft, 0f)).BlockCell();
        if (!Restores(chunks, cell))
        {
            // Deep in a cell the look down may end in the bed
            cell = drop.Position.BlockCell();
            if (!Restores(chunks, cell)) return false;
        }
        return !form.IsKey || puzzles.WantsKey(cell);
    }

    private static bool Restores(ChunkManager chunks, (int X, int Y, int Z) cell) =>
        chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out _) && BlockType.Restores(id);
}
