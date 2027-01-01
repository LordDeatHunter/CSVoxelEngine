using System.Numerics;
using VoxelEngine.Chunks;

namespace VoxelEngine.Effects.Climate;

/// <summary>
/// Which palette a <c>modelTint</c> plant wears: the one of the turf it stands on, so a bush or a fern has the grass's
/// color on the surface and the sky grass's on an island, with one block for both. The upper half of a tall plant reads
/// the turf under its lower half. A plant on anything else (stone, sand, a wall) wears the palette its file names.
/// </summary>
public static class PlantTint
{
    // The up face in CubeFaces order
    private const int Up = 4;

    /// <summary>The palette of <paramref name="plant"/> standing on <paramref name="below"/>, itself on
    /// <paramref name="secondBelow"/>, or null for a block without a <c>modelTint</c>.</summary>
    public static BiomeTintPalette? PaletteOf(BlockType plant, ushort below, ushort secondBelow)
    {
        if (plant.ModelBiomeTint is not { } own || plant.SupportAttached || plant.SupportAbove) return plant.ModelBiomeTint;
        var turf = BlockType.ById[below]?.ModelBiomeTint != null ? secondBelow : below;
        return TurfPalette(turf) ?? own;
    }

    /// <summary>The palette block <paramref name="id"/> wears in world cell <paramref name="cell"/>
    /// (<see cref="PaletteOf"/>), or null when it is no tinted plant.</summary>
    public static BiomeTintPalette? PaletteAt(ChunkManager chunks, Vector3 cell, ushort id)
    {
        if (BlockType.ById[id] is not { ModelBiomeTint: not null } plant) return null;
        int x = (int)cell.X, y = (int)cell.Y, z = (int)cell.Z;
        return PaletteOf(plant, chunks.GetBlockGlobal(x, y - 1, z), chunks.GetBlockGlobal(x, y - 2, z));
    }

    private static BiomeTintPalette? TurfPalette(ushort id) =>
        BlockType.ById[id]?.BiomeTint is { Palette: not BiomeTintPalette.Foliage } tint && tint.IsTinted(Up)
            ? tint.Palette
            : null;
}
