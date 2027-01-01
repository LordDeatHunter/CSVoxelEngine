using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Sky.Ground;

namespace VoxelEngine.WorldGen.Sky.Wonders;

/// <summary>
/// What the floor of a hollow island's room is dressed in (<see cref="SkyCover.Of"/> asks here for it): turf with patches of
/// glowing moss, thick with ferns, grass and flowers between plants that glow, so the garden lights itself; in the frost
/// highland frost ferns and sapphire among the same lights. A pure function of the column.
/// </summary>
internal static class HollowFloor
{
    private const ulong PlantSalt = 0x534B484FUL, KindSalt = 0x534B4850UL, MossSalt = 0x534B4851UL;

    private static readonly ushort GlowMoss = ContentRegistry.RequireBlock("glow_moss").Id;
    private static readonly ushort Sapphire = ContentRegistry.RequireBlock("sapphire_crystal").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;

    private static readonly ushort[] MeadowPlants =
        Blocks("fern", "tall_fern", "tall_grass", "glow_fern", "glow_mushroom", "bush", "rose", "cornflower");
    private static readonly float[] MeadowWeights = [0.27f, 0.17f, 0.21f, 0.13f, 0.05f, 0.05f, 0.06f, 0.06f];

    private static readonly ushort[] FrostPlants = Blocks("frost_fern", "tall_grass", "glow_mushroom", "glow_fern");
    private static readonly float[] FrostWeights = [0.5f, 0.22f, 0.16f, 0.12f];

    private static ushort[] Blocks(params string[] names) => System.Array.ConvertAll(names, name => ContentRegistry.RequireBlock(name).Id);

    /// <summary>The dress of a dry floor column of a room, from the <paramref name="dress"/> its palette gives it.</summary>
    internal static SkyDress Dress(SkyBiome biome, int x, int z, in SkyDress dress)
    {
        var frost = biome == SkyBiome.FrostHighland;
        // The moss lies in patches: the noise picks where, the roll frays their rims
        var patch = SkyIslands.OutlineNoise.GetNoise(x * 6f + 917f, z * 6f - 311f);
        var moss = SplitMix64.Unit(SkyBiomes.Hash(x, z, MossSalt), 0);
        if (patch > 0.35f && moss < SkyWonderConfig.GlowMossShare * 6f) return dress with { Top = GlowMoss };
        if (frost && moss > 0.985f) return dress with { Top = Sapphire };

        var roll = SplitMix64.Unit(SkyBiomes.Hash(x, z, PlantSalt), 0);
        if (roll >= SkyWonderConfig.RoomPlantShare) return dress;
        var kind = SplitMix64.Unit(SkyBiomes.Hash(x, z, KindSalt), 0);
        var plant = frost
            ? FrostPlants[DynamicGroundCover.WeightedPick(kind, FrostWeights)]
            : MeadowPlants[DynamicGroundCover.WeightedPick(kind, MeadowWeights)];
        return dress with { Plant = plant, PlantTop = plant == TallFern ? TallFernTop : BlockType.Air };
    }
}
