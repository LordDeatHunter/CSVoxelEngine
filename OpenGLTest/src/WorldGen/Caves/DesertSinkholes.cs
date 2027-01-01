using System;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertHollows;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Water;

namespace VoxelEngine.WorldGen.Caves;

/// <summary>
/// Desert sinkholes (Dynamic only): a near-round shaft in flat desert, its crumbly rim flaring and sloping in, its walls
/// banded in strata of sandstone, ochre clay, red sandstone and stone whose ledges step in and out, narrowing as it falls
/// <see cref="WorldFeatureConfig.DesertSinkholeMinDepth"/>..<see cref="WorldFeatureConfig.DesertSinkholeMaxDepth"/> rows
/// into a domed cavern with a rubble-strewn floor, from which a few tunnels lead off down into the rock. A green
/// malachite stain runs down one side of its lower half.
/// <para>
/// At most one per 2^<see cref="WorldFeatureConfig.DesertSinkholeCellShift"/>-block cell, decided from a pure hash of
/// (cell, seed) and kept only where the center and its rim ring are dry desert within
/// <see cref="WorldFeatureConfig.DesertSinkholeMaxStep"/> of the center's ground and clear of the
/// <see cref="FeatureExclusion"/> footprints and any oasis. <see cref="CellAt"/> is the one per-cell rule, a function of the
/// site and the cell only, so every chunk the hole crosses stamps the same cells. The wall bands replace only the
/// desert's own loose and plain rock (<see cref="IsHost"/>), so every sand cell of the shell turns to rock and no
/// gravity block is left hanging over the hole, while ores and the caves crossing it keep their cells. The far LOD and
/// the map read the real blocks, so they need no twin.
/// </para>
/// <para>
/// The heightmap follows the hole (<see cref="LowerColumns"/>, the last step of
/// <see cref="TerrainGenerator.Compute(int, int, bool)"/>): a column the hole opens to the sky drops to its first closed
/// row, so the sun seeds the shaft down to the cavern floor instead of the light dying a few blocks under the rim. The
/// verdict therefore measures the ground on <see cref="WaterfallProbe"/> columns, built without that step, and never
/// asks for a sinkhole while one is being decided.
/// </para>
/// </summary>
internal static class DesertSinkholes
{
    private const int Shift = WorldFeatureConfig.DesertSinkholeCellShift;
    private const int Salt = 0x5E85;
    private const int CellSalt = 0x5E86;
    // Rows over the center's ground the cut clears: every rim column stands within MaxStep of it
    private const int Headroom = WorldFeatureConfig.DesertSinkholeMaxStep + 1;
    // The farthest any cell of a sinkhole lies from its center: the longest tunnel and its wobble
    private const int Reach = WorldFeatureConfig.DesertSinkholeMaxTunnelLength + 6;
    // The deepest a tunnel falls under the cavern floor it leaves from
    private const int TunnelDrop = (int)(WorldFeatureConfig.DesertSinkholeMaxTunnelLength
                                         * WorldFeatureConfig.DesertSinkholeTunnelFall) + 4;

    /// <summary>What a sinkhole makes of one cell.</summary>
    internal enum Kind : byte
    {
        /// <summary>Outside the sinkhole: left as it is.</summary>
        None,
        /// <summary>Carved open.</summary>
        Air,
        /// <summary>A wall band: replaces the desert's own rock and sand (<see cref="IsHost"/>), leaves anything else.</summary>
        Wall,
        /// <summary>The mouth's rim over the cut: firms only loose ground (a falling block) into rock, so nothing hangs
        /// over the hole and the rest of the rim keeps the ground's own look.</summary>
        Firm,
        /// <summary>The cavern's floor and its rubble: always written.</summary>
        Solid,
    }

    /// <summary>One cell's verdict: its kind and, for a wall or a solid, its block.</summary>
    internal readonly record struct Cell(Kind Kind, ushort Block);

    /// <summary>One sinkhole: its center column and ground, its shaft radius, the shaft's foot (the cavern's roof), the
    /// cavern's floor row and the hash every other choice is drawn from.</summary>
    internal readonly record struct Site(int X, int Z, int Ground, float Radius, int ShaftFoot, int CavernFloor, ulong Hash)
    {
        /// <summary>The lowest row the site can write: its deepest tunnel's floor.</summary>
        internal int LowestY => CavernFloor - TunnelDrop;

        /// <summary>The highest row the site can write: the headroom over its ground.</summary>
        internal int HighestY => Ground + Headroom;

        /// <summary>The mouth's widest radius: the shaft under its full flare, ledge and outline wobble.</summary>
        internal float MouthRadius => Radius + WorldFeatureConfig.DesertSinkholeFlare + 2f;
    }

