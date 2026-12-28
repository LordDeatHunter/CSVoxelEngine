using System;
using System.Collections.Generic;
using VoxelEngine.Chunks;
using VoxelEngine.Content;
using VoxelEngine.WorldGen.Anomalies;
using VoxelEngine.WorldGen.Arches;
using VoxelEngine.WorldGen.Caves;
using VoxelEngine.WorldGen.Coast;
using VoxelEngine.WorldGen.Desert;
using VoxelEngine.WorldGen.DesertRocks;
using VoxelEngine.WorldGen.Ents;
using VoxelEngine.WorldGen.Features;
using VoxelEngine.WorldGen.Features.Underground;
using VoxelEngine.WorldGen.Monoliths;
using VoxelEngine.WorldGen.Ranges;
using VoxelEngine.WorldGen.RiverCountry;
using VoxelEngine.WorldGen.Shapes;
using VoxelEngine.WorldGen.Spires;
using VoxelEngine.WorldGen.Structures;
using VoxelEngine.WorldGen.Uplands;
using VoxelEngine.WorldGen.Water;
using VoxelEngine.WorldGen.Wetlands;

namespace VoxelEngine.WorldGen.Mires;

/// <summary>
/// The natural pits: quicksand on the flat ground between the desert's dunes, deep mud in the muddy parts of the swamp and
/// the jungle and now and then in a forest. At most one <see cref="MirePit"/> per chunk column, rolled from a pure hash of
/// (column, seed) and read off that column's finished <see cref="ColumnData"/> alone (its ravines and water included), so
/// the stamp, the far LOD, the trees and <c>/locate</c> all see the same pit and none crosses a chunk border. A pit's
/// columns are dry, dead level and walled by ground at least as high on all eight sides; most of its rim is level with it.
/// It keeps off the spawn, every landmark and structure, and any cave under it, and what a carver still opens beside or
/// right under it is closed again by the stamp. It reads finished columns, so nothing a column is built from may ask it.
/// Dynamic worlds only.
/// </summary>
public static class MirePits
{
    private const int Salt = 0x3A1E;
    private const int JitterSalt = 0x3A1F;

    /// <summary>The mires' blocks.</summary>
    public static readonly ushort QuicksandBlock = ContentRegistry.RequireBlock("quicksand").Id;
    public static readonly ushort DeepMudBlock = ContentRegistry.RequireBlock("deep_mud").Id;

    // What lies at the bottom of a few pits
    private static readonly ushort UrnBlock = ContentRegistry.RequireBlock("clay_urn").Id;
    private static readonly ushort BonesBlock = ContentRegistry.RequireBlock("bone_pile").Id;

    private static readonly GenerationalCache<(int X, int Z), MirePit?> Cache =
        new(WorldGenerationConfig.ColumnCacheCapacity, WorldGenerationConfig.ColumnCacheGenerations);

    private static readonly Func<(int X, int Z), MirePit?> BuildFor = static key => Build(key.X, key.Z);

    /// <summary>Whether this world has pits: a Dynamic one with the feature switched on.</summary>
    public static bool Active => MirePitConfig.Enabled && WorldSeed.Profile == WorldGenProfile.Dynamic;

    /// <summary>Drops every cached pit (<see cref="WorldSeed.Apply(int, WorldGenProfile)"/>): they depend on the seed.</summary>
    internal static void ResetCache() => Cache.Clear();

    /// <summary>The pit of a chunk column, or null.</summary>
    public static MirePit? InColumn(int chunkX, int chunkZ) => Active ? Cache.GetOrAdd((chunkX, chunkZ), BuildFor) : null;

    /// <summary>Whether any column of the inclusive world box is a pit's: what keeps a trunk, a log, a boulder or a pillar
    /// off one.</summary>
    public static bool Meets(int minX, int minZ, int maxX, int maxZ)
    {
        if (!Active) return false;
        for (var x = minX; x <= maxX; x++)
        for (var z = minZ; z <= maxZ; z++)
            if (InColumn(x >> Chunk.SizeShift, z >> Chunk.SizeShift) is { } pit
                && pit.DepthAt(x & Chunk.SizeMask, z & Chunk.SizeMask) > 0) return true;
        return false;
    }

