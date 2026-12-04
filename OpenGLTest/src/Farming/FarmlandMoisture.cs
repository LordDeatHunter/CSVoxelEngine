using VoxelEngine.Chunks;

namespace VoxelEngine.Farming;

/// <summary>
/// Whether a farmland cell is wet: its fluid (water, the block's <c>randomTick.target</c>) stands, as any level or held
/// by a submerged plant, in a cell within <see cref="FarmingConfig.FarmlandWaterReach"/> blocks of it horizontally (the
/// square, as in Minecraft) on the farmland's own level or the one above. An unloaded cell counts as dry. The state byte
/// keeps the answer as the farmland's stage (<see cref="Dry"/>, <see cref="Wet"/>); the hoe sets it when it tills and
/// the farmland's random tick (<c>FarmlandTick</c>) keeps it current.
/// </summary>
public static class FarmlandMoisture
{
    /// <summary>The stage (state byte) of dry farmland.</summary>
    public const byte Dry = 0;

    /// <summary>The stage (state byte) of wet farmland.</summary>
    public const byte Wet = 1;

    /// <summary>Whether the farmland cell (x, y, z) has <paramref name="fluid"/> within reach.</summary>
    public static bool IsWet(ChunkManager chunks, int x, int y, int z, ushort fluid)
    {
        const int reach = FarmingConfig.FarmlandWaterReach;
        for (var dy = 0; dy <= 1; dy++)
        for (var dx = -reach; dx <= reach; dx++)
        for (var dz = -reach; dz <= reach; dz++)
        {
            if (!chunks.TryGetCell(x + dx, y + dy, z + dz, out var id, out _)) continue;
            if (id == fluid || BlockType.SubmergedInById[id] == fluid) return true;
        }
        return false;
    }

    /// <summary>The stage a farmland cell at (x, y, z) should be in now (<see cref="IsWet"/>).</summary>
    public static byte StageAt(ChunkManager chunks, int x, int y, int z, ushort fluid) =>
        IsWet(chunks, x, y, z, fluid) ? Wet : Dry;
}
