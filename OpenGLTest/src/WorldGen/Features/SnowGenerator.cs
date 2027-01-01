using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Shapes;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Ranges;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Cold weather: freezes a cold column's surface water into a walkable ice lid (<see cref="SurfaceFreezes"/>)
/// and lays layered snow on dry ground and on the sea's ice deeper in the cold. Both read <see cref="TerrainGenerator.ColdWeight"/>,
/// a biome-generation input, so the snow line fades in as a column cools instead of snapping at a
/// biome border, and freezing runs over a pack-ice band (<see cref="IsFrozenWater"/>): ragged floes
/// and open leads from <see cref="WorldGenerationConfig.PackIceColdStart"/> that thicken into a
/// solid sheet past <see cref="WorldGenerationConfig.FreezeColdThreshold"/>. A pure function of
/// (x, z) like the other generators, so neighbors agree without shared state; it runs after the
/// trees and cacti so it only fills cells they left air.
/// </summary>
public static class SnowGenerator
{
    private static FastNoiseLite DriftNoise;

    static SnowGenerator()
    {
        Reseed();
    }

    /// <summary>
    /// Builds the noise from the current <see cref="WorldGenerationConfig.Seed"/>: once from the
    /// static constructor, and again by <see cref="WorldSeed.Apply"/> while no worker thread runs.
    /// </summary>
    internal static void Reseed() => DriftNoise = TerrainGenerator.MakeNoise(89, WorldGenerationConfig.SnowFrequency, octaves: 2);

    /// <summary>
    /// Natural snow depth of the column (x, z) in layers: 0 when it is too warm for snow, otherwise
    /// 1..<see cref="WorldGenerationConfig.SnowMaxDepth"/>, deeper where the drift noise runs high.
    /// This is the depth a bare (state 0) snow cell draws (see <see cref="SnowShape"/>), so a cell
    /// on a mountain cap reads its own height.
    /// </summary>
    public static int DepthAt(float x, float z, int height)
    {
        if (FeatureExclusion.Intersects((int)MathF.Floor(x), (int)MathF.Floor(z),
                (int)MathF.Floor(x), (int)MathF.Floor(z))) return 0;
        // Off, no column is cold enough
        var cold = ColdWeightAt(x, z, height)
                   * (WorldGenerationConfig.SnowAndIceEnabled ? 1f : 0f);
        if (!HasSnow(x, z, cold)) return 0;

        var amount = (cold - WorldGenerationConfig.SnowColdThreshold)
                     / (1f - WorldGenerationConfig.SnowColdThreshold);
        // Bias the drift upward so even a borderline cold column gets a visible layer or two.
        var drift = 0.4f + 0.6f * (0.5f + 0.5f * DriftNoise.GetNoise(x, z));
        var depth = 1 + (int)(amount * drift * (WorldGenerationConfig.SnowMaxDepth - 1));
        return depth < 1 ? 1 : depth;
    }

    /// <summary>
    /// Whether snow settles on the column (x, z) at coldness <paramref name="cold"/>: never at or below
    /// <see cref="WorldGenerationConfig.SnowColdThreshold"/>, always from
    /// <see cref="WorldGenerationConfig.SnowFullColdThreshold"/> up, and in between a coherent noise against a
    /// smoothstep of the cold, so the snow line is a ragged band of drifts and bare patches rather than a hard
    /// edge, the way the pack-ice edge breaks into floes. Monotone in the cold, pure, safe on any thread; the
    /// near stamp and the drawn depth both call it.
    /// </summary>
    public static bool HasSnow(float x, float z, float cold)
    {
        var c = cold * (WorldGenerationConfig.SnowAndIceEnabled ? 1f : 0f);
        if (c <= WorldGenerationConfig.SnowColdThreshold) return false;
        if (c >= WorldGenerationConfig.SnowFullColdThreshold) return true;
        // Sampled far from the floe field's own coordinates so the two patterns never line up
        var noise = 0.5f + 0.5f * TerrainNoise.PackIceNoise.GetNoise(x + 4096f, z - 4096f);
        return noise < MathUtils.SmoothStep(WorldGenerationConfig.SnowColdThreshold,
            WorldGenerationConfig.SnowFullColdThreshold, c);
    }
    /// <summary>
    /// The coldness the snow rules read at a column: the climate's own
    /// <see cref="TerrainGenerator.ColdWeight"/>, raised by altitude so a peak above
    /// <see cref="WorldGenerationConfig.MountainRockHeight"/> wears snow even in a warm biome —
    /// full snow at <see cref="WorldGenerationConfig.MountainSnowFullHeight"/>. The near stamp
    /// and the drawn depth both read this one function and feed it to
    /// <see cref="IsFrozenWater"/>, so their snow and ice lines agree. Charred land is scorched instead: the
    /// result is scaled by <c>1 - </c><see cref="CharredHeat"/>, so neither the climate nor any altitude brings snow
    /// or ice to it, and the snow line fades out across the province's fringe instead of stopping in a wall.
    /// </summary>
    public static float ColdWeightAt(float x, float z, int height)
    {
        var cold = AltitudeCold(x, z, height);
        // Below both the snow and the pack-ice start the heat changes no verdict, so its noise read is skipped
        if (cold <= MathF.Min(WorldGenerationConfig.SnowColdThreshold, WorldGenerationConfig.PackIceColdStart))
            return cold;
        return cold * (1f - CharredHeat(x, z));
    }