    /// <summary>The nearest pit of a kind round column (x, z), ring by ring of chunk columns up to <paramref name="rings"/>,
    /// or false when there is none.</summary>
    public static bool TryFindNearest(MireKind kind, int x, int z, int rings, out MirePit pit)
    {
        pit = null!;
        if (!Active) return false;
        var (cx, cz) = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        for (var ring = 0; ring <= rings; ring++)
        {
            var best = long.MaxValue;
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz += Math.Abs(dx) == ring || ring == 0 ? 1 : 2 * ring)
            {
                if (InColumn(cx + dx, cz + dz) is not { } found || found.Kind != kind) continue;
                var (awayX, awayZ) = ((long)found.X - x, (long)found.Z - z);
                if (awayX * awayX + awayZ * awayZ >= best) continue;
                best = awayX * awayX + awayZ * awayZ;
                pit = found;
            }
            if (pit != null) return true;
        }
        return false;
    }

    /// <summary>Lays the chunk's share of its column's pit: the mire down to each column's depth, and solid ground in whatever
    /// a carver opened right under it or beside it. Writes only this chunk's own cells.</summary>
    public static void Stamp(ushort[] blocks, ColumnData column, int worldX0, int worldY0, int worldZ0)
    {
        if (InColumn(worldX0 >> Chunk.SizeShift, worldZ0 >> Chunk.SizeShift) is not { } pit) return;
        var bottom = pit.Level - pit.MaxDepth - MirePitConfig.BedBlocks + 1;
        if (worldY0 > pit.Level || worldY0 + Chunk.SizeMask < bottom) return;

        var (mire, bed) = pit.Kind == MireKind.Quicksand
            ? (QuicksandBlock, TerrainGenerator.SandstoneBlock)
            : (DeepMudBlock, TerrainGenerator.SoilBlock);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var depth = pit.DepthAt(x, z);
            if (depth == 0 && !pit.IsRim(x, z)) continue;
            for (var y = Math.Max(0, bottom - worldY0); y <= Math.Min(pit.Level - worldY0, Chunk.SizeMask); y++)
            {
                var i = Chunk.Idx(x, y, z);
                if (y + worldY0 > pit.Level - depth) blocks[i] = mire;
                else if (!BlockType.IsSolid(blocks[i])) blocks[i] = bed;
            }
        }

        if (!pit.HasFind) return;
        var (fx, fz) = (pit.X & Chunk.SizeMask, pit.Z & Chunk.SizeMask);
        var floor = pit.Level - pit.DepthAt(fx, fz) + 1 - worldY0;
        if ((uint)floor < Chunk.Size)
            blocks[Chunk.Idx(fx, floor, fz)] = pit.Kind == MireKind.Quicksand ? UrnBlock : BonesBlock;
    }

    private static MirePit? Build(int chunkX, int chunkZ)
    {
        var h = SplitMix64.Hash(chunkX, chunkZ, WorldGenerationConfig.Seed ^ Salt);
        var roll = SplitMix64.Unit(h, 0);
        if (roll >= MathF.Max(MirePitConfig.QuicksandChance, MathF.Max(MirePitConfig.SwampChance, MirePitConfig.JungleChance)))
            return null;

        // The biome is a cheap read: most columns are let go before their ground is asked for
        var (x0, z0) = (chunkX << Chunk.SizeShift, chunkZ << Chunk.SizeShift);
        const int middle = Chunk.Size / 2;
        if (roll >= ChanceIn(TerrainGenerator.BiomeAt(x0 + middle, z0 + middle))) return null;
        var column = ColumnCache.Get(chunkX, chunkZ);
        for (var attempt = 0; attempt < MirePitConfig.Tries; attempt++)
            if (BuildAt(column, x0, z0, roll, SplitMix64.Mix(h + (ulong)attempt + 1)) is { } pit) return pit;
        return null;
    }

    private static float ChanceIn(Biome biome) => biome switch
    {
        Biome.Desert => MirePitConfig.QuicksandChance,
        Biome.Swamp => MirePitConfig.SwampChance,
        Biome.Jungle => MirePitConfig.JungleChance,
        Biome.Forest => MirePitConfig.ForestChance,
        _ => 0f,
    };

    private static MirePit? BuildAt(ColumnData column, int x0, int z0, float roll, ulong h)
    {
        var desert = column.Biomes[VoxelCoords.ColumnIndex(Chunk.Size / 2, Chunk.Size / 2)] == Biome.Desert;
        var radius = desert
            ? MathUtils.Lerp(MirePitConfig.QuicksandMinRadius, MirePitConfig.QuicksandMaxRadius, SplitMix64.Unit(h, 0))
            : MathUtils.Lerp(MirePitConfig.MudMinRadius, MirePitConfig.MudMaxRadius, SplitMix64.Unit(h, 0));
        // Room for the outline inside the chunk column where it can have it
        var margin = Math.Min((int)MathF.Ceiling(radius) + 1, Chunk.Size / 2 - 1);
        var room = Chunk.Size - 2 * margin;
        var (mx, mz) = (margin + (int)(SplitMix64.Unit(h, 1) * room), margin + (int)(SplitMix64.Unit(h, 2) * room));
        var middle = VoxelCoords.ColumnIndex(mx, mz);
        var level = column.Heights[middle];
        var biome = column.Biomes[middle];
        var (x, z) = (x0 + mx, z0 + mz);
        if (ChanceIn(biome) <= 0f || biome == Biome.Desert != desert || level >= TerrainGenerator.MountainRockHeight
            || !IsMuddy(biome, x, z, column.RiverGround?[middle] ?? RiverGround.None, roll)) return null;

        var depths = Patch(column, x0, z0, mx, mz, level, radius, new LobedOutline(h, 3, MirePitConfig.Lobing));
        if (depths == null || Crowded(x, z, (int)MathF.Ceiling(radius) + MirePitConfig.FeatureClearance, desert)) return null;

        var (min, max) = desert
            ? (MirePitConfig.QuicksandMinDepth, MirePitConfig.QuicksandMaxDepth)
            : (MirePitConfig.MudMinDepth, MirePitConfig.MudMaxDepth);
        var deepest = Math.Min(max, min + (int)(SplitMix64.Unit(h, 9) * (max - min + 1)));
        var reached = Deepen(depths, min, deepest);
        if (OverCave(column, depths, x0, z0, level)) return null;
        var find = reached >= max - 1 && SplitMix64.Unit(h, 10)
            < (desert ? MirePitConfig.QuicksandFindChance : MirePitConfig.MudFindChance);
        return new MirePit(desert ? MireKind.Quicksand : MireKind.DeepMud, x, z, level, depths, reached, find);
    }

    // Whether the ground there is what the biome's pits lie in: a swamp's and a jungle's mud, any other floor as it is. A mud
    // shore of the jungle's rivers takes one for fewer of the chunk column's rolls, so a river is reached on foot, and its
    // grass above none
    private static bool IsMuddy(Biome biome, int x, int z, RiverGround shore, float roll) => biome switch
    {
        Biome.Swamp => Wetland.SurfaceBlock(biome, x, z, TerrainGenerator.SurfaceBlock) == TerrainGenerator.MudBlock,
        Biome.Jungle => shore == RiverGround.None ? JungleMud.IsMud(x, z)
            : shore == RiverGround.Mud && roll < MirePitConfig.RiverShoreChance,
        _ => true,
    };

    // The columns inside the outline that can hold mire, joined to the middle one and marked 1; null when they are too few or
    // too little of their rim is level with them
    private static byte[]? Patch(ColumnData column, int x0, int z0, int mx, int mz, int level, float radius, LobedOutline outline)
    {
        var depths = new byte[Chunk.Size * Chunk.Size];
        if (!CanHold(column, mx, mz, level)) return null;
        var open = new Stack<(int X, int Z)>();
        depths[VoxelCoords.ColumnIndex(mx, mz)] = 1;
        open.Push((mx, mz));
        var count = 0;
        while (open.TryPop(out var at))
        {
            count++;
            foreach (var (x, z) in ((int, int)[])[(at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1)])
            {
                var (dx, dz) = (x - mx, z - mz);
                var edge = radius * outline.Factor(dx, dz) + MirePitConfig.RimJitter * LobedOutline.Jitter(x0 + x, z0 + z, JitterSalt);
                if (dx * dx + dz * dz > edge * edge || !CanHold(column, x, z, level)) continue;
                ref var depth = ref depths[VoxelCoords.ColumnIndex(x, z)];
                if (depth > 0) continue;
                depth = 1;
                open.Push((x, z));
            }
        }
        if (count < MirePitConfig.MinColumns) return null;

        var (rim, even) = (0, 0);
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = VoxelCoords.ColumnIndex(x, z);
            if (depths[i] > 0 || !MirePit.Touches(depths, x, z)) continue;
            rim++;
            if (column.Heights[i] == level) even++;
        }
        return even >= rim * MirePitConfig.LevelRimShare ? depths : null;
    }

    // Whether a column can hold mire: a block inside its chunk column, ordinary dry ground at the pit's level, with ground
    // at least as high on all eight sides
    private static bool CanHold(ColumnData column, int x, int z, int level)
    {
        if (x < 1 || z < 1 || x > Chunk.SizeMask - 1 || z > Chunk.SizeMask - 1) return false;
        var i = VoxelCoords.ColumnIndex(x, z);
        if (column.Heights[i] != level || column.Bed[i] != level || column.DirtDepth[i] == 0 || column.Oasis[i]
            || column.LavaPool[i] || column.OilPool[i] || column.Craggy?[i] == true
            || column.Funky != null && column.Funky.Solid[i] != UInt128.Zero) return false;
        for (var nx = x - 1; nx <= x + 1; nx++)
        for (var nz = z - 1; nz <= z + 1; nz++)
        {
            var n = VoxelCoords.ColumnIndex(nx, nz);
            if (column.Heights[n] < level || column.WaterLevel[n] > level) return false;
        }
        return true;
    }

    // Lowers the patch block by block from its edge inward, never under deepest; returns the depth it reached
    private static int Deepen(byte[] depths, int min, int deepest)
    {
        for (var i = 0; i < depths.Length; i++)
            if (depths[i] > 0) depths[i] = (byte)min;
        var reached = min;
        for (var depth = min; depth < deepest; depth++)
        {
            var lower = (byte[])depths.Clone();
            for (var x = 1; x < Chunk.SizeMask; x++)
            for (var z = 1; z < Chunk.SizeMask; z++)
            {
                var i = VoxelCoords.ColumnIndex(x, z);
                if (depths[i] != depth || depths[VoxelCoords.ColumnIndex(x + 1, z)] < depth
                    || depths[VoxelCoords.ColumnIndex(x - 1, z)] < depth || depths[VoxelCoords.ColumnIndex(x, z + 1)] < depth
                    || depths[VoxelCoords.ColumnIndex(x, z - 1)] < depth) continue;
                lower[i] = (byte)(depth + 1);
                reached = depth + 1;
            }
            lower.CopyTo(depths, 0);
        }
        return reached;
    }

    // Whether a carver opens the ground right under any of the pit's bed
    private static bool OverCave(ColumnData column, byte[] depths, int x0, int z0, int level)
    {
        for (var x = 0; x < Chunk.Size; x++)
        for (var z = 0; z < Chunk.Size; z++)
        {
            var i = VoxelCoords.ColumnIndex(x, z);
            if (depths[i] == 0) continue;
            var y = level - depths[i] - MirePitConfig.BedBlocks;
            if (WorldGenerationConfig.NoiseCavesEnabled && NoiseCaves.CarvesAt(x0 + x, y, z0 + z, column, i)) return true;
            if (WorldGenerationConfig.WormCavesEnabled && WormCarver.CarvesAt(x0 + x, y, z0 + z, column, i)) return true;
            if (SeaCliffCarver.CarvesAt(x0 + x, y, z0 + z, column, i)) return true;
        }
        return false;
    }

    // Whether the box of reach round (x, z) comes near the spawn or anything else that stands on, or opens, the ground
    private static bool Crowded(int x, int z, int reach, bool desert)
    {
        var far = (long)reach + MirePitConfig.SpawnClearance;
        if ((long)x * x + (long)z * z <= far * far) return true;
        var (minX, minZ, maxX, maxZ) = (x - reach, z - reach, x + reach, z + reach);
        if (desert && (DesertLandmarks.Crowd(x, z, reach) || OilPools.Meets(minX, minZ, maxX, maxZ)
                       || SaltFlats.Meets(minX, minZ, maxX, maxZ) || DesertSinkholes.IsNear(x, z)
                       || DesertRockSites.Meets(minX, minZ, maxX, maxZ))) return true;
        return FeatureExclusion.IntersectsDisc(x, z, reach)
               || SurfaceStructureFootprints.Meets(minX, minZ, maxX, maxZ)
               || WaterfallSites.Meets(minX, minZ, maxX, maxZ) || SpireFalls.Meets(minX, minZ, maxX, maxZ)
               || SpireSites.Meets(minX, minZ, maxX, maxZ) || MegaArchSites.Meets(minX, minZ, maxX, maxZ)
               || AnomalySites.Meets(minX, minZ, maxX, maxZ) || MonolithSites.Meets(minX, minZ, maxX, maxZ)
               || HotSpringGenerator.Meets(minX, minZ, maxX, maxZ) || RangeSites.IsRangeNear(x, z, reach)
               || HillOutcrops.IsNear(x, z) || BigBoulders.IsNear(x, z) || EntSites.IsNear(x, z)
               || CenoteGenerator.IsNear(x, z) || JungleShafts.IntersectsDisc(x, z, reach);
    }
}
