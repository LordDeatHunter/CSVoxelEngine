using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>The Skeleton King always drops exactly one unique from its pool, and never armor; and always its jaw (the
/// workbench upgrade the equipment recipes need), which no other loot table holds.</summary>
public sealed class SkeletonKingLootTests
{
    public SkeletonKingLootTests() => TestContent.EnsureLoaded();

    private static readonly string[] Uniques = ["bone_breaker_blade", "bone_charm", "crystal_staff"];

    [Fact]
    public void EveryKillYieldsTheBoneBreakerAndSometimesOneOtherUnique()
    {
        var table = EntityRegistry.Require("skeleton_king").LootTable!;
        var uniqueIds = Uniques.Select(n => ContentRegistry.RequireItem(n).Id).ToHashSet();
        var blade = ContentRegistry.RequireItem("bone_breaker_blade").Id;
        var random = new Random(7);
        var withAnother = 0;
        for (var i = 0; i < 200; i++)
        {
            var into = new List<ushort>();
            table.Roll(new LootContext(0, 0, 0), into, random);
            Assert.Equal(1, into.Count(id => id == blade));
            var others = into.Count(id => uniqueIds.Contains(id) && id != blade);
            Assert.InRange(others, 0, 1);
            withAnother += others;
        }
        Assert.InRange(withAnother, 1, 199);
    }

    [Fact]
    public void EveryKillYieldsTheKingsJawWhichNothingElseDrops()
    {
        var king = EntityRegistry.Require("skeleton_king").LootTable!;
        var jaw = ContentRegistry.RequireItem("kings_jaw").Id;
        var random = new Random(11);
        for (var i = 0; i < 200; i++)
        {
            var into = new List<ushort>();
            king.Roll(new LootContext(0, 0, 0), into, random);
            Assert.Equal(1, into.Count(id => id == jaw));
        }

        foreach (var (name, table) in ContentRegistry.LootTables)
        {
            if (ReferenceEquals(table, king) || name == "skeleton_king") continue;
            Assert.DoesNotContain(table.AllEntries(), e => e.Nested == null && !e.IsEmpty && e.Item == jaw);
        }
    }
}
