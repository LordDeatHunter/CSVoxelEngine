namespace VoxelEngine.Chunks;

/// <summary>
/// Takes the blocks that stand only while a fight lasts (<see cref="BlockType.IsFightSeal"/>) out of the copy of a chunk
/// that goes to the save: the fight itself is never saved, so a slab left in a save would shut its doorway for good. The
/// world and what a client is sent keep theirs. Main thread only.
/// </summary>
internal static class FightSealFilter
{
    /// <summary><paramref name="blocks"/>, a copy of nobody else's, with air for every such block, whose state in
    /// <paramref name="state"/> is cleared.</summary>
    internal static ChunkBlocks Without(ChunkBlocks blocks, byte[]? state)
    {
        foreach (var id in BlockType.FightSealIds)
            for (var i = blocks.IndexOf(id, 0); i >= 0; i = blocks.IndexOf(id, i + 1))
            {
                blocks = blocks.Set(i, BlockType.Air, out _);
                if (state != null) state[i] = 0;
            }
        return blocks;
    }
}
