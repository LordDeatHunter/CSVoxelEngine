using System;

namespace VoxelEngine.WorldGen.Water;

/// <summary>
/// The level a Dynamic world's river stands at, which is no longer always the sea level: a pure function of position,
/// read the same way by every chunk, so neighbors agree on it with no shared state. The land is summarized by a coarse
/// reference (<see cref="ReferenceHeight"/>): a node every <see cref="HighWaterConfig.RiverGridBlocks"/> holds the lowest
/// valley-free land (<see cref="TerrainGenerator.ValleyFreeLandHeight"/>) of a 3x3 sample around it, and a column lerps
/// its four nodes. The level sits <see cref="HighWaterConfig.RiverLevelMargin"/> under that, rounded down to whole
/// <see cref="HighWaterConfig.RiverStepBlocks"/> steps over the sea level (<see cref="LevelFor"/>), so a river keeps one
/// flat level for a stretch and drops a whole step where its land falls away, and is the sea level on every lowland and at
/// every coast (whose low samples pull the reference down, and whose ocean weight eases it to the sea level before the coast
/// line). The level never rises as the reference falls, so walking downhill a river only ever steps down. The steps are banked by <see cref="WaterSeal"/> and pour as open
/// cascades (<see cref="ElevatedWaterSeal"/>). A Legacy world, the spawn clearing and a world without rivers keep the sea level.
/// </summary>
internal static class HighRivers
{
    // One reference node per grid point: a pure function of the node and the seed
    private static readonly GenerationalCache<(int X, int Z), float> NodeCache =
        new(HighWaterConfig.RiverNodeCacheCapacity, HighWaterConfig.RiverNodeCacheGenerations);

    private static readonly Func<(int X, int Z), float> BuildNodeFor = BuildNode;

    // The four nodes of the last grid cell a thread read: a chunk column asks for the same four at every point near a river
    private struct CellMemo
    {
        internal int Epoch, X, Z;
        internal float A, B, C, D;
    }

    [ThreadStatic] private static CellMemo t_cell;
    private static int _epoch = 1;

    /// <summary>Whether rivers may stand above the sea level at all: a Dynamic world with rivers.</summary>
    internal static bool Active => WorldSeed.Profile == WorldGenProfile.Dynamic && WorldGenerationConfig.LakesAndRiversEnabled;

    /// <summary>Drops every cached node. Only for <see cref="WorldSeed.Apply"/>, while no worldgen thread runs.</summary>
    internal static void ResetCache()
    {
        NodeCache.Clear();
        _epoch++;
    }

    /// <summary>The level a river channel at (x, z) floods to, outside every great lake's guard (which keeps its own
    /// ramp levels): <see cref="LevelFor"/> of the reference there, eased down to the sea level toward the coast line
    /// (<see cref="HighWaterConfig.RiverCoastStart"/>..<see cref="HighWaterConfig.RiverCoastEnd"/>), the sea level when not
    /// <see cref="Active"/> or inside the spawn clearing.</summary>
    internal static int LevelAt(float x, float z)
    {
        if (!Active) return WorldGenerationConfig.SeaLevel;
        const float clear = HighWaterConfig.RiverSpawnClear;
        if (MathF.Abs(x) < clear && MathF.Abs(z) < clear) return WorldGenerationConfig.SeaLevel;
        var reference = ReferenceHeight(x, z);
        // The coast is asked only of a river that would stand raised, which most do not
        if (LevelFor(reference) <= WorldGenerationConfig.SeaLevel) return WorldGenerationConfig.SeaLevel;
        var coast = MathUtils.SmoothStep(HighWaterConfig.RiverCoastStart, HighWaterConfig.RiverCoastEnd,
            BiomeClassifier.FoldedOceanWeight(x, z, out _, out _, out _));
        return LevelFor(MathUtils.Lerp(reference, WorldGenerationConfig.SeaLevel, coast));
    }

    /// <summary>The river level over land whose reference height is <paramref name="reference"/>: the reference less the
    /// margin, rounded down to whole steps over the sea level, and never under it. Monotone: a lower reference never
    /// gives a higher level.</summary>
    internal static int LevelFor(float reference)
    {
        var lift = reference - WorldGenerationConfig.SeaLevel - HighWaterConfig.RiverLevelMargin;
        if (lift < HighWaterConfig.RiverStepBlocks) return WorldGenerationConfig.SeaLevel;
        return WorldGenerationConfig.SeaLevel
               + HighWaterConfig.RiverStepBlocks * (int)MathF.Floor(lift / HighWaterConfig.RiverStepBlocks);
    }

    /// <summary>The coarse land reference at (x, z): the bilinear blend of its four grid nodes (<see cref="BuildNode"/>).
    /// Continuous, and a pure function of position (the grid is a power of two, so the cell split is exact).</summary>
    internal static float ReferenceHeight(float x, float z)
    {
        const float grid = HighWaterConfig.RiverGridBlocks;
        var fx = x / grid;
        var fz = z / grid;
        var gx = (int)MathF.Floor(fx);
        var gz = (int)MathF.Floor(fz);
        var tx = fx - gx;
        var tz = fz - gz;
        ref var cell = ref t_cell;
        if (cell.Epoch != _epoch || cell.X != gx || cell.Z != gz)
        {
            // Built aside: a half-filled memo must never be read
            var (a, b) = (Node(gx, gz), Node(gx + 1, gz));
            var (c, d) = (Node(gx, gz + 1), Node(gx + 1, gz + 1));
            cell = new CellMemo { Epoch = _epoch, X = gx, Z = gz, A = a, B = b, C = c, D = d };
        }
        return MathUtils.Lerp(MathUtils.Lerp(cell.A, cell.B, tx), MathUtils.Lerp(cell.C, cell.D, tx), tz);
    }

    private static float Node(int gx, int gz) => NodeCache.GetOrAdd((gx, gz), BuildNodeFor);

    /// <summary>The uncached node: the lowest valley-free land of the 3x3 sample half a grid apart around it. The valley-free
    /// profile never reads a river level, so the node cannot recurse into this field.</summary>
    internal static float BuildNode((int X, int Z) node)
    {
        const int grid = HighWaterConfig.RiverGridBlocks;
        const int half = grid / 2;
        var min = float.MaxValue;
        for (var i = -1; i <= 1; i++)
        for (var j = -1; j <= 1; j++)
        {
            var h = TerrainGenerator.ValleyFreeLandHeight(node.X * grid + i * half, node.Z * grid + j * half,
                out _, out _, out _, out _);
            if (h < min) min = h;
        }
        return min;
    }
}
