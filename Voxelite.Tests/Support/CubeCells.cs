using VoxelEngine.Content.Shapes;

namespace VoxelEngine.Tests.Support;

/// <summary>
/// The cells of a cube of one block, worked out here rather than read from its pattern: the five structures that are such
/// cubes are held to it, and the world tests that build one stack their blocks by it.
/// </summary>
internal static class CubeCells
{
    /// <summary>The cells of a cube as offsets from its low corner, X fastest, then Y, then Z.</summary>
    internal static (int X, int Y, int Z)[] Offsets(int size)
    {
        var offsets = new (int X, int Y, int Z)[size * size * size];
        var i = 0;
        for (var z = 0; z < size; z++)
        for (var y = 0; y < size; y++)
        for (var x = 0; x < size; x++)
            offsets[i++] = (x, y, z);
        return offsets;
    }

    /// <summary>Whether the cell touches no face of the cube.</summary>
    internal static bool IsInterior(int x, int y, int z, int size) =>
        x > 0 && y > 0 && z > 0 && x < size - 1 && y < size - 1 && z < size - 1;

    /// <summary>The edge of a cube-shaped multiblock anchor in cells; 0 for a block that is no anchor.</summary>
    internal static int CubeSize(this BlockType type) => type.Multiblock?.Size.X ?? 0;

    /// <summary>The block a cube-shaped multiblock anchor is built of; 0 for a block that is no anchor.</summary>
    internal static ushort CubeSource(this BlockType type) => type.Multiblock?.At(0, 0, 0).Id ?? BlockType.Air;

    /// <summary>The pattern of a cube of <paramref name="source"/>, for <paramref name="anchor"/> or for no shipped block.</summary>
    internal static MultiblockPattern Pattern(int size, ushort source, BlockType? anchor = null) =>
        new(anchor ?? BlockType.ById[source]!, MultiblockPlan.Cube(size, null), _ => source);
}
