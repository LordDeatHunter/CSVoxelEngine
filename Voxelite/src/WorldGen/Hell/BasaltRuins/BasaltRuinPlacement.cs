using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Structures.Rooms;

namespace VoxelEngine.WorldGen.Hell.BasaltRuins;

/// <summary>
/// Where the basalt ruins stand: one hashed cell of <see cref="WorldFeatureConfig.BasaltRuinCellShift"/> blocks per hell
/// layer rolls <see cref="WorldFeatureConfig.BasaltRuinChance"/> and a center kept a footprint's reach inside the cell
/// (<see cref="TryRoll"/>), and
/// keeps it only in a hall's core (<see cref="HellHalls.InCore"/>), where the caverns are open enough to hold it. The hash
/// then rolls 1-3 floors and grows the <c>basalt_ruin</c> room set's layout (<see cref="RoomLayoutBuilder"/>), and the
/// ground floor's floor replaces the first cavern floor under a hashed row at the center: a dry floor or a lava pool's
/// surface, the foundation (<see cref="BasaltRuinGenerator"/>) filling the dips under it. A pure function of (cell, layer,
/// seed), judged once and cached (salt 0x5E81). Its band is hell's (<see cref="HellGenerator.WriteBand"/>).
/// </summary>
public static class BasaltRuinPlacement
{
    /// <summary>The room set the ruins are built from.</summary>
    public const string RoomSet = "basalt_ruin";

    private const int Salt = 0x5E81;
    private const int Shift = WorldFeatureConfig.BasaltRuinCellShift;
    private const int CellBlocks = 1 << Shift;

    /// <summary>The farthest a footprint reaches from its center column, with a column of slack.</summary>
    internal const int Reach = WorldFeatureConfig.BasaltRuinMaxExtent + 1;

    private static readonly GenerationalCache<(int X, int Z, int Layer), BasaltRuinSite?> Cache =
        new(WorldFeatureConfig.BasaltRuinCacheCapacity, WorldFeatureConfig.BasaltRuinCacheGenerations);

    private static readonly Func<(int X, int Z, int Layer), BasaltRuinSite?> BuildFor =
        static key => Build(key.X, key.Z, key.Layer);

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The ruin of cell (cellX, cellZ) in hell <paramref name="layer"/>, or null.</summary>
    public static BasaltRuinSite? SiteOf(int cellX, int cellZ, int layer) => Cache.GetOrAdd((cellX, cellZ, layer), BuildFor);

    /// <summary>The cell world column coordinate <paramref name="v"/> lies in.</summary>
    public static int CellOf(int v) => v >> Shift;

    /// <summary>Stamps every basalt ruin whose footprint reaches the chunk whose minimum corner is (worldX0, worldY0, worldZ0),
    /// in each hell layer the chunk spans, after the hell stamp, its trees and the template ruins.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        if (!RuinPlacement.TryHellLayers(worldY0, out var first, out var last)) return;
        for (var layer = first; layer <= last; layer++)
        for (var cx = CellOf(worldX0 - Reach); cx <= CellOf(worldX0 + Chunk.Size - 1 + Reach); cx++)
        for (var cz = CellOf(worldZ0 - Reach); cz <= CellOf(worldZ0 + Chunk.Size - 1 + Reach); cz++)
        {
            if (SiteOf(cx, cz, layer) is not { } site) continue;
            if (site.MaxX < worldX0 || site.MinX >= worldX0 + Chunk.Size || site.MaxZ < worldZ0 || site.MinZ >= worldZ0 + Chunk.Size
                || site.TopY < worldY0 || site.BottomY >= worldY0 + Chunk.Size) continue;
            BasaltRuinGenerator.StampSite(site, blocks, ref state, worldX0, worldY0, worldZ0);
        }
    }

    /// <summary>The site at hell column (x, z) of <paramref name="layer"/> whose footprint covers it, or null.</summary>
    public static BasaltRuinSite? SiteCovering(int x, int z, int layer) => SiteNear(x, z, layer, 0);

    /// <summary>The site of <paramref name="layer"/> whose footprint, grown by <paramref name="margin"/> columns, covers
    /// column (x, z), or null.</summary>
    public static BasaltRuinSite? SiteNear(int x, int z, int layer, int margin)
    {
        for (var cx = CellOf(x - Reach - margin); cx <= CellOf(x + Reach + margin); cx++)
        for (var cz = CellOf(z - Reach - margin); cz <= CellOf(z + Reach + margin); cz++)
            if (SiteOf(cx, cz, layer) is { } site && x >= site.MinX - margin && x <= site.MaxX + margin
                && z >= site.MinZ - margin && z <= site.MaxZ + margin)
                return site;
        return null;
    }

    /// <summary>The cell's roll in <paramref name="layer"/>: its hash and, when the chance passes, the center a site there
    /// would stand on (kept a footprint's reach inside the cell). Only a hash: whether a ruin really stands there is
    /// <see cref="SiteOf"/>'s verdict.</summary>
    internal static bool TryRoll(int cellX, int cellZ, int layer, out ulong hash, out int x, out int z)
    {
        hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt ^ (layer * 0x2545F491));
        x = z = 0;
        if (SplitMix64.Unit(hash, 0) >= WorldFeatureConfig.BasaltRuinChance) return false;
        var span = (ulong)(CellBlocks - 2 * Reach);
        x = (cellX << Shift) + Reach + (int)(SplitMix64.Mix(hash + 1) % span);
        z = (cellZ << Shift) + Reach + (int)(SplitMix64.Mix(hash + 2) % span);
        return true;
    }

    private static BasaltRuinSite? Build(int cellX, int cellZ, int layer)
    {
        if (!TryRoll(cellX, cellZ, layer, out var hash, out var x, out var z)) return null;
        if (!HellHalls.InCore(x, layer, z)) return null;

        var maxRooms = (int[])WorldFeatureConfig.BasaltRuinMaxRooms.Clone();
        maxRooms[0] = WorldFeatureConfig.BasaltRuinMinGroundRooms
                      + (int)(SplitMix64.Unit(hash, 3) * (maxRooms[0] - WorldFeatureConfig.BasaltRuinMinGroundRooms + 1));
        var floors = 1 + (int)(SplitMix64.Unit(hash, 4) * 3);
        var layout = RoomLayoutBuilder.Build(RoomSet, SplitMix64.Mix(hash + 7),
            new RoomLayoutOptions(floors, maxRooms, WorldFeatureConfig.BasaltRuinMaxExtent,
                WorldFeatureConfig.BasaltRuinLayoutAttempts));
        if (layout == null || !TryFloor(x, z, layer, layout.Height, SplitMix64.Unit(hash, 5), out var floorY)) return null;
        return new BasaltRuinSite(x, z, layer, floorY, hash, layout);
    }

    // The first cavern floor at the center scanning down from a hashed row in the pocket's upper half: the row under an air
    // cell that is solid or a pool's surface, low enough that the whole layout stands under the pocket's top
    private static bool TryFloor(int x, int z, int layer, int height, float startShare, out int floorY)
    {
        var top = HellLayers.Top(layer);
        var pocket = HellLayers.PocketHeight(layer);
        var bottom = top - pocket + 1;
        var start = top - height - (int)(startShare * pocket / 2);
        var samples = new Dictionary<long, float>();
        for (var y = start; y > bottom; y--)
        {
            if (!HellGenerator.IsCavernAir(x, y, z, samples) || HellGenerator.IsCavernAir(x, y - 1, z, samples)) continue;
            floorY = y - 1;
            return true;
        }

        floorY = 0;
        return false;
    }
}
