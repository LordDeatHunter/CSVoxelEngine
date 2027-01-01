using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Uplands;

namespace VoxelEngine.WorldGen.Features;

/// <summary>
/// The rock of one big-boulder cluster (<see cref="BigBoulders"/>), voxelized whole from its hash and the ground round
/// it, so every chunk it reaches stamps the same cells. Each rock is a rounded box (a superellipsoid) in its own
/// leaned, turned frame, its half extents a hashed size and aspect, cut by a near-flat top, a handful of random planes
/// (the facets, each slicing off a side or an edge) and a few chips on its upper side, so it reads as an angular, chipped
/// rock with flat faces rather than a sphere or a brick. It sits a hashed share of its height under its center column's ground. A column whose rock floats over the
/// ground by at most <see cref="BoulderConfig.BigBoulderMaxGap"/> (more under a big rock) is propped with stone down to it; a larger gap (a cliff
/// edge) drops the rock, as do lava, the ocean and water deeper than <see cref="BoulderConfig.BigBoulderMaxWaterDepth"/>
/// at its center. The main rock decides the cluster; a satellite that fails is just left out. The material follows the
/// center's biome (sandstone in the desert, basalt in the Charred land, stone elsewhere) with cobble patches and, on the
/// upper side in the wet and wooded biomes, moss; a rock whose center wears snow wears a snow cap. A pure function of the
/// hash, the center and the column heights.
/// </summary>
internal static class BoulderShape
{
    private const ulong SatelliteStream = 0xA24BAED4963EE407UL;
    private const int CellSalt = 0x4242434C; // "BBCL"

    private static readonly ushort Stone, Cobblestone, MossyCobblestone, OvergrownStone, Sandstone, CobbledSandstone,
        RedSandstone, CobbledRedSandstone, Basalt, CobbledBasalt;

    static BoulderShape()
    {
        Stone = ContentRegistry.RequireBlock("stone").Id;
        Cobblestone = ContentRegistry.RequireBlock("cobblestone").Id;
        MossyCobblestone = ContentRegistry.RequireBlock("mossy_cobblestone").Id;
        OvergrownStone = ContentRegistry.RequireBlock("overgrown_stone").Id;
        Sandstone = ContentRegistry.RequireBlock("sandstone").Id;
        CobbledSandstone = ContentRegistry.RequireBlock("cobbled_sandstone").Id;
        RedSandstone = ContentRegistry.RequireBlock("red_sandstone").Id;
        CobbledRedSandstone = ContentRegistry.RequireBlock("cobbled_red_sandstone").Id;
        Basalt = ContentRegistry.RequireBlock("basalt").Id;
        CobbledBasalt = ContentRegistry.RequireBlock("cobbled_basalt").Id;
    }

    // The largest half extents: the main rock's (a giant's) and a satellite's
    private const float MaxMainHalfHeight = BoulderConfig.BigBoulderGiantMaxHalfHeight;
    private const float MaxMainHalfWidth = MaxMainHalfHeight * BoulderConfig.BigBoulderMaxAspect;
    private const float MaxSatelliteHalfWidth = MaxMainHalfWidth * BoulderConfig.BigBoulderSatelliteMaxScale;

    // The farthest a rock's cell can lie from its own center along any axis: its box's half diagonal
    private static float Diagonal(float halfWidth, float halfHeight) =>
        MathF.Sqrt(2f * halfWidth * halfWidth + halfHeight * halfHeight);

    /// <summary>The farthest a cell's column can lie from the cluster's center column on either axis (blocks).</summary>
    internal static readonly int MaxReach = (int)MathF.Ceiling(MathF.Max(
        Diagonal(MaxMainHalfWidth, MaxMainHalfHeight),
        MaxMainHalfWidth + BoulderConfig.BigBoulderSatelliteMaxGap + 0.5f * MaxSatelliteHalfWidth
        + Diagonal(MaxSatelliteHalfWidth, MaxMainHalfHeight * BoulderConfig.BigBoulderSatelliteMaxScale))) + 1;

