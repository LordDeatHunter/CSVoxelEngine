using System;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The blast craters of the scorchlands: hashed candidates on two grids, dense ones
/// (<see cref="ScorchConfig.CraterDenseBlocks"/>, kept only where the district at their center is
/// <see cref="ScorchDistrict.Cratered"/>, so a crater is whole or absent, never cut by its district's line) and sparse
/// ones everywhere (<see cref="ScorchConfig.CraterSparseBlocks"/>). Each is a bowl <see cref="ScorchConfig.CraterDepthShare"/>
/// of its radius deep rising as r^3 to a rim <see cref="ScorchConfig.CraterRimShare"/> of its radius high, which falls
/// back to the ground by <see cref="ScorchConfig.CraterOuterRadii"/> radii; overlapping craters add. A share of them
/// (<see cref="ScorchConfig.CraterGlassChance"/>) melted to glass: their floor wears obsidian. A pure function of
/// position and seed.
/// </summary>
internal static class ScorchCraters
{
    private const int DenseSalt = 0x53434344; // "SCCD"
    private const int SparseSalt = 0x53434353; // "SCCS"

    /// <summary>The craters' summed height offset at (x, z), and whether a glassy floor covers it.</summary>
    internal static float OffsetAt(float x, float z, out bool glass)
    {
        glass = false;
        var offset = Grid(x, z, ScorchConfig.CraterDenseBlocks, DenseSalt, ScorchConfig.CraterDenseChance, true, ref glass);
        offset += Grid(x, z, ScorchConfig.CraterSparseBlocks, SparseSalt, ScorchConfig.CraterSparseChance, false, ref glass);
        return offset;
    }

    private static float Grid(float x, float z, int cell, int salt, float chance, bool dense, ref bool glass)
    {
        var gx0 = (int)MathF.Floor(x / cell);
        var gz0 = (int)MathF.Floor(z / cell);
        var sum = 0f;
        var seed = WorldGenerationConfig.Seed ^ salt;
        for (var gx = gx0 - 1; gx <= gx0 + 1; gx++)
        for (var gz = gz0 - 1; gz <= gz0 + 1; gz++)
        {
            var hash = SplitMix64.Hash(gx, gz, seed);
            if (SplitMix64.Unit(hash, 0) >= chance) continue;
            var cx = (gx + 0.15f + 0.7f * SplitMix64.Unit(hash, 1)) * cell;
            var cz = (gz + 0.15f + 0.7f * SplitMix64.Unit(hash, 2)) * cell;
            var radius = MathUtils.Lerp(ScorchConfig.CraterMinRadius, ScorchConfig.CraterMaxRadius,
                MathF.Pow(SplitMix64.Unit(hash, 3), 1.6f));
            var dx = x - cx;
            var dz = z - cz;
            var reach = radius * ScorchConfig.CraterOuterRadii;
            var d2 = dx * dx + dz * dz;
            if (d2 >= reach * reach) continue;
            if (dense && ScorchDistricts.KindAt(cx, cz) != ScorchDistrict.Cratered) continue;
            var r = MathF.Sqrt(d2) / radius;
            sum += Profile(r, radius);
            if (r < ScorchConfig.CraterGlassShare && SplitMix64.Unit(hash, 4) < ScorchConfig.CraterGlassChance)
                glass = true;
        }
        return sum;
    }

    /// <summary>The crater's height offset at <paramref name="r"/> radii from its center.</summary>
    internal static float Profile(float r, float radius)
    {
        var rim = radius * ScorchConfig.CraterRimShare;
        if (r < 1f) return MathUtils.Lerp(-radius * ScorchConfig.CraterDepthShare, rim, r * r * r);
        return rim * (1f - MathUtils.SmoothStep(1f, ScorchConfig.CraterOuterRadii, r));
    }
}
