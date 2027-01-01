using System;

namespace VoxelEngine.WorldGen.UnderJungle;

/// <summary>
/// One fall from the roof into still water: a small disc of columns whose water springs from the rock at
/// <paramref name="Spring"/> and drops in one piece. Sprung from inside the rock with stone round every spring, each
/// column is just what the fluid simulation settles a source over a drop into, so it never moves.
/// </summary>
internal sealed record JungleFall(int X, int Z, float Radius, int Spring)
{
    /// <summary>Whether column (<paramref name="x"/>, <paramref name="z"/>) falls.</summary>
    internal bool Holds(int x, int z) => In(x, z, Radius);

    private bool In(int x, int z, float radius) => (x - X) * (x - X) + (z - Z) * (z - Z) <= radius * radius;

    private const int Salt = 0x6B21;
    private const int Spread = 3;

    private static readonly GenerationalCache<(int X, int Z), JungleFall?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), JungleFall?> BuildFor = static key => Build(key.X, key.Z);

    internal static void ResetCache() => Cache.Clear();

    /// <summary>The fall over column (<paramref name="x"/>, <paramref name="z"/>), or null. A fall stays inside its own
    /// square of columns.</summary>
    internal static JungleFall? Over(int x, int z)
    {
        const float cell = UnderJungleConfig.FallCell;
        var fall = Cache.GetOrAdd((MathUtils.FloorToInt(x / cell), MathUtils.FloorToInt(z / cell)), BuildFor);
        return fall != null && fall.Holds(x, z) ? fall : null;
    }

    // Of the hashed columns that hold still water under a high roof, the one nearest a wall
    private static JungleFall? Build(int cellX, int cellZ)
    {
        const int cell = UnderJungleConfig.FallCell;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= UnderJungleConfig.FallChance) return null;
        var land = new LandBuilder(cellX * cell, cellZ * cell, cell);
        if (!land.Any) return null;

        // Cubed, so most are a thin thread and few are broad
        var roll = SplitMix64.Unit(hash, 1);
        var radius = MathUtils.Lerp(UnderJungleConfig.MinFallRadius, UnderJungleConfig.MaxFallRadius, roll * roll * roll);
        JungleFall? best = null;
        var nearest = int.MaxValue;
        for (var i = 0; i < UnderJungleConfig.FallTries; i++)
        {
            var x = cellX * cell + Spread + (int)(SplitMix64.Unit(hash, 2 + 2 * i) * (cell - 2 * Spread));
            var z = cellZ * cell + Spread + (int)(SplitMix64.Unit(hash, 3 + 2 * i) * (cell - 2 * Spread));
            var center = land.Column(x, z);
            if (!center.HasWater || center.Edge >= nearest || !TrySpring(land, x, z, radius, center.WaterTop, out var spring)) continue;
            nearest = center.Edge;
            best = new JungleFall(x, z, radius, spring);
        }
        return best;
    }

    // The row over every roof the fall and the columns beside it have, or false where one of its columns or their
    // neighbors is not the same still water or the drop is too low
    private static bool TrySpring(LandBuilder land, int x, int z, float radius, int waterTop, out int spring)
    {
        spring = int.MinValue;
        for (var dx = -Spread; dx <= Spread; dx++)
        for (var dz = -Spread; dz <= Spread; dz++)
        {
            if (dx * dx + dz * dz > (radius + 1f) * (radius + 1f)) continue;
            var column = land.Column(x + dx, z + dz);
            if (column.WaterTop != waterTop || column.Roof - waterTop < UnderJungleConfig.MinFallHeight) return false;
            spring = Math.Max(spring, column.Roof + 1);
        }
        return true;
    }
}