    /// <summary>The highest a cell (its snow cap included) can stand over its rock's center column's ground: higher
    /// cells are dropped.</summary>
    internal static readonly int MaxRise =
        (int)MathF.Ceiling(MaxMainHalfHeight * (1f - 2f * BoulderConfig.BigBoulderMinSink)
                           + Diagonal(MaxMainHalfWidth, MaxMainHalfHeight)) + 2;

    /// <summary>The cells of one cluster as it is built: block and whether the cell is above its column's ground,
    /// keyed by world position; the first rock to claim a cell keeps it.</summary>
    private sealed class Cells
    {
        internal readonly Dictionary<(int X, int Y, int Z), (ushort Block, bool Above)> Map = new();

        // Every column's highest rock cell above its ground, for the snow cap
        internal readonly Dictionary<(int X, int Z), int> Tops = new();
    }

    /// <summary>The materials of a cluster: the rock, its cobble patches and its moss (0: none), and how readily moss
    /// grows (a bias added to the moss field).</summary>
    private readonly record struct Palette(ushort Rock, ushort Cobble, ushort Moss, float MossBias);

    /// <summary>
    /// The cluster of site hash <paramref name="hash"/> centered on column (<paramref name="centerX"/>,
    /// <paramref name="centerZ"/>) in <paramref name="biome"/>, or <see cref="BoulderSite.None"/> when its main rock
    /// cannot stand there.
    /// </summary>
    internal static BoulderSite Build(ulong hash, int centerX, int centerZ, Biome biome)
    {
        var palette = PaletteFor(biome, hash);
        var cells = new Cells();
        var giant = SplitMix64.Unit(hash, 4) < BoulderConfig.BigBoulderGiantChance;
        var halfHeight = giant
            ? MathUtils.Lerp(BoulderConfig.BigBoulderGiantMinHalfHeight, BoulderConfig.BigBoulderGiantMaxHalfHeight,
                SplitMix64.Unit(hash, 5))
            : MathUtils.Lerp(BoulderConfig.BigBoulderMinHalfHeight, BoulderConfig.BigBoulderMaxHalfHeight,
                MathF.Pow(SplitMix64.Unit(hash, 5), BoulderConfig.BigBoulderSizeSkew));
        if (!TryRock(hash, centerX, centerZ, halfHeight, palette, cells, out var mainHalfWidth)) return BoulderSite.None;

        if (SplitMix64.Unit(hash, 6) < BoulderConfig.BigBoulderClusterChance)
        {
            var count = 1 + (int)(SplitMix64.Unit(hash, 7) * BoulderConfig.BigBoulderMaxSatellites);
            var heading = SplitMix64.Unit(hash, 8) * MathF.Tau;
            for (var i = 0; i < count; i++)
            {
                var satHash = SplitMix64.Mix(hash + SatelliteStream * (ulong)(i + 1));
                var scale = MathUtils.Lerp(BoulderConfig.BigBoulderSatelliteMinScale, BoulderConfig.BigBoulderSatelliteMaxScale,
                    SplitMix64.Unit(satHash, 0));
                var satHalfHeight = MathF.Max(BoulderConfig.BigBoulderMinHalfHeight * 0.8f, halfHeight * scale);
                var satHalfWidth = satHalfHeight * BoulderConfig.BigBoulderMaxAspect;
                // Satellites fan out round one side of the main rock, so a cluster reads as a group, not a ring
                var angle = heading + (SplitMix64.Unit(satHash, 1) * 2f - 1f) * 1.4f;
                var distance = mainHalfWidth + 0.5f * satHalfWidth
                               + SplitMix64.Unit(satHash, 2) * BoulderConfig.BigBoulderSatelliteMaxGap;
                var sx = centerX + (int)MathF.Round(MathF.Cos(angle) * distance);
                var sz = centerZ + (int)MathF.Round(MathF.Sin(angle) * distance);
                if (HillOutcrops.IsNear(sx, sz)) continue;
                TryRock(satHash, sx, sz, satHalfHeight, palette, cells, out _);
            }
        }

        AddSnow(centerX, centerZ, cells);
        return ToSite(centerX, centerZ, cells);
    }

