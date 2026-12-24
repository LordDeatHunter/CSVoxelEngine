using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Loot;
using VoxelEngine.Content.Quests;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Goblins;
using VoxelEngine.Quests;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Champion loot (CB-10): the tier table follows the killer's highest completed age quest (the first tier
/// for no killer or none done), a boss bonus only comes for a killer who beat that boss, a champion's death adds loot an
/// ordinary mob's never does, and a tiers file naming a quest or a table that does not exist is refused.
/// </summary>
public sealed class ChampionLootTests
{
    public ChampionLootTests() => TestContent.EnsureLoaded();

    private static ChampionLootTiers Tiers => ChampionLootTiers.Current ?? throw new InvalidOperationException("no tiers");

    [Fact]
    public void TheTierFollowsTheKillersHighestCompletedAgeQuest()
    {
        var tiers = Tiers;
        Assert.Same(tiers.Tiers[0].Table, tiers.TableFor(null));
        var log = new QuestLog(QuestRegistry.Book);
        Assert.Same(tiers.Tiers[0].Table, tiers.TableFor(log));

        for (var i = 1; i < tiers.Tiers.Count; i++)
        {
            log.ForceEarn(tiers.Tiers[i].Quest!);
            Assert.Same(tiers.Tiers[i].Table, tiers.TableFor(log));
        }
    }

    [Fact]
    public void ABossBonusComesOnlyForAKillerWhoBeatThatBoss()
    {
        var tiers = Tiers;
        Assert.NotEmpty(tiers.Bonuses);
        var context = new LootContext(0, 0, 0, 0);
        // A roll that passes every chance: the tier roll always, a bonus only once its quest is done
        var fresh = new QuestLog(QuestRegistry.Book);
        var into = new List<ushort>();
        tiers.Roll(fresh, context, into, () => 0f);
        var tierOnly = into.Count;

        var veteran = new QuestLog(QuestRegistry.Book);
        foreach (var bonus in tiers.Bonuses) veteran.ForceEarn(bonus.Quest);
        into.Clear();
        tiers.Roll(veteran, context, into, () => 0f);
        Assert.True(into.Count > tierOnly, "a veteran killer got no boss bonus");

        // A roll that passes nothing adds nothing
        into.Clear();
        tiers.Roll(veteran, context, into, () => 0.999f);
        Assert.Empty(into);
    }

    /// <summary>The fang dagger is made from the sandworm's fangs, and neither it nor a fang comes from anything else.</summary>
    [Fact]
    public void TheFangDaggerIsMadeOfWhatOnlyTheSandwormDrops()
    {
        var dagger = ContentRegistry.RequireItem("fang_dagger").Id;
        var fang = ContentRegistry.RequireItem("sandworm_fang").Id;
        var recipes = ContentRegistry.Recipes.Where(r => r.ResultId == dagger).ToList();
        Assert.NotEmpty(recipes);
        Assert.All(recipes, r => Assert.Contains(r.Ingredients, i => !i.IsTag && i.Id == fang));
        Assert.DoesNotContain(ContentRegistry.Recipes, r => r.ResultId == fang);

        var random = new Random(5);
        var into = new List<ushort>();
        foreach (var (name, table) in ContentRegistry.LootTables)
        {
            into.Clear();
            for (var i = 0; i < 300; i++) table.Roll(new LootContext(0, 0, 0, 0), into, random);
            Assert.DoesNotContain(dagger, into);
            Assert.True(name == "sandworm" == into.Contains(fang), $"{name} and the sandworm's fang");
        }
    }

    [Fact]
    public void OnlyAChampionsDeathAddsLoot()
    {
        var type = EntityRegistry.Require("goblin");
        var ordinary = new Goblin(type, Vector3.Zero, ammo: 0, spawnIn: false);
        var champion = new Goblin(type, Vector3.Zero, ammo: 0, spawnIn: false);
        champion.SetDanger(0, champion: true, ChampionTrait.None);
        var context = new LootContext(0, 0, 0, 0);
        var ordinaryExtra = new List<ushort>();
        var championExtra = new List<ushort>();
        for (var i = 0; i < 200; i++)
        {
            MobLoot.ChampionExtra(ordinary, type.LootTable, context, ordinaryExtra);
            MobLoot.ChampionExtra(champion, type.LootTable, context, championExtra);
        }
        Assert.Empty(ordinaryExtra);
        Assert.NotEmpty(championExtra);
    }

    [Fact]
    public void ATiersFileNamingAnUnknownQuestOrTableIsRefused()
    {
        var real = Path.Combine(TestContent.FindAssetsRoot(), "data", "loot", "champion", "tiers.json");
        var dir = Path.Combine(Path.GetTempPath(), "champion-tiers-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            var badQuest = Path.Combine(dir, "quest.json");
            File.WriteAllText(badQuest,
                "{ \"chance\": 0.1, \"tiers\": [ { \"quest\": null, \"table\": \"champion_t0\" }, { \"quest\": \"no_such_quest\", \"table\": \"champion_t1\" } ] }");
            Assert.Throws<InvalidOperationException>(() => ChampionLootTiers.Load(badQuest));
            var badTable = Path.Combine(dir, "table.json");
            File.WriteAllText(badTable, "{ \"chance\": 0.1, \"tiers\": [ { \"quest\": null, \"table\": \"no_such_table\" } ] }");
            Assert.Throws<InvalidOperationException>(() => ChampionLootTiers.Load(badTable));
        }
        finally
        {
            ChampionLootTiers.Load(real);
            Directory.Delete(dir, recursive: true);
        }
    }
}
