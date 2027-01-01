using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.DryTowers;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.DryTowers;

/// <summary>The dry lands' rows of rock towers (<see cref="DryTowerSites"/>, <see cref="DryTowerGroup"/>,
/// <see cref="DryTowerColumns"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class DryTowerTests : IDisposable
{
    private readonly int _previousSeed;
    private readonly WorldGenProfile _previousProfile;

    public DryTowerTests()
    {
        TestContent.EnsureLoaded();
        _previousSeed = WorldSeed.Value;
        _previousProfile = WorldSeed.Profile;
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    [Fact]
    public void TheTowersStandWholeAcrossChunkSidesAndTheSlopeLeavesOtherLandformsAlone()
    {
        var group = Groups().First();
        var columns = new Dictionary<(int, int), ColumnData>();
        var others = 0;
        for (var x = group.MinX; x <= group.MaxX; x++)
        for (var z = group.MinZ; z <= group.MaxZ; z++)
        {
            var top = group.TowerTop(x, z, out _);
            var taken = group.Room(x + 0.5f, z + 0.5f) <= 0f;
            if (top == int.MinValue && !taken) continue;
            var key = (x >> Chunk.SizeShift, z >> Chunk.SizeShift);
            if (!columns.TryGetValue(key, out var column))
                columns[key] = column = TerrainGenerator.Compute(key.Item1, key.Item2);
            var i = ((x & Chunk.SizeMask) << Chunk.SizeShift) | (z & Chunk.SizeMask);
            if (taken)
            {
                others++;
                Assert.Equal(DryTowerCell.None, column.DryTowers?.Cells[i] ?? DryTowerCell.None);
            }
            // The slope's debris may bury a tower's edge
            else Assert.True(column.Heights[i] >= top, $"({x}, {z}) ends at {column.Heights[i]} under a tower's {top}");
        }
        Assert.NotEqual(0, others);
    }

    [Fact]
    public void EveryCleftIsWideEnoughToWalkThrough()
    {
        foreach (var group in Groups().Take(2))
        {
            Assert.True(group.Towers.Length >= 2);
            // No column lies within one block of two towers, so at least three free ones part them everywhere
            var near = new HashSet<(int, int)>();
            foreach (var tower in group.Towers)
            {
                var own = new HashSet<(int, int)>();
                for (var x = tower.Box.MinX; x <= tower.Box.MaxX; x++)
                for (var z = tower.Box.MinZ; z <= tower.Box.MaxZ; z++)
                {
                    if (tower.TopAt(x, z, out _) == int.MinValue) continue;
                    for (var i = -1; i <= 1; i++)
                    for (var j = -1; j <= 1; j++) own.Add((x + i, z + j));
                }
                Assert.False(near.Overlaps(own));
                near.UnionWith(own);
            }
        }
    }

    // The cells round a stretch of dry land first
    private static IEnumerable<DryTowerGroup> Groups() =>
        from cell in (from x in Enumerable.Range(-4, 8) from z in Enumerable.Range(-4, 8) select (X: x, Z: z))
            .OrderBy(c => Math.Abs(c.X - 2) + Math.Abs(c.Z - 3))
        let site = DryTowerSites.SiteAt(cell.X, cell.Z)
        where site != null
        select site;
}
