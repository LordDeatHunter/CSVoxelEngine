using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Bells;

namespace VoxelEngine.Interaction;

/// <summary>
/// Ringing a bell: a right-click strikes it away from the player, whatever is in hand. The authoritative side decides
/// it and writes the stroke into the bell's state byte (<see cref="BellState"/>), so it reaches every client as a cell
/// change and each side swings and sounds the bell from that (<see cref="BellSwings"/>). A client only claims the
/// click; its <c>Use</c> intent rings the bell on the server.
/// </summary>
internal sealed class BellInteraction(World world, ChunkManager chunks, Action<Vector3, byte> writeState)
{
    /// <summary>Rings the bell <paramref name="player"/> aims at. True for any bell: one struck a moment ago takes the
    /// click and stays as it is.</summary>
    internal bool TryRing(float maxDistance, PlayerContext player)
    {
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        var cell = hit.BlockCell();
        if (!chunks.TryGetCell(cell.X, cell.Y, cell.Z, out var id, out var state) || BlockType.ById[id] is not { IsBell: true })
            return false;
        if (world.IsClientMode || !world.Openables.BellSwings.CanRing(cell)) return true;

        var struck = BellState.Struck(state, player.Forward);
        world.Openables.BellSwings.Start(cell, id, struck);
        writeState(new Vector3(cell.X, cell.Y, cell.Z), struck);
        return true;
    }
}
