using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.LeaningRocks;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.LeaningRocks;

/// <summary>The giant leaning rocks (<see cref="LeaningRockSites"/>, <see cref="LeaningRock"/>,
/// <see cref="LeaningRockColumns"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LeaningRockTests : IDisposable
{
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public LeaningRockTests()
    {
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void ARockStandsWholeAcrossChunkSidesAndNothingOfItHangsLoose()
    {
        var sites = Sites().Take(4).ToList();
        Assert.NotEmpty(sites);
        foreach (var site in sites)
        {
            // Every cell the finished chunk columns hold over their ground, against what the site itself says
            var columns = new Dictionary<(int, int), ColumnData>();
            var cells = new HashSet<(int X, int Y, int Z)>();
            var open = new Queue<(int X, int Y, int Z)>();
            // Only the rocks' own boxes are free of other landforms, not the corners between a pair
            foreach (var (x, z) in site.Rocks.SelectMany(r => Cells(r.Box)).Distinct())
            {
                var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
                if (!columns.TryGetValue(key, out var column))
                    columns[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
                var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
                var banded = column.Funky is { } funky && funky.Solid[i] != UInt128.Zero;
                var ground = banded ? column.Funky!.Base[i] : column.Heights[i];
                var bits = site.Bits(x, z, ground);
                Assert.Equal(bits, banded ? column.Funky!.Solid[i] & ~UInt128.One : UInt128.Zero);
                for (var k = 1; k < 128; k++)
                {
                    if ((bits & (UInt128.One << k)) == UInt128.Zero) continue;
                    cells.Add((x, ground + k, z));
                    if (k == 1) open.Enqueue((x, ground + k, z));
                }
            }
            Assert.NotEmpty(cells);

            foreach (var foot in open) cells.Remove(foot);
            while (open.TryDequeue(out var c))
                foreach (var next in (ReadOnlySpan<(int, int, int)>)
                         [(c.X + 1, c.Y, c.Z), (c.X - 1, c.Y, c.Z), (c.X, c.Y + 1, c.Z), (c.X, c.Y - 1, c.Z),
                             (c.X, c.Y, c.Z + 1), (c.X, c.Y, c.Z - 1)])
                    if (cells.Remove(next)) open.Enqueue(next);
            Assert.Empty(cells);
        }
    }

    private static IEnumerable<(int X, int Z)> Cells((int MinX, int MinZ, int MaxX, int MaxZ) box) =>
        from x in Enumerable.Range(box.MinX, box.MaxX - box.MinX + 1)
        from z in Enumerable.Range(box.MinZ, box.MaxZ - box.MinZ + 1)
        select (x, z);

    [Fact]
    public void TheBackClimbsToTheTipInSingleBlockSteps()
    {
        var rocks = Sites().Take(12).SelectMany(s => s.Rocks).ToList();
        Assert.NotEmpty(rocks);
        foreach (var rock in rocks)
        {
            // Every column reachable from the ground beside the rock by steps of at most one block up
            var (minX, minZ, maxX, maxZ) = rock.Box;
            int HeightAt(int x, int z) => rock.BaseY + 127 - (int)UInt128.LeadingZeroCount(rock.Bits(x, z, rock.BaseY) | UInt128.One);
            var seen = new HashSet<(int X, int Z)> { (minX - 1, minZ - 1) };
            var open = new Queue<(int X, int Z)>(seen);
            var highest = rock.BaseY;
            while (open.TryDequeue(out var at))
            {
                var here = HeightAt(at.X, at.Z);
                highest = Math.Max(highest, here);
                foreach (var next in (ReadOnlySpan<(int X, int Z)>)
                         [(at.X + 1, at.Z), (at.X - 1, at.Z), (at.X, at.Z + 1), (at.X, at.Z - 1)])
                    if (next.X >= minX - 1 && next.X <= maxX + 1 && next.Z >= minZ - 1 && next.Z <= maxZ + 1
                        && HeightAt(next.X, next.Z) <= here + 1 && seen.Add(next)) open.Enqueue(next);
            }
            Assert.True(highest >= rock.Top - 3, $"the climb ends at {highest} under a tip at {rock.Top}");
        }
    }

    private static IEnumerable<LeaningRockSite> Sites()
    {
        for (var gx = -14; gx < 14; gx++)
        for (var gz = -14; gz < 14; gz++)
            if (LeaningRockSites.SiteAt(gx, gz) is { } site) yield return site;
    }
}
