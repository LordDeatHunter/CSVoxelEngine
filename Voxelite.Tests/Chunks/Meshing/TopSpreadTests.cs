using VoxelEngine.Chunks.Meshing;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Definitions;
using Xunit;

namespace VoxelEngine.Tests.Chunks.Meshing;

/// <summary>Which of two blocks side by side lies on the other: each side of a border works it out alone, in its own chunk.</summary>
public sealed class TopSpreadTests
{
    private const int Padded = Chunk.Size + 2;
    private const int Here = 8 * Padded * Padded + 8 * Padded + 8;

    public TopSpreadTests() => TestContent.EnsureLoaded();

    // Whether the block takes the other's spread, which stands one cell toward +X or -X of it
    private static bool Takes(BlockType type, BlockType other, int side, (int X, int Y, int Z) world)
    {
        var padded = new ushort[Padded * Padded * Padded];
        padded[Here] = type.Id;
        padded[Here + side * Padded * Padded] = other.Id;
        return TopSpread.Takes(type, TopSpread.Up, padded, Here, world);
    }

    [Fact]
    public void ExactlyOneOfTwoEqualBlocksLiesOnTheOtherAndThePositionPicksWhich()
    {
        var a = ContentRegistry.RequireBlock("cobbled_sandstone");
        var b = ContentRegistry.RequireBlock("cobbled_basalt");
        Assert.Equal(a.SpreadRank, b.SpreadRank);
        var taken = 0;
        for (var x = -20; x < 20; x++)
        for (var z = -20; z < 20; z++)
        {
            var aTakes = Takes(a, b, 1, (x, 5, z));
            Assert.NotEqual(aTakes, Takes(b, a, -1, (x + 1, 5, z)));
            Assert.False(Takes(a, a, 1, (x, 5, z)));
            if (aTakes) taken++;
        }
        Assert.InRange(taken, 400, 1200); // of 1600: neither block always wins
    }

    [Fact]
    public void ARawStoneLiesOnOresButNotOnSoil()
    {
        var stone = ContentRegistry.RequireBlock("stone");
        Assert.True(Takes(ContentRegistry.RequireBlock("coal_ore"), stone, 1, (0, 5, 0)));
        Assert.False(Takes(ContentRegistry.RequireBlock("dirt"), stone, 1, (0, 5, 0)));
    }

    [Fact]
    public void AListNarrowsWhatABlockLiesOnAndTwoListsAreIgnored()
    {
        var (ore, dirt) = (ContentRegistry.RequireBlock("coal_ore").Id, ContentRegistry.RequireBlock("dirt").Id);
        var never = SpreadTargets.Resolve("test", new BlockDefinition { SpreadBlacklist = ["#ore"] })!;
        Assert.False(never[ore]);
        Assert.True(never[dirt]);
        Assert.Null(SpreadTargets.Resolve("test", new BlockDefinition { SpreadWhitelist = ["dirt"], SpreadBlacklist = ["#ore"] }));
    }
}