    // The climate's cold raised by altitude, before the Charred heat
    private static float AltitudeCold(float x, float z, int height) =>
        MathF.Max(TerrainGenerator.ColdWeight(x, z) * Alps.AlpineRegions.SnowKept(x, z), AltitudeRamp(x, z, height));

    // 0 at or under the rock line, rising to 1 at the full-snow height: the cold altitude alone brings. Both lines stand
    // higher on a great range (TrailRanges), whose flanks show bare rock before the snow
    private static float AltitudeRamp(float x, float z, int height)
    {
        var rock = TerrainGenerator.MountainRockHeight;
        // An alpine region stands bare at any height but for the snow in its gullies and under its walls
        if (Alps.AlpineRegions.Owns(x, z)) return Alps.AlpineRegions.HoldsSnow(x, z) ? 1f : 0f;
        if (height <= rock) return 0f;
        var fullSnow = WorldSeed.Profile == WorldGenProfile.Dynamic
            ? WorldGenerationConfig.DynamicMountainSnowFullHeight : WorldGenerationConfig.MountainSnowFullHeight;
        return MathUtils.Clamp01((height - TrailRanges.SnowLift(x, z) - rock) / (fullSnow - rock));
    }

    /// <summary>
    /// The one verdict on a water column's surface cell, which the near stamp writes and the river cascades read
    /// (<see cref="Water.ElevatedWaterSeal"/>): whether it freezes to ice (only that one top cell; the water under the lid
    /// stays liquid) and, through <paramref name="snowed"/>, whether snow lies on the ice. <paramref name="biome"/> is
    /// the column's stored biome (<see cref="ColumnData.Biomes"/>; the sea is never dithered). The sea freezes by its
    /// cold over the pack-ice band (<see cref="IsFrozenWater"/>) and wears snow only deeper in the cold
    /// (<see cref="SnowsOnSeaIce"/>), so its edge is bare ice. Lakes and rivers never wear snow: a taiga's stay open, a
    /// frozen tundra's freeze by the climate's cold, and any other biome's only by altitude (a mountain tarn), so a
    /// temperate lake does not ice over where the colder taiga beside it stays open. Pure, safe on any thread.
    /// </summary>
    public static bool SurfaceFreezes(int x, int z, int height, Biome biome, out bool snowed)
    {
        snowed = false;
        if (biome == Biome.Ocean)
        {
            var seaCold = ColdWeightAt(x, z, height);
            if (!IsFrozenWater(x, z, seaCold)) return false;
            snowed = SnowsOnSeaIce(x, z, seaCold);
            return true;
        }
        if (biome == Biome.Taiga) return false;
        var cold = biome == Biome.Frozen ? ColdWeightAt(x, z, height) : AltitudeOnlyCold(x, z, height);
        return IsFrozenWater(x, z, cold);
    }

    // The cold altitude alone brings an inland water column, with the Charred heat like ColdWeightAt
    private static float AltitudeOnlyCold(float x, float z, int height)
    {
        var cold = AltitudeRamp(x, z, height);
        return cold <= WorldGenerationConfig.PackIceColdStart ? cold : cold * (1f - CharredHeat(x, z));
    }

    /// <summary>
    /// Whether snow lies on frozen sea at coldness <paramref name="cold"/>: never at or below
    /// <see cref="WorldGenerationConfig.SeaIceSnowColdStart"/> (the solid sheet's start, so snow only ever lies inside
    /// the ice edge), always from <see cref="WorldGenerationConfig.SeaIceSnowFullCold"/>, and in between a finer cut of
    /// the floe noise against a smoothstep of the cold, so the bare-ice fringe breaks up into ragged snow patches.
    /// Monotone in the cold, pure, safe on any thread.
    /// </summary>
    public static bool SnowsOnSeaIce(float x, float z, float cold)
    {
        if (cold <= WorldGenerationConfig.SeaIceSnowColdStart) return false;
        if (cold >= WorldGenerationConfig.SeaIceSnowFullCold) return true;
        // Read finer than the floes and far from both other samples, so no pattern lines up with another
        var scale = WorldGenerationConfig.SeaIceSnowNoiseScale;
        var noise = 0.5f + 0.5f * TerrainNoise.PackIceNoise.GetNoise(x * scale - 8192f, z * scale + 8192f);
        return noise < MathUtils.SmoothStep(WorldGenerationConfig.SeaIceSnowColdStart,
            WorldGenerationConfig.SeaIceSnowFullCold, cold);
    }

