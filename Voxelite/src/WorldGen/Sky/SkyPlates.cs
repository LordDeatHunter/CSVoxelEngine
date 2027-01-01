using System;

namespace VoxelEngine.WorldGen.Sky;

/// <summary>
/// The plates a sky landmass is shattered into: a Voronoi diagram of one hashed site per square cell of the
/// landmass's <see cref="SkyIsland.PlateBlocks"/>, read at a point first bent by a coherent warp so the borders
/// wander instead of running straight. Each plate rolls its own shape from its site's hash alone (missing or
/// not, its height over or under the landmass's base, rolling hills, a terraced plateau or a peak, the scale of
/// its hills and keel, the rift along its border), so a plate's vertical extent is known in closed form
/// (<see cref="SkyPlate.Floor"/>, <see cref="SkyPlate.Ceiling"/>) and always lies inside its landmass set's band
/// (<see cref="SkyStoreys.LandmassBottom"/>); a high landmass reads its sites with a salt of its own. A
/// pure function of position and the seed, safe on any worker thread.
/// </summary>
internal static class SkyPlates
{
    private const int PlateSalt = 0x534B5950; // "SKYP"

    private static FastNoiseLite _warpX, _warpZ;

    static SkyPlates() => Reseed();

    /// <summary>Builds the noises from the current seed (static constructor and <see cref="WorldSeed.Apply"/>).</summary>
    internal static void Reseed()
    {
        _warpX = TerrainGenerator.MakeNoise(221, SkyIslandConfig.PlateWarpFrequency, octaves: 2);
        _warpZ = TerrainGenerator.MakeNoise(222, SkyIslandConfig.PlateWarpFrequency, octaves: 2);
    }

    /// <summary>The most cells a plate's top can stand over its base, given its hills and its peak.</summary>
    internal static int Rise(float hills, float peak) =>
        (int)MathF.Ceiling((peak > 0f ? hills * 0.5f + peak : hills) + SkyIslandConfig.IslandTopDetail + 0.5f);

    /// <summary>The most cells a plate hangs under its base, given its keel: the cell under the base, the keel, a
    /// stalactite and a vine.</summary>
    internal static int Down(float depth) =>
        1 + (int)MathF.Ceiling(depth + SkyIslandConfig.IslandStalactiteMax) + SkyIslandConfig.SkyVineMaxLength;

    /// <summary>The most any plate of a landmass of hill height <paramref name="hills"/> rises over its base.</summary>
    internal static int MaxRise(float hills)
    {
        var scaled = hills * SkyIslandConfig.PlateMaxHillScale;
        return Math.Max(Rise(scaled, 0f), Rise(scaled, SkyIslandConfig.PlateMaxPeak));
    }

    /// <summary>The most any plate of a landmass of keel depth <paramref name="depth"/> hangs under its base.</summary>
    internal static int MaxDown(float depth) => Down(depth * SkyIslandConfig.PlateMaxKeelScale);

