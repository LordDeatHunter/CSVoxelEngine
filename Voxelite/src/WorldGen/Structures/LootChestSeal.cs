using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;

namespace VoxelEngine.WorldGen.Structures;

/// <summary>
/// Generation's last word on chests: every chest block with a loot table a chunk generated (a ruin, tower, den, outpost
/// or volcano chest) gets <see cref="ChestProfile.SealedBit"/> in its state, so it rolls its loot the first time it is
/// used. One pass after every stamp, so no stamp has to remember it; a chest a player places is never sealed and starts
/// empty. Pure and thread-safe like the rest of worldgen.
/// </summary>
internal static class LootChestSeal
{
    /// <summary>
    /// Seals every loot chest in a generated chunk's dense <paramref name="blocks"/>, allocating
    /// <paramref name="state"/> when the chunk had none. <paramref name="palette"/> is the ids the chunk holds, so a
    /// chunk with no loot chest (nearly all of them) pays one palette scan.
    /// </summary>
    internal static void Seal(ushort[] blocks, ref byte[]? state, ReadOnlySpan<ushort> palette) =>
        Seal(blocks, ref state, palette, ReadOnlySpan<ushort>.Empty);

    /// <summary>
    /// A saved chunk's restore: seals every loot chest that is not among <paramref name="playerPlaced"/> (its cell
    /// indices). A save written before generation sealed its chests holds them unsealed; a chest a player placed is
    /// always in the player-placed set, so only generated ones are sealed and an old world keeps its loot.
    /// </summary>
    internal static void Seal(ushort[] blocks, ref byte[]? state, ReadOnlySpan<ushort> palette,
        ReadOnlySpan<ushort> playerPlaced)
    {
        var any = false;
        foreach (var id in palette)
            any |= IsLootChest(id);
        if (!any) return;
        state ??= new byte[blocks.Length];
        for (var i = 0; i < blocks.Length; i++)
            if (IsLootChest(blocks[i]) && playerPlaced.IndexOf((ushort)i) < 0)
                state[i] |= ChestProfile.SealedBit;
    }

    private static bool IsLootChest(ushort id) => BlockType.ById[id]?.Chest is { HasLoot: true };
}