    /// <summary>
    /// 0..1 how scorched (x, z) is: 0 off the volcanic province, rising across its fringe
    /// (<see cref="WorldGenerationConfig.CharredSnowFadeStart"/> to <see cref="WorldGenerationConfig.CharredSnowFadeEnd"/>)
    /// to 1 one ecotone band before the Charred line, so every column that can classify Charred, dithered or not, reads
    /// 1. Exactly 0 in a Legacy world, which has no province.
    /// </summary>
    internal static float CharredHeat(float x, float z)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic) return 0f;
        var ocean = BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _);
        return MathUtils.SmoothStep(WorldGenerationConfig.CharredSnowFadeStart, WorldGenerationConfig.CharredSnowFadeEnd,
            BiomeClassifier.VolcanicProvince(x, z, ocean));
    }

    /// <summary>
    /// Whether the surface water of the column (x, z) freezes, given that column's
    /// <see cref="ColdWeightAt"/>: open water at or below
    /// <see cref="WorldGenerationConfig.PackIceColdStart"/>, a solid sheet past
    /// <see cref="WorldGenerationConfig.FreezeColdThreshold"/>, and in between the coherent floe
    /// noise against a smoothstep of the cold, so the ice share rises with the cold. A hot spring
    /// never freezes. A pure, stateless function of (x, z, seed), safe on any thread.
    /// </summary>
    public static bool IsFrozenWater(float x, float z, float cold)
    {
        if (cold * (WorldGenerationConfig.SnowAndIceEnabled ? 1f : 0f) <= WorldGenerationConfig.PackIceColdStart)
            return false;

        // For a fixed column the floe value is fixed and the smoothstep only rises with the cold,
        // so the result is monotone in cold: ice that forms stays as the column gets colder.
        var frozen = cold > WorldGenerationConfig.FreezeColdThreshold
                     || 0.5f + 0.5f * TerrainNoise.PackIceNoise.GetNoise(x, z)
                     < MathUtils.SmoothStep(WorldGenerationConfig.PackIceColdStart,
                         WorldGenerationConfig.FreezeColdThreshold, cold);
        if (!frozen) return false;

        // Last, and only where ice would form: the site test is the costly one (climate and land
        // height reads), and a hot spring keeps its own warm surface however cold it gets.
        return !(WorldFeatureConfig.HotSpringsEnabled && HotSpringGenerator.IsSite((int)x, (int)z));
    }

    /// <summary>
    /// Freezes this chunk's cold surface water to ice and stamps one snow cell per cold column on
    /// the ground or the ice. Runs on a generation worker thread; writes only this chunk's own
    /// cells. Runs before <see cref="StampCanopy"/>, which must see the snowed ground.
    /// </summary>
    public static void StampGround(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        // The caller gates this on SnowAndIceEnabled, so the body has no toggle of its own.
        var seaBlock = TerrainGenerator.SeaBlock;
        var iceBlock = TerrainGenerator.IceBlock;
        var snowBlock = TerrainGenerator.SnowBlock;
        // A hot spring's warmth keeps the snow off its bank (one box test per chunk, the site read only inside it)
        var springs = WorldFeatureConfig.HotSpringsEnabled
                      && HotSpringGenerator.Meets(worldX0, worldZ0, worldX0 + Chunk.SizeMask, worldZ0 + Chunk.SizeMask);

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var worldX = worldX0 + x;
            var worldZ = worldZ0 + z;
            var local = VoxelCoords.ColumnIndex(x, z);
            var height = column.Heights[local];
            var level = column.WaterLevel[local];
            // The dry towers stand high over warm, dry land and stay bare
            if (column.DryTowers is { } towers && towers.Cells[local] != DryTowers.DryTowerCell.None) continue;
            // An oil pool neither freezes nor takes snow
            if (column.OilPool[local]) continue;
            // Every test before a write is pure, so the order is free: the chunk-local cell tests
            // come first and the noise reads (the cold, the pack ice) and site lookups wait for a column they admit.
            int surfaceLy;
            if (height < level)
            {
                var seaLy = level - worldY0;
                if ((uint)seaLy >= Chunk.Size) continue;
                var wi = Chunk.Idx(x, seaLy, z);
                if (blocks[wi] != seaBlock) continue;
                // Open water (a lead in the pack ice, a taiga lake, a hot spring) keeps its surface and no snow;
                // only the top cell freezes, so the water under the lid stays liquid
                if (!SurfaceFreezes(worldX, worldZ, height, column.Biomes[local], out var snowed)
                    || FeatureExclusion.Intersects(worldX, worldZ, worldX, worldZ)) continue;
                blocks[wi] = iceBlock;
                // Bare ice: lake and river ice, and the sea's ice toward the frozen zone's edge
                if (!snowed) continue;
                surfaceLy = seaLy;
            }
            else
            {
                surfaceLy = height - worldY0;
                // The ground of the chunk below is out of reach, but a cliff prow's level top is always solid, and would show the
                // row left out as a bare stripe
                if (surfaceLy != -1 || !column.IsProw(local))
                {
                    if ((uint)surfaceLy >= Chunk.Size) continue;
                    var ground = blocks[Chunk.Idx(x, surfaceLy, z)];
                    if (ground == BlockType.Air || BlockType.IsFluid(ground) || BlockType.MireOf(ground) != null) continue;
                }
                var groundSnowLy = surfaceLy + 1;
                if ((uint)groundSnowLy >= Chunk.Size) continue;
                if (blocks[Chunk.Idx(x, groundSnowLy, z)] != BlockType.Air) continue;
                if (!HasSnow(worldX, worldZ, ColdWeightAt(worldX, worldZ, height))
                    || FeatureExclusion.Intersects(worldX, worldZ, worldX, worldZ)) continue;
                // A wild massif's and a trailed range's steepest faces shed their snow in patches, so the rock shows through
                if (RangeSites.ShedsSnow(worldX, worldZ)) continue;
                // No snow settles on a lava lake's warm obsidian shore, nor on a hot spring's bank
                if (LavaPoolCrust.IsShore(column, x, z, worldX0, worldZ0)) continue;
                if (springs && HotSpringGenerator.IsSite(worldX, worldZ)) continue;
            }

            var snowLy = surfaceLy + 1;
            if ((uint)snowLy >= Chunk.Size) continue;
            var si = Chunk.Idx(x, snowLy, z);
            if (blocks[si] != BlockType.Air) continue;
            blocks[si] = snowBlock;
        }
    }

    /// <summary>
    /// The world-y band <see cref="StampGround"/> can write (see <see cref="StampBand"/>). In the
    /// water branch ice goes at <c>level</c> and snow at <c>level + 1</c>, where
    /// <c>level &gt; height &gt;= MinHeight</c> and <c>level &lt;= MaxWaterLevel</c>; in the land
    /// branch snow goes at <c>height + 1</c>, with <c>MinHeight &lt;= height &lt;= MaxHeight</c>.
    /// <c>MaxWaterLevel</c> may be <see cref="TerrainGenerator.NoWater"/> (int.MinValue); the max
    /// with <c>MaxHeight</c> keeps the band sane and never subtracts from it.
    /// </summary>
    internal static StampBand GroundWriteBand(ColumnData column) =>
        new(column.MinHeight + 1, Math.Max(column.MaxHeight, column.MaxWaterLevel) + 1);

    /// <summary>
    /// Taiga spruce crowns wear snow on their top leaves: a cold column's highest non-air cell
    /// with air over it, when it is a leaf, takes a snow cell the way the ground does. The scan
    /// stops at the first non-air cell, so a snowed ground (or any other cover) is left alone.
    /// Runs after <see cref="StampGround"/>; writes only this chunk's own cells. Never gated by a
    /// band: its leaves can come from trees rooted in neighbor columns.
    /// </summary>
    public static void StampCanopy(ushort[] blocks, ColumnData column, int worldX0, int worldZ0)
    {
        var snowBlock = TerrainGenerator.SnowBlock;

        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            // The scan stops at the first non-air cell whatever the cold, and the cold read is
            // pure, so the noise read waits for a column whose top cell is a leaf under air.
            var top = -1;
            for (var ly = Chunk.Size - 2; ly > 0; ly--)
            {
                var i = Chunk.Idx(x, ly, z);
                if (blocks[i] == BlockType.Air) continue;
                top = i;
                break;
            }

            if (top < 0) continue;
            if (!TreeGenerator.IsLeaf(blocks[top]) || blocks[top + Chunk.Size] != BlockType.Air) continue;
            var height = column.Heights[(x << Chunk.SizeShift) | z];
            if (!HasSnow(worldX0 + x, worldZ0 + z, ColdWeightAt(worldX0 + x, worldZ0 + z, height)))
                continue;
            blocks[top + Chunk.Size] = snowBlock;
        }
    }
}
