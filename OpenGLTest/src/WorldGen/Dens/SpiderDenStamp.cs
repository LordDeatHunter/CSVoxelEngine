using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;

namespace VoxelEngine.WorldGen.Dens;

/// <summary>
/// Digs and dresses the spider dens (<see cref="SpiderDenSites"/>) one chunk at a time, writing only that chunk's cells
/// from the site alone, so every chunk a den crosses agrees: first the cracks (carved like worm tunnels, under the ground
/// margin), then the cavern, every cell of the warped shell cleared to air and dressed by its own hash: cobwebs thin in
/// the middle and thick by the walls and the roof (<see cref="SpiderDenConfig.WallWebChance"/>), bone piles on the
/// floor, egg sacs on the floor round the heart, a few webs strung along each crack's mouth, and the heart chest on the floor under the center with the cells
/// around it left clear. Runs after the cave palette and before the underground ruins (whose sealed rooms keep their
/// walls where they meet a den).
/// </summary>
public static class SpiderDenStamp
{
    private const int RollSalt = 0x5D1F;

    /// <summary>The blocks a den is dressed with; resolved once in the static constructor.</summary>
    public static readonly ushort Cobweb;
    public static readonly ushort BonePile;
    public static readonly ushort HeartChest;
    public static readonly ushort EggSac;

    static SpiderDenStamp()
    {
        Cobweb = ContentRegistry.RequireBlock("cobweb").Id;
        BonePile = ContentRegistry.RequireBlock("bone_pile").Id;
        HeartChest = ContentRegistry.RequireBlock("den_chest").Id;
        EggSac = ContentRegistry.RequireBlock("spider_egg_sac").Id;
    }

    /// <summary>The world-y band a den can write: above the barrier, below the tallest ground in reach (the cavern keeps
    /// its cover and a crack the worm margin under its own column).</summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(WorldGenerationConfig.BarrierTopY + 1, neighborhoodMaxHeight);

