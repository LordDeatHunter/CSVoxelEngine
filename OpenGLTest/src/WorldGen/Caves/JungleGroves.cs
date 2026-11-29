using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Hell;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Trees;
using VoxelEngine.WorldGen.Trees.Shape;
using VoxelEngine.WorldGen.Volcanoes;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// The jungle groves (plans/CAVE_LIFE.md CL-4, tuning <see cref="JungleGroveConfig"/>, Dynamic only): wide, low
/// caverns deep under the jungle, below its tube caves, grown over like the forest above. A
/// 2^<see cref="JungleGroveConfig.CellShift"/>-block cell rolls one, kept where the land over its center and round it
/// is jungle; the cavern is a <see cref="WarpedOval"/> cut flat at its floor. <see cref="Stamp"/> clears it and
/// dresses each cell from its own hash: a grass floor (glow moss now and then) over dirt, a pond, ferns, tall grass,
/// bushes and glow ferns, vines from the roof, overgrown stone and glow moss on the rock round the shell, and jungle
/// trees rooted one to a square of columns, each grown inside its own square of the cavern so it is a pure function
/// of the site (the hell trees' way). Each has a way in, a ramp winding down from the ground over it to its floor
/// (<see cref="JungleGroveSite.InRamp"/>), and its share of the caves reports the jungle echo
/// (<see cref="EchoAt"/>, <see cref="ExpandEcho"/>), so its fog, motes, mobs and chests are the jungle caves'. The far
/// LOD draws none.
/// </summary>
public static class JungleGroves
{
    private const int Salt = 0x6A01;
    private const ulong PlantSalt = 0x6A02UL;
    private const ulong VineSalt = 0x6A03UL;
    private const ulong WallSalt = 0x6A04UL;
    private const int TreeSalt = 0x6A05;
    private const int RampSalt = 0x6A06;
    private const string TreeSpeciesName = "jungle_tree";

