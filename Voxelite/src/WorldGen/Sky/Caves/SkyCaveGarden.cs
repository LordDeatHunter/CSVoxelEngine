using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Sky.Islands;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Trees.Shape;

namespace VoxelEngine.WorldGen.Sky.Caves;

/// <summary>
/// What hangs, glitters and hides in a sky island's caves: vines where daylight reaches in and in patches of the chambers, a
/// few lights with dark between them, clusters of sapphire along the walls and under the ceiling of a crystal pocket, and in
/// some islands a chest at the back of the deepest chamber. The floor's own dress is <see cref="SkyCaveFloor"/>'s. Pure.
/// </summary>
internal static class SkyCaveGarden
{
    private const ulong Salt = 0x534B4347UL;
    private const int ChestRoll = 120;

    private static readonly ushort SkyVine = ContentRegistry.RequireBlock("sky_vine").Id;
    private static readonly ushort HangingMoss = ContentRegistry.RequireBlock("hanging_moss").Id;
    private static readonly ushort GlowVine = ContentRegistry.RequireBlock("glowfruit_vine").Id;
    private static readonly ushort Bellflower = ContentRegistry.RequireBlock("amber_bellflower").Id;

    internal static SkyGrowth Grow(SkyIslandPlan plan, SkyCaves caves)
    {
        var body = plan.Body;
        var island = SkyIsland.Of(plan);
        var cells = new List<TreeCell>();
        var chest = SplitMix64.Unit(SplitMix64.Mix(plan.Hash + ChestRoll), 0) < SkyCaveConfig.CacheChance ? FindNiche(body, caves) : null;
        if (chest is { } spot) cells.Add(new TreeCell(spot.X, spot.Y, spot.Z, HollowGarden.Chest, (byte)spot.Facing));
        for (var x = caves.MinX; x <= caves.MaxX; x++)
        for (var z = caves.MinZ; z <= caves.MaxZ; z++)
        {
            if (chest is { } at && at.X == x && at.Z == z) continue;
            foreach (ref readonly var space in caves.At(x, z)) Fill(cells, body, island, caves, space, x, z);
        }

        return new SkyGrowth(cells);
    }

    private static void Fill(List<TreeCell> cells, SkyIslandBody body, in SkyIsland island, SkyCaves caves, in SkyCaveSpace space, int x, int z)
    {
        // Dropped with a cut-off part of the island: nothing to hang from
        if (!space.HasCeiling || !IsRock(body, x, z, space.Ceiling)) return;
        var row = space.HasFloor ? space.Floor : space.Ceiling - SkyCaveConfig.Headroom;
        var hash = SplitMix64.Mix(SkyBiomes.Hash(x, z, Salt) + (ulong)(uint)space.Ceiling);
        var chamber = caves.ChamberAt(x, row, z);
        var room = space.Ceiling - row - 1;
        if (chamber?.Kind == SkyCaveKind.CrystalPocket && space.HasFloor && !caves.Ways.Contains((x, z)) && Cluster(cells, body, space, x, z, room, hash)) return;

        // The island's own vines and pods hang in some columns already
        var palette = SkyBiomes.PaletteOfColumn(island, x, z);
        if (SkyFlora.VineLength(palette, x, z) > 0 || SkyHarvest.HangsPod(x, z)) return;
        var longest = Math.Min(SkyCaveConfig.VineMaxLength, room - (IsByWall(body, x, z, row + 1) ? 1 : 3));
        if (longest < 1) return;
        var frost = body.Biome == SkyBiome.FrostHighland;
        var rate = chamber != null ? SkyCaveConfig.ChamberLampRate : SkyCaveConfig.PassageLampRate;
        if (hash % (ulong)rate == 0)
        {
            var strand = frost || (hash >> 20) % 2 == 0 ? 1 : Math.Min(longest, 1 + (int)((hash >> 24) % 3));
            Hang(cells, x, space.Ceiling, z, strand == 1 ? Bellflower : GlowVine, strand);
            return;
        }

        var share = VineShare(caves, chamber, x, row, z) * (frost ? 0.4f : 1f);
        if (SplitMix64.Unit(hash, 1) >= share) return;
        var length = 1 + (int)(SplitMix64.Unit(hash, 2) * longest);
        Hang(cells, x, space.Ceiling, z, frost || SplitMix64.Unit(hash, 3) < 0.6f ? SkyVine : HangingMoss, Math.Min(longest, length));
    }