    private static readonly GenerationalCache<(int X, int Z, int Seed), Site?> Cache =
        new(WorldGenerationConfig.CellCacheCapacity, WorldGenerationConfig.CellCacheGenerations);

    private static readonly Func<(int X, int Z, int Seed), Site?> BuildFor = static key => Build(key.X, key.Z, key.Seed);

    private static readonly ushort Sandstone = TerrainGenerator.SandstoneBlock;
    private static readonly ushort CobbledSandstone = ContentRegistry.RequireBlock("cobbled_sandstone").Id;
    private static readonly ushort RedSandstone = ContentRegistry.RequireBlock("red_sandstone").Id;
    private static readonly ushort OchreClay = ContentRegistry.RequireBlock("ochre_clay").Id;
    private static readonly ushort Stone = TerrainGenerator.RockBlock;
    private static readonly ushort Stain = ContentRegistry.RequireBlock("malachite_ore").Id;
    private static readonly ushort Pebbles = ContentRegistry.RequireBlock("sandstone_pebble_pile").Id;

    /// <summary>The sinkhole cell (cellX, cellZ) holds, or null (always null outside a Dynamic world).</summary>
    internal static Site? SiteOf(int cellX, int cellZ) =>
        WorldSeed.Profile == WorldGenProfile.Dynamic && WorldFeatureConfig.DesertSinkholesEnabled
            ? Cache.GetOrAdd((cellX, cellZ, WorldGenerationConfig.Seed), BuildFor)
            : null;

    /// <summary>Whether a block is the desert's own rock or sand, which a wall band may replace.</summary>
    internal static bool IsHost(ushort id) =>
        id == TerrainGenerator.SandBlock || id == Sandstone || id == Stone || id == TerrainGenerator.GravelBlock
        || id == RedSandstone || id == OchreClay;

    /// <summary>Whether column (x, z) lies within <see cref="WorldFeatureConfig.DesertSinkholeTreeMargin"/> of a
    /// sinkhole's mouth, where no tree or cactus is planted.</summary>
    internal static bool IsNear(int x, int z)
    {
        const int reach = Reach + WorldFeatureConfig.DesertSinkholeTreeMargin;
        for (var cx = (x - reach) >> Shift; cx <= (x + reach) >> Shift; cx++)
        for (var cz = (z - reach) >> Shift; cz <= (z + reach) >> Shift; cz++)
        {
            if (SiteOf(cx, cz) is not { } site) continue;
            var r = site.MouthRadius + WorldFeatureConfig.DesertSinkholeTreeMargin;
            if ((x - site.X) * (x - site.X) + (z - site.Z) * (z - site.Z) <= r * r) return true;
        }
        return false;
    }

