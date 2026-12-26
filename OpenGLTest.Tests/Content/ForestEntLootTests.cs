using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Ents;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>The forest ent is fought before the tower, by a player just settling into copper: besides its own cudgel it
/// drops only what the oak it passes for gives (the log, what an axe splits it into, what its leaves drop), so no metal or
/// part of a later stage comes early.</summary>
public sealed class ForestEntLootTests
{
    public ForestEntLootTests() => TestContent.EnsureLoaded();

    [Fact]
    public void BesidesItsCudgelTheEntDropsOnlyWhatAnOakGives()
    {
        var oak = ContentRegistry.LootTables["log_split"].PossibleItems()
            .Concat(ContentRegistry.LootTables["oak_leaves"].PossibleItems())
            .Append(ContentRegistry.RequireBlock("oak_log").Id)
            .Append(ContentRegistry.RequireItem("heartwood_cudgel").Id).ToHashSet();
        var drops = EntityRegistry.Require(ForestEnt.EntityName).LootTable!.PossibleItems();
        Assert.NotEmpty(drops);
        Assert.All(drops, id => Assert.True(oak.Contains(id),
            $"{ItemRegistry.TryGet(id)?.Name ?? BlockType.ById[id]?.Name} is nothing an oak gives"));
    }
}
