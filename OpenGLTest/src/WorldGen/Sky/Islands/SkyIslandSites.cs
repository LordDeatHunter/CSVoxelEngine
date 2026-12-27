using System;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// Where a Dynamic world's islands stand (<see cref="SkyIslandPlan"/>): the sky's whole volume, every storey at once, is
/// cut into a 3D grid of cells per size tier, and each cell rolls one island. An island tries a few places in its cell
/// for one clear of every bigger tier's island and of the landmasses' land, then gives way to a lower-hash island of its
/// own tier that crowds it. So the big islands lie loosely spread, the smaller ones fill the air between them, and any
/// two neighbors keep the space they rolled (<see cref="SkyIslandPlan.Crowds"/>) in all three dimensions. A tier only
/// reads the tiers over it and its own unyielded candidates, so the answer is a pure function of the cell and the seed,
/// whichever is asked first; both steps are cached.
/// </summary>
internal static class SkyIslandSites
{
    private const int Salt = 0x534B5633; // "SKV3"; each tier adds its index

    private readonly record struct Cell(int X, int Y, int Z, int Tier);

    private static readonly GenerationalCache<Cell, SkyIslandPlan?> Candidates =
        new(SkyIslandBodyConfig.PlanCacheCapacity, SkyIslandBodyConfig.CacheGenerations);

    private static readonly GenerationalCache<Cell, SkyIslandPlan?> Standing =
        new(SkyIslandBodyConfig.PlanCacheCapacity, SkyIslandBodyConfig.CacheGenerations);

    private static readonly Func<Cell, SkyIslandPlan?> BuildCandidate = static cell => Place(cell);
    private static readonly Func<Cell, SkyIslandPlan?> BuildStanding = static cell => Stand(cell);

    /// <summary>The rows of cells of <paramref name="tier"/> over the sky's band.</summary>
    internal static int Rows(int tier) =>
        (WorldGenerationConfig.SkyIslandTopY - WorldGenerationConfig.SkyIslandBottomY) / SkyIslandBodyConfig.CellHeight[tier] + 1;

    /// <summary>The most a tier's island can reach from its center in plan, its noise included.</summary>
    internal static int MaxRadius(int tier) =>
        (int)MathF.Ceiling(SkyIslandBodyConfig.MaxReach[tier] * SkyIslandForms.FullReach) + SkyIslandPlan.Margin;

    /// <summary>Drops every cached island (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache()
    {
        Candidates.Clear();
        Standing.Clear();
    }

    /// <summary>The island of a cell, or null.</summary>
    internal static SkyIslandPlan? At(int x, int y, int z, int tier) =>
        y < 0 || y >= Rows(tier) ? null : Standing.GetOrAdd(new Cell(x, y, z, tier), BuildStanding);

    /// <summary>The cells of <paramref name="tier"/> whose island can reach the box, its lowest and highest row
    /// included.</summary>
    internal static (int MinX, int MaxX, int MinY, int MaxY, int MinZ, int MaxZ) CellsReaching(int tier, int minX, int minY, int minZ,
        int maxX, int maxY, int maxZ)
    {
        var side = SkyIslandBodyConfig.CellBlocks[tier];
        var reach = MaxRadius(tier);
        const int bottom = WorldGenerationConfig.SkyIslandBottomY;
        const int top = WorldGenerationConfig.SkyIslandTopY;
        var height = SkyIslandBodyConfig.CellHeight[tier];
        var up = SkyIslandForms.MaxRise(SkyIslandBodyConfig.MaxReach[tier]) + SkyIslandConfig.IslandFloraHeadroom;
        var down = SkyIslandForms.MaxDrop(SkyIslandBodyConfig.MaxReach[tier]) + SkyIslandConfig.SkyVineMaxLength;
        // An island rolled too near the band's bottom or top is moved in, out of its own row: a box such an island can
        // reach asks every row on that side
        var low = minY - up <= bottom + down ? 0 : FloorDiv(minY - up - bottom, height);
        var high = maxY + down >= top - up ? Rows(tier) - 1 : FloorDiv(maxY + down - bottom, height);
        return (FloorDiv(minX - reach, side), FloorDiv(maxX + reach, side), low, Math.Min(Rows(tier) - 1, high),
            FloorDiv(minZ - reach, side), FloorDiv(maxZ + reach, side));
    }

    private static int FloorDiv(int v, int by) => (int)Math.Floor((double)v / by);

