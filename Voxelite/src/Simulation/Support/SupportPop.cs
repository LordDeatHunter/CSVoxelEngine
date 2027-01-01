using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Interaction;

namespace VoxelEngine.Simulation.Support;

/// <summary>
/// The support pop of the main-thread simulations that write through a <see cref="ChunkCellCache"/>
/// (the leaf decay, the random tick): after a cell changed, every support-fragile block it held up
/// (<see cref="BlockSupport.IsHeldUpBy"/>) that the block now in it can no longer hold
/// (<see cref="BlockSupport.CanHold"/>) pops with its loot, and so does whatever a popped block held
/// in turn (a vine below a vine). A cell emptied to air holds nothing, so a removal pops every
/// dependent; a replacement pops only what the new block refuses (a crop off soil turned to
/// something it cannot stand on). A popped block may emit light (a torch), so the light radius
/// around it rebuilds, not just its own chunk. An unloaded neighbor is left alone, and so is a block its site still
/// locks (<see cref="ChunkManager.IsUnbreakableAt"/>).
/// </summary>
internal static class SupportPop
{
    /// <summary>Pops what the changed cell <paramref name="holder"/> no longer holds up.</summary>
    internal static void PopAround(ChunkCellCache cells, DropManager drops, Vector3 holder)
    {
        if (!cells.TryGetCell((int)holder.X, (int)holder.Y, (int)holder.Z, out var holderId, out var holderState)) return;

        for (var face = 0; face < 6; face++)
        {
            var cell = holder + Chunk.CubeFaces[face].normal;
            int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
            if (!cells.TryGetCell(x, y, z, out var id, out var state) || id == 0) continue;
            if (!BlockSupport.IsHeldUpBy(id, state, cell, holder)) continue;
            if (BlockSupport.CanHold(id, holderId, holderState)) continue;
            if (cells.Chunks.IsUnbreakableAt(id, x, y, z)) continue;

            // The write queues the light radius itself when the popped block changes light (a torch)
            cells.Write(x, y, z, 0, 0, remesh: true);
            cells.Chunks.UnmarkPlayerPlaced(x, y, z);
            drops.SpawnLoot(id, cell, DropManager.PileCount(id, state), DropManager.PileSecondary(id, state), state);
            PopAround(cells, drops, cell);
        }
    }
}