    // The cluster's materials by its center's biome
    private static Palette PaletteFor(Biome biome, ulong hash) => biome switch
    {
        Biome.Desert => SplitMix64.Unit(hash, 9) < BoulderConfig.BigBoulderRedSandstoneChance
            ? new Palette(RedSandstone, CobbledRedSandstone, 0, 0f)
            : new Palette(Sandstone, CobbledSandstone, 0, 0f),
        Biome.Charred => new Palette(Basalt, CobbledBasalt, 0, 0f),
        Biome.Jungle => new Palette(Stone, MossyCobblestone, OvergrownStone, 1.2f),
        Biome.Swamp or Biome.Mangrove => new Palette(Stone, Cobblestone, MossyCobblestone, 1.1f),
        Biome.Forest => new Palette(Stone, Cobblestone, MossyCobblestone, 0.45f),
        Biome.Taiga => new Palette(Stone, Cobblestone, MossyCobblestone, 0.3f),
        Biome.Steppe => new Palette(Stone, Cobblestone, MossyCobblestone, -0.2f),
        _ => new Palette(Stone, Cobblestone, 0, 0f),
    };

    /// <summary>
    /// Voxelizes one rock into <paramref name="cells"/>, or leaves them untouched and returns false when it cannot stand
    /// at (<paramref name="x"/>, <paramref name="z"/>): lava or the ocean under it, water too deep at its center, a gap
    /// over the ground past <see cref="BoulderConfig.BigBoulderMaxGap"/> anywhere, or too little of it above the ground.
    /// </summary>
    private static bool TryRock(ulong hash, int x, int z, float halfHeight, Palette palette, Cells cells,
        out float halfWidth)
    {
        var a = halfHeight * MathUtils.Lerp(BoulderConfig.BigBoulderMinAspect, BoulderConfig.BigBoulderMaxAspect,
            SplitMix64.Unit(hash, 10));
        var c = halfHeight * MathUtils.Lerp(BoulderConfig.BigBoulderMinAspect, BoulderConfig.BigBoulderMaxAspect,
            SplitMix64.Unit(hash, 11));
        var b = halfHeight;
        halfWidth = MathF.Max(a, c);

        var ground0 = HeightAt(x, z, out var level0, out var bed0, out var lava0);
        if (lava0) return false;
        if (level0 > bed0)
        {
            if (level0 - ground0 > BoulderConfig.BigBoulderMaxWaterDepth) return false;
            if (TerrainGenerator.BiomeAt(x, z) == Biome.Ocean) return false;
        }
        if (!SurfaceClearance.Allows(ground0, MaxRise)) return false;

        Frame(hash, out var ex, out var up, out var ez);
        var sink = MathUtils.Lerp(BoulderConfig.BigBoulderMinSink, BoulderConfig.BigBoulderMaxSink, SplitMix64.Unit(hash, 15));
        var centerY = ground0 + 1 - 2f * b * sink + b;
        var planes = Facets(hash);
        var patch = PatchField(hash);

        // A cell's position in the rock's normalized frame, and its offset from the rock's center
        Vector3 LocalOf(int ox, int y, int oz, out Vector3 pos)
        {
            pos = new Vector3(ox, y + 0.5f - centerY, oz);
            return new Vector3(Vector3.Dot(pos, ex) / a, Vector3.Dot(pos, up) / b, Vector3.Dot(pos, ez) / c);
        }

        var reach = (int)MathF.Ceiling(Diagonal(halfWidth, b));
        var maxGap = Math.Max(BoulderConfig.BigBoulderMaxGap, (int)(b * BoulderConfig.BigBoulderMaxGapPerHalfHeight));
        var yMin = (int)MathF.Floor(centerY - reach);
        var yMax = Math.Min((int)MathF.Ceiling(centerY + reach), ground0 + MaxRise - 1);

        // Every column's shape cells (low to high) first, so a failing rock adds nothing
        var pending = new List<(int X, int Y, int Z, ushort Block, bool Above)>();
        var tops = new List<(int X, int Z, int Top)>();
        var visible = 0;
        for (var ox = -reach; ox <= reach; ox++)
        for (var oz = -reach; oz <= reach; oz++)
        {
            int wx = x + ox, wz = z + oz;
            var lowest = int.MinValue;
            var highest = int.MinValue;
            var g = 0;
            var groundRead = false;
            for (var y = yMin; y <= yMax; y++)
            {
                if (!Inside(LocalOf(ox, y, oz, out _), planes, Roughness(wx, y, wz))) continue;
                if (!groundRead)
                {
                    g = HeightAt(wx, wz, out _, out _, out var lava);
                    if (lava) return false;
                    groundRead = true;
                }
                if (y < g - BoulderConfig.BigBoulderBurial) continue;
                if (lowest == int.MinValue) lowest = y;
                highest = y;
            }
            if (highest == int.MinValue) continue;
            // The body is convex, so its column is one solid span: a cell the roughness left out inside it is filled
            for (var y = lowest; y <= highest; y++)
            {
                var local = LocalOf(ox, y, oz, out var pos);
                pending.Add((wx, y, wz, Material(palette, patch, pos, local, wx, y, wz), y > g));
            }
            if (highest <= g) continue;

            // A rock hanging over its ground is propped down to it, or dropped when the gap is a drop
            var gap = lowest - (g + 1);
            if (gap > maxGap) return false;
            for (var y = g + 1; y < lowest; y++) pending.Add((wx, y, wz, palette.Rock, true));
            visible += highest - g;
            tops.Add((wx, wz, highest));
        }
        if (visible < 3) return false;

        foreach (var (px, py, pz, block, above) in pending) cells.Map.TryAdd((px, py, pz), (block, above));
        foreach (var (tx, tz, top) in tops)
            if (!cells.Tops.TryGetValue((tx, tz), out var old) || top > old)
                cells.Tops[(tx, tz)] = top;
        return true;
    }

