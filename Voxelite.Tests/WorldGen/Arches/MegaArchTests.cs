using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Arches;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Arches;

/// <summary>The mega arches (<see cref="MegaArchSites"/>, <see cref="MegaArchColumns"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MegaArchTests : IDisposable
{
    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    private const int ScanCells = 24;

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
