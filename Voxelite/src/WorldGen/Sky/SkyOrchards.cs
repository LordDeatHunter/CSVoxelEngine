using System;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The floating orchards. In a Dynamic world an island rolls one as its feature (<see cref="SkyIslandFeature.Orchard"/>),
/// its pool on the level spot it found; in a Legacy world a share (<see cref="SkyIslandConfig.OrchardShare"/>) of the meadow's ordinary dome, mesa and
/// terraced islands of at least <see cref="SkyIslandConfig.OrchardMinRadius"/> is an orchard, wearing the orchard palette
/// (<see cref="SkyBiomes.PaletteOfColumn"/>: apple trees in their tree cells, a carpet of flowers) round a square irrigation
/// pool sunk into its top at the center (<see cref="IsPool"/>, read by <see cref="SkyIslandShapes.TryGetColumn(in SkyIsland, int, int, out int, out int, out int)"/>).
/// A pure function of the island and the seed. GL-free.
/// </summary>
public static class SkyOrchards
{
    private const ulong Salt = 0x5E85;

    /// <summary>Whether <paramref name="island"/> is an orchard.</summary>
    public static bool IsOrchard(in SkyIsland island)
    {
        if (island.Plan is { } plan) return plan.Body.Feature == SkyIslandFeature.Orchard;
        if (island.IsLandmass || island.Radius < SkyIslandConfig.OrchardMinRadius) return false;
        if (island.Shape is not (SkyIslandShape.Dome or SkyIslandShape.Mesa or SkyIslandShape.Terraced)) return false;
        var hash = SkyBiomes.Hash((int)MathF.Floor(island.CenterX), (int)MathF.Floor(island.CenterZ), Salt);
        if ((hash >> 40) * (1f / (1 << 24)) >= SkyIslandConfig.OrchardShare) return false;
        return SkyBiomes.OfIsland(island) == SkyBiome.Meadow;
    }

    /// <summary>Whether column (x, z) lies in an orchard island's pool: a square of
    /// <see cref="SkyIslandConfig.OrchardPoolHalf"/> round its center. Cheap outside it, so the column code may ask always.</summary>
    public static bool IsPool(in SkyIsland island, int x, int z) => Within(island, x, z, SkyIslandConfig.OrchardPoolHalf);

    /// <summary>Whether column (x, z) lies in an orchard island's pool or the curb ring round it.</summary>
    public static bool IsNearPool(in SkyIsland island, int x, int z) => Within(island, x, z, SkyIslandConfig.OrchardPoolHalf + 1);

    private static bool Within(in SkyIsland island, int x, int z, int half)
    {
        var cx = (int)MathF.Floor(island.CenterX);
        var cz = (int)MathF.Floor(island.CenterZ);
        return Math.Abs(x - cx) <= half && Math.Abs(z - cz) <= half && IsOrchard(island);
    }
}