    // The rock's frame: turned by a hashed yaw and leaned by up to BigBoulderMaxLean toward a hashed heading
    private static void Frame(ulong hash, out Vector3 ex, out Vector3 up, out Vector3 ez)
    {
        var yaw = SplitMix64.Unit(hash, 12) * MathF.Tau;
        var lean = (SplitMix64.Unit(hash, 13) * 2f - 1f) * BoulderConfig.BigBoulderMaxLean * (MathF.PI / 180f);
        var leanHeading = SplitMix64.Unit(hash, 14) * MathF.Tau;
        var tilt = new Vector3(MathF.Cos(leanHeading), 0f, MathF.Sin(leanHeading));
        up = MathF.Cos(lean) * Vector3.UnitY + MathF.Sin(lean) * tilt;
        var along = new Vector3(MathF.Cos(yaw), 0f, MathF.Sin(yaw));
        ex = Vector3.Normalize(along - Vector3.Dot(along, up) * up);
        ez = Vector3.Cross(ex, up);
    }

    // The cutting planes in the rock's normalized frame (normal, offset): a near-flat top, the facets anywhere and the
    // chips on the upper side. Each offset is a share of the body's support in its normal's direction, so a plane
    // always cuts and never empties the rock
    private static (Vector3 N, float D)[] Facets(ulong hash)
    {
        var facets = BoulderConfig.BigBoulderMinFacets + (int)(SplitMix64.Unit(hash, 16)
            * (BoulderConfig.BigBoulderMaxFacets - BoulderConfig.BigBoulderMinFacets + 1));
        var chips = (int)(SplitMix64.Unit(hash, 17) * (BoulderConfig.BigBoulderMaxChips + 1));
        var planes = new (Vector3, float)[1 + facets + chips];
        for (var i = 0; i < planes.Length; i++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(i + 1) * 0xD6E8FEB86659FD93UL);
            // The up component: the top within about 25 degrees of up, a chip facing up and out, a facet near
            // horizontal (BigBoulderFacetTilt), so the facets stand as steep flat walls rather than terraced slopes
            var ny = i == 0 ? 0.9f + 0.1f * SplitMix64.Unit(h, 0)
                : i > facets ? 0.3f + 0.5f * SplitMix64.Unit(h, 0)
                : (SplitMix64.Unit(h, 0) * 2f - 1f) * BoulderConfig.BigBoulderFacetTilt;
            var phi = SplitMix64.Unit(h, 1) * MathF.Tau;
            var r = MathF.Sqrt(MathF.Max(0f, 1f - ny * ny));
            var n = new Vector3(r * MathF.Cos(phi), ny, r * MathF.Sin(phi));
            var cut = i == 0
                ? MathUtils.Lerp(BoulderConfig.BigBoulderTopMinCut, BoulderConfig.BigBoulderTopMaxCut, SplitMix64.Unit(h, 2))
                : i > facets
                    ? BoulderConfig.BigBoulderChipCut + 0.12f * SplitMix64.Unit(h, 2)
                    : MathUtils.Lerp(BoulderConfig.BigBoulderMinCut, BoulderConfig.BigBoulderMaxCut, SplitMix64.Unit(h, 2));
            planes[i] = (n, Support(n) * cut);
        }
        return planes;
    }

    // The unit superellipsoid's support in direction n: the dual norm of its exponent
    private static float Support(Vector3 n)
    {
        const float q = BoulderConfig.BigBoulderSquareness / (BoulderConfig.BigBoulderSquareness - 1f);
        return MathF.Pow(MathF.Pow(MathF.Abs(n.X), q) + MathF.Pow(MathF.Abs(n.Y), q) + MathF.Pow(MathF.Abs(n.Z), q), 1f / q);
    }

    private static bool Inside(Vector3 p, (Vector3 N, float D)[] planes, float rough)
    {
        if (MathF.Abs(p.X) > 1.1f || MathF.Abs(p.Y) > 1.1f || MathF.Abs(p.Z) > 1.1f) return false;
        const float e = BoulderConfig.BigBoulderSquareness;
        if (MathF.Pow(MathF.Abs(p.X), e) + MathF.Pow(MathF.Abs(p.Y), e) + MathF.Pow(MathF.Abs(p.Z), e) > 1f + rough)
            return false;
        foreach (var (n, d) in planes)
            if (Vector3.Dot(p, n) > d + rough * 0.5f)
                return false;
        return true;
    }

    // Three hashed plane waves per field (wave vector, phase): the cobble field and the moss field
    private static (Vector3 K, float Phase)[] PatchField(ulong hash)
    {
        var waves = new (Vector3, float)[6];
        for (var i = 0; i < waves.Length; i++)
        {
            var h = SplitMix64.Mix(hash + (ulong)(i + 1) * 0x9E3779B97F4A7C15UL + 0x5151UL);
            var nz = SplitMix64.Unit(h, 0) * 2f - 1f;
            var phi = SplitMix64.Unit(h, 1) * MathF.Tau;
            var r = MathF.Sqrt(MathF.Max(0f, 1f - nz * nz));
            var k = new Vector3(r * MathF.Cos(phi), nz, r * MathF.Sin(phi))
                    * (BoulderConfig.BigBoulderPatchFrequency * (0.7f + 0.6f * SplitMix64.Unit(h, 2)));
            waves[i] = (k, SplitMix64.Unit(h, 3) * MathF.Tau);
        }
        return waves;
    }

    private static float Wave((Vector3 K, float Phase)[] waves, int from, Vector3 pos)
    {
        var sum = 0f;
        for (var i = from; i < from + 3; i++) sum += MathF.Sin(Vector3.Dot(waves[i].K, pos) + waves[i].Phase);
        return sum;
    }

    // A cell's block: moss on the upper side where the moss field passes, cobble where the patch field passes, with a
    // sparse speckle of cobble over the rest, else the rock
    private static ushort Material(Palette palette, (Vector3 K, float Phase)[] patch, Vector3 pos, Vector3 local,
        int x, int y, int z)
    {
        if (palette.Moss != 0
            && Wave(patch, 3, pos) + palette.MossBias + 1.2f * local.Y > BoulderConfig.BigBoulderMossThreshold)
            return palette.Moss;
        if (Wave(patch, 0, pos) > BoulderConfig.BigBoulderCobbleThreshold) return palette.Cobble;
        return SplitMix64.Unit(CellHash(x, y, z), 0) < 0.06f ? palette.Cobble : palette.Rock;
    }

    // A snow cap on every column top when the cluster's center wears snow
    private static void AddSnow(int x, int z, Cells cells)
    {
        var ground = HeightAt(x, z, out _, out _, out _);
        if (!SnowGenerator.HasSnow(x, z, SnowGenerator.ColdWeightAt(x, z, ground))) return;
        foreach (var ((tx, tz), top) in cells.Tops)
            cells.Map.TryAdd((tx, top + 1, tz), (TerrainGenerator.SnowBlock, true));
    }

    // The flat cell lists and the kept-clear mask round every column a rock shows in
    private static BoulderSite ToSite(int centerX, int centerZ, Cells cells)
    {
        var count = cells.Map.Count;
        var xs = new int[count];
        var ys = new int[count];
        var zs = new int[count];
        var blocks = new ushort[count];
        var above = new bool[count];
        var i = 0;
        foreach (var ((x, y, z), (block, isAbove)) in cells.Map)
        {
            xs[i] = x;
            ys[i] = y;
            zs[i] = z;
            blocks[i] = block;
            above[i] = isAbove;
            i++;
        }

        const int clearance = BoulderConfig.BigBoulderClearance;
        var keepReach = MaxReach + clearance;
        var keepSize = 2 * keepReach + 1;
        int keepX0 = centerX - keepReach, keepZ0 = centerZ - keepReach;
        var keep = new bool[keepSize * keepSize];
        foreach (var (tx, tz) in cells.Tops.Keys)
            for (var dx = -clearance; dx <= clearance; dx++)
            for (var dz = -clearance; dz <= clearance; dz++)
            {
                if (dx * dx + dz * dz > clearance * clearance) continue;
                int ix = tx + dx - keepX0, iz = tz + dz - keepZ0;
                if ((uint)ix < (uint)keepSize && (uint)iz < (uint)keepSize) keep[ix * keepSize + iz] = true;
            }
        return new BoulderSite(xs, ys, zs, blocks, above, keepX0, keepZ0, keepSize, keep);
    }

    private static int HeightAt(int x, int z, out int level, out int bed, out bool lava)
    {
        var column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
        level = column.WaterLevel[i];
        bed = column.Bed[i];
        lava = column.LavaPool[i] || column.OilPool[i];
        return column.Heights[i];
    }

    // A cell's jitter of the inside test (see BigBoulderRoughness)
    private static float Roughness(int x, int y, int z) =>
        (SplitMix64.Unit(CellHash(x, y, z), 1) * 2f - 1f) * BoulderConfig.BigBoulderRoughness;

    private static ulong CellHash(int x, int y, int z) =>
        SplitMix64.Mix(SplitMix64.Hash(x, z, WorldGenerationConfig.Seed ^ CellSalt) + (ulong)(uint)y * 0x9E3779B97F4A7C15UL);
}
