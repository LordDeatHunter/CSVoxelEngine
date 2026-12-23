using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Where the volcano map is found: only in the chests the underground generators place (cave outposts and the
/// mineshafts that share their chest, spider dens, the underground ruins of every cave tier, and the buried dungeons),
/// in every one of them, never in a surface, sky, hell or tower chest, even through a table one of those nests; and
/// often enough that a handful of underground chests finds one, never in every chest.
/// </summary>
public sealed class VolcanoMapLootTests
{
    public VolcanoMapLootTests() => TestContent.EnsureLoaded();

    // The chests the underground generators place
    private static readonly string[] UndergroundChests =
    [
        "outpost_chest", "den_chest", "ruin_chest_underground", "catacomb_chest", "reliquary_chest", "forge_hall_chest",
        "forge_vault_chest", "hideout_chest", "hideout_stash_chest",
    ];

    private static ushort Map => ContentRegistry.RequireItem("volcano_map").Id;

    private static bool CanYield(LootTable table, ushort item) =>
        table.AllEntries().Any(e => e.Nested != null ? CanYield(e.Nested, item) : !e.IsEmpty && e.Item == item);

    // Every table a chest may roll: its own, or one per tier
    private static IEnumerable<LootTable> TablesOf(BlockType block)
    {
        var chest = block.Chest!;
        var names = chest.TierTables ?? (chest.LootTable is { } name ? [name] : []);
        return names.Select(n => ContentRegistry.LootTables[n]);
    }

    private static IEnumerable<BlockType> LootChests() =>
        BlockType.ById.Where(b => b?.Chest is { HasLoot: true } && b.Chest.LootTable != "none").Select(b => b!);

    [Fact]
    public void OnlyUndergroundChestsCanHoldAVolcanoMapAndEachOfThemCan()
    {
        var underground = UndergroundChests.Select(n => ContentRegistry.RequireBlock(n).Id).ToHashSet();
        Assert.All(underground, id => Assert.True(BlockType.ById[id]?.Chest is { HasLoot: true }));

        foreach (var chest in LootChests())
        {
            var tables = TablesOf(chest).ToList();
            if (underground.Contains(chest.Id))
                Assert.All(tables, t => Assert.True(CanYield(t, Map), $"{chest.Name} ({t.Name}) never holds a volcano map"));
            else
                Assert.All(tables, t => Assert.False(CanYield(t, Map), $"{chest.Name} ({t.Name}) is no underground chest"));
        }
    }

    [Fact]
    public void AHandfulOfUndergroundChestsFindsAMapButNotEveryOne()
    {
        var random = new Random(1234);
        var into = new List<ushort>();
        foreach (var name in UndergroundChests)
        foreach (var table in TablesOf(ContentRegistry.RequireBlock(name)))
        {
            const int rolls = 2000;
            var found = 0;
            for (var i = 0; i < rolls; i++)
            {
                into.Clear();
                table.Roll(new LootContext(0, -40, 0), into, random);
                if (into.Contains(Map)) found++;
            }
            // At least one in ten (a handful of chests finds one), never more than every other chest
            Assert.InRange(found / (double)rolls, 0.1, 0.5);
        }
    }
}
