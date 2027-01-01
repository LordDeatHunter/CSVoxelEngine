using VoxelEngine.Chunks;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Signs;

namespace VoxelEngine.Interaction;

/// <summary>The right-click on a sign: an empty hand opens it to write. The click itself changes nothing, so a server
/// replaying it only claims it; the writing comes as its own message.</summary>
internal static class SignInteraction
{
    /// <summary>Whether <paramref name="player"/>, standing with nothing in hand, aims at a sign, and its cell.</summary>
    internal static bool TryOpen(ChunkManager chunks, float maxDistance, PlayerContext player, out (int X, int Y, int Z) cell)
    {
        cell = default;
        if (player.IsSneaking || player.Inventory.HeldItem != null) return false;
        if (!player.Raycast(maxDistance, chunks, out var hit, out _)) return false;
        cell = hit.BlockCell();
        return SignManager.IsSignAt(chunks, cell);
    }
}
