using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.RiverCountry;

/// <summary>
/// What grows in the jungle's river country (<see cref="JungleRivers.IsAt"/>), in place of the dense jungle's cover: lily
/// pads and water hyacinths on the shallow edges of its rivers, reeds and seagrass in them, taro and reeds on the mud, and
/// on the open ground drifts of one flower at a time between grass, ferns and fan palms. A per-column hash of (x, z) and the
/// seed over this chunk's own blocks and the pure column data, so chunks agree without shared state; every write goes into
/// air, or a shallow water cell a reed or the seagrass takes.
/// </summary>
internal static class RiverCountryFlora
{
    private const int Salt = 0x5243464C; // RCFL

    private static FastNoiseLite DriftNoise = null!;

    private static readonly ushort Reed = ContentRegistry.RequireBlock("reed").Id;
    private static readonly ushort Seagrass = ContentRegistry.RequireBlock("seagrass").Id;
    private static readonly ushort Hyacinth = ContentRegistry.RequireBlock("water_hyacinth").Id;
    private static readonly ushort Taro = ContentRegistry.RequireBlock("taro").Id;
    private static readonly ushort Fern = ContentRegistry.RequireBlock("fern").Id;
    private static readonly ushort TallFern = ContentRegistry.RequireBlock("tall_fern").Id;
    private static readonly ushort TallFernTop = ContentRegistry.RequireBlock("tall_fern_top").Id;
    private static readonly ushort FanPalm = ContentRegistry.RequireBlock("fan_palm").Id;
    private static readonly ushort FanPalmTop = ContentRegistry.RequireBlock("fan_palm_top").Id;
    private static readonly ushort[] Flowers =
    [
        ContentRegistry.RequireBlock("river_orchid").Id, ContentRegistry.RequireBlock("fire_lily").Id,
        ContentRegistry.RequireBlock("blue_ginger").Id,
    ];

    static RiverCountryFlora() => Reseed();

    /// <summary>Builds the drift noise from the current seed; called again by
    /// <see cref="WorldSeed.Apply(int, WorldGenProfile)"/> while no worker thread runs.</summary>
    internal static void Reseed() =>
        DriftNoise = TerrainNoise.MakeNoise(RiverCountryConfig.DriftSeedOffset, RiverCountryConfig.DriftFrequency);

    /// <summary>Every world y <see cref="Stamp"/> can write in a chunk over <paramref name="column"/>.</summary>
    internal static StampBand WriteBand(ColumnData column) =>
        new(column.MinHeight + 1, Math.Max(column.MaxHeight + 2, column.MaxWaterLevel + 1));

