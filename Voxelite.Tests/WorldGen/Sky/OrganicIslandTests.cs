using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Sky;
using VoxelEngine.WorldGen.Sky.Islands;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Sky;

/// <summary>The organic islands of a Dynamic world.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class OrganicIslandTests
{
    public OrganicIslandTests() => TestContent.EnsureLoaded();

    private static readonly int[] Seeds = [WorldSeed.Default, WorldSeed.Default + 7];

    private static void ForEachSeed(Action<List<SkyIsland>> body, int reach = 450)
    {
        try
        {
            foreach (var seed in Seeds)
            {
                WorldSeed.Apply(seed, WorldGenProfile.Dynamic);
                var islands = new List<SkyIsland>();
                SkyIslands.CollectIslands(-reach, -reach, reach, reach, islands);
                islands.RemoveAll(i => i.Plan is null);
                body(islands);
            }
        }
        finally
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
    }

    [Fact]
    public void NoWaterStandsBesideOrOverOpenAir() => ForEachSeed(islands =>
    {
        var wet = 0;
        foreach (var island in islands)
        {
            var body = island.Plan!.Body;
            // The stream of an island that spills is a fluid that never moves, and leaves the land on purpose
            var stream = (body.Spill?.Stream ?? []).Select(c => (c.X, c.Z)).ToHashSet();
            for (var x = body.MinX; x <= body.MaxX; x++)
            for (var z = body.MinZ; z <= body.MaxZ; z++)
                foreach (ref readonly var span in body.At(x, z))
                {
                    if (span.Water == span.Top || stream.Contains((x, z))) continue;
                    wet++;
                    foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                        for (var y = span.Top + 1; y <= span.Water; y++)
                            Assert.True(Holds(body.At(x + dx, z + dz), y), $"water at {x},{y},{z} runs out");
                }
        }

        Assert.True(wet > 0, "no island holds water");
    }, reach: 900);

    private static bool Holds(ReadOnlySpan<SkySpan> column, int y)
    {
        foreach (ref readonly var span in column)
            if (y >= span.Bottom && y <= span.Water) return true;
        return false;
    }

    [Fact]
    public void AnIslandIsTheSameWhicheverIsAskedFirst()
    {
        var first = new List<int>();
        ForEachSeed(islands => first.AddRange(islands.Select(Print)), reach: 200);
        var second = new List<int>();
        ForEachSeed(islands =>
        {
            // From the far end back, after another part of the sky was asked
            SkyIslands.CollectIslands(700, 700, 900, 900, new List<SkyIsland>());
            second.AddRange(islands.AsEnumerable().Reverse().Select(Print).Reverse());
        }, reach: 200);
        Assert.Equal(first, second);
    }

    private static int Print(SkyIsland island)
    {
        var hash = new HashCode();
        var body = island.Plan!.Body;
        for (var x = body.MinX; x <= body.MaxX; x++)
        for (var z = body.MinZ; z <= body.MaxZ; z++)
            foreach (ref readonly var span in body.At(x, z)) hash.Add((x, z, span));
        return hash.ToHashCode();
    }
}
