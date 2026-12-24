using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.WorldGen;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen;

/// <summary>Actual generated canyon material controls for Dynamic strata. The tests look for a bare arid wall near
/// where the terrain once had one instead of pinning a coordinate, so they survive the terrain moving.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class S2MaterialsTests(ITestOutputHelper output)
{
    private const int SearchCenterX = -4000;
    private const int SearchCenterZ = 5000;
    private const int SearchSteps = 40;
    private const int WallFloorY = 80;

    private static ushort Ochre => ContentRegistry.RequireBlock("ochre_clay").Id;

    private static int LocalIndex(int x, int z) => ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);

    /// <summary>Whether (<paramref name="x"/>, <paramref name="z"/>) is a tall bare arid column the strata own.</summary>
    private static bool IsBareWall(int x, int z, out ColumnData column, out int local)
    {
        column = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift);
        local = LocalIndex(x, z);
        return column.Heights[local] > WallFloorY && TerrainStrata.OwnsColumn(column, local, x, z);
    }

    private static Chunk Generate(int x, int chunkY, int z)
    {
        var chunk = new Chunk(null!, new Vector3(x >> Chunk.SizeShift, chunkY, z >> Chunk.SizeShift),
            generateBlockData: false);
        ChunkTerrainFill.GenerateBlockData(chunk);
        return chunk;
    }

    /// <summary>The column's cells from <paramref name="bottomY"/> up to its top, bottom first.</summary>
    private static ushort[] Cells(int x, int z, int bottomY, ref int probes, ref int chunks)
    {
        var top = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[LocalIndex(x, z)];
        probes++;
        var cells = new List<ushort>();
        for (var chunkY = bottomY >> Chunk.SizeShift; chunkY <= top >> Chunk.SizeShift; chunkY++)
        {
            var chunk = Generate(x, chunkY, z);
            chunks++;
            for (var y = Math.Max(bottomY, chunkY << Chunk.SizeShift); y <= Math.Min(top, (chunkY << Chunk.SizeShift) + Chunk.SizeMask); y++)
            {
                probes++;
                cells.Add(chunk.Storage.Get(Chunk.Idx(x & Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)));
            }
        }
        return [.. cells];
    }

    /// <summary>The first bare arid wall column, searching outward from the old pinned spot, whose bands include ochre.</summary>
    private static (int X, int Z, ColumnData Column, int Local, HashSet<ushort> Ids) FindBandedWall(ref int probes, ref int chunks)
    {
        for (var ring = 0; ring <= SearchSteps; ring++)
        for (var dx = -ring; dx <= ring; dx++)
        for (var dz = -ring; dz <= ring; dz++)
        {
            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
            var x = SearchCenterX + dx * Chunk.Size + 5;
            var z = SearchCenterZ + dz * Chunk.Size + 5;
            probes++;
            if (!IsBareWall(x, z, out var column, out var local)) continue;
            var ids = new HashSet<ushort>(Cells(x, z, WallFloorY, ref probes, ref chunks));
            if (ids.Contains(Ochre)) return (x, z, column, local, ids);
        }
        throw new InvalidOperationException("no bare arid wall with ochre bands near the search center");
    }

    [Fact]
    public void RealBareAridCanyonExposesSedimentaryBand()
    {
        TestContent.EnsureLoaded();
        var probes = 0;
        var chunks = 0;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var (x, z, column, local, ids) = FindBandedWall(ref probes, ref chunks);
            output.WriteLine($"real bare arid canyon ({x},{z}) top {column.Heights[local]} IDs {string.Join(",", ids)}");
            Assert.Equal(0, column.DirtDepth[local]);
            Assert.Contains(ContentRegistry.RequireBlock("sandstone").Id, ids);
            Assert.Contains(Ochre, ids);
        }
        finally
        {
            output.WriteLine($"S2 materials direct entries={probes}, new chunks={chunks}");
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void BareWallBandsRepeatAfterProfileResetWhileLegacyAndSoilStayUnchanged()
    {
        TestContent.EnsureLoaded();
        var probes = 0;
        var chunks = 0;
        try
        {
            var newIds = new HashSet<ushort>
            {
                ContentRegistry.RequireBlock("red_sandstone").Id,
                Ochre,
            };
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            var (x, z, _, _, _) = FindBandedWall(ref probes, ref chunks);
            var first = Sample(x, z, ref probes, ref chunks);
            Assert.Contains(first, id => newIds.Contains(id));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Legacy);
            var old = Sample(x, z, ref probes, ref chunks);
            Assert.DoesNotContain(old, id => newIds.Contains(id));

            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            Assert.Equal(first, Sample(x, z, ref probes, ref chunks));

            // The spawn's ordinary Forest soil is generated by the same fill path.
            var soil = Sample(0, 0, ref probes, ref chunks);
            Assert.DoesNotContain(soil, id => newIds.Contains(id));
        }
        finally
        {
            output.WriteLine($"S2 materials direct entries={probes}, new chunks={chunks}");
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    /// <summary>The cells of the column at (<paramref name="x"/>, <paramref name="z"/>) over the depth the strata reach.</summary>
    private static ushort[] Sample(int x, int z, ref int probes, ref int chunks)
    {
        var top = ColumnCache.Get(x >> Chunk.SizeShift, z >> Chunk.SizeShift).Heights[LocalIndex(x, z)];
        return Cells(x, z, top - WorldGenerationConfig.StrataMaxDepth, ref probes, ref chunks);
    }

    [Fact]
    public void RealBandsContinueAcrossNegativeChunkBoundary()
    {
        TestContent.EnsureLoaded();
        var probes = 0;
        var chunks = 0;
        try
        {
            WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
            // Two bare walls side by side across a chunk seam at negative X, each banded with ochre
            for (var ring = 0; ring <= SearchSteps; ring++)
            for (var dx = -ring; dx <= ring; dx++)
            for (var dz = -ring; dz <= ring; dz++)
            {
                if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != ring) continue;
                var right = SearchCenterX + dx * Chunk.Size - (SearchCenterX & Chunk.SizeMask);
                var z = SearchCenterZ + dz * Chunk.Size + 5;
                probes += 2;
                if (!IsBareWall(right - 1, z, out var leftColumn, out var leftLocal)
                    || !IsBareWall(right, z, out var rightColumn, out var rightLocal)) continue;

                var top = Math.Min(leftColumn.Heights[leftLocal], rightColumn.Heights[rightLocal]);
                var shared = 0;
                for (var chunkY = WallFloorY >> Chunk.SizeShift; chunkY <= top >> Chunk.SizeShift; chunkY++)
                {
                    var left = Generate(right - 1, chunkY, z);
                    var rightChunk = Generate(right, chunkY, z);
                    chunks += 2;
                    for (var y = Math.Max(WallFloorY, chunkY << Chunk.SizeShift); y < Math.Min(top, (chunkY << Chunk.SizeShift) + Chunk.Size); y++)
                    {
                        probes++;
                        if (left.Storage.Get(Chunk.Idx(Chunk.SizeMask, y & Chunk.SizeMask, z & Chunk.SizeMask)) == Ochre
                            && rightChunk.Storage.Get(Chunk.Idx(0, y & Chunk.SizeMask, z & Chunk.SizeMask)) == Ochre)
                            shared++;
                    }
                }
                if (shared == 0) continue;
                output.WriteLine($"negative-X seam at x={right}, z={z}: common ochre wall cells={shared}");
                return;
            }
            Assert.Fail("no chunk seam at negative X has a banded bare wall on both sides sharing an ochre cell");
        }
        finally
        {
            output.WriteLine($"S2 materials direct entries={probes}, new chunks={chunks}");
            WorldSeed.Apply(WorldSeed.Default);
        }
    }
}
