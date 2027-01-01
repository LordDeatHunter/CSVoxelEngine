using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Farming;

/// <summary>
/// The hoe's rule (<see cref="TillItem"/>): a block with a <c>tillsTo</c> (dirt, grass) turns into that block (farmland)
/// unless the block above it covers its top (<see cref="BlockShape.CoversCellBelow"/>: a full cube, a bottom slab). A
/// plant over it that a placement would take over (<see cref="BlockType.ReplaceableByPlacement"/>, the tall grass) is
/// broken first; anything else that leaves the top open (air, a torch, a fence post's gap) stays. GL-free; the write is
/// <c>IItemUseWorld.Till</c>.
/// </summary>
public static class Tilling
{
    /// <summary>The cell a hoe aimed at (x, y, z) works: that cell, or the one under it when the aim rested on a plant
    /// a placement would take over (the tall grass on the turf) and that one tills.</summary>
    public static int SoilY(ChunkManager chunks, int x, int y, int z)
    {
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || id == BlockType.Air) return y;
        if (BlockType.ById[id] is { TillsToId: not 0 } || !BlockType.ReplaceableByPlacementById[id]) return y;
        return chunks.TryGetCell(x, y - 1, z, out var below, out _) && BlockType.ById[below] is { TillsToId: not 0 } ? y - 1 : y;
    }

    /// <summary>What tilling cell (x, y, z) would turn it into, or 0 when it cannot be tilled: unloaded, nothing to
    /// till into, or covered. <paramref name="clearAbove"/> says the plant above must be broken first.</summary>
    public static ushort TilledId(ChunkManager chunks, int x, int y, int z, out bool clearAbove)
    {
        clearAbove = false;
        if (!chunks.TryGetCell(x, y, z, out var id, out _) || BlockType.ById[id] is not { TillsToId: not 0 } soil) return 0;
        if (!chunks.TryGetCell(x, y + 1, z, out var above, out var aboveState)) return 0;
        if (above != BlockType.Air && BlockShape.CoversCellBelow(above, aboveState, chunks, x, y + 1, z)) return 0;
        clearAbove = above != BlockType.Air && BlockType.ReplaceableByPlacementById[above];
        return soil.TillsToId;
    }

    /// <summary>The stage a freshly tilled cell of <paramref name="tilled"/> starts in: farmland's moisture right away
    /// (<see cref="FarmlandMoisture"/>), 0 for anything that keeps no stage.</summary>
    public static byte TilledStage(ChunkManager chunks, ushort tilled, int x, int y, int z) =>
        BlockType.ById[tilled] is { RandomTick: Content.Blocks.RandomTickKind.Farmland } farmland
            ? FarmlandMoisture.StageAt(chunks, x, y, z, farmland.RandomTickTargetId)
            : (byte)0;
}
