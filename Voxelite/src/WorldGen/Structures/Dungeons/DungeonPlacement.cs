using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Dungeons;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Structures.Dungeons;

/// <summary>
/// Where the buried dungeons stand (<see cref="DungeonRegistry"/>): for each kind, one hashed cell of
/// <c>2^CellShift</c> blocks rolls its chance and a center kept the kind's reach inside the cell. The hash then rolls the
/// floors and grows the room set's layout (<see cref="RoomLayoutBuilder"/>, the heart room first at the bottom floor's
/// center); the way in leads into the entry room, the top floor's room farthest from the heart, whose inside center must lie
/// under an allowed biome. A shaft drops over that center, and the site stands only where its entrance finds a surface
/// ruin's ground there (<see cref="RuinPlacement.TrySurfaceGround"/>: dry, level, clear of towers and owned volcano boxes);
/// an adit needs dry ground there and a tunnel from the room's wall to open ground within its length (<c>TryTunnel</c>),
/// so it stands only under a slope. Either way the top ceiling lies a hashed cover under that ground, every column over the
/// layout keeps <see cref="WorldFeatureConfig.DungeonMinCover"/> rows of ground over it, and the bottom stays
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

    /// <summary>Every site, of every kind, whose cells may reach within <paramref name="margin"/> columns of column
    /// (<paramref name="x"/>, <paramref name="z"/>).</summary>
    public static IEnumerable<DungeonSite> SitesNear(int x, int z, int margin)
    {
        foreach (var spec in DungeonRegistry.All)
        {
            var reach = spec.Reach + margin;
            for (var cx = (x - reach) >> spec.CellShift; cx <= (x + reach) >> spec.CellShift; cx++)
            for (var cz = (z - reach) >> spec.CellShift; cz <= (z + reach) >> spec.CellShift; cz++)
                if (SiteOf(spec, cx, cz) is { } site)
                    yield return site;
        }
    }

    /// <summary>Whether any dungeon's written cells (its rooms and its way in) come into the box, whatever its kind.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        var margin = Math.Max(maxX - minX, maxZ - minZ) / 2 + 1;
        foreach (var site in SitesNear((minX + maxX) / 2, (minZ + maxZ) / 2, margin))
            if (site.MinX <= maxX && site.MaxX >= minX && site.MinZ <= maxZ && site.MaxZ >= minZ
                && site.BottomY <= maxY && site.TopY >= minY)
                return true;
        return false;
    }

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
        OutpostShafts.Stamp(blocks, ref state, worldX0, worldY0, worldZ0);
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
            new RoomLayoutOptions(floors, spec.MaxRooms, spec.MaxExtent, WorldFeatureConfig.DungeonLayoutAttempts, spec.Heart));
        // A layout that found no room over the stairs below stops short; one under the minimum is refused
        if (layout == null || layout.Floors < spec.MinFloors) return null;

        // The way in leads into the top floor's room farthest from the heart, through the middle of its inside
        var entry = Farthest(layout, layout.Floors - 1, 0, 0);
        var entryX = x + entry.X + entry.Size / 2;
        var entryZ = z + entry.Z + entry.Size / 2;
        if (!spec.Allows(TerrainGenerator.BiomeAt(entryX, entryZ))) return null;

        int ground;
        if (spec.Access is ShaftAccess shaftAccess)
        {
            if (!RuinPlacement.TrySurfaceGround(shaftAccess.Entrance, entryX, entryZ, out ground)) return null;
        }
        else
        {
            ground = RuinPlacement.HeightAt(entryX, entryZ);
            if (TerrainGenerator.IsWaterColumn(entryX, entryZ, ground)) return null;
        }

        // A cover whose rooms would meet a chamber gives way to the next one the hash picks: a dungeon stays sealed in rock
        var floorY = int.MinValue;
        for (var attempt = 0; attempt < ChamberClearance.Tries && floorY == int.MinValue; attempt++)
        {
            var share = ChamberClearance.Depth(hash, attempt, SplitMix64.Unit(hash, 5));
            var tryFloor = ground - (spec.MinCover + (int)(share * (spec.MaxCover - spec.MinCover + 1))) - (layout.Height - 1);
            if (tryFloor < WorldGenerationConfig.BarrierTopY + WorldFeatureConfig.DungeonBarrierMargin) continue;
            if (!ChamberClearance.Meets(x + layout.MinX - 1, tryFloor - 1, z + layout.MinZ - 1, x + layout.MaxX + 1, ground,
                    z + layout.MaxZ + 1))
                floorY = tryFloor;
        }
        if (floorY == int.MinValue) return null;
        if (!Buried(layout, x, z, floorY + layout.Height - 1)) return null;
        if (FeatureExclusion.Intersects(x + layout.MinX, z + layout.MinZ, x + layout.MaxX, z + layout.MaxZ)) return null;
        if (Passages.MountainPassages.Meets(x + layout.MinX, z + layout.MinZ, x + layout.MaxX, z + layout.MaxZ)) return null;
        if (DesertHollows.DesertHollowSites.Meets(x + layout.MinX, z + layout.MinZ, x + layout.MaxX, z + layout.MaxZ)) return null;

        ShaftOpening? shaft = null;
        AditTunnel? tunnel = null;
        if (spec.Access is ShaftAccess access)
            shaft = new ShaftOpening(access, entryX, entryZ, ground, (int)(SplitMix64.Mix(hash + 9) & 3),
                RopeBottom(layout, entry, floorY, entryX - x, entryZ - z));
        // The tunnel must reach open ground
        else if (spec.Access is AditAccess adit
                 && (tunnel = TryTunnel(layout, entry, x, z, floorY + layout.FloorRow(entry.Floor), adit, hash)) == null)
            return null;

        return new DungeonSite(spec, x, z, floorY, layout, shaft, tunnel);
    }

    // The room of the floor whose inside center lies farthest from layout column (fromX, fromZ)
    private static PlacedRoom Farthest(RoomLayout layout, int floor, int fromX, int fromZ)
    {
        PlacedRoom best = default;
        var bestDistance = -1;
        foreach (var room in layout.Rooms)
        {
            if (room.Floor != floor) continue;
            var dx = room.X + room.Size / 2 - fromX;
            var dz = room.Z + room.Size / 2 - fromZ;
            if (dx * dx + dz * dz <= bestDistance) continue;
            best = room;
            bestDistance = dx * dx + dz * dz;
        }
        return best;
    }

    private static readonly (int X, int Z)[] Directions = [(1, 0), (0, 1), (-1, 0), (0, -1)];

    // The shortest tunnel from the middle of one of the room's walls straight out, from its floor (climbing when the access
    // has a step), to the first column whose ground lies at or under the floor of the mouth cell before it (the door opens flush), crossing no other room
    // with its passage or side walls and opening onto dry ground; ties go to the hashed first direction
    private static AditTunnel? TryTunnel(RoomLayout layout, PlacedRoom room, int x, int z, int floorY, AditAccess adit,
        ulong hash)
    {
        var maxLength = adit.MaxLength;
        AditTunnel? best = null;
        var start = (int)(SplitMix64.Mix(hash + 13) & 3);
        var half = room.Size / 2;
        for (var i = 0; i < 4; i++)
        {
            var (dx, dz) = Directions[(start + i) & 3];
            var wallLx = room.X + half + dx * half;
            var wallLz = room.Z + half + dz * half;
            for (var k = 1; k <= maxLength + 1 && (best == null || k <= best.Length); k++)
            {
                var lx = wallLx + dx * k;
                var lz = wallLz + dz * k;
                if (CrossesRoom(layout, room.Floor, lx, lz, dz, dx, adit.HalfWidth + 1)) break;
                var candidate = new AditTunnel(x + wallLx, z + wallLz, dx, dz, floorY, k - 1, adit.Climbs, adit.HalfWidth,
                    adit.Height);
                var h = RuinPlacement.HeightAt(x + lx, z + lz);
                // The door sits one row over the mouth cell's floor, so the ground in front must not reach that row
                if (h > candidate.FloorAt(candidate.Length)) continue;
                if (k >= 2 && !TerrainGenerator.IsWaterColumn(x + lx, z + lz, h)) best = candidate;
                break;
            }
        }
        return best;
    }

    // Whether a room of the floor covers layout column (lx, lz) or one up to reach columns either side of it across the
    // tunnel (sideX, sideZ)
    private static bool CrossesRoom(RoomLayout layout, int floor, int lx, int lz, int sideX, int sideZ, int reach)
    {
        for (var s = -reach; s <= reach; s++)
            if (layout.RoomAt(floor, lx + sideX * s, lz + sideZ * s) != null) return true;
        return false;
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
