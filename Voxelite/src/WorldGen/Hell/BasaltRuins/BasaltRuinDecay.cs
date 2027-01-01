using System;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;

namespace VoxelEngine.WorldGen.Hell.BasaltRuins;

/// <summary>
/// What the ages left of a basalt ruin's room cells: the pure collapse rule of one layout cell, GL-free.
/// <list type="bullet">
/// <item>each column keeps its cells only up to a collapse height, a smooth surface blended bilinearly from hashed lattice
/// heights every <see cref="WorldFeatureConfig.BasaltRuinCollapseLattice"/> columns and skewed low by
/// <see cref="WorldFeatureConfig.BasaltRuinCollapseExponent"/>, never under
/// <see cref="WorldFeatureConfig.BasaltRuinMinKeepRows"/> over the ground floor; everything above falls to air, so the top
/// floor is mostly gone and the middle one broken;</item>
/// <item>the ground floor's floor always stands; every higher slab and ceiling has 2x2 patches fallen in
/// (<see cref="WorldFeatureConfig.BasaltRuinSlabHoleChance"/>);</item>
/// <item>some wall basalt is weathered to cobbled basalt;</item>
/// <item>an air cell right over a room's floor that still stands holds rubble now and then: cobbled basalt or a basalt pebble
/// pile, always on that solid floor, never in a door.</item>
/// </list>
/// A chest is kept wherever its cell is (so a ground floor chest always survives, since the collapse never reaches row 1).
/// Every roll is a hash of the site and the cell, so a chunk that loads late gets the same ruin; nothing is cached.
/// </summary>
public static class BasaltRuinDecay
{
    private static readonly ushort Basalt = ContentRegistry.RequireBlock("basalt").Id;
    private static readonly ushort CobbledBasalt = ContentRegistry.RequireBlock("cobbled_basalt").Id;
    private static readonly ushort PebblePile = ContentRegistry.RequireBlock("basalt_pebble_pile").Id;

    private const int HoleSalt = 0x48;
    private const int WeatherSalt = 0x57;
    private const int RubbleSalt = 0x52;
    private const int RubbleKindSalt = 0x4B;

    /// <summary>The cell the collapsed ruin holds at layout column (lx, lz) and row ly (0 the ground floor's floor):
    /// <see cref="StructureCell.None"/> where no room writes, else a packed <see cref="StructureCell"/>.</summary>
    public static int CellAt(BasaltRuinSite site, int lx, int ly, int lz)
    {
        var cell = Standing(site, lx, ly, lz);
        if (cell < 0 || StructureCell.BlockOf(cell) != BlockType.Air) return cell;
        return IsRubble(site, lx, ly, lz) ? StructureCell.Pack(RubbleBlock(site, lx, ly, lz), 0) : cell;
    }

    /// <summary>The highest layout row column (lx, lz) keeps.</summary>
    public static int CollapseTop(BasaltRuinSite site, int lx, int lz)
    {
        const int lattice = WorldFeatureConfig.BasaltRuinCollapseLattice;
        var gx = Math.Floor((double)lx / lattice);
        var gz = Math.Floor((double)lz / lattice);
        var fx = (float)((lx - gx * lattice + 0.5) / lattice);
        var fz = (float)((lz - gz * lattice + 0.5) / lattice);
        float Point(double px, double pz) => SplitMix64.Unit(Hash(site, (int)px, 0, (int)pz, 0x43), 0);
        var near = Point(gx, gz) + (Point(gx, gz + 1) - Point(gx, gz)) * fz;
        var far = Point(gx + 1, gz) + (Point(gx + 1, gz + 1) - Point(gx + 1, gz)) * fz;
        var v = MathF.Pow(near + (far - near) * fx, WorldFeatureConfig.BasaltRuinCollapseExponent);
        const int min = WorldFeatureConfig.BasaltRuinMinKeepRows;
        return min + (int)(v * (site.Layout.Height - min));
    }

    // The layout cell after the collapse, weathering and fallen slabs, before any rubble
    private static int Standing(BasaltRuinSite site, int lx, int ly, int lz)
    {
        var cell = site.Layout.CellAt(lx, ly, lz);
        if (cell < 0) return cell;
        var air = StructureCell.Pack(BlockType.Air, 0);
        if (ly > CollapseTop(site, lx, lz)) return air;

        var block = StructureCell.BlockOf(cell);
        if (block == BlockType.Air) return cell;
        var slab = ly > 0 && ly % (site.Layout.FloorHeight - 1) == 0;
        if (slab && SplitMix64.Unit(Hash(site, lx >> 1, ly, lz >> 1, HoleSalt), 0) < WorldFeatureConfig.BasaltRuinSlabHoleChance)
            return air;
        if (block == Basalt && SplitMix64.Unit(Hash(site, lx, ly, lz, WeatherSalt), 0) < WorldFeatureConfig.BasaltRuinWeatheredShare)
            return StructureCell.Pack(CobbledBasalt, 0);
        return cell;
    }

    // Rubble lies in an inside air cell right over a floor (row 1 of a floor) whose floor cell still stands as a full block
    private static bool IsRubble(BasaltRuinSite site, int lx, int ly, int lz)
    {
        var row = ly % (site.Layout.FloorHeight - 1);
        if (row != 1 || ly >= site.Layout.Height) return false;
        if (SplitMix64.Unit(Hash(site, lx, ly, lz, RubbleSalt), 0) >= WorldFeatureConfig.BasaltRuinRubbleChance) return false;
        // Inside a room only, so never in a door on its wall line
        var floor = ly / (site.Layout.FloorHeight - 1);
        if (site.Layout.RoomAt(floor, lx, lz) is not { } room || !room.CoversInside(lx, lz)) return false;
        var below = Standing(site, lx, ly - 1, lz);
        if (below < 0) return false;
        // A plain full cube (the greedy mesher's kind): never a chest, a step's slab or a pebble pile
        return BlockType.IsGreedy(StructureCell.BlockOf(below));
    }

    private static ushort RubbleBlock(BasaltRuinSite site, int lx, int ly, int lz) =>
        SplitMix64.Unit(Hash(site, lx, ly, lz, RubbleKindSalt), 0) < 0.5f ? CobbledBasalt : PebblePile;

    private static ulong Hash(BasaltRuinSite site, int x, int y, int z, int salt)
    {
        var packed = ((ulong)(uint)x * 0x9E3779B97F4A7C15UL) ^ ((ulong)(uint)y * 0xC2B2AE3D27D4EB4FUL)
                     ^ ((ulong)(uint)z * 0x165667B19E3779F9UL) ^ (ulong)salt;
        return SplitMix64.Mix(packed ^ site.Hash);
    }
}
