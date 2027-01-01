using System;

namespace VoxelEngine.WorldGen.Scorch;

/// <summary>
/// The collapsed sinkholes of the scorchlands: hashed candidates on a dense grid (<see cref="ScorchConfig.SinkholeDenseBlocks"/>,
/// kept where the district at the center is <see cref="ScorchDistrict.Sinkholes"/>) and a sparse one everywhere
/// (<see cref="ScorchConfig.SinkholeSparseBlocks"/>). A kept sinkhole is a shaft with sheer, wobbling walls down to one
/// flat floor <see cref="ScorchConfig.SinkholeMinDepth"/>..<see cref="ScorchConfig.SinkholeMaxDepth"/> under the land at its
/// center: the inner <see cref="ScorchConfig.SinkholeLavaShare"/> of it a lava pool
/// <see cref="ScorchConfig.SinkholeLavaDepth"/> deep, the rest a ledge one cell over the lava, so the pool is walled on
/// every side; the ground round the mouth slumps a little. The verdict (the strength at the center, at least
/// <see cref="ScorchConfig.FormMinStrength"/>, and the floor from <see cref="TerrainGenerator.LandHeight"/>) is cached per
/// cell; it reads the column functions only, never <see cref="Chunks.ColumnCache"/>.
/// </summary>
internal static class ScorchSinkholes
{
    private const int DenseSalt = 0x5353484B; // "SSHK"
    private const int SparseSalt = 0x53534853; // "SSHS"
    private const float SlumpRadii = 1.35f;
    private const float SlumpDepth = 2f;

    private static readonly GenerationalCache<(int Grid, int X, int Z), Sinkhole?> Cache =
        new(ScorchConfig.SinkholeCacheCapacity, ScorchConfig.SinkholeCacheGenerations);

    private static readonly Func<(int Grid, int X, int Z), Sinkhole?> BuildFor = Build;

    /// <summary>Drops every cached verdict. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>
    /// Reshapes a column a sinkhole reaches: inside, its height becomes the floor (the pool, whose level it returns in
    /// <paramref name="lavaLevel"/>) or the ledge, never higher than it was; round the mouth it slumps by up to
    /// <c>SlumpDepth</c> times <paramref name="strength"/>. False (everything unchanged) where none reaches.
    /// </summary>
    internal static bool Shape(float x, float z, float strength, ref float height, out int lavaLevel)
    {
        lavaLevel = TerrainGenerator.NoWater;
        var hit = Grid(x, z, 0, ScorchConfig.SinkholeDenseBlocks, ref height, ref lavaLevel, strength);
        hit |= Grid(x, z, 1, ScorchConfig.SinkholeSparseBlocks, ref height, ref lavaLevel, strength);
        return hit;
    }

    private static bool Grid(float x, float z, int grid, int cell, ref float height, ref int lavaLevel, float strength)
    {
        var gx0 = (int)MathF.Floor(x / cell);
        var gz0 = (int)MathF.Floor(z / cell);
        var hit = false;
        for (var gx = gx0 - 1; gx <= gx0 + 1; gx++)
        for (var gz = gz0 - 1; gz <= gz0 + 1; gz++)
        {
            if (!Rolled(grid, gx, gz, cell, out var cx, out var cz, out var radius)) continue;
            var dx = x - cx;
            var dz = z - cz;
            var reach = radius * (1f + ScorchConfig.SinkholeWallWobble) * SlumpRadii;
            if (dx * dx + dz * dz >= reach * reach) continue;
            if (Cache.GetOrAdd((grid, gx, gz), BuildFor) is not { } hole) continue;
            var angle = MathF.Atan2(dz, dx);
            var wall = radius * (1f + ScorchConfig.SinkholeWallWobble * MathF.Sin(3f * angle + hole.Phase));
            var r = MathF.Sqrt(dx * dx + dz * dz) / wall;
            hit = true;
            if (r >= 1f)
            {
                height -= strength * SlumpDepth * (1f - MathUtils.SmoothStep(1f, SlumpRadii, r));
                continue;
            }
            var pool = r < ScorchConfig.SinkholeLavaShare;
            var floor = pool ? hole.Floor : hole.Floor + ScorchConfig.SinkholeLavaDepth + 1;
            if (floor >= height) continue;
            height = floor;
            if (pool) lavaLevel = hole.Floor + ScorchConfig.SinkholeLavaDepth;
        }
        return hit;
    }

    // The candidate of a cell: its roll, center and radius, a pure hash (the cached verdict decides whether it stands)
    private static bool Rolled(int grid, int gx, int gz, int cell, out float cx, out float cz, out float radius)
    {
        var hash = SplitMix64.Hash(gx, gz, WorldGenerationConfig.Seed ^ (grid == 0 ? DenseSalt : SparseSalt));
        var chance = grid == 0 ? ScorchConfig.SinkholeDenseChance : ScorchConfig.SinkholeSparseChance;
        cx = (gx + 0.2f + 0.6f * SplitMix64.Unit(hash, 1)) * cell;
        cz = (gz + 0.2f + 0.6f * SplitMix64.Unit(hash, 2)) * cell;
        radius = MathUtils.Lerp(ScorchConfig.SinkholeMinRadius, ScorchConfig.SinkholeMaxRadius, SplitMix64.Unit(hash, 3));
        return SplitMix64.Unit(hash, 0) < chance;
    }

    private static Sinkhole? Build((int Grid, int X, int Z) key)
    {
        var cell = key.Grid == 0 ? ScorchConfig.SinkholeDenseBlocks : ScorchConfig.SinkholeSparseBlocks;
        Rolled(key.Grid, key.X, key.Z, cell, out var cx, out var cz, out _);
        if (key.Grid == 0 && ScorchDistricts.KindAt(cx, cz) != ScorchDistrict.Sinkholes) return null;
        if (ScorchStrength.At(cx, cz) < ScorchConfig.FormMinStrength) return null;
        var hash = SplitMix64.Hash(key.X, key.Z, WorldGenerationConfig.Seed ^ (key.Grid == 0 ? DenseSalt : SparseSalt));
        var depth = MathUtils.Lerp(ScorchConfig.SinkholeMinDepth, ScorchConfig.SinkholeMaxDepth, SplitMix64.Unit(hash, 4));
        var ground = TerrainGenerator.LandHeightAt(cx, cz);
        return new Sinkhole((int)MathF.Floor(ground - depth), SplitMix64.Unit(hash, 5) * MathF.Tau);
    }

    /// <summary>A kept sinkhole: its floor's y and its wall wobble's phase.</summary>
    private sealed record Sinkhole(int Floor, float Phase);
}
