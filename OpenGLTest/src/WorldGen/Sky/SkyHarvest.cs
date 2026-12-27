using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// What the sky people harvest, growing wild: clumps of wild millet on the meadow islands, knots of tea bushes on any, and
/// lantern pods under the islands' undersides. A pure function of the column and the seed, asked by <see cref="SkyFlora"/>
/// for the one cell over an island's top and the one under its bottom. Dynamic worlds only: a Legacy world has none.
/// </summary>
internal static class SkyHarvest
{
    private const ulong PodSalt = 0x534B504FUL;

    /// <summary>The wild millet, the tea bush and the ripe hanging lantern pod.</summary>
    internal static readonly ushort WildMillet = ContentRegistry.RequireBlock("wild_millet").Id;
    internal static readonly ushort TeaBush = ContentRegistry.RequireBlock("tea_bush").Id;
    internal static readonly ushort LanternPod = ContentRegistry.RequireBlock("hanging_lantern_pod").Id;

    private static readonly PlantClumpSpec Millet = new(SkyHarvestConfig.CellShift, SkyHarvestConfig.Radius, SkyHarvestConfig.Jitter,
        SkyHarvestConfig.MilletMinMembers, SkyHarvestConfig.MilletChance, SkyHarvestConfig.EdgeDensity, 0x534B4D);
    private static readonly PlantClumpSpec Tea = new(SkyHarvestConfig.CellShift, SkyHarvestConfig.Radius, SkyHarvestConfig.Jitter,
        SkyHarvestConfig.TeaMinMembers, SkyHarvestConfig.TeaChance, SkyHarvestConfig.TeaEdgeDensity, 0x534B54);

    /// <summary>The wild plant over the top of island column (x, z), or air.</summary>
    internal static ushort PlantAt(int x, int z)
    {
        if (!SkyBiomes.OnSkyGround) return BlockType.Air;
        var seed = WorldGenerationConfig.Seed;
        if (PlantClumps.TryGetMember(Tea, seed, x, z, null, out _, out _)) return TeaBush;
        return PlantClumps.TryGetMember(Millet, seed, x, z, static (cx, cz) => SkyBiomes.At(cx, cz) == SkyBiome.Meadow, out _, out _)
            ? WildMillet
            : BlockType.Air;
    }

    /// <summary>Whether a lantern pod hangs right under the bottom of island column (x, z), where no vine does.</summary>
    internal static bool HangsPod(int x, int z) =>
        SkyBiomes.OnSkyGround && SkyBiomes.Hash(x, z, PodSalt) % SkyHarvestConfig.PodRate == 0;
}
