using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.Content.Structures;
using VoxelEngine.WorldGen.Garden;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Islands;

namespace VoxelEngine.WorldGen.Structures.Citadels;

/// <summary>
/// The sky citadels: a ruined keep and one or two towers on neighboring sky islands, joined by plank bridges. One hashed
/// cell of 2^<see cref="WorldFeatureConfig.CitadelCellShift"/> blocks rolls <see cref="WorldFeatureConfig.CitadelChance"/>
/// and a point; the keep (the <c>citadel_keep</c> template, kind <see cref="StructureKind.Citadel"/>) stands on the biggest
/// ordinary island (no landmass, no lake, no orchard, none holding a sky ruin or a waystone) within
/// <see cref="WorldFeatureConfig.CitadelSearchRadius"/> of it with level ground for its footprint
/// (<see cref="SkyIslandGround.TryFindLevel"/>; on a Legacy world's island its middle,
/// <see cref="RuinPlacement.TrySkyTop"/>), and a tower (<c>citadel_tower</c>) on each of the nearest such islands within
/// <see cref="WorldFeatureConfig.CitadelLinkMaxDistance"/> whose bridge from the keep climbs no steeper than
/// <see cref="WorldFeatureConfig.CitadelMaxSlope"/> and runs through no other island; a site with no tower is refused. A bridge leaves the keep's door on the
/// side facing the tower and reaches the tower's door facing back: a plank deck sloping between the two floors, two cells of
/// head room cleared over it, half slabs where it stands between rows so it climbs in half steps, fence rails on both
/// sides with gaps. <see cref="CellAt"/> is the one cell rule the stamp and
/// any point query share: a building's own cell, else a bridge's, inside the sky's band. Every storey of the sky
/// (<see cref="SkyStoreys"/>) has its own citadels, a cell rolling one per storey from that storey's islands only, the
/// first band's with the salt it always had. A pure function of (cell, storey, seed), cached. GL-free.
/// </summary>
public static class SkyCitadels
{
    private const int Salt = 0x5E86;

    /// <summary>The farthest a citadel's cells lie from its cell's rolled point.</summary>
    private const int Reach = WorldFeatureConfig.CitadelSearchRadius + WorldFeatureConfig.CitadelLinkMaxDistance + StructureRegistry.MaxSize;

    private static readonly GenerationalCache<(int X, int Z, int Storey), CitadelSite?> Cache =
        new(WorldFeatureConfig.CitadelCacheCapacity, WorldFeatureConfig.CitadelCacheGenerations);

    private static readonly Func<(int X, int Z, int Storey), CitadelSite?> BuildFor = static key => Build(key.X, key.Z, key.Storey);

    private static readonly ushort Planks = ContentRegistry.RequireBlock("oak_planks").Id;
    private static readonly ushort Fence = ContentRegistry.RequireBlock("oak_fence").Id;
    private static readonly ushort Slab = ContentRegistry.RequireBlock("oak_planks_slab").Id;

    /// <summary>Drops every cached site (<see cref="WorldSeed.Apply"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The citadel of <paramref name="storey"/> in cell (cellX, cellZ), or null.</summary>
    public static CitadelSite? SiteOf(int cellX, int cellZ, int storey = 0) => Cache.GetOrAdd((cellX, cellZ, storey), BuildFor);

    /// <summary>Whether any citadel's bounds meet the inclusive world box: what a cloud batch keeps clear of.</summary>
    internal static bool Meets(int minX, int minY, int minZ, int maxX, int maxY, int maxZ)
    {
        const int shift = WorldFeatureConfig.CitadelCellShift;
        var live = SkyStoreys.Live;
        for (var cx = (minX - Reach) >> shift; cx <= (maxX + Reach) >> shift; cx++)
        for (var cz = (minZ - Reach) >> shift; cz <= (maxZ + Reach) >> shift; cz++)
        for (var storey = 0; storey < live; storey++)
        {
            if (SiteOf(cx, cz, storey) is { } site && site.MinX <= maxX && site.MaxX >= minX && site.MinZ <= maxZ
                && site.MaxZ >= minZ && site.MinY <= maxY && site.MaxY >= minY)
                return true;
        }
        return false;
    }

