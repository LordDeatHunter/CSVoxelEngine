using System.Linq;
using VoxelEngine.Entities;
using VoxelEngine.Simulation.Caves;
using Xunit;

namespace VoxelEngine.Tests.Entities.CaveMobs;

/// <summary>The volcano dungeon's mobs.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoDungeonMobTests
{
    public VolcanoDungeonMobTests() => TestContent.EnsureLoaded();

    private static EntityType Type(string name) => EntityRegistry.Require(name);

    [Fact]
    public void EveryKindTheDungeonSpawnsCanDropTheKeyItsChestsTake()
    {
        var key = BlockType.Types.Values.First(b => b.Chest is { IsLocked: true }).Chest!.LockKey;
        var kinds = new[] { false, true }.Select(VolcanoShaftSpawns.KindFor).Distinct().ToArray();
        Assert.Equal(2, kinds.Length);
        Assert.All(kinds, kind => Assert.Contains(Type(kind).LootTable!.AllEntries(),
            e => e.Nested == null && !e.IsEmpty && e.Item == key));
    }
}
