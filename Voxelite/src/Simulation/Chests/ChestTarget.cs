namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// What a chest screen has open: a chest block at a cell, the chest a cart carries (<see cref="CartId"/> above 0) or the
/// chests a tamed mount carries (<see cref="MountId"/> above 0), the cell unused for both. The chest panel, the server's
/// sessions and the chest messages name their chest by it, so one screen and one codec serve them all. GL-free.
/// </summary>
public readonly record struct ChestTarget(int X, int Y, int Z, int CartId, int MountId = 0)
{
    /// <summary>The chest block at a cell.</summary>
    public static ChestTarget AtCell(int x, int y, int z) => new(x, y, z, 0);

    /// <summary>The chest a cart carries.</summary>
    public static ChestTarget OfCart(int cartId) => new(0, 0, 0, cartId);

    /// <summary>The chests a tamed mount carries (<see cref="Entities.Taming.TameBond.ChestId"/>).</summary>
    public static ChestTarget OfMount(int chestId) => new(0, 0, 0, 0, chestId);

    /// <summary>Whether it is a cart's chest.</summary>
    public bool IsCart => CartId > 0;

    /// <summary>Whether it is a mount's chests.</summary>
    public bool IsMount => MountId > 0;

    /// <summary>Whether it is a chest block, which has a cell, a lid and a lock.</summary>
    public bool IsBlock => !IsCart && !IsMount;

    /// <summary>The chest block's cell (meaningless for a cart or a mount).</summary>
    public (int X, int Y, int Z) Cell => (X, Y, Z);
}