    private static float VineShare(SkyCaves caves, SkyCaveChamber? chamber, int x, int row, int z)
    {
        if (caves.ToDaylight(x, row, z) < SkyCaveConfig.DaylightBlocks) return SkyCaveConfig.DaylightVineShare;
        if (chamber == null) return 0.01f;
        var patch = 0.5f + 0.5f * SkyIslands.OutlineNoise.GetNoise(x * 5f - 420f, z * 5f + row);
        return SkyCaveConfig.ChamberVineShare * patch * patch;
    }

    // Crystals grown out of the wall's foot, or down from the ceiling where there is room under them
    private static bool Cluster(List<TreeCell> cells, SkyIslandBody body, in SkyCaveSpace space, int x, int z, int room, ulong hash)
    {
        if (IsByWall(body, x, z, space.Floor + 1) && !IsWet(body, x, z, space.Floor) && SplitMix64.Unit(hash, 4) < SkyCaveConfig.PocketClusterShare)
        {
            var high = Math.Min(room, 1 + (int)(SplitMix64.Unit(hash, 5) * SplitMix64.Unit(hash, 6) * 4f));
            for (var i = 1; i <= high; i++) cells.Add(new TreeCell(x, space.Floor + i, z, SkyCaveFloor.Sapphire, 0));
            return true;
        }

        if (room < 5 || SplitMix64.Unit(hash, 7) >= SkyCaveConfig.PocketClusterShare * 0.25f) return false;
        cells.Add(new TreeCell(x, space.Ceiling - 1, z, SkyCaveFloor.Sapphire, 0));
        return true;
    }

    private static void Hang(List<TreeCell> cells, int x, int from, int z, ushort block, int length)
    {
        for (var i = 1; i <= length; i++) cells.Add(new TreeCell(x, from - i, z, block, 0));
    }

    // The dry floor along the deepest chamber's wall farthest from the open sky, and the way a chest there faces
    private static (int X, int Y, int Z, int Facing)? FindNiche(SkyIslandBody body, SkyCaves caves)
    {
        var chamber = caves.Chambers[0];
        (int, int, int, int)? best = null;
        var farthest = 0f;
        var reach = (int)MathF.Ceiling(chamber.Radius);
        for (var x = chamber.X - reach; x <= chamber.X + reach; x++)
        for (var z = chamber.Z - reach; z <= chamber.Z + reach; z++)
            foreach (ref readonly var space in caves.At(x, z))
            {
                if (!space.HasFloor || !space.HasCeiling || Math.Abs(space.Floor - chamber.Y) > 3 || space.Ceiling - space.Floor < 4) continue;
                if (caves.Ways.Contains((x, z)) || !IsRock(body, x, z, space.Floor) || IsWet(body, x, z, space.Floor)) continue;
                var away = caves.ToDaylight(x, space.Floor, z);
                if (away <= farthest || HollowGarden.FacingFromWall(body, x, space.Floor + 1, z) is not { } facing) continue;
                (best, farthest) = ((x, space.Floor + 1, z, facing), away);
            }

        return best;
    }

    private static bool IsByWall(SkyIslandBody body, int x, int z, int row) =>
        IsRock(body, x + 1, z, row) || IsRock(body, x - 1, z, row) || IsRock(body, x, z + 1, row) || IsRock(body, x, z - 1, row);

    private static bool IsRock(SkyIslandBody body, int x, int z, int row) => HollowGarden.IsRock(body, x, z, row);

    private static bool IsWet(SkyIslandBody body, int x, int z, int floor)
    {
        foreach (ref readonly var span in body.At(x, z))
            if (span.Top == floor) return span.Water > floor;
        return false;
    }
}
