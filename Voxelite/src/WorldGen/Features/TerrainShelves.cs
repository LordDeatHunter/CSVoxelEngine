using System;
using VoxelEngine.WorldGen.RiverCountry;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// Stepped Dynamic plateau relief, both on <see cref="MathUtils.Terrace"/>: the highland shelves
/// (<see cref="HeightDelta"/>, a broad plateau lift with narrow escarpment risers) and the rare
/// lowland tablelands (<see cref="TablelandMask"/> and <see cref="WithTablelands"/>, the land
/// climbing in broad flat treads joined by short smoothstep risers, badlands in the desert). Every
/// term returns its input unchanged where its mask is 0, so land outside it keeps its bits.
/// </summary>
internal static class TerrainShelves
{
    /// <summary>Extra forest-profile lift before valley compression and the whole-profile ceiling.</summary>
    internal static float HeightDelta(float x, float z, float highland, float existingLift)
    {
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || highland <= 0f) return 0f;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return 0f;
        var noise = TerrainNoise.ShelfNoise.GetNoise(x, z);
        var mask = highland * clear * MathUtils.SmoothStep(WorldGenerationConfig.ShelfMaskStart,
            WorldGenerationConfig.ShelfMaskEnd, noise);
        if (mask <= 0f) return 0f;

        var broadLift = existingLift + WorldGenerationConfig.ShelfPlateauLift * (0.5f + 0.5f * noise);
        var stepped = MathUtils.Terrace(broadLift, WorldGenerationConfig.ShelfStepHeight,
            1f - WorldGenerationConfig.ShelfRiserShare);
        return mask * MathF.Max(0f, stepped - existingLift);
    }

    /// <summary>
    /// 0..1 how much of a tableland (x, z) lies in, and in <paramref name="rise"/> the blocks its
    /// land climbs there before the treads are cut. The region is a smoothstep of the low-frequency
    /// <see cref="TerrainNoise.TablelandNoise"/> and the rise climbs on with it toward the region's
    /// heart, so the land rises tier on tier inward. The mask fades out over the coast band (no
    /// column that can sit under the sea is touched), across the Dynamic spawn clearing, and where
    /// a highland or a cordillera takes over (the shelves own stepped highland relief). Exactly 0,
    /// with no other noise read, wherever the region noise is below its start. <paramref name="cordillera"/> is the
    /// point's <see cref="TerrainRelief.CordilleraSupport"/>.
    /// </summary>
    internal static float TablelandMask(float x, float z, float highland, float cordillera, float oceanWeight, out float rise)
    {
        rise = 0f;
        var enabled = WorldGenerationConfig.TablelandsEnabled ? 1f : 0f;
        if (WorldSeed.Profile != WorldGenProfile.Dynamic || highland >= 1f) return 0f;
        var coast = 1f - MathUtils.SmoothStep(0f, WorldGenerationConfig.OceanShoreWeight, oceanWeight);
        if (coast <= 0f) return 0f;
        var clear = TerrainRelief.DynamicSpawnClear(x, z);
        if (clear <= 0f) return 0f;
        var noise = TerrainNoise.TablelandNoise.GetNoise(x, z);
        var region = MathUtils.SmoothStep(WorldGenerationConfig.TablelandMaskStart,
            WorldGenerationConfig.TablelandMaskEnd, noise);
        if (region <= 0f) return 0f;

        var mask = region * coast * clear * (1f - highland) * (1f - cordillera) * enabled
            * JungleRivers.ReliefKept(x, z);
        if (mask <= 0f) return 0f;
        rise = WorldGenerationConfig.TablelandRise * MathUtils.InverseLerp(WorldGenerationConfig.TablelandMaskStart,
            WorldGenerationConfig.TablelandRiseEnd, noise);
        return mask;
    }

    /// <summary>
    /// <paramref name="height"/> cut into tableland treads: the land plus its <paramref name="rise"/>,
    /// terraced in <see cref="WorldGenerationConfig.TablelandStepHeight"/> steps whose risers take the
    /// last <see cref="WorldGenerationConfig.TablelandRiserShare"/> of each step, never below the
    /// incoming height, blended in by <paramref name="mask"/>. The treads sit on absolute levels, so
    /// the forest and dune profiles step together. <paramref name="riser"/> marks a column on a riser
    /// well inside the region (bare rock: the strata show on an arid one). The input float itself
    /// where the mask is 0.
    /// </summary>
    internal static float WithTablelands(float height, float mask, float rise, out bool riser)
    {
        riser = false;
        if (mask <= 0f) return height;
        var value = height + rise;
        const float riserStart = 1f - WorldGenerationConfig.TablelandRiserShare;
        var stepped = MathUtils.Terrace(value, WorldGenerationConfig.TablelandStepHeight, riserStart);
        var target = MathF.Max(height, stepped);
        var scaled = value / WorldGenerationConfig.TablelandStepHeight;
        riser = mask >= WorldGenerationConfig.TablelandRockMask && scaled - MathF.Floor(scaled) > riserStart
            && target > height;
        return mask >= 1f ? target : MathUtils.Lerp(height, target, mask);
    }
}
