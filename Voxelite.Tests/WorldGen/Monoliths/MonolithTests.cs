using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Monoliths;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.WorldGen.Monoliths;

/// <summary>The rock monoliths (<see cref="MonolithSites"/>, <see cref="Monolith"/>, <see
/// cref="MonolithColumns"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class MonolithTests : IDisposable
{
    private const int Seed = 1337;
    // The square of blocks the survey reads round the origin
    private const int Half = 6144;

    private readonly ITestOutputHelper _output;
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public MonolithTests(ITestOutputHelper output)
    {
        _output = output;
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(Seed, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void FormsMeetAcrossChunkSidesWithoutASeam()
    {
        // No cleanup runs, so on a chunk side every cell of every monolith over its column's band base is solid,
        // whichever chunk column holds it
        var columns = new Columns();
        var checkedCells = 0;
        foreach (var group in Groups().Take(6))
        foreach (var form in group.Forms)
        {
            var (minX, minZ, maxX, maxZ) = form.Box;
            for (var x = minX; x <= maxX; x++)
            for (var z = minZ; z <= maxZ; z++)
            {
                if ((x & Chunk.SizeMask) is not (0 or Chunk.SizeMask) && (z & Chunk.SizeMask) is not (0 or Chunk.SizeMask))
                    continue;
                var (column, i) = columns.At(x, z);
                var bandBase = column.Funky is { } f && f.Solid[i] != UInt128.Zero ? f.Base[i] : column.Heights[i];
                var bits = form.Bits(x, z, bandBase);
                for (var k = 1; k < 128; k++)
                {
                    if ((bits & (UInt128.One << k)) == UInt128.Zero) continue;
                    checkedCells++;
                    Assert.True(column.IsFilledSolid(i, bandBase + k), $"cell ({x},{bandBase + k},{z}) is missing at a chunk side");
                }
            }
        }
        Assert.True(checkedCells > 0, "no monolith crosses a chunk side in the survey");
    }

    private static List<MonolithGroup> Groups() =>
        Cells(MonolithConfig.CellBlocks).Select(c => MonolithSites.GroupAt(c.X, c.Z)).OfType<MonolithGroup>().ToList();

    private static IEnumerable<(int X, int Z)> Cells(int size)
    {
        var n = Half / size;
        for (var gx = -n; gx < n; gx++)
        for (var gz = -n; gz < n; gz++)
            yield return (gx, gz);
    }

    /// <summary>Computed chunk columns of the current seed on demand.</summary>
    private sealed class Columns
    {
        private readonly Dictionary<(int, int), ColumnData> _byChunk = new();

        internal (ColumnData Column, int Index) At(int x, int z)
        {
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!_byChunk.TryGetValue(key, out var column)) _byChunk[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            return (column, ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask));
        }
    }
}
