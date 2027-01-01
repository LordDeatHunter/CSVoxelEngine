using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Player;
using VoxelEngine.UI.Hud;

namespace VoxelEngine.Simulation.Milking;

/// <summary>What the click, the running milking and a client's own stream all ask alike.</summary>
internal static class MilkingRules
{
    /// <summary>The animal under <paramref name="player"/>'s crosshair within <paramref name="reach"/>, nearer than any
    /// block or other mob in the way; null for none.</summary>
    internal static Animal? AimedAnimal(IReadOnlyList<Mob> mobs, PlayerContext player, ChunkManager chunks, float reach) =>
        EntityLookLabel.Pick(mobs, player.Eye, player.ViewDirection, reach, chunks) is Animal { IsDying: false } animal
            ? animal
            : null;
}
