using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.LeaningRocks;
using VoxelEngine.WorldGen.Mires;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Trees.Shape;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Trees;

/// <summary>
/// Whether a Dynamic worldgen tree keeps its footing once the rest of worldgen has run, judged at placement
/// (<see cref="TreeGenerator.TryGetTree"/>) so every chunk the tree spans agrees on whether it exists. Trees grow over
/// the heightmap, but the cave carvers run before them and can open the ground under a trunk (an entrance zone's tunnel
/// or room cutting the surface), and the surface structures run after them and overwrite whatever stands in their
/// footprint; either would leave a trunk or a crown hanging. So a tree roots only where:
/// <list type="bullet">
/// <item>no base cell of its trunk footprint (the widest trunk the species grows) is flooded by the water fill, no
/// column of a dry footprint lies lower than the base's ground (a wide trunk's shell would hang over it), and
/// every cell under that footprint that the heightmap calls ground (for a wading species the water's floor under it)
/// survives both carvers (<see cref="NoiseCaves.CarvesAt"/>, <see cref="WormCarver.CarvesAt"/>, exact point twins of
/// the chunk carves, so the cell under a base in the chunk below is judged the same from every chunk), and</item>
/// <item>no surface structure footprint, waterfall, spire fall or mega arch meets its reach box, and no giant leaning rock its reach
/// (<see cref="SurfaceStructureFootprints"/>, <see cref="MegaArchSites"/>).</item>
/// </list>
/// Both are pure functions of position and seed. Only the few columns that pass every cheaper gate ask, and the carve
/// queries read no noise outside the entrance zones.
/// </summary>
internal static class TreeFooting
{
    /// <summary>Whether <paramref name="species"/> rooted at (x, z) with its base cell at <paramref name="baseY"/> keeps its
    /// footing; <paramref name="reach"/> is the species' horizontal reach.</summary>
    internal static bool Holds(TreeSpecies species, int x, int baseY, int z, int reach) =>
        !SurfaceStructureFootprints.Meets(x - reach, z - reach, x + reach, z + reach)
        && !WaterfallSites.Meets(x - reach, z - reach, x + reach, z + reach)
        && !SpireFalls.Meets(x - reach, z - reach, x + reach, z + reach)
        && !MegaArchSites.Meets(x - reach, z - reach, x + reach, z + reach)
        && !LeaningRockSites.IsNear(x, z, reach)
        && GroundHolds(species, x, baseY, z);

    /// <summary>Whether the trunk's footprint stands dry on uncarved ground: no footprint column's base cell is flooded by
    /// the water fill, and no carver opens the cell one under the base in any footprint column whose heightmap top reaches
    /// it; a dry footprint never reaches over a column lower than the base's ground.</summary>
    internal static bool GroundHolds(TreeSpecies species, int x, int baseY, int z)
    {
        var r = TreeRasterizer.BlockRadius(species.MaxPx);
        var y = baseY - 1;
        for (var dx = -r; dx <= r; dx++)
        for (var dz = -r; dz <= r; dz++)
        {
            if (!TreeRasterizer.InFootprint(species.TrunkShape, r, dx, dz)) continue;
            int cx = x + dx, cz = z + dz;
            if (MirePits.Meets(cx, cz, cx, cz)) return false;
            var column = ColumnCache.Get(cx >> Chunk.SizeShift, cz >> Chunk.SizeShift);
            var li = ((cx & Chunk.SizeMask) << Chunk.SizeShift) | (cz & Chunk.SizeMask);
            // The fill floods a column whose bed lies under its level up to that level (ChunkTerrainFill.FillWater), which
            // can reach a base cell IsWaterColumn called dry
            if (WorldGenerationConfig.WaterEnabled && column.Bed[li] < column.WaterLevel[li] && column.WaterLevel[li] >= baseY)
                return false;
            // A wading tree's base stands over the water (TreeGenerator.TryGetSite): its roots end on the water's
            // floor, which must hold as a dry base's ground does
            var groundY = y;
            if (column.Heights[li] < y)
            {
                // A dry trunk stands on its ground: a wide trunk's shell over a lower column would float (the base
                // column itself is never lower, so a one-block trunk never fails here)
                if (species.Worldgen is not { WadeDepth: > 0 }) return false;
                // Roots never reach down through a lava or oil pool
                if (column.LavaPool[li] || column.OilPool[li]) return false;
                groundY = column.Heights[li];
            }
            if (WorldGenerationConfig.NoiseCavesEnabled && NoiseCaves.CarvesAt(cx, groundY, cz, column, li)) return false;
            if (WorldGenerationConfig.WormCavesEnabled && WormCarver.CarvesAt(cx, groundY, cz, column, li)) return false;
            if (SeaCliffCarver.CarvesAt(cx, groundY, cz, column, li)) return false;
        }
        return true;
    }
}
