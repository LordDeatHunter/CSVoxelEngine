namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What a random tick does to a cell of a block (its JSON <c>randomTick.behavior</c>, parsed once at
/// load into <see cref="BlockType.RandomTick"/>); <c>RandomTickManager</c> maps each kind to its handler
/// once, so the tick loop never branches on a block id. A new behavior is a new kind here, its name in
/// <see cref="BlockFieldRules.ParseRandomTick"/> and its handler in the manager's table.
/// </summary>
public enum RandomTickKind : byte
{
    /// <summary>Random ticks pass the block by.</summary>
    None,

    /// <summary>Grass: turns into <c>becomes</c> when a block covers its top, otherwise turns one
    /// exposed <c>target</c> cell of its 18-neighborhood into itself (<c>GrassSpread</c>).</summary>
    GrassSpread,

    /// <summary>Dirt: turns into <c>becomes</c> under the <c>target</c> fluid with enough of it around
    /// (<c>Soak</c>).</summary>
    Soak,

    /// <summary>A hanging plant (a vine): grows one cell of itself into the empty cell below, up to a
    /// hanging length cap (<c>GrowDown</c>).</summary>
    GrowDown,
}
