using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// Where the buried dungeons stand (<see cref="DungeonRegistry"/>): for each kind, one hashed cell of
/// <c>2^CellShift</c> blocks rolls its chance and a center kept the kind's reach inside the cell. The hash then rolls the
/// floors and grows the room set's layout (<see cref="RoomLayoutBuilder"/>, the heart room first at the bottom floor's
/// center); the shaft drops over the inside center of the top floor's first room, and the site stands only where its
/// entrance finds a surface ruin's ground there (<see cref="RuinPlacement.TrySurfaceGround"/>: dry, level, in an allowed
/// biome, clear of towers and owned volcano boxes), the top ceiling lies a hashed cover under that ground, every column
/// over the layout keeps <see cref="WorldFeatureConfig.DungeonMinCover"/> rows of ground over it, and the bottom stays
/// <see cref="WorldFeatureConfig.DungeonBarrierMargin"/> over the barrier. A pure function of (kind, cell, seed), judged once
/// and cached.
/// </summary>
public static class DungeonPlacement
{
    private static readonly GenerationalCache<(int Kind, int X, int Z), DungeonSite?> Cache =
        new(WorldFeatureConfig.DungeonCacheCapacity, WorldFeatureConfig.DungeonCacheGenerations);

    private static readonly Func<(int Kind, int X, int Z), DungeonSite?> BuildFor =
        static key => Build(DungeonRegistry.All[key.Kind], key.X, key.Z);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The world-y band <see cref="Stamp"/> can write: over the barrier, up to the tallest template over the
    /// tallest ground in reach.</summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(WorldGenerationConfig.BarrierTopY + 1, neighborhoodMaxHeight + StructureRegistry.MaxHeight);

    /// <summary>The dungeon of <paramref name="spec"/> in cell (cellX, cellZ), or null.</summary>
    public static DungeonSite? SiteOf(DungeonSpec spec, int cellX, int cellZ) =>
        Cache.GetOrAdd((spec.Index, cellX, cellZ), BuildFor);

    /// <summary>Stamps every dungeon whose cells reach the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        foreach (var spec in DungeonRegistry.All)
        {
            var shift = spec.CellShift;
            for (var cx = (worldX0 - spec.Reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + spec.Reach) >> shift; cx++)
            for (var cz = (worldZ0 - spec.Reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + spec.Reach) >> shift; cz++)
            {
                if (SiteOf(spec, cx, cz) is not { } site) continue;
                if (site.MaxX < worldX0 || site.MinX >= worldX0 + Chunk.Size || site.MaxZ < worldZ0
                    || site.MinZ >= worldZ0 + Chunk.Size || site.TopY < worldY0 || site.BottomY >= worldY0 + Chunk.Size)
                    continue;
                DungeonGenerator.StampSite(site, blocks, ref state, worldX0, worldY0, worldZ0);
            }
        }
    }

    /// <summary>The cell's roll for <paramref name="spec"/>: its hash and, when the chance passes, the center a site there
    /// would stand on. Only a hash: whether a dungeon really stands there is <see cref="SiteOf"/>'s verdict.</summary>
    internal static bool TryRoll(DungeonSpec spec, int cellX, int cellZ, out ulong hash, out int x, out int z)
    {
        hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ spec.Salt);
        x = z = 0;
        if (SplitMix64.Unit(hash, 0) >= spec.Chance) return false;
        var span = (ulong)((1 << spec.CellShift) - 2 * spec.Reach);
        x = (cellX << spec.CellShift) + spec.Reach + (int)(SplitMix64.Mix(hash + 1) % span);
        z = (cellZ << spec.CellShift) + spec.Reach + (int)(SplitMix64.Mix(hash + 2) % span);
        return true;
    }

    private static DungeonSite? Build(DungeonSpec spec, int cellX, int cellZ)
    {
        if (!TryRoll(spec, cellX, cellZ, out var hash, out var x, out var z)) return null;

        var floors = spec.MinFloors + (int)(SplitMix64.Unit(hash, 3) * (spec.MaxFloors - spec.MinFloors + 1));
        var layout = RoomLayoutBuilder.Build(spec.Set, SplitMix64.Mix(hash + 7),
            new RoomLayoutOptions(floors, spec.MaxRooms, spec.MaxExtent,
                WorldFeatureConfig.DungeonLayoutAttempts, spec.Heart));
        // A layout that found no room over the stairs below stops short; one under the minimum is refused, so the shaft never
        // drops straight into the heart
        if (layout == null || layout.Floors < spec.MinFloors) return null;

        // The shaft drops into the top floor's first room, through the middle of its inside
        var top = layout.Floors - 1;
        PlacedRoom entry = default;
        foreach (var room in layout.Rooms)
            if (room.Floor == top) { entry = room; break; }
        var shaftX = x + entry.X + entry.Size / 2;
        var shaftZ = z + entry.Z + entry.Size / 2;
        if (!spec.Allows(TerrainGenerator.BiomeAt(shaftX, shaftZ))
            || !RuinPlacement.TrySurfaceGround(spec.Entrance, shaftX, shaftZ, out var ground))
            return null;

        var cover = spec.MinCover + (int)(SplitMix64.Unit(hash, 5) * (spec.MaxCover - spec.MinCover + 1));
        var floorY = ground - Math.Min(cover, spec.MaxCover) - (layout.Height - 1);
        if (floorY < WorldGenerationConfig.BarrierTopY + WorldFeatureConfig.DungeonBarrierMargin) return null;
        if (!Buried(layout, x, z, floorY + layout.Height - 1)) return null;
        if (FeatureExclusion.Intersects(x + layout.MinX, z + layout.MinZ, x + layout.MaxX, z + layout.MaxZ)) return null;

        return new DungeonSite(spec, x, z, floorY, shaftX, shaftZ, ground, (int)(SplitMix64.Mix(hash + 9) & 3),
            RopeBottom(layout, entry, floorY, shaftX - x, shaftZ - z), layout);
    }

    // Every sampled column over a room keeps DungeonMinCover rows of ground over the top ceiling, so no room breaks out
    // of a hillside
    private static bool Buried(RoomLayout layout, int x, int z, int ceilingY)
    {
        const int step = 4;
        for (var lx = layout.MinX; lx <= layout.MaxX + step - 1; lx += step)
        for (var lz = layout.MinZ; lz <= layout.MaxZ + step - 1; lz += step)
        {
            var cx = Math.Min(lx, layout.MaxX);
            var cz = Math.Min(lz, layout.MaxZ);
            if (layout.RoomAt(0, cx, cz) == null) continue;
            if (RuinPlacement.HeightAt(x + cx, z + cz) < ceilingY + WorldFeatureConfig.DungeonMinCover) return false;
        }
        return true;
    }

    // The rope runs from the ceiling down through the entry room's open cells under the shaft, to the lowest one over
    // something it can rest beside
    private static int RopeBottom(RoomLayout layout, PlacedRoom entry, int floorY, int lx, int lz)
    {
        var row = layout.FloorRow(entry.Floor) + layout.FloorHeight - 2;
        while (row > layout.FloorRow(entry.Floor) + 1 && layout.CellAt(lx, row - 1, lz) == StructureCell.Pack(BlockType.Air, 0))
            row--;
        return floorY + row;
    }
}