    /// <summary>Stamps every citadel reaching the chunk whose minimum corner is (worldX0, worldY0, worldZ0).</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int shift = WorldFeatureConfig.CitadelCellShift;
        var live = SkyStoreys.Live;
        for (var cx = (worldX0 - Reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + Reach) >> shift; cx++)
        for (var cz = (worldZ0 - Reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + Reach) >> shift; cz++)
        for (var storey = 0; storey < live; storey++)
        {
            if (SiteOf(cx, cz, storey) is not { } site) continue;
            if (site.MaxX < worldX0 || site.MinX >= worldX0 + Chunk.Size || site.MaxZ < worldZ0 || site.MinZ >= worldZ0 + Chunk.Size
                || site.MaxY < worldY0 || site.MinY >= worldY0 + Chunk.Size)
                continue;
            for (var x = Math.Max(site.MinX, worldX0); x <= Math.Min(site.MaxX, worldX0 + Chunk.Size - 1); x++)
            for (var z = Math.Max(site.MinZ, worldZ0); z <= Math.Min(site.MaxZ, worldZ0 + Chunk.Size - 1); z++)
            {
                if (!site.Reaches(x, z)) continue;
                for (var y = Math.Max(site.MinY, worldY0); y <= Math.Min(site.MaxY, worldY0 + Chunk.Size - 1); y++)
                {
                    var cell = CellAt(site, x, y, z);
                    if (cell >= 0) StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), cell);
                }
            }
        }
    }

    /// <summary>The cell <paramref name="site"/> writes at world (x, y, z): <see cref="StructureCell.None"/> where it writes
    /// nothing, else a packed <see cref="StructureCell"/>.</summary>
    public static int CellAt(CitadelSite site, int x, int y, int z)
    {
        // Never out of the sky's band, so the stamp's gate holds
        if (y < WorldGenerationConfig.SkyIslandBottomY || y > WorldGenerationConfig.SkyIslandTopY) return StructureCell.None;
        foreach (var building in site.Buildings)
        {
            var template = building.Template;
            var lx = x - StructureStamper.OriginOf(building.X, template);
            var lz = z - StructureStamper.OriginOf(building.Z, template);
            var ly = y - building.OriginY;
            if ((uint)lx >= template.Size || (uint)lz >= template.Size) continue;
            // The footprint is the building's own: its template's cell, or nothing (never a bridge's)
            return (uint)ly < template.Height ? template.CellAt(0, lx, ly, lz) : StructureCell.None;
        }

        for (var i = 0; i < site.Bridges.Count; i++)
        {
            var cell = BridgeCell(site.Bridges[i], x, y, z);
            if (cell != StructureCell.None) return cell;
        }
        return StructureCell.None;
    }

    // A bridge's cell: the deck under each step's column (a half slab on top where its height stands halfway up the next
    // row, so the deck climbs in half steps a body walks up), two rows of head room over the walking surface, a fence rail
    // beside it on both sides
    private static int BridgeCell(CitadelBridge bridge, int x, int y, int z)
    {
        var steps = bridge.Steps;
        var alongX = Math.Abs(bridge.ToX - bridge.FromX) >= Math.Abs(bridge.ToZ - bridge.FromZ);
        for (var i = 0; i <= steps; i++)
        {
            var (px, height, pz) = StepAt(bridge, i);
            var side = alongX ? z - pz : x - px;
            if ((alongX ? x != px : z != pz) || Math.Abs(side) > 1) continue;
            // The height on the half-row grid: with the slope at most half a row per column, neighbors differ by half a
            // row at most
            var rounded = MathF.Round(height * 2f) / 2f;
            var deck = (int)MathF.Floor(rounded);
            var half = rounded - deck >= 0.5f;
            var dy = y - deck;
            if (dy == 0) return StructureCell.Pack(Planks, 0);
            if (side == 0)
            {
                if (dy == 1 && half) return StructureCell.Pack(Slab, 0);
                if (dy is >= 1 and <= 3) return StructureCell.Pack(BlockType.Air, 0);
                continue;
            }
            if (dy == 1 && SplitMix64.Unit(SplitMix64.Hash(x, z, y ^ Salt), 0) >= WorldFeatureConfig.CitadelRailGapShare)
                return StructureCell.Pack(Fence, 0);
            if (dy is >= 1 and <= 3) return StructureCell.Pack(BlockType.Air, 0);
        }
        return StructureCell.None;
    }

    // The column and deck height of step i: the line from the bridge's start to its end, its rise spread evenly
    private static (int X, float Height, int Z) StepAt(CitadelBridge bridge, int i)
    {
        var steps = Math.Max(1, bridge.Steps);
        var t = i / (float)steps;
        return ((int)MathF.Round(bridge.FromX + (bridge.ToX - bridge.FromX) * t),
            bridge.FromY + (bridge.ToY - bridge.FromY) * t,
            (int)MathF.Round(bridge.FromZ + (bridge.ToZ - bridge.FromZ) * t));
    }

    private static CitadelSite? Build(int cellX, int cellZ, int storey)
    {
        var keepTemplate = StructureRegistry.Of(StructureKind.Citadel).FirstOrDefault(t => t.Name == "citadel_keep");
        var towerTemplate = StructureRegistry.Of(StructureKind.Citadel).FirstOrDefault(t => t.Name == "citadel_tower");
        if (keepTemplate == null || towerTemplate == null) return null;

        const int shift = WorldFeatureConfig.CitadelCellShift;
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ (Salt + 0x100 * storey));
        var chance = SkyIslands.Organic ? WorldFeatureConfig.CitadelDynamicChance : WorldFeatureConfig.CitadelChance;
        if (SplitMix64.Unit(hash, 0) >= chance) return null;
        var px = (cellX << shift) + (int)(SplitMix64.Unit(hash, 1) * (1 << shift));
        var pz = (cellZ << shift) + (int)(SplitMix64.Unit(hash, 2) * (1 << shift));

        const int r = WorldFeatureConfig.CitadelSearchRadius;
        var islands = new List<SkyIsland>();
        SkyIslands.CollectIslands(px - r - WorldFeatureConfig.CitadelLinkMaxDistance, pz - r - WorldFeatureConfig.CitadelLinkMaxDistance,
            px + r + WorldFeatureConfig.CitadelLinkMaxDistance, pz + r + WorldFeatureConfig.CitadelLinkMaxDistance, islands,
            SkyStoreys.Bottom(storey), SkyStoreys.Top(storey));
        // Asked one by one as they are tried: whether an island holds a ruin builds its land
        var usable = islands.Where(i => i.Storey == storey && Usable(i, WorldFeatureConfig.CitadelMinTowerRadius));

        // The keep: the biggest usable island near the point that holds it level
        CitadelBuilding? keep = null;
        SkyIsland keepIsland = default;
        foreach (var island in usable.Where(i => i.Radius >= WorldFeatureConfig.CitadelMinKeepRadius
                                                 && Distance(i.CenterX, i.CenterZ, px, pz) <= r).OrderByDescending(i => i.Radius))
        {
            if (HoldsRuin(island) || !TryStand(island, keepTemplate, hash, out var building)) continue;
            if (Distance(building.X, building.Z, px, pz) > r) continue;
            keep = building;
            keepIsland = island;
            break;
        }
        if (keep is not { } k) return null;

        // The towers: the nearest usable islands round the keep that hold a tower level and a bridge not too steep
        var towers = new List<CitadelBuilding>();
        var bridges = new List<CitadelBridge>();
        foreach (var island in usable.Where(i => i != keepIsland).OrderBy(i => Distance(i.CenterX, i.CenterZ, k.X, k.Z)))
        {
            if (towers.Count >= WorldFeatureConfig.CitadelMaxTowers) break;
            if (Distance(island.CenterX, island.CenterZ, k.X, k.Z) > WorldFeatureConfig.CitadelLinkMaxDistance) break;
            if (HoldsRuin(island) || !TryStand(island, towerTemplate, hash, out var tower)) continue;
            if (Distance(tower.X, tower.Z, k.X, k.Z) > WorldFeatureConfig.CitadelLinkMaxDistance) continue;
            var bridge = BridgeBetween(k, tower);
            if (Math.Abs(bridge.ToY - bridge.FromY) > bridge.Steps * WorldFeatureConfig.CitadelMaxSlope) continue;
            if (bridges.Any(b => Crosses(b, bridge)) || MeetsGarden(bridge) || MeetsIsland(bridge, islands, keepIsland, island)) continue;
            towers.Add(tower);
            bridges.Add(bridge);
        }
        return towers.Count == 0 ? null : new CitadelSite(k, towers, bridges);
    }

    // An ordinary island big enough, not a lake or an orchard. What an organic island rolled counts, so none is built to
    // find out
    private static bool Usable(SkyIsland island, float minRadius)
    {
        if (island.IsLandmass) return false;
        if (island.Plan is { } plan) return plan.Size >= minRadius && plan.Rolled == SkyIslandFeature.None;
        return island.Shape != SkyIslandShape.Lake && island.Radius >= minRadius && !SkyOrchards.IsOrchard(island);
    }

    private static bool HoldsRuin(in SkyIsland island) =>
        RuinPlacement.TryFindSkySite(island, out _, out _, out _, out _, out _) || WaystonePlacement.TryFindSky(island, out _, out _);

    private static bool TryStand(in SkyIsland island, StructureTemplate template, ulong hash, out CitadelBuilding building)
    {
        building = default;
        var x = (int)MathF.Floor(island.CenterX);
        var z = (int)MathF.Floor(island.CenterZ);
        var stands = island.Plan != null
            ? SkyIslandGround.TryFindLevel(island, template.Half, WorldFeatureConfig.RuinSkyMaxStep, hash, out x, out z, out var top)
            : RuinPlacement.TrySkyTop(island, template, x, z, out top);
        if (!stands) return false;
        building = new CitadelBuilding(template, x, top + 1 - template.GroundLayer, z);
        return true;
    }

    // Whether an organic island other than the two it joins stands in the bridge's way (a Legacy world's kept no such look out)
    private static bool MeetsIsland(CitadelBridge bridge, List<SkyIsland> islands, SkyIsland from, SkyIsland to)
    {
        foreach (var island in islands)
        {
            if (island.Plan is not { } plan || island == from || island == to) continue;
            for (var i = 0; i <= bridge.Steps; i++)
            {
                var (x, height, z) = StepAt(bridge, i);
                if (Math.Abs(x - plan.X) > plan.Radius || Math.Abs(z - plan.Z) > plan.Radius) continue;
                foreach (ref readonly var span in plan.Body.At(x, z))
                    if (span.Bottom <= height + 4 && span.Water >= height - 1) return true;
            }
        }

        return false;
    }

    // From the cell outside the keep's door facing the tower to the cell outside the tower's door facing back; the deck
    // rows are the two floors' rows under the walking level
    private static CitadelBridge BridgeBetween(CitadelBuilding from, CitadelBuilding to)
    {
        var dx = to.X - from.X;
        var dz = to.Z - from.Z;
        var (ax, az) = Math.Abs(dx) >= Math.Abs(dz) ? (Math.Sign(dx), 0) : (0, Math.Sign(dz));
        var fromOut = from.Template.Half + 1;
        var toOut = to.Template.Half + 1;
        return new CitadelBridge(from.X + ax * fromOut, from.FloorY - 1, from.Z + az * fromOut,
            to.X - ax * toOut, to.FloorY - 1, to.Z - az * toOut);
    }

    // Whether a Lost Garden's hill or tree stands in the bridge's way
    private static bool MeetsGarden(CitadelBridge b) => GardenPlacement.Meets(
        Math.Min(b.FromX, b.ToX) - 1, Math.Min(b.FromY, b.ToY), Math.Min(b.FromZ, b.ToZ) - 1,
        Math.Max(b.FromX, b.ToX) + 1, Math.Max(b.FromY, b.ToY) + 4, Math.Max(b.FromZ, b.ToZ) + 1);

    // Whether two bridges leave from the same door (they would share their first cells)
    private static bool Crosses(CitadelBridge a, CitadelBridge b) => a.FromX == b.FromX && a.FromZ == b.FromZ;

    private static float Distance(float ax, float az, float bx, float bz) => MathF.Sqrt((ax - bx) * (ax - bx) + (az - bz) * (az - bz));
}
