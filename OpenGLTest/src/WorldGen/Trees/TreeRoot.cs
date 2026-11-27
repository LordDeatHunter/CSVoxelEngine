namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// Finds a tree's root from any of its attached wood cells by following the stored parent directions
/// (<see cref="WoodState.TryParentOffset"/>): a shell steps toward its core, a limb or shoot toward the trunk, the trunk
/// down to the root. So growth aimed anywhere on a tree, a tall stalk's top or a wide trunk's rim included, reaches the
/// tree it belongs to. GL-free.
/// </summary>
public static class TreeRoot
{
    /// <summary>
    /// Walks from wood cell (x, y, z) of <paramref name="woodId"/> to its root, at most <paramref name="maxSteps"/> cells.
    /// False when the cell is not attached wood of that id, a parent cell is unloaded or is not that wood, or the walk is
    /// too long.
    /// </summary>
    public static bool TryFind(TreeCellReader read, ushort woodId, int x, int y, int z, int maxSteps,
        out int rootX, out int rootY, out int rootZ)
    {
        rootX = x;
        rootY = y;
        rootZ = z;
        for (var step = 0; step <= maxSteps; step++)
        {
            if (!read(rootX, rootY, rootZ, out var id, out var state) || id != woodId || WoodState.IsDetached(state))
                return false;
            if (WoodState.IsRoot(state))
                return true;
            if (!WoodState.TryParentOffset(state, out var dx, out var dy, out var dz))
                return false;
            rootX += dx;
            rootY += dy;
            rootZ += dz;
        }
        return false;
    }
}
