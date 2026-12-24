using System;
using VoxelEngine.WorldGen.Caves;

namespace VoxelEngine.WorldGen.Features.Underground;

/// <summary>
/// Where a Dynamic world's glow mushrooms grow: in patches, not one per column. The world is cut into 3D cells of
/// <see cref="CaveLifeConfig.MushroomPatchCellBlocks"/> across and <see cref="CaveLifeConfig.MushroomPatchCellHeight"/>
/// high; each hashes one patch center, kept a radius in from its cell's sides, with its own radius and density. A
/// floor cell near that center grows a mushroom with a chance that is the density at the center and falls to none at
/// the rim (an ellipsoid as flat as <see cref="CaveLifeConfig.MushroomPatchReachY"/>, so a floor above or below is
/// not covered). Whether the patch exists at all is the patch's roll against the share of the floor cell's cave
/// biome: fungal caves hold the most, plain caves near a pool source (damp floor) and seldom elsewhere, crystal and echo
/// caves rarely,
/// the magma-touched deep never. A pure function of the cell, its cave biome and the seed, so every chunk and every
/// point query agree.
/// </summary>
public static class GlowMushroomPatches
{
    private const int CellXZ = CaveLifeConfig.MushroomPatchCellBlocks;
    private const int CellY = CaveLifeConfig.MushroomPatchCellHeight;
    private const int PatchSalt = 0x6106;
    private const int CellSalt = 0x6107;

    /// <summary>One cell's patch: its center, horizontal radius, peak density and the roll its biome share is read
    /// against.</summary>
    internal readonly record struct Patch(int X, int Y, int Z, float Radius, float Density, float Roll);

    /// <summary>The patch of patch cell (cx, cy, cz).</summary>
    internal static Patch PatchOf(int cx, int cy, int cz)
    {
        var h = SplitMix64.Hash(cx ^ (cy * 0x2F6B), cz, WorldGenerationConfig.Seed ^ PatchSalt);
        var margin = (int)MathF.Ceiling(CaveLifeConfig.MushroomPatchMaxRadius);
        var marginY = (int)MathF.Ceiling(CaveLifeConfig.MushroomPatchReachY);
        var radius = MathUtils.Lerp(CaveLifeConfig.MushroomPatchMinRadius, CaveLifeConfig.MushroomPatchMaxRadius,
            SplitMix64.Unit(h, 3));
        var density = MathUtils.Lerp(CaveLifeConfig.MushroomPatchMinDensity, CaveLifeConfig.MushroomPatchMaxDensity,
            SplitMix64.Unit(h, 4));
        return new Patch(
            cx * CellXZ + margin + (int)(SplitMix64.Mix(h) % (ulong)(CellXZ - 2 * margin)),
            cy * CellY + marginY + (int)(SplitMix64.Mix(h + 1) % (ulong)(CellY - 2 * marginY)),
            cz * CellXZ + margin + (int)(SplitMix64.Mix(h + 2) % (ulong)(CellXZ - 2 * margin)),
            radius, density, SplitMix64.Unit(h, 5));
    }

    /// <summary>The patch whose cell holds world cell (x, y, z).</summary>
    internal static Patch PatchAt(int x, int y, int z) =>
        PatchOf(FloorDiv(x, CellXZ), FloorDiv(y, CellY), FloorDiv(z, CellXZ));

    /// <summary>The share of patch cells that hold a patch for a floor of <paramref name="biome"/>.</summary>
    internal static float Share(CaveBiome biome, in Patch patch) => biome switch
    {
        CaveBiome.Fungal => CaveLifeConfig.MushroomPatchFungalShare,
        CaveBiome.Plain => IsDamp(patch) ? CaveLifeConfig.MushroomPatchDampShare : CaveLifeConfig.MushroomPatchDryShare,
        CaveBiome.MagmaDeep => 0f,
        _ => CaveLifeConfig.MushroomPatchRareShare,
    };

    /// <summary>
    /// The chance in 0..1 that the floor cell (x, y, z) of <paramref name="biome"/> grows a mushroom, before the
    /// terrain checks: zero outside every patch, the patch's density at its center, thinning to none at its rim.
    /// </summary>
    public static float ChanceAt(int x, int y, int z, CaveBiome biome)
    {
        if (biome == CaveBiome.MagmaDeep) return 0f;
        var patch = PatchAt(x, y, z);
        if (patch.Roll >= Share(biome, patch)) return 0f;
        float dx = x - patch.X, dz = z - patch.Z, dy = y - patch.Y;
        // Flat-topped in height (a floor anywhere in the reach counts nearly alike), round across, so the patch is
        // a disk on whatever floor it meets: dense in the middle, thinning to its rim
        var v = dy / CaveLifeConfig.MushroomPatchReachY;
        var f = 1f - (dx * dx + dz * dz) / (patch.Radius * patch.Radius) - v * v * v * v;
        return f <= 0f ? 0f : patch.Density * MathF.Sqrt(f);
    }

    /// <summary>Whether the floor cell (x, y, z) of <paramref name="biome"/> grows a mushroom, before the terrain
    /// checks (<see cref="ChanceAt"/> against the cell's own hash).</summary>
    public static bool Has(int x, int y, int z, CaveBiome biome)
    {
        var chance = ChanceAt(x, y, z, biome);
        if (chance <= 0f) return false;
        var h = SplitMix64.Hash(x ^ (y * 0x5BD1), z, WorldGenerationConfig.Seed ^ CellSalt);
        return SplitMix64.Unit(h, 0) < chance;
    }

    // Damp: a pool source candidate lies near the patch, in the band where pools form
    private static bool IsDamp(in Patch patch)
    {
        if (patch.Y <= WorldGenerationConfig.LavaMaxY || patch.Y > WorldGenerationConfig.SeaLevel) return false;
        const int shift = WorldGenerationConfig.CaveFluidCellShift;
        var site = CaveFluidSources.SiteAt(patch.X >> shift, patch.Y >> shift, patch.Z >> shift);
        float dx = site.X - patch.X, dy = site.Y - patch.Y, dz = site.Z - patch.Z;
        return dx * dx + dy * dy + dz * dz <= CaveLifeConfig.MushroomPatchDampReach * CaveLifeConfig.MushroomPatchDampReach;
    }

    private static int FloorDiv(int a, int b) => a >= 0 ? a / b : -((-a + b - 1) / b);
}
