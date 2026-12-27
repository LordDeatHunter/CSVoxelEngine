using System.Numerics;
using VoxelEngine.Simulation.Weathering;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Weathering;

/// <summary>Where falling weather lands (<see cref="ColumnTops"/>): on the ground under the clouds, cloud or none over it,
/// and nowhere on a column that stands into them.</summary>
public sealed class ColumnTopsTests
{
    private const int CloudY = WorldGenerationConfig.CloudSlabBottomY;

    private readonly ChunkManager _chunks = new(null!);
    private readonly ushort _stone;

    public ColumnTopsTests()
    {
        TestContent.EnsureLoaded();
        _stone = ContentRegistry.RequireBlock("stone").Id;
        for (var cy = 0; cy <= CloudY >> Chunk.SizeShift; cy++)
            _chunks.Chunks[new Vector3(0, cy, 0)] = new Chunk(null!, new Vector3(0, cy, 0), generateBlockData: false)
            {
                IsBlockDataReady = true,
            };
    }

    private void Fill(int x, int bottomY, int topY, ushort id)
    {
        for (var y = bottomY; y <= topY; y++)
            _chunks.Chunks[new Vector3(0, y >> Chunk.SizeShift, 0)].SetBlockRaw(x, y & Chunk.SizeMask, 0, id, 0);
    }

    private bool TryFind(int x, out int y) => ColumnTops.TryFind(_chunks, x, 0, 4, 8, out y, out _, out _);

    [Fact]
    public void WeatherLandsOnTheGroundWhetherOrNotACloudIsOverIt()
    {
        Fill(1, 0, 40, _stone);
        Fill(2, 0, 41, _stone);
        Fill(2, CloudY, CloudY + 1, ContentRegistry.RequireBlock("cloud_block").Id);

        Assert.True(TryFind(1, out var open));
        Assert.Equal(40, open);
        Assert.True(TryFind(2, out var clouded));
        Assert.Equal(41, clouded);
    }

    [Fact]
    public void NoWeatherLandsOnAMountainThatStandsIntoTheClouds()
    {
        Fill(1, 0, CloudY + 3, _stone);
        // A roof in the clouds covers the hollow under it too
        Fill(2, 0, 60, _stone);
        Fill(2, CloudY + 2, CloudY + 3, _stone);

        Assert.False(TryFind(1, out _));
        Assert.False(TryFind(2, out _));
    }
}
