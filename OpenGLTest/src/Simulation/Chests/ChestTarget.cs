namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// What a chest screen has open: a chest block at a cell, or the chest a cart carries (<see cref="CartId"/> above 0,
/// the cell unused). The chest panel, the server's sessions and the chest messages name their chest by it, so one
/// screen and one codec serve both. GL-free.
/// </summary>
public readonly record struct ChestTarget(int X, int Y, int Z, int CartId)
{
    /// <summary>The chest block at a cell.</summary>
    public static ChestTarget AtCell(int x, int y, int z) => new(x, y, z, 0);

    /// <summary>The chest a cart carries.</summary>
    public static ChestTarget OfCart(int cartId) => new(0, 0, 0, cartId);

    /// <summary>Whether it is a cart's chest rather than a chest block.</summary>
    public bool IsCart => CartId > 0;

    /// <summary>The chest block's cell (meaningless for a cart).</summary>
    public (int X, int Y, int Z) Cell => (X, Y, Z);
}