    private static SkyIslandPlan? Place(Cell cell)
    {
        var hash = SplitMix64.Mix(SplitMix64.Hash(cell.X, cell.Z, WorldGenerationConfig.Seed ^ (Salt + cell.Tier))
                                  + (ulong)(cell.Y + 1) * 0x9E3779B97F4A7C15UL);
        if (SplitMix64.Unit(hash, 0) >= ChanceIn(cell)) return null;

        var plan = SkyIslandForms.Lay(hash, cell.Tier);
        var side = SkyIslandBodyConfig.CellBlocks[cell.Tier];
        var height = SkyIslandBodyConfig.CellHeight[cell.Tier];
        var lowest = WorldGenerationConfig.SkyIslandBottomY + plan.Drop + plan.Hang + SkyIslandConfig.SkyVineMaxLength;
        var highest = WorldGenerationConfig.SkyIslandTopY - plan.Rise - SkyIslandConfig.IslandFloraHeadroom;
        for (var attempt = 0; attempt < SkyIslandBodyConfig.PlaceTries; attempt++)
        {
            var roll = 1 + 3 * attempt;
            var y = WorldGenerationConfig.SkyIslandBottomY + (int)((cell.Y + SplitMix64.Unit(hash, roll)) * height);
            var placed = plan with
            {
                X = cell.X * side + (int)(SplitMix64.Unit(hash, roll + 1) * side),
                Y = Math.Clamp(y, lowest, highest),
                Z = cell.Z * side + (int)(SplitMix64.Unit(hash, roll + 2) * side),
            };
            if (!CrowdsABigger(placed) && !SkyLandmasses.Crowds(placed)) return placed;
        }

        return null;
    }

    // Rarer toward the top of the sky (SkyIslandBodyConfig.ThinFromY)
    private static float ChanceIn(Cell cell)
    {
        const float span = WorldGenerationConfig.SkyIslandTopY - SkyIslandBodyConfig.ThinFromY;
        var middle = WorldGenerationConfig.SkyIslandBottomY + (cell.Y + 0.5f) * SkyIslandBodyConfig.CellHeight[cell.Tier];
        var high = Math.Clamp((middle - SkyIslandBodyConfig.ThinFromY) / span, 0f, 1f);
        return SkyIslandBodyConfig.CellChance[cell.Tier] * (1f - high * (1f - SkyIslandBodyConfig.TopChanceShare));
    }

    private static bool CrowdsABigger(SkyIslandPlan plan)
    {
        for (var tier = 0; tier < plan.Tier; tier++)
        {
            var cells = CellsAround(plan, tier);
            for (var x = cells.MinX; x <= cells.MaxX; x++)
            for (var z = cells.MinZ; z <= cells.MaxZ; z++)
            for (var y = cells.MinY; y <= cells.MaxY; y++)
                if (At(x, y, z, tier) is { } bigger && plan.Crowds(bigger)) return true;
        }

        return false;
    }

    // A candidate stands unless a lower-hash candidate of its own tier crowds it: of two that crowd each other exactly
    // one gives way
    private static SkyIslandPlan? Stand(Cell cell)
    {
        if (Candidates.GetOrAdd(cell, BuildCandidate) is not { } plan) return null;
        var cells = CellsAround(plan, cell.Tier);
        for (var x = cells.MinX; x <= cells.MaxX; x++)
        for (var z = cells.MinZ; z <= cells.MaxZ; z++)
        for (var y = cells.MinY; y <= cells.MaxY; y++)
        {
            var other = new Cell(x, y, z, cell.Tier);
            if (other != cell && Candidates.GetOrAdd(other, BuildCandidate) is { } rival && rival.Hash < plan.Hash && plan.Crowds(rival))
                return null;
        }

        return plan;
    }

    // The cells of a tier whose island could crowd the plan
    private static (int MinX, int MaxX, int MinY, int MaxY, int MinZ, int MaxZ) CellsAround(SkyIslandPlan plan, int tier)
    {
        var pad = plan.Radius + (int)SkyIslandBodyConfig.MaxSpace + 1;
        var padY = (int)(SkyIslandBodyConfig.MaxSpace + SkyIslandBodyConfig.OverheadSpace) + 1;
        return CellsReaching(tier, plan.X - pad, plan.Y - plan.Drop - padY, plan.Z - pad, plan.X + pad, plan.Y + plan.Rise + padY,
            plan.Z + pad);
    }
}