    /// <summary>The plate of <paramref name="landmass"/> at column (x, z).</summary>
    internal static SkyPlate At(in SkyIsland landmass, int x, int z)
    {
        var size = landmass.PlateBlocks;
        var px = x + _warpX.GetNoise(x, z) * SkyIslandConfig.PlateWarpBlocks;
        var pz = z + _warpZ.GetNoise(x, z) * SkyIslandConfig.PlateWarpBlocks;
        var gx = (int)MathF.Floor(px / size);
        var gz = (int)MathF.Floor(pz / size);

        // The nearest site is always among the 3 x 3 cells (PlateSiteMargin)
        Span<float> siteX = stackalloc float[9];
        Span<float> siteZ = stackalloc float[9];
        Span<float> distance2 = stackalloc float[9];
        var nearest = 0;
        ulong nearestHash = 0;
        var seed = WorldGenerationConfig.Seed ^ (PlateSalt + SkyLandmasses.SetOf(landmass));
        var span = 1f - 2f * SkyIslandConfig.PlateSiteMargin;
        for (var k = 0; k < 9; k++)
        {
            var cx = gx + k % 3 - 1;
            var cz = gz + k / 3 - 1;
            var hash = SplitMix64.Hash(cx, cz, seed);
            siteX[k] = (cx + SkyIslandConfig.PlateSiteMargin + span * SplitMix64.Unit(hash, 1)) * size;
            siteZ[k] = (cz + SkyIslandConfig.PlateSiteMargin + span * SplitMix64.Unit(hash, 2)) * size;
            var dx = siteX[k] - px;
            var dz = siteZ[k] - pz;
            distance2[k] = dx * dx + dz * dz;
            if (k != 0 && distance2[k] >= distance2[nearest]) continue;
            nearest = k;
            nearestHash = hash;
        }

        // The distance to the nearest bisector between the plate's site and another's
        var border = float.MaxValue;
        for (var k = 0; k < 9; k++)
        {
            if (k == nearest) continue;
            var dx = siteX[k] - siteX[nearest];
            var dz = siteZ[k] - siteZ[nearest];
            border = MathF.Min(border, (distance2[k] - distance2[nearest]) / (2f * MathF.Sqrt(dx * dx + dz * dz)));
        }

        return Shape(landmass, nearestHash, border, MathF.Sqrt(distance2[nearest]));
    }

    /// <summary>The plate of site hash <paramref name="hash"/>: its shape rolled from the hash, its base height
    /// from the landmass's, moved as far as the roll says and the band allows.</summary>
    private static SkyPlate Shape(in SkyIsland landmass, ulong hash, float border, float siteDistance)
    {
        if (SplitMix64.Unit(hash, 3) < SkyIslandConfig.PlateMissingChance)
            return new SkyPlate(true, border, siteDistance, landmass.BaseY, 0f, 0f, 0f, 0f, false);

        var style = SplitMix64.Unit(hash, 5);
        var plateau = style < SkyIslandConfig.PlatePlateauShare;
        var peak = !plateau && style < SkyIslandConfig.PlatePlateauShare + SkyIslandConfig.PlatePeakShare
            ? MathUtils.Lerp(SkyIslandConfig.PlateMinPeak, SkyIslandConfig.PlateMaxPeak, SplitMix64.Unit(hash, 9))
            : 0f;
        var hillRoll = SplitMix64.Unit(hash, 6);
        var hills = landmass.Dome * MathUtils.Lerp(SkyIslandConfig.PlateMinHillScale, SkyIslandConfig.PlateMaxHillScale,
            hillRoll * MathF.Sqrt(hillRoll));
        var depth = landmass.Depth * MathUtils.Lerp(SkyIslandConfig.PlateMinKeelScale, SkyIslandConfig.PlateMaxKeelScale,
            SplitMix64.Unit(hash, 7));
        var riftRoll = SplitMix64.Unit(hash, 8);
        var rift = MathUtils.Lerp(SkyIslandConfig.PlateMinRift, SkyIslandConfig.PlateMaxRift, riftRoll * MathF.Sqrt(riftRoll));

        // The offset the plate rolls, kept to what leaves its whole body, vines and flora inside the band
        var set = SkyLandmasses.SetOf(landmass);
        var low = MathF.Max(-SkyIslandConfig.PlateHeightSpread,
            SkyStoreys.LandmassBottom(set) + Down(depth) - landmass.BaseY);
        var high = MathF.Min(SkyIslandConfig.PlateHeightSpread,
            SkyStoreys.LandmassTop(set) - SkyIslandConfig.IslandFloraHeadroom - Rise(hills, peak) - landmass.BaseY);
        var baseY = landmass.BaseY + (int)MathF.Round(MathUtils.Lerp(low, high, SplitMix64.Unit(hash, 4)));
        return new SkyPlate(false, border, siteDistance, baseY, hills, depth, rift, peak, plateau);
    }
}
