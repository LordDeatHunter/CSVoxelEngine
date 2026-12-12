using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Arches;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Arches;

/// <summary>
/// The mega arches (<see cref="MegaArchSites"/>, <see cref="MegaArchColumns"/>): a size spectrum from small to huge,
/// small ones far more common, standing in water and on land; the roof always rests on its pillars, the arches stay
/// open (at the waterline on water), no carver opens the rock, every cell is folded in from every chunk the same way,
/// and all of it is a function of the seed.
/// </summary>
[Collection("Worldgen seed")]
public sealed class MegaArchTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 24;

    [Fact]
    public void SizesSpanTheSpectrumAndLargeOnesAreRarer()
    {
        var arches = Arches();
        int small = arches.Count(a => a.Size < 1f / 3f), medium = arches.Count(a => a.Size is >= 1f / 3f and < 2f / 3f);
        var large = arches.Count(a => a.Size >= 2f / 3f);
        Assert.True(large > 0, "no large arch");
        Assert.True(small > medium && medium > large, $"small {small}, medium {medium}, large {large}");
        // A larger arch is longer and taller over its floor
        var smallest = arches.MinBy(a => a.Size)!;
        var largest = arches.MaxBy(a => a.Size)!;
        Assert.True(Length(largest) > Length(smallest));
        Assert.True(largest.Top - largest.FloorY > smallest.Top - smallest.FloorY);
        Assert.Contains(arches, a => a.Wet);
        Assert.Contains(arches, a => !a.Wet);
    }

    [Fact]
    public void ArchesStandInWaterOrGrasslandAwayFromSpawn()
    {
        foreach (var arch in Arches())
        {
            var r = MegaArchConfig.SpawnClearRadius;
            Assert.True(arch.CenterX * arch.CenterX + arch.CenterZ * arch.CenterZ >= r * r);
            if (arch.Wet) continue;
            Assert.True(TerrainGenerator.BiomeAt(arch.CenterX, arch.CenterZ) is Biome.Forest or Biome.Steppe
                or Biome.Savanna or Biome.Taiga, $"land arch at ({arch.CenterX}, {arch.CenterZ})");
        }
    }

    [Fact]
    public void TheRoofRestsOnItsPillars()
    {
        // Every solid cell of an arch is joined, through solid cells, to the ground under it: nothing floats
        foreach (var arch in Sample())
        {
            var columns = new Columns();
            int minY = arch.Pillars.Min(p => p.BaseY) - 2, maxY = arch.Top + 1;
            int sx = arch.MaxX - arch.MinX + 1, sz = arch.MaxZ - arch.MinZ + 1, sy = maxY - minY + 1;
            var seen = new bool[sx * sy * sz];
            int Index(int x, int y, int z) => ((y - minY) * sz + (z - arch.MinZ)) * sx + (x - arch.MinX);
            var queue = new Queue<(int, int, int)>();
            for (var x = arch.MinX; x <= arch.MaxX; x++)
            for (var z = arch.MinZ; z <= arch.MaxZ; z++)
            {
                if (!columns.Solid(x, minY, z)) continue;
                seen[Index(x, minY, z)] = true;
                queue.Enqueue((x, minY, z));
            }
            while (queue.Count > 0)
            {
                var (x, y, z) = queue.Dequeue();
                foreach (var (dx, dy, dz) in Steps)
                {
                    int nx = x + dx, ny = y + dy, nz = z + dz;
                    if (nx < arch.MinX || nx > arch.MaxX || nz < arch.MinZ || nz > arch.MaxZ || ny < minY || ny > maxY) continue;
                    var i = Index(nx, ny, nz);
                    if (seen[i] || !columns.Solid(nx, ny, nz)) continue;
                    seen[i] = true;
                    queue.Enqueue((nx, ny, nz));
                }
            }
            var roof = 0;
            for (var x = arch.MinX; x <= arch.MaxX; x++)
            for (var z = arch.MinZ; z <= arch.MaxZ; z++)
            {
                if (!arch.RoofSpan(x, z, out var under, out var top)) continue;
                for (var y = under; y <= top; y++)
                {
                    roof++;
                    Assert.True(seen[Index(x, y, z)], $"arch at ({arch.CenterX:F0}, {arch.CenterZ:F0}): roof cell ({x},{y},{z}) floats");
                }
            }
            Assert.True(roof > 0);
        }
    }

    [Fact]
    public void TheArchesStayOpenAndOnWaterOpenAtTheWaterline()
    {
        var world = new GeneratedCells();
        foreach (var arch in Sample())
        {
            var columns = new Columns();
            for (var k = 0; k < arch.Arches; k++)
            {
                var (mx, mz) = arch.ArchMid(k);
                int x = (int)MathF.Floor(mx), z = (int)MathF.Floor(mz);
                var where = $"arch at ({arch.CenterX:F0}, {arch.CenterZ:F0}) span {k}";
                // The clearance under the crown, from the water's surface or the highest ground, is open
                for (var y = arch.FloorY + 1; y <= arch.CrownY - 2; y++)
                    Assert.False(columns.Solid(x, y, z), $"{where}: ({x},{y},{z}) is solid");
                if (arch.Wet)
                    Assert.True(world.IsWater(x, arch.FloorY, z, out _), $"{where}: no water at the waterline");
                else
                    Assert.False(world.IsSolid(x, arch.FloorY + 1, z), $"{where}: ground under the arch is not open");
            }
        }
    }

    [Fact]
    public void EveryHollowUnderARoofLiesNearOpenSky()
    {
        // Skylight falls one level per step under a roof, so a hollow within maxSkySteps air steps of open sky (or of
        // open air beside the arch) keeps a skylight of at least 15 - maxSkySteps: never pitch black, even at the top
        // of a tall vault under a roof whose axis runs diagonally (six-neighbor steps)
        const int maxSkySteps = 11;
        foreach (var arch in Sample())
        {
            var columns = new Columns();
            int minX = arch.MinX - 1, maxX = arch.MaxX + 1, minZ = arch.MinZ - 1, maxZ = arch.MaxZ + 1;
            int minY = arch.FloorY + 1, maxY = arch.Top + 1;
            int sx = maxX - minX + 1, sz = maxZ - minZ + 1, sy = maxY - minY + 1;
            var steps = new int[sx * sy * sz];
            Array.Fill(steps, -1);
            int Index(int x, int y, int z) => ((y - minY) * sz + (z - minZ)) * sx + (x - minX);
            var queue = new Queue<(int, int, int)>();
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                var edge = x == minX || x == maxX || z == minZ || z == maxZ;
                for (var y = minY; y <= maxY; y++)
                {
                    if (columns.Solid(x, y, z) || (!edge && y <= columns.Height(x, z))) continue;
                    steps[Index(x, y, z)] = 0;
                    queue.Enqueue((x, y, z));
                }
            }
            while (queue.Count > 0)
            {
                var (x, y, z) = queue.Dequeue();
                var next = steps[Index(x, y, z)] + 1;
                foreach (var (dx, dy, dz) in Steps)
                {
                    int nx = x + dx, ny = y + dy, nz = z + dz;
                    if (nx < minX || nx > maxX || nz < minZ || nz > maxZ || ny < minY || ny > maxY) continue;
                    var i = Index(nx, ny, nz);
                    if (steps[i] >= 0 || columns.Solid(nx, ny, nz)) continue;
                    steps[i] = next;
                    queue.Enqueue((nx, ny, nz));
                }
            }
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            for (var y = Math.Max(minY, columns.Ground(x, z) + 1); y <= Math.Min(maxY, columns.Height(x, z)); y++)
            {
                if (columns.Solid(x, y, z)) continue;
                var s = steps[Index(x, y, z)];
                Assert.True(s >= 0 && s <= maxSkySteps,
                    $"arch at ({arch.CenterX:F0}, {arch.CenterZ:F0}): hollow ({x},{y},{z}) is {s} steps from the sky");
            }
        }
    }

    [Fact]
    public void NoCarverOrPocketOpensThePillars()
    {
        // The carvers measure depth from the ground an arch stands on, not from its roof, so its rock is whole
        var arch = Arches().Where(a => a.Wet).OrderBy(a => Math.Abs(a.Size - 0.45f)).First();
        var world = new GeneratedCells();
        var columns = new Columns();
        var checkedCells = 0;
        foreach (var pillar in arch.Pillars)
        {
            var (minX, minZ, maxX, maxZ) = pillar.Box;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            for (var y = columns.Ground(x, z) + 1; y <= pillar.Top; y++)
            {
                if (!pillar.Contains(x, y, z)) continue;
                checkedCells++;
                var id = world.Cell(x, y, z).Id;
                // Solid all the way down; over the water no loose pocket of sand or gravel hangs in it (under the
                // water the sea floor's own sediment may cover a skirt's foot)
                var loose = id == TerrainGenerator.SandBlock || id == TerrainGenerator.GravelBlock;
                Assert.True(world.IsSolid(x, y, z) && !(loose && y > arch.FloorY),
                    $"pillar cell ({x},{y},{z}) of the arch at ({arch.CenterX:F0}, {arch.CenterZ:F0}) is {BlockType.ById[id]?.Name}");
            }
        }
        Assert.True(checkedCells > 0);
    }

    [Fact]
    public void EveryChunkHoldsTheArchesWholeSoNeighborsMeetWithoutASeam()
    {
        // No cleanup decides at a chunk side: every cell of an arch over a column's ground is solid in whichever chunk
        // column holds it, and the column's height is the band's real top
        var checkedCells = 0;
        foreach (var arch in Sample())
        {
            var columns = new Columns();
            for (var x = arch.MinX; x <= arch.MaxX; x++)
            for (var z = arch.MinZ; z <= arch.MaxZ; z++)
            for (var y = columns.Ground(x, z) + 1; y <= arch.Top; y++)
            {
                if (!arch.Contains(x, y, z)) continue;
                checkedCells++;
                Assert.True(columns.Solid(x, y, z), $"arch cell ({x},{y},{z}) missing");
                Assert.True(columns.Height(x, z) >= y);
            }
        }
        Assert.True(checkedCells > 0);
    }

    [Fact]
    public void ArchesAndTheirColumnsAreAFunctionOfTheSeed()
    {
        var first = Arches().Select(Signature).ToList();
        var arch = Sample()[0];
        var (cx, cz) = ((int)arch.CenterX >> Chunk.SizeShift, (int)arch.CenterZ >> Chunk.SizeShift);
        var column = TerrainGenerator.Compute(cx, cz);
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        Assert.Equal(first, Arches().Select(Signature).ToList());
        var again = TerrainGenerator.Compute(cx, cz);
        Assert.Equal(column.Heights, again.Heights);
        Assert.Equal(column.Funky!.Solid, again.Funky!.Solid);
        Assert.Equal(column.Funky.Base, again.Funky.Base);
    }

    [Fact]
    public void ALegacyWorldHasNoArches()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
        for (var gx = -ScanCells; gx < ScanCells; gx++)
        for (var gz = -ScanCells; gz < ScanCells; gz++)
            Assert.Null(MegaArchSites.ArchAt(gx, gz));
    }

    private static readonly (int, int, int)[] Steps = [(1, 0, 0), (-1, 0, 0), (0, 1, 0), (0, -1, 0), (0, 0, 1), (0, 0, -1)];

    private static float Length(MegaArch a) => MathF.Max(a.MaxX - a.MinX, a.MaxZ - a.MinZ);

    private static string Signature(MegaArch a) =>
        $"{a.CenterX},{a.CenterZ},{a.Size},{a.FloorY},{a.CrownY},{a.Top},{string.Join(";", a.Pillars)}";

    /// <summary>The accepted arches of the default Dynamic world near the origin (asserts there is at least one).</summary>
    private static List<MegaArch> Arches()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
        var arches = new List<MegaArch>();
        for (var gx = -ScanCells; gx < ScanCells; gx++)
        for (var gz = -ScanCells; gz < ScanCells; gz++)
            if (MegaArchSites.ArchAt(gx, gz) is { } arch) arches.Add(arch);
        Assert.NotEmpty(arches);
        return arches;
    }

    /// <summary>A small, a medium and the largest arch, on water and on land.</summary>
    private static List<MegaArch> Sample()
    {
        var arches = Arches();
        var sample = new List<MegaArch>();
        foreach (var wet in new[] { true, false })
        {
            var kind = arches.Where(a => a.Wet == wet).OrderBy(a => a.Size).ToList();
            if (kind.Count == 0) continue;
            sample.Add(kind[0]);
            sample.Add(kind[kind.Count / 2]);
            sample.Add(kind[^1]);
        }
        return sample.Distinct().ToList();
    }

    /// <summary>The computed columns of the current seed, read as the fill will lay them.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _cache = new();

        private (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_cache.TryGetValue(key, out var column)) _cache[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }

        internal bool Solid(int x, int y, int z)
        {
            var (column, i) = At(x, z);
            return column.IsFilledSolid(i, y);
        }

        internal int Height(int x, int z)
        {
            var (column, i) = At(x, z);
            return column.Heights[i];
        }

        /// <summary>The ground the column stands on under any band (the band's base), or its height.</summary>
        internal int Ground(int x, int z)
        {
            var (column, i) = At(x, z);
            return column.UndergroundTop(i);
        }
    }
}
