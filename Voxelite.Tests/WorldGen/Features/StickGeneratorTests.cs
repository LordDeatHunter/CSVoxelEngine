using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Features;
using Xunit;

namespace VoxelEngine.Tests.WorldGen.Features;

/// <summary>The sticks worldgen lays on the ground.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class StickGeneratorTests : IDisposable
{
    public StickGeneratorTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default, WorldGenProfile.Dynamic);
    }

    public void Dispose() => WorldSeed.Apply(WorldSeed.Default);

    /// <summary>Every generated stick pile of the 5x5 chunk columns round a wooded forest column, with the ground
    /// under it and its state.</summary>
    private static List<(int X, int Y, int Z, ushort Ground, byte State)> ForestPiles(bool reverse = false)
    {
        var (cx, cz) = TreeWorldgenFixture.FindForestTreeColumn();
        var cells = TreeWorldgenFixture.Generate(cx, cz, reverse, radius: 2);
        return cells.Where(c => c.Value.Block == StickGenerator.PileBlock)
            .Select(c => (c.Key.X, c.Key.Y, c.Key.Z, cells[(c.Key.X, c.Key.Y - 1, c.Key.Z)].Block, c.Value.State))
            .OrderBy(p => p.X).ThenBy(p => p.Z).ThenBy(p => p.Y)
            .ToList();
    }

    [Fact]
    public void TheScatterIsTheSameWhicheverOrderTheChunksGenerateIn()
    {
        var forward = ForestPiles();
        Assert.NotEmpty(forward);
        Assert.Equal(forward, ForestPiles(reverse: true));
    }
}