    /// <summary>Digs and dresses this chunk's share of every den that reaches it.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        var chunkMin = new Vector3(worldX0, worldY0, worldZ0);
        var chunkMax = chunkMin + new Vector3(Chunk.Size);
        foreach (var (cellX, cellZ) in SpiderDenSites.CellsReaching(worldX0, worldZ0))
        {
            if (!SpiderDenSites.TryGetSite(cellX, cellZ, out var site)) continue;
            foreach (var crack in site.Cracks)
            {
                if (!crack.Intersects(chunkMin, chunkMax)) continue;
                foreach (var node in crack.Nodes)
                    WormCarver.CarveNode(blocks, column, worldX0, worldY0, worldZ0, node);
                StringCrack(blocks, state, site, crack, worldX0, worldY0, worldZ0);
            }
            DigCavern(blocks, ref state, site, worldX0, worldY0, worldZ0);
        }
    }

    // Clears the cavern's cells in the chunk and dresses each from its own roll
    private static void DigCavern(ushort[] blocks, ref byte[]? state, DenSite site, int worldX0, int worldY0, int worldZ0)
    {
        var grow = 1f + SpiderDenConfig.WarpAmplitude;
        var xMin = Math.Max(worldX0, (int)MathF.Floor(site.Center.X - site.RadiusX * grow) - 1);
        var xMax = Math.Min(worldX0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.X + site.RadiusX * grow) + 1);
        var zMin = Math.Max(worldZ0, (int)MathF.Floor(site.Center.Z - site.RadiusZ * grow) - 1);
        var zMax = Math.Min(worldZ0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.Z + site.RadiusZ * grow) + 1);
        var yMin = Math.Max(worldY0, site.FloorY);
        var yMax = Math.Min(worldY0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.Y + site.RadiusUp * grow) + 1);
        if (xMin > xMax || yMin > yMax || zMin > zMax) return;

        var (heartX, heartY, heartZ) = site.Heart;
        for (var x = xMin; x <= xMax; x++)
        for (var z = zMin; z <= zMax; z++)
        for (var y = yMin; y <= yMax; y++)
        {
            if (!site.Holds(x, y, z)) continue;
            var (id, cellState) = DressCavernCell(site, x, y, z, heartX, heartY, heartZ);
            StructureStamper.WriteCell(blocks, ref state, Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0), id, cellState);
        }
    }

    /// <summary>
    /// What a cavern cell holds: the heart chest on the floor under the center (facing a hashed way), air around it,
    /// else by the cell's roll a bone pile on the floor or a cobweb, thicker toward the shell
    /// (<see cref="WebChance"/>), else air.
    /// </summary>
    internal static (ushort Id, byte State) DressCavernCell(DenSite site, int x, int y, int z, int heartX, int heartY,
        int heartZ)
    {
        if (x == heartX && y == heartY && z == heartZ) return (HeartChest, (byte)((site.Hash >> 9) & 3));
        if (Math.Abs(x - heartX) <= SpiderDenConfig.HeartClearRadius && Math.Abs(z - heartZ) <= SpiderDenConfig.HeartClearRadius
            && y <= heartY + SpiderDenConfig.HeartClearRadius)
            return (BlockType.Air, 0);

        var roll = Roll(x, y, z);
        if (y == site.FloorY && roll < SpiderDenConfig.BoneChance) return (BonePile, 0);
        if (y == site.FloorY && roll < SpiderDenConfig.BoneChance + SpiderDenConfig.EggSacChance && NearHeart(site, x, z))
            return (EggSac, 0);
        return roll < WebChance(site, x, y, z) ? (Cobweb, (byte)0) : (BlockType.Air, (byte)0);
    }

    /// <summary>The cells of the den's egg sacs, as generation lays them: a scan of its floor.</summary>
    internal static List<(int X, int Y, int Z)> EggSacCells(DenSite site)
    {
        var sacs = new List<(int X, int Y, int Z)>();
        var (heartX, heartY, heartZ) = site.Heart;
        var reachX = (int)MathF.Ceiling(site.RadiusX * SpiderDenConfig.EggSacRadiusShare) + 1;
        var reachZ = (int)MathF.Ceiling(site.RadiusZ * SpiderDenConfig.EggSacRadiusShare) + 1;
        for (var x = site.CenterX - reachX; x <= site.CenterX + reachX; x++)
        for (var z = site.CenterZ - reachZ; z <= site.CenterZ + reachZ; z++)
            if (site.Holds(x, site.FloorY, z)
                && DressCavernCell(site, x, site.FloorY, z, heartX, heartY, heartZ).Id == EggSac)
                sacs.Add((x, site.FloorY, z));
        return sacs;
    }

    // Whether floor column (x, z) lies within EggSacRadiusShare of the cavern's radii: the clutch keeps to the middle
    private static bool NearHeart(DenSite site, int x, int z)
    {
        var dx = (x + 0.5f - site.Center.X) / site.RadiusX;
        var dz = (z + 0.5f - site.Center.Z) / site.RadiusZ;
        return dx * dx + dz * dz < SpiderDenConfig.EggSacRadiusShare * SpiderDenConfig.EggSacRadiusShare;
    }

    /// <summary>The chance a cavern cell holds a cobweb: <see cref="SpiderDenConfig.InteriorWebChance"/> in the middle
    /// rising to <see cref="SpiderDenConfig.WallWebChance"/> at the shell, less on the floor (a web there is walked
    /// into), more under the roof.</summary>
    internal static float WebChance(DenSite site, int x, int y, int z)
    {
        var toWall = (SpiderDenSites.ShellDistance(site, x, y, z) - SpiderDenConfig.WallWebFrom)
                     / (1f - SpiderDenConfig.WallWebFrom);
        var chance = MathUtils.Lerp(SpiderDenConfig.InteriorWebChance, SpiderDenConfig.WallWebChance,
            MathUtils.Clamp01(toWall));
        if (y == site.FloorY) return chance * 0.4f;
        return y > site.CenterY ? MathF.Min(1f, chance * 1.25f) : chance;
    }

    // Webs hung across the first stretch of a crack's air, where it leaves the cavern
    private static void StringCrack(ushort[] blocks, byte[]? state, DenSite site, Worm crack, int worldX0, int worldY0,
        int worldZ0)
    {
        var nodes = Math.Min(crack.Nodes.Length, SpiderDenConfig.CrackWebNodes);
        for (var i = 0; i < nodes; i++)
        {
            var node = crack.Nodes[i];
            var r = node.Radius;
            var xMin = Math.Max(worldX0, (int)MathF.Floor(node.Center.X - r));
            var xMax = Math.Min(worldX0 + Chunk.Size - 1, (int)MathF.Floor(node.Center.X + r));
            var yMin = Math.Max(worldY0, (int)MathF.Floor(node.Center.Y - r));
            var yMax = Math.Min(worldY0 + Chunk.Size - 1, (int)MathF.Floor(node.Center.Y + r));
            var zMin = Math.Max(worldZ0, (int)MathF.Floor(node.Center.Z - r));
            var zMax = Math.Min(worldZ0 + Chunk.Size - 1, (int)MathF.Floor(node.Center.Z + r));
            for (var x = xMin; x <= xMax; x++)
            for (var y = yMin; y <= yMax; y++)
            for (var z = zMin; z <= zMax; z++)
            {
                var index = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
                if (blocks[index] != BlockType.Air || site.Holds(x, y, z)) continue;
                if (Roll(x, y, z) >= SpiderDenConfig.CrackWebChance) continue;
                blocks[index] = Cobweb;
                if (state != null) state[index] = 0;
            }
        }
    }

    // One cell's 0..1 dressing roll: a pure function of the cell and the seed
    private static float Roll(int x, int y, int z) =>
        SplitMix64.Unit(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ RollSalt ^ (y * 0x2F0B3A49)), 0);
}
