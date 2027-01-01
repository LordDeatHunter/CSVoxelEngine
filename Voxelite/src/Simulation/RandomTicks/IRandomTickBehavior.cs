namespace VoxelEngine.Simulation.RandomTicks;

/// <summary>
/// What a random tick does to one cell of a block whose <see cref="BlockType.RandomTick"/> names this
/// behavior. A behavior is stateless: everything it reads comes from the block's type (its
/// <see cref="BlockType.RandomTickTargetId"/> and <see cref="BlockType.RandomTickBecomesId"/> links), the
/// cell and <paramref name="cells"/>, and every change it makes goes through
/// <see cref="RandomTickCells.Replace"/>. A read that meets an unloaded chunk means "do nothing this time".
/// </summary>
internal interface IRandomTickBehavior
{
    /// <summary>Runs the behavior on cell (x, y, z), which holds <paramref name="type"/> with <paramref name="state"/>.</summary>
    void Tick(RandomTickCells cells, BlockType type, int x, int y, int z, byte state);
}