    /// <summary>Grows the plants of the chunk at world origin (<paramref name="worldX0"/>, <paramref name="worldY0"/>,
    /// <paramref name="worldZ0"/>).</summary>
    internal static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = (x << Chunk.SizeShift) | z;
            if (column.Biomes[i] != Biome.Jungle) continue;
            var worldX = worldX0 + x;
            var worldZ = worldZ0 + z;
            if (!JungleRivers.IsAt(worldX, worldZ)) continue;
            var height = column.Heights[i];
            var level = column.WaterLevel[i];
            var h = SplitMix64.Hash(worldX, worldZ, WorldGenerationConfig.Seed ^ Salt);
            if (height < level)
            {
                if (!column.LavaPool[i] && !column.OilPool[i])
                    GrowInWater(blocks, x, z, height - worldY0, level - worldY0, worldX, worldZ, h);
                continue;
            }
            var ly = height + 1 - worldY0;
            // The ground must lie in this chunk
            if (ly < 1 || ly >= Chunk.Size || blocks[Chunk.Idx(x, ly, z)] != BlockType.Air) continue;
            var ground = blocks[Chunk.Idx(x, ly - 1, z)];
            if (ground != TerrainGenerator.SurfaceBlock && ground != JungleMud.MudBlock) continue;
            if (!SurfaceClearance.Allows(height, 2)) continue;
            var shore = column.RiverGround?[i] ?? RiverGround.None;
            var plant = shore == RiverGround.Mud
                ? ShorePlant(worldX, worldZ, height == level, h)
                : GroundPlant(worldX, worldZ, shore == RiverGround.Bank, h);
            if (plant == BlockType.Air || FeatureExclusion.Intersects(worldX, worldZ, worldX, worldZ)) continue;
            Grow(blocks, x, ly, z, plant);
        }
    }

    // A wet column: rafts and pads over its edge in patches, reeds in the shallows, seagrass on a deeper floor
    private static void GrowInWater(ushort[] blocks, int x, int z, int floor, int surface, int worldX, int worldZ, ulong h)
    {
        var depth = surface - floor;
        var patch = DriftNoise.GetNoise(worldX, worldZ);
        var bottom = floor + 1;
        if (depth <= RiverCountryConfig.PadMaxDepth && patch > RiverCountryConfig.PadThreshold
            && SplitMix64.Unit(h, 0) < RiverCountryConfig.PadChance)
        {
            var pad = surface + 1;
            if (pad < 1 || pad >= Chunk.Size || blocks[Chunk.Idx(x, surface, z)] != TerrainGenerator.SeaBlock
                || blocks[Chunk.Idx(x, pad, z)] != BlockType.Air) return;
            blocks[Chunk.Idx(x, pad, z)] = KindField(worldX, worldZ) > 0f ? Hyacinth : LilyPadGenerator.PadFor(h);
            return;
        }
        if ((uint)bottom >= Chunk.Size || blocks[Chunk.Idx(x, bottom, z)] != TerrainGenerator.SeaBlock) return;
        if (depth <= RiverCountryConfig.ReedMaxDepth)
        {
            if (patch < -RiverCountryConfig.PadThreshold && SplitMix64.Unit(h, 1) < RiverCountryConfig.ReedChance)
                blocks[Chunk.Idx(x, bottom, z)] = Reed;
        }
        else if (SplitMix64.Unit(h, 2) < RiverCountryConfig.SeagrassChance)
            blocks[Chunk.Idx(x, bottom, z)] = Seagrass;
    }

    // Mostly bare mud: taro in patches, reeds in the others at the waterline
    private static ushort ShorePlant(int x, int z, bool atWaterline, ulong h)
    {
        var patch = DriftNoise.GetNoise(x, z);
        var roll = SplitMix64.Unit(h, 3);
        if (patch > RiverCountryConfig.TaroThreshold) return roll < RiverCountryConfig.TaroChance ? Taro : BlockType.Air;
        if (atWaterline && patch < -RiverCountryConfig.PadThreshold && roll < RiverCountryConfig.ReedChance) return Reed;
        return roll < RiverCountryConfig.ShoreFernChance ? Fern : BlockType.Air;
    }

    // The open ground: a drift's one flower, thick at its middle, else the sparser cover
    private static ushort GroundPlant(int x, int z, bool bank, ulong h)
    {
        var drift = MathUtils.SmoothStep(RiverCountryConfig.DriftStart, RiverCountryConfig.DriftFull, DriftNoise.GetNoise(x, z));
        if (SplitMix64.Unit(h, 4) < drift * RiverCountryConfig.DriftDensity)
            return Flowers[MeadowFlowers.KindIndex(KindField(x, z), Flowers.Length)];
        var roll = SplitMix64.Unit(h, 5);
        if (roll < RiverCountryConfig.FanPalmChance) return FanPalm;
        roll -= RiverCountryConfig.FanPalmChance;
        if (bank)
        {
            if (roll < RiverCountryConfig.BankTaroChance) return Taro;
            roll -= RiverCountryConfig.BankTaroChance;
        }
        if (roll < RiverCountryConfig.TallFernChance) return TallFern;
        roll -= RiverCountryConfig.TallFernChance;
        if (roll < RiverCountryConfig.FernChance) return Fern;
        roll -= RiverCountryConfig.FernChance;
        return roll < RiverCountryConfig.GrassChance ? FoliageGenerator.GrassTuftBlock : BlockType.Air;
    }

    // The slow field that keeps one kind to a drift or a raft: the drift noise read far off and stretched
    private static float KindField(int x, int z) =>
        DriftNoise.GetNoise(x * RiverCountryConfig.KindStretch + 9000f, z * RiverCountryConfig.KindStretch);

    private static void Grow(ushort[] blocks, int x, int ly, int z, ushort plant)
    {
        var top = plant == TallFern ? TallFernTop : plant == FanPalm ? FanPalmTop : BlockType.Air;
        if (top != BlockType.Air)
        {
            // Its top cannot be stamped by the chunk above on its own
            if (ly + 1 >= Chunk.Size || blocks[Chunk.Idx(x, ly + 1, z)] != BlockType.Air) plant = Fern;
            else blocks[Chunk.Idx(x, ly + 1, z)] = top;
        }
        blocks[Chunk.Idx(x, ly, z)] = plant;
    }
}