    private static readonly GenerationalCache<(int X, int Z), JungleGroveSite?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z), JungleGroveSite?> BuildFor = static key => Build(key.X, key.Z);

    // The tree rooted in one square of columns: a pure function of the square, the grove it lies in and the seed
    private static readonly GenerationalCache<(int X, int Z), TreeBatches.TreeShape?> Trees =
        new(WorldGenerationConfig.HellTreeCacheCapacity, WorldGenerationConfig.HellTreeCacheGenerations);

    private static readonly Func<(int X, int Z), TreeBatches.TreeShape?> BuildTreeFor = static key => BuildTree(key.X, key.Z);

    private static readonly ushort Stone, Dirt, Grass, GlowMoss, Overgrown, Water, Vine, Fern, TallGrass, Bush, GlowFern;

    static JungleGroves()
    {
        ushort Block(string name) => ContentRegistry.RequireBlock(name).Id;
        Stone = Block("stone");
        Dirt = Block("dirt");
        Grass = Block("grass");
        GlowMoss = Block("glow_moss");
        Overgrown = Block("overgrown_stone");
        Water = Block("water");
        Vine = Block("jungle_vine");
        Fern = Block("fern");
        TallGrass = Block("tall_grass");
        Bush = Block("bush");
        GlowFern = Block("glow_fern");
    }

    /// <summary>Drops every cached site and tree; only <see cref="WorldSeed.Apply"/> calls it.</summary>
    internal static void ResetCache()
    {
        Cache.Clear();
        Trees.Clear();
    }

    /// <summary>The grove cell <paramref name="cellX"/>, <paramref name="cellZ"/> holds, or false for a cell without one.</summary>
    public static bool TryGetSite(int cellX, int cellZ, out JungleGroveSite site)
    {
        site = Cache.GetOrAdd((cellX, cellZ), BuildFor)!;
        return site != null;
    }

    /// <summary>The grove whose center lies horizontally nearest (<paramref name="x"/>, <paramref name="z"/>) among
    /// the cells within <paramref name="rings"/> of its own, passing over any <paramref name="skip"/> refuses, or false.</summary>
    public static bool TryFindNearest(int x, int z, int rings, out JungleGroveSite site, Func<JungleGroveSite, bool>? skip = null)
    {
        var cellX = x >> JungleGroveConfig.CellShift;
        var cellZ = z >> JungleGroveConfig.CellShift;
        site = null!;
        var best = double.MaxValue;
        for (var cx = cellX - rings; cx <= cellX + rings; cx++)
        for (var cz = cellZ - rings; cz <= cellZ + rings; cz++)
        {
            if (!TryGetSite(cx, cz, out var candidate) || skip?.Invoke(candidate) == true) continue;
            var dx = (double)candidate.CenterX - x;
            var dz = (double)candidate.CenterZ - z;
            var distance = dx * dx + dz * dz;
            if (distance >= best) continue;
            best = distance;
            site = candidate;
        }
        return site != null;
    }

    /// <summary>The world-y band a grove can write: above the barrier, below the tallest ground in reach less the
    /// shallowest grove's cover.</summary>
    internal static StampBand WriteBand(int neighborhoodMaxHeight) =>
        new(WorldGenerationConfig.BarrierTopY + 1, neighborhoodMaxHeight);

    private static JungleGroveSite? Build(int cellX, int cellZ)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= JungleGroveConfig.Chance) return null;

        const int margin = JungleGroveConfig.CellMargin;
        var inner = (ulong)((1 << JungleGroveConfig.CellShift) - 2 * margin);
        var x = (cellX << JungleGroveConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 1) % inner);
        var z = (cellZ << JungleGroveConfig.CellShift) + margin + (int)(SplitMix64.Mix(hash + 2) % inner);
        var radiusX = MathUtils.Lerp(JungleGroveConfig.MinRadius, JungleGroveConfig.MaxRadius, SplitMix64.Unit(hash, 3));
        var radiusZ = radiusX * MathUtils.Lerp(JungleGroveConfig.MinAspect, JungleGroveConfig.MaxAspect, SplitMix64.Unit(hash, 4));
        var radiusUp = MathUtils.Lerp(JungleGroveConfig.MinHeight, JungleGroveConfig.MaxHeight, SplitMix64.Unit(hash, 5));

        // Jungle over the center and round it: the grove belongs to the forest above
        var rim = (int)(radiusX * 0.7f);
        if (TerrainGenerator.BiomeAt(x, z) != Biome.Jungle || TerrainGenerator.BiomeAt(x + rim, z) != Biome.Jungle
            || TerrainGenerator.BiomeAt(x - rim, z) != Biome.Jungle || TerrainGenerator.BiomeAt(x, z + rim) != Biome.Jungle
            || TerrainGenerator.BiomeAt(x, z - rim) != Biome.Jungle)
            return null;

        var depth = JungleGroveConfig.MinDepth
                    + (int)(SplitMix64.Unit(hash, 6) * (JungleGroveConfig.MaxDepth - JungleGroveConfig.MinDepth + 1));
        var y = RuinPlacement.HeightAt(x, z) - depth;
        var floorY = y - (int)MathF.Round(radiusUp * JungleGroveConfig.FloorShare);
        if (floorY - 2 <= WorldGenerationConfig.BarrierTopY + JungleGroveConfig.BarrierMargin) return null;

        var reach = (int)MathF.Ceiling(Math.Max(radiusX, radiusZ));
        if (VolcanoSites.IntersectsOwnedBox(x - reach, floorY - 2, z - reach, x + reach, y + (int)MathF.Ceiling(radiusUp),
                z + reach))
            return null;

        var pondAngle = SplitMix64.Unit(hash, 7) * MathF.Tau;
        var pondOut = SplitMix64.Unit(hash, 8) * JungleGroveConfig.PondOffsetShare;
        var pondRadius = JungleGroveConfig.MinPondRadius
                         + (int)(SplitMix64.Unit(hash, 9) * (JungleGroveConfig.MaxPondRadius - JungleGroveConfig.MinPondRadius + 1));
        var site = new JungleGroveSite(cellX, cellZ, x, y, z, radiusX, radiusZ, radiusUp, floorY,
            x + (int)(MathF.Cos(pondAngle) * radiusX * pondOut), z + (int)(MathF.Sin(pondAngle) * radiusZ * pondOut),
            pondRadius, hash);
        return WithRamp(site, SplitMix64.Hash(cellX, cellZ, WorldGenerationConfig.Seed ^ RampSalt));
    }

    // The grove with its way in: the ramp's axis a share of the smaller radius out at a hashed angle, kept off the pond,
    // where it meets the cavern's floor under a dry column; the ramp starts on that column's top
    private static JungleGroveSite WithRamp(JungleGroveSite site, ulong hash)
    {
        var angle = SplitMix64.Unit(hash, 0) * MathF.Tau;
        var reach = Math.Min(site.RadiusX, site.RadiusZ) * JungleGroveConfig.RampOffsetShare;
        var x = site.CenterX + (int)MathF.Round(MathF.Cos(angle) * reach);
        var z = site.CenterZ + (int)MathF.Round(MathF.Sin(angle) * reach);
        if (!site.Holds(x, site.FloorY + JungleGroveConfig.RampClearance, z) || site.InPond(x, z)) return site;
        var top = RuinPlacement.HeightAt(x, z);
        return TerrainGenerator.IsWaterColumn(x, z, top) ? site : site with { RampX = x, RampZ = z, RampTop = top + 1 };
    }

    /// <summary>Whether world cell (x, y, z) lies in a grove's share of the caves (<see cref="JungleGroveSite.InEcho"/>),
    /// which <c>CaveBiomes.At</c> reports as the jungle echo; never outside Dynamic.</summary>
    internal static bool EchoAt(int x, int y, int z)
    {
        if (!JungleGroveConfig.Enabled || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        const int reach = JungleGroveConfig.Reach;
        const int shift = JungleGroveConfig.CellShift;
        for (var cx = (x - reach) >> shift; cx <= (x + reach) >> shift; cx++)
        for (var cz = (z - reach) >> shift; cz <= (z + reach) >> shift; cz++)
            if (TryGetSite(cx, cz, out var site) && InEchoBox(site, x, y, z) && site.InEcho(x, y, z))
                return true;
        return false;
    }

    /// <summary>Marks every cell of the chunk at (x0, y0, z0) that <see cref="EchoAt"/> holds as the jungle echo in
    /// <paramref name="map"/>, exactly as the point query reports it; true when any cell of the map is not plain.</summary>
    internal static bool ExpandEcho(CaveBiomeMap map, int x0, int y0, int z0)
    {
        if (!JungleGroveConfig.Enabled || WorldSeed.Profile != WorldGenProfile.Dynamic)
            return map.Present != 1 << (int)CaveBiome.Plain;
        const int reach = JungleGroveConfig.Reach;
        const int shift = JungleGroveConfig.CellShift;
        var marked = false;
        for (var cx = (x0 - reach) >> shift; cx <= (x0 + Chunk.SizeMask + reach) >> shift; cx++)
        for (var cz = (z0 - reach) >> shift; cz <= (z0 + Chunk.SizeMask + reach) >> shift; cz++)
        {
            if (!TryGetSite(cx, cz, out var site)) continue;
            for (var x = 0; x < Chunk.Size; x++)
            for (var y = 0; y < Chunk.Size; y++)
            for (var z = 0; z < Chunk.Size; z++)
            {
                if (!InEchoBox(site, x0 + x, y0 + y, z0 + z) || !site.InEcho(x0 + x, y0 + y, z0 + z)) continue;
                map.Set(Chunk.Idx(x, y, z), CaveBiome.JungleEcho);
                marked = true;
            }
        }
        if (marked) map.Recount();
        return map.Present != 1 << (int)CaveBiome.Plain;
    }

    // A cheap box round the grove's echo region, so a far cell never pays for the warped shell
    private static bool InEchoBox(JungleGroveSite site, int x, int y, int z)
    {
        const float grow = 1f + JungleGroveConfig.WarpAmplitude + JungleGroveConfig.WallShare;
        return y >= site.FloorY - 2 && y <= site.CenterY + site.RadiusUp * grow + 1
               && MathF.Abs(x - site.CenterX) <= site.RadiusX * grow + 1 && MathF.Abs(z - site.CenterZ) <= site.RadiusZ * grow + 1;
    }

    /// <summary>Whether a grove's ramp comes within <paramref name="radius"/> blocks of column (x, z): a surface tree
    /// keeps its trunk off one. False outside Dynamic.</summary>
    internal static bool RampIntersectsDisc(int x, int z, int radius)
    {
        if (!JungleGroveConfig.Enabled || WorldSeed.Profile != WorldGenProfile.Dynamic) return false;
        const int reach = JungleGroveConfig.Reach;
        const int shift = JungleGroveConfig.CellShift;
        var span = radius + JungleGroveConfig.RampRadius + JungleGroveConfig.RampHalfWidth;
        for (var cx = (x - reach) >> shift; cx <= (x + reach) >> shift; cx++)
        for (var cz = (z - reach) >> shift; cz <= (z + reach) >> shift; cz++)
        {
            if (!TryGetSite(cx, cz, out var site) || !site.HasRamp) continue;
            float dx = x - site.RampX, dz = z - site.RampZ;
            if (dx * dx + dz * dz < span * span) return true;
        }
        return false;
    }

    /// <summary>Digs and dresses this chunk's share of every grove that reaches it.</summary>
    public static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        const int reach = JungleGroveConfig.Reach;
        const int shift = JungleGroveConfig.CellShift;
        for (var cx = (worldX0 - reach) >> shift; cx <= (worldX0 + Chunk.Size - 1 + reach) >> shift; cx++)
        for (var cz = (worldZ0 - reach) >> shift; cz <= (worldZ0 + Chunk.Size - 1 + reach) >> shift; cz++)
        {
            if (!TryGetSite(cx, cz, out var site)) continue;
            if (Dig(blocks, site, worldX0, worldY0, worldZ0)) StampTrees(blocks, ref state, site, worldX0, worldY0, worldZ0);
            DigRamp(blocks, site, worldX0, worldY0, worldZ0);
        }
    }

    // Clears the ramp's tube in the chunk, from the ground down to the cavern, after the dressing (which would close the
    // roof where the tube cuts it); the cavern's own cells keep their dressing
    private static void DigRamp(ushort[] blocks, JungleGroveSite site, int worldX0, int worldY0, int worldZ0)
    {
        if (!site.HasRamp) return;
        var span = (int)MathF.Ceiling(JungleGroveConfig.RampRadius + JungleGroveConfig.RampHalfWidth);
        var xMin = Math.Max(worldX0, site.RampX - span);
        var xMax = Math.Min(worldX0 + Chunk.Size - 1, site.RampX + span);
        var zMin = Math.Max(worldZ0, site.RampZ - span);
        var zMax = Math.Min(worldZ0 + Chunk.Size - 1, site.RampZ + span);
        var yMin = Math.Max(worldY0, site.FloorY);
        var yMax = Math.Min(worldY0 + Chunk.Size - 1, site.RampTop + JungleGroveConfig.RampClearance - 1);
        for (var x = xMin; x <= xMax; x++)
        for (var z = zMin; z <= zMax; z++)
        for (var y = yMin; y <= yMax; y++)
        {
            if (!site.InRamp(x, y, z) || site.Holds(x, y, z)) continue;
            var index = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
            if (blocks[index] != BlockType.Air) blocks[index] = BlockType.Air;
        }
    }

    // Clears and dresses the cavern's cells in the chunk; false when the chunk holds none of its box
    private static bool Dig(ushort[] blocks, JungleGroveSite site, int worldX0, int worldY0, int worldZ0)
    {
        const float grow = 1f + JungleGroveConfig.WarpAmplitude + JungleGroveConfig.WallShare;
        var xMin = Math.Max(worldX0, (int)MathF.Floor(site.Center.X - site.RadiusX * grow) - 1);
        var xMax = Math.Min(worldX0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.X + site.RadiusX * grow) + 1);
        var zMin = Math.Max(worldZ0, (int)MathF.Floor(site.Center.Z - site.RadiusZ * grow) - 1);
        var zMax = Math.Min(worldZ0 + Chunk.Size - 1, (int)MathF.Ceiling(site.Center.Z + site.RadiusZ * grow) + 1);
        var top = (int)MathF.Ceiling(site.Center.Y + site.RadiusUp * grow) + 1;
        var yMin = Math.Max(worldY0, site.FloorY - 2);
        var yMax = Math.Min(worldY0 + Chunk.Size - 1, top);
        if (xMin > xMax || zMin > zMax || yMin > yMax) return false;

        for (var x = xMin; x <= xMax; x++)
        for (var z = zMin; z <= zMax; z++)
        {
            // The column's open run: from the floor row to the roof, where the shell first closes over it
            var open = site.Holds(x, site.FloorY, z);
            var roof = site.FloorY - 1;
            if (open)
                for (roof = site.FloorY; roof < top && site.Holds(x, roof + 1, z); roof++) { }

            for (var y = yMin; y <= yMax; y++)
            {
                var index = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
                var id = CellAt(site, x, y, z, open, roof, blocks[index]);
                if (id != blocks[index]) blocks[index] = id;
            }
        }
        return true;
    }

    /// <summary>
    /// What world cell (x, y, z) of a grove's box holds, given what the terrain left there (<paramref name="was"/>):
    /// the column's open run (<paramref name="open"/>, floor row to <paramref name="roof"/>) is air with a plant on
    /// the floor row and vines under the roof, over grass (a pond's water, glow moss now and then) over dirt; plain
    /// stone within <see cref="JungleGroveConfig.WallShare"/> of the shell is overgrown; everything else is kept.
    /// </summary>
    internal static ushort CellAt(JungleGroveSite site, int x, int y, int z, bool open, int roof, ushort was)
    {
        if (open && y >= site.FloorY && y <= roof)
        {
            if (y == site.FloorY) return site.InPond(x, z) ? BlockType.Air : PlantAt(x, y, z);
            // No vine hangs where the ramp opens the roof over it
            return y > site.FloorY + 2 && roof - y < VineLength(x, roof, z) && !site.InRamp(x, roof + 1, z) ? Vine : BlockType.Air;
        }

        if (open && y == site.FloorY - 1)
        {
            if (site.InPond(x, z)) return Water;
            return HellBiomes.Hash(x, y, z, WallSalt) % JungleGroveConfig.FloorGlowRate == 0 ? GlowMoss : Grass;
        }

        if (open && y == site.FloorY - 2) return Dirt;
        // The roof over the open run is closed where a cave had cut it, so every vine hangs from something
        if (open && y == roof + 1 && !BlockType.IsSolid(was)) return Overgrown;
        // The pond's bank: the rock beside the water never lets it out
        if (!open && y == site.FloorY - 1 && !BlockType.IsSolid(was) && NearPond(site, x, z)) return Dirt;

        if (was != Stone || site.ShellDistance(x, Math.Max(y, site.FloorY), z) >= 1f + JungleGroveConfig.WallShare) return was;
        return HellBiomes.Hash(x, y, z, WallSalt) % JungleGroveConfig.WallGlowRate == 0 ? GlowMoss : Overgrown;
    }

    // Whether column (x, z) touches the pond: one of its four neighbors is in it
    private static bool NearPond(JungleGroveSite site, int x, int z) =>
        site.InPond(x - 1, z) || site.InPond(x + 1, z) || site.InPond(x, z - 1) || site.InPond(x, z + 1);

    // The length of the vine hanging from the roof cell (x, roof, z): 0 for none
    private static int VineLength(int x, int roof, int z)
    {
        if (HellBiomes.Hash(x, roof, z, VineSalt) % JungleGroveConfig.VineRate != 0) return 0;
        return 1 + (int)((HellBiomes.Hash(x, roof, z, VineSalt) >> 16) % JungleGroveConfig.VineMaxLength);
    }

    // What grows on the floor cell (x, y, z): nothing, or a fern, tall grass, a bush or a glow fern
    private static ushort PlantAt(int x, int y, int z)
    {
        var hash = HellBiomes.Hash(x, y, z, PlantSalt);
        if (SplitMix64.Unit(hash, 0) >= JungleGroveConfig.PlantChance) return BlockType.Air;
        var pick = (hash >> 8) % (ulong)JungleGroveConfig.GlowFernRate;
        return pick == 0 ? GlowFern : pick == 1 ? Bush : pick % 2 == 0 ? Fern : TallGrass;
    }

    // Writes the part of every tree of the grove inside the chunk
    private static void StampTrees(ushort[] blocks, ref byte[]? state, JungleGroveSite site, int worldX0, int worldY0, int worldZ0)
    {
        const int cell = JungleGroveConfig.TreeCell;
        // A tree stays inside its own square of columns, so only the squares the chunk overlaps matter
        for (var tx = MathUtils.FloorToInt(worldX0 / (float)cell); tx * cell < worldX0 + Chunk.Size; tx++)
        for (var tz = MathUtils.FloorToInt(worldZ0 / (float)cell); tz * cell < worldZ0 + Chunk.Size; tz++)
        {
            var tree = Trees.GetOrAdd((tx, tz), BuildTreeFor);
            if (tree == null || tree.MaxY < worldY0 || tree.MinY > worldY0 + Chunk.Size - 1) continue;
            foreach (var c in tree.Cells)
            {
                int lx = c.X - worldX0, ly = c.Y - worldY0, lz = c.Z - worldZ0;
                if ((uint)lx >= Chunk.Size || (uint)ly >= Chunk.Size || (uint)lz >= Chunk.Size) continue;
                var index = Chunk.Idx(lx, ly, lz);
                blocks[index] = c.Block;
                (state ??= new byte[Chunk.BlockCount])[index] = c.State;
            }
        }
    }

    // The tree of one square of columns: rooted on a grove's floor at a hashed column of the square, grown inside the
    // square's share of the cavern, or null (no grove there, the roll, a root in the pond or off the floor)
    private static TreeBatches.TreeShape? BuildTree(int tx, int tz)
    {
        const int cell = JungleGroveConfig.TreeCell;
        var hash = SplitMix64.Hash(tx, tz, WorldGenerationConfig.Seed ^ TreeSalt);
        if (SplitMix64.Unit(hash, 0) >= JungleGroveConfig.TreeChance) return null;
        var x = tx * cell + 3 + (int)(SplitMix64.Unit(hash, 1) * (cell - 6));
        var z = tz * cell + 3 + (int)(SplitMix64.Unit(hash, 2) * (cell - 6));
        if (!TryGetSite(x >> JungleGroveConfig.CellShift, z >> JungleGroveConfig.CellShift, out var site)) return null;
        if (!site.Holds(x, site.FloorY, z) || !site.Holds(x, site.FloorY + 6, z) || site.InPond(x, z)) return null;
        if (TreeSpeciesRegistry.TryGet(TreeSpeciesName) is not { } species) return null;

        var space = new GroveSpace(site, tx * cell, tz * cell, cell);
        var graph = TreeGrower.GrowToMaturity(species, x, site.FloorY, z, space);
        var cells = TreeRasterizer.Rasterize(graph, species, space, out var woodCount).ToArray();
        return cells.Length == 0 ? null : TreeBatches.TreeShape.Build(species, x, site.FloorY, z, cells, woodCount);
    }

    // The space a grove tree grows in: its own square of columns, inside the cavern's open run
    private sealed class GroveSpace(JungleGroveSite site, int x0, int z0, int size) : ITreeSpace
    {
        public bool IsFree(int x, int y, int z) =>
            x >= x0 && x < x0 + size && z >= z0 && z < z0 + size && site.Holds(x, y, z);
    }
}
