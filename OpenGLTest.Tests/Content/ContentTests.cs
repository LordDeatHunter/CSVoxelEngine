using System;
using System.Linq;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

public sealed class ContentTests
{
    public ContentTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryBlockAndItemIdIsUniqueAndIndexesTheTables()
    {
        var ids = BlockType.Types.Keys
            .Concat(ItemRegistry.All.Where(i => i is not BlockItem).Select(i => i.Id))
            .ToArray();
        Assert.NotEmpty(ids);
        Assert.Equal(ids.Length, ids.Distinct().Count());
        Assert.All(ids, id => Assert.NotEqual(BlockType.Air, id));

        // Blocks and items share one dense id space after air, and every table is sized to exactly it
        Assert.Equal(ids.Length + 1, BlockTables.IdCount);
        Assert.All(ids, id => Assert.True(BlockTables.IsAssignedId(id), $"id {id} is outside the tables"));
        foreach (var (id, type) in BlockType.Types)
            Assert.Same(type, BlockType.ById[id]);
    }
}