    /// <summary>Whether any sinkhole's box meets the inclusive world box.</summary>
    internal static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        for (var cx = (minX - Reach) >> Shift; cx <= (maxX + Reach) >> Shift; cx++)
        for (var cz = (minZ - Reach) >> Shift; cz <= (maxZ + Reach) >> Shift; cz++)
            if (SiteOf(cx, cz) is { } site && site.X + Reach >= minX && site.X - Reach <= maxX
                && site.Z + Reach >= minZ && site.Z - Reach <= maxZ) return true;
        return false;
    }

    // Whether a desert hollow swallows the sinkhole, so nothing of it is written. Only the passes that write one ask: the hollows
    // ask landforms that ask Meets
    private static bool InHollow(in Site site) =>
        DesertHollowSites.Meets(site.X - Reach, site.Z - Reach, site.X + Reach, site.Z + Reach);

    /// <summary>Every world y <see cref="Stamp"/> can write in the chunk column at (worldX0, worldZ0): the union of the
    /// bands of the sites in reach, empty when none is.</summary>
    internal static StampBand WriteBand(int worldX0, int worldZ0)
    {
        var band = new StampBand(int.MaxValue, int.MinValue);
        for (var cx = (worldX0 - Reach) >> Shift; cx <= (worldX0 + Chunk.SizeMask + Reach) >> Shift; cx++)
        for (var cz = (worldZ0 - Reach) >> Shift; cz <= (worldZ0 + Chunk.SizeMask + Reach) >> Shift; cz++)
            if (SiteOf(cx, cz) is { } site)
                band = new StampBand(Math.Min(band.Min, site.LowestY), Math.Max(band.Max, site.HighestY));
        return band;
    }

    /// <summary>Cuts every sinkhole reaching the chunk whose minimum corner is (worldX0, worldY0, worldZ0). Runs after the
    /// cave palette and the strata, so its bands keep their blocks.</summary>
    internal static void Stamp(ushort[] blocks, ref byte[]? state, int worldX0, int worldY0, int worldZ0)
    {
        for (var cx = (worldX0 - Reach) >> Shift; cx <= (worldX0 + Chunk.SizeMask + Reach) >> Shift; cx++)
        for (var cz = (worldZ0 - Reach) >> Shift; cz <= (worldZ0 + Chunk.SizeMask + Reach) >> Shift; cz++)
        {
            if (SiteOf(cx, cz) is not { } site || InHollow(site)) continue;
            var minY = Math.Max(site.LowestY, worldY0);
            var maxY = Math.Min(site.HighestY, worldY0 + Chunk.SizeMask);
            if (minY > maxY) continue;
            for (var x = Math.Max(site.X - Reach, worldX0); x <= Math.Min(site.X + Reach, worldX0 + Chunk.SizeMask); x++)
            for (var z = Math.Max(site.Z - Reach, worldZ0); z <= Math.Min(site.Z + Reach, worldZ0 + Chunk.SizeMask); z++)
            for (var y = minY; y <= maxY; y++)
            {
                var cell = CellAt(site, x, y, z);
                if (cell.Kind == Kind.None) continue;
                var index = Chunk.Idx(x - worldX0, y - worldY0, z - worldZ0);
                if (cell.Kind == Kind.Wall && !IsHost(blocks[index])
                    || cell.Kind == Kind.Firm && !BlockType.IsFalling(blocks[index])) continue;
                StructureStamper.WriteCell(blocks, ref state, index, cell.Kind == Kind.Air ? BlockType.Air : cell.Block, 0);
            }
        }
    }

    /// <summary>What <paramref name="site"/> makes of world cell (x, y, z): a function of the site and the cell only.</summary>
    internal static Cell CellAt(in Site site, int x, int y, int z)
    {
        if (y > site.HighestY || y < site.LowestY) return default;
        var dx = x - site.X;
        var dz = z - site.Z;
        if (dx * dx + dz * dz > Reach * Reach) return default;
        var d = MathF.Sqrt(dx * dx + dz * dz);
        var angle = MathF.Atan2(dz, dx);

        if (y < site.ShaftFoot && InTunnel(site, x, y, z)) return new Cell(Kind.Air, 0);

        if (y >= site.ShaftFoot)
        {
            var open = ShaftRadius(site, x, y, z, angle);
            if (d < open) return new Cell(Kind.Air, 0);
            if (d >= open + WorldFeatureConfig.DesertSinkholeShell) return default;
            if (site.Ground - y >= WorldFeatureConfig.DesertSinkholeFlareRows)
                return new Cell(Kind.Wall, WallBlock(site, x, y, z, angle));
            // The rim keeps its loose ground but where it overhangs the cut
            return d < ShaftRadius(site, x, y - 1, z, angle) ? new Cell(Kind.Firm, WallBlock(site, x, y, z, angle)) : default;
        }

        var cavern = CavernRadius(site, y, angle);
        // The floor is sealed under the whole cavern (rubble needs it), its rim walled like the rest
        if (y == site.CavernFloor - 1)
        {
            var floor = CavernRadius(site, site.CavernFloor, angle);
            if (d < floor) return new Cell(Kind.Solid, WallBlock(site, x, y, z, angle));
            return d < floor + WorldFeatureConfig.DesertSinkholeShell
                ? new Cell(Kind.Wall, WallBlock(site, x, y, z, angle))
                : default;
        }
        if (y == site.CavernFloor && d < cavern - 1f && !InTunnel(site, x, y - 1, z))
        {
            if (CellRoll(site, x, y, z, 0) < WorldFeatureConfig.DesertSinkholeRubbleShare) return new Cell(Kind.Solid, Pebbles);
        }
        if (d < cavern) return new Cell(Kind.Air, 0);
        return d < cavern + WorldFeatureConfig.DesertSinkholeShell
            ? new Cell(Kind.Wall, WallBlock(site, x, y, z, angle))
            : default;
    }

    /// <summary>Whether column (x, z) lies in a sinkhole's reach: never false for one <see cref="LowerColumns"/> would
    /// lower.</summary>
    internal static bool MayLower(int x, int z)
    {
        for (var cx = (x - Reach) >> Shift; cx <= (x + Reach) >> Shift; cx++)
        for (var cz = (z - Reach) >> Shift; cz <= (z + Reach) >> Shift; cz++)
            if (SiteOf(cx, cz) is { } site && Math.Abs(x - site.X) <= Reach && Math.Abs(z - site.Z) <= Reach) return true;
        return false;
    }

    /// <summary>
    /// Lowers every column of the chunk column (chunkX, chunkZ) that a sinkhole opens to the sky to its first row the hole
    /// leaves closed, its rubble counted open (a pebble pile stands over the ground like any pebble), so nothing the hole
    /// leaves stands above the height and the sun lights the shaft to its floor. A column whose top the hole leaves alone
    /// keeps its height.
    /// </summary>
    internal static void LowerColumns(int chunkX, int chunkZ, int[] heights)
    {
        var worldX0 = chunkX << Chunk.SizeShift;
        var worldZ0 = chunkZ << Chunk.SizeShift;
        for (var cx = (worldX0 - Reach) >> Shift; cx <= (worldX0 + Chunk.SizeMask + Reach) >> Shift; cx++)
        for (var cz = (worldZ0 - Reach) >> Shift; cz <= (worldZ0 + Chunk.SizeMask + Reach) >> Shift; cz++)
        {
            if (SiteOf(cx, cz) is not { } site || InHollow(site)) continue;
            for (var x = Math.Max(site.X - Reach, worldX0); x <= Math.Min(site.X + Reach, worldX0 + Chunk.SizeMask); x++)
            for (var z = Math.Max(site.Z - Reach, worldZ0); z <= Math.Min(site.Z + Reach, worldZ0 + Chunk.SizeMask); z++)
            {
                var i = ((x - worldX0) << Chunk.SizeShift) | (z - worldZ0);
                for (var y = Math.Min(heights[i], site.HighestY); y >= site.LowestY; y--)
                {
                    var cell = CellAt(site, x, y, z);
                    if (cell.Kind == Kind.Air || cell.Kind == Kind.Solid && cell.Block == Pebbles) continue;
                    heights[i] = Math.Min(heights[i], y);
                    break;
                }
            }
        }
    }

    /// <summary>The shaft's open radius at row y toward <paramref name="angle"/>: narrowing as it falls, its outline
    /// wobbling round the circle, each band's ledge stepping in or out, and the crumbly flare of its mouth.</summary>
    private static float ShaftRadius(in Site site, int x, int y, int z, float angle)
    {
        var below = site.Ground - y;
        var fall = Math.Clamp(below / (float)(site.Ground - site.ShaftFoot), 0f, 1f);
        var r = site.Radius * (1f - WorldFeatureConfig.DesertSinkholeNarrowing * fall)
                + Outline(site, angle, y);
        if (below >= WorldFeatureConfig.DesertSinkholeFlareRows) return r + Ledge(site, y);

        // The mouth: flaring out toward the ground and above it, every column crumbling its own way
        var flare = Math.Min(1f, (WorldFeatureConfig.DesertSinkholeFlareRows - below)
                                   / (float)WorldFeatureConfig.DesertSinkholeFlareRows);
        var crumble = SplitMix64.Unit(SplitMix64.Hash(x, z, (int)site.Hash ^ CellSalt), 0) - 0.5f;
        return r + WorldFeatureConfig.DesertSinkholeFlare * flare * flare + crumble * 1.4f * flare;
    }

    /// <summary>The cavern's open radius at row y: a dome widest at its floor, never narrower than the shaft's foot.</summary>
    private static float CavernRadius(in Site site, int y, float angle)
    {
        var h = (y - site.CavernFloor) / (float)(site.ShaftFoot - site.CavernFloor);
        var dome = (site.Radius + WorldFeatureConfig.DesertSinkholeCavernWiden) * MathF.Sqrt(Math.Max(0f, 1f - 0.85f * h * h));
        var foot = site.Radius * (1f - WorldFeatureConfig.DesertSinkholeNarrowing);
        return Math.Max(foot, dome) + 1.3f * Outline(site, angle, y);
    }

    // A gentle, slowly turning wobble of the outline round the circle, so the hole is never a perfect disc
    private static float Outline(in Site site, float angle, int y)
    {
        var p1 = SplitMix64.Unit(site.Hash, 10) * MathF.Tau;
        var p2 = SplitMix64.Unit(site.Hash, 11) * MathF.Tau;
        return 0.45f * MathF.Sin(3f * angle + p1 + y * 0.04f) + 0.3f * MathF.Sin(2f * angle + p2 - y * 0.03f);
    }

    // A strata band of DesertSinkholeBandRows rows (offset per site), counted from the ground down
    private static int BandOf(in Site site, int y) =>
        MathUtils.FloorDiv(y + (int)(SplitMix64.Unit(site.Hash, 12) * 8f), WorldFeatureConfig.DesertSinkholeBandRows);

    // How far a band's face steps out (positive, a recess) or in (a ledge) from the shaft's line
    private static float Ledge(in Site site, int y)
    {
        var roll = SplitMix64.Unit(SplitMix64.Hash(BandOf(site, y), 0, (int)site.Hash ^ Salt), 0);
        return roll switch
        {
            < 0.25f => -0.4f * WorldFeatureConfig.DesertSinkholeLedge,
            < 0.55f => 0f,
            < 0.8f => 0.5f * WorldFeatureConfig.DesertSinkholeLedge,
            _ => WorldFeatureConfig.DesertSinkholeLedge,
        };
    }

    /// <summary>The wall's block at a cell: the green stain low on one side, crumbly sandstone round the mouth, else the
    /// cell's strata band, stonier the deeper it lies.</summary>
    private static ushort WallBlock(in Site site, int x, int y, int z, float angle)
    {
        var below = site.Ground - y;
        var fall = Math.Clamp(below / (float)(site.Ground - site.CavernFloor), 0f, 1f);
        var roll = CellRoll(site, x, y, z, 1);
        if (fall >= WorldFeatureConfig.DesertSinkholeStainFrom && y >= site.ShaftFoot)
        {
            var stainAt = SplitMix64.Unit(site.Hash, 13) * MathF.Tau;
            var gap = MathF.Abs(MathF.IEEERemainder(angle - stainAt, MathF.Tau));
            var spread = WorldFeatureConfig.DesertSinkholeStainSpread * (0.75f + 0.25f * MathF.Sin(y * 0.7f));
            var depth = (fall - WorldFeatureConfig.DesertSinkholeStainFrom) / (1f - WorldFeatureConfig.DesertSinkholeStainFrom);
            if (gap < spread && roll < 0.35f + 0.5f * depth) return Stain;
        }
        if (below < WorldFeatureConfig.DesertSinkholeFlareRows) return roll < 0.35f ? CobbledSandstone : Sandstone;

        var band = SplitMix64.Unit(SplitMix64.Hash(BandOf(site, y), 1, (int)site.Hash ^ Salt), 0);
        var stone = 0.04f + 0.18f * fall;
        if (band < stone) return Stone;
        return ((band - stone) / (1f - stone)) switch
        {
            < 0.35f => Sandstone,
            < 0.6f => OchreClay,
            < 0.8f => RedSandstone,
            _ => CobbledSandstone,
        };
    }

    /// <summary>Whether (x, y, z) lies in one of the tunnels leaving the cavern: a tube from the cavern's middle running out
    /// and down, wandering a little sideways.</summary>
    private static bool InTunnel(in Site site, int x, int y, int z)
    {
        var count = WorldFeatureConfig.DesertSinkholeMinTunnels + (int)(SplitMix64.Unit(site.Hash, 20)
            * (WorldFeatureConfig.DesertSinkholeMaxTunnels - WorldFeatureConfig.DesertSinkholeMinTunnels + 1));
        var first = SplitMix64.Unit(site.Hash, 21) * MathF.Tau;
        var sx = site.X + 0.5f;
        var sy = site.CavernFloor + 1.5f;
        var sz = site.Z + 0.5f;
        float px = x + 0.5f, py = y + 0.5f, pz = z + 0.5f;
        for (var i = 0; i < count; i++)
        {
            // Spread round the circle, each a little off its even share
            var heading = first + i * MathF.Tau / count + (SplitMix64.Unit(site.Hash, 22 + i) - 0.5f) * 0.9f;
            var length = WorldFeatureConfig.DesertSinkholeMinTunnelLength + SplitMix64.Unit(site.Hash, 26 + i)
                * (WorldFeatureConfig.DesertSinkholeMaxTunnelLength - WorldFeatureConfig.DesertSinkholeMinTunnelLength);
            var (cos, sin) = (MathF.Cos(heading), MathF.Sin(heading));
            // Along the tunnel's heading from the cavern's middle, and across it
            var along = (px - sx) * cos + (pz - sz) * sin;
            if (along < 0f || along > length) continue;
            var across = -(px - sx) * sin + (pz - sz) * cos;
            var t = along / length;
            var wander = 2f * MathF.Sin(t * MathF.PI * 1.5f + SplitMix64.Unit(site.Hash, 30 + i) * MathF.Tau) * t;
            var cy = sy - along * WorldFeatureConfig.DesertSinkholeTunnelFall;
            var r = WorldFeatureConfig.DesertSinkholeTunnelRadius * (1f - 0.25f * t);
            var off = across - wander;
            var up = (py - cy) * 1.25f;
            if (off * off + up * up < r * r) return true;
        }
        return false;
    }

    private static float CellRoll(in Site site, int x, int y, int z, int index) =>
        SplitMix64.Unit(SplitMix64.Hash(x * 31 + y, z, (int)site.Hash ^ CellSalt), index);

    private static Site? Build(int cellX, int cellZ, int seed)
    {
        var hash = SplitMix64.Hash(cellX, cellZ, seed ^ Salt);
        if (SplitMix64.Unit(hash, 0) >= WorldFeatureConfig.DesertSinkholeChance) return null;
        var span = (ulong)((1 << Shift) - 2 * Reach);
        var x = (cellX << Shift) + Reach + (int)(SplitMix64.Mix(hash + 1) % span);
        var z = (cellZ << Shift) + Reach + (int)(SplitMix64.Mix(hash + 2) % span);
        if (TerrainGenerator.BiomeAt(x, z) != Biome.Desert) return null;
        if (FeatureExclusion.IntersectsDisc(x, z, Reach)
            || SaltFlats.Meets(x - Reach, z - Reach, x + Reach, z + Reach)) return null;
        var probe = new WaterfallProbe();
        var ground = probe.Height(x, z);
        if (!probe.IsDry(x, z)) return null;

        var radius = MathUtils.Lerp(WorldFeatureConfig.DesertSinkholeMinRadius, WorldFeatureConfig.DesertSinkholeMaxRadius,
            SplitMix64.Unit(hash, 3));
        // Flat, dry desert round the whole mouth and a little past it: the cut is taken from the center's ground
        var rim = radius + WorldFeatureConfig.DesertSinkholeFlare + 2f;
        for (var i = 0; i < 12; i++)
        {
            var angle = i * MathF.Tau / 12f;
            for (var r = rim * 0.5f; r <= rim + 3f; r += rim * 0.5f + 1.5f)
            {
                var sx = x + (int)MathF.Round(MathF.Cos(angle) * r);
                var sz = z + (int)MathF.Round(MathF.Sin(angle) * r);
                if (Math.Abs(probe.Height(sx, sz) - ground) > WorldFeatureConfig.DesertSinkholeMaxStep
                    || TerrainGenerator.BiomeAt(sx, sz) != Biome.Desert
                    || !probe.IsDry(sx, sz) || OasisGenerator.IsDisc(sx, sz))
                    return null;
            }
        }

        var depth = WorldFeatureConfig.DesertSinkholeMinDepth + (int)(SplitMix64.Unit(hash, 4)
            * (WorldFeatureConfig.DesertSinkholeMaxDepth - WorldFeatureConfig.DesertSinkholeMinDepth + 1));
        var foot = ground - depth;
        return new Site(x, z, ground, radius, foot, foot - WorldFeatureConfig.DesertSinkholeCavernRows, hash);
    }
}
