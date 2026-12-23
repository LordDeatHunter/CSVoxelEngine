using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Loot;
using VoxelEngine.Entities;
using VoxelEngine.Entities.Wildlife;
using VoxelEngine.Items;
using VoxelEngine.Simulation;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Entities.Wildlife;

/// <summary>
/// Fresh water's fish (<see cref="Fish"/>'s trout and catfish): each lives in the lakes and rivers of its own land and
/// never in the sea, the sea's fish keep to the sea, a catfish comes alone and a trout in a school, and like every fish
/// they take a lure and their catch cooks into food.
/// </summary>
public sealed class FreshwaterFishTests
{
    public FreshwaterFishTests() => TestContent.EnsureLoaded();

    // Every species the water spawn rules give a column of the biome deep enough for all of them, over the whole roll
    private static HashSet<WildlifeKind> LivingIn(Biome biome, int depth = 20)
    {
        var kinds = new HashSet<WildlifeKind>();
        for (var roll = 0f; roll < 1f; roll += 0.002f)
            if (WildlifeSpawnRules.PickSea(biome, depth, roll, _ => true) is { } rule)
                kinds.Add(rule.Kind);
        return kinds;
    }

    [Fact]
    public void EachFreshwaterFishLivesInItsOwnLandsWaterAndNeverTheSea()
    {
        var sea = LivingIn(Biome.Ocean);
        Assert.DoesNotContain(WildlifeKind.Trout, sea);
        Assert.DoesNotContain(WildlifeKind.Catfish, sea);

        // The cold and temperate rivers and lakes hold trout, the warm and swampy ones catfish
        foreach (var cold in new[] { Biome.Taiga, Biome.Frozen })
        {
            Assert.Contains(WildlifeKind.Trout, LivingIn(cold));
            Assert.DoesNotContain(WildlifeKind.Catfish, LivingIn(cold));
        }
        foreach (var warm in new[] { Biome.Swamp, Biome.Mangrove, Biome.Jungle })
        {
            Assert.Contains(WildlifeKind.Catfish, LivingIn(warm));
            Assert.DoesNotContain(WildlifeKind.Trout, LivingIn(warm));
        }
        Assert.Contains(WildlifeKind.Trout, LivingIn(Biome.Forest));
        Assert.Contains(WildlifeKind.Catfish, LivingIn(Biome.Forest));
    }

    [Fact]
    public void TheSeasOwnFishStayTheSeas()
    {
        var oceanOnly = WildlifeSpawnRules.Sea.Where(rule => rule is { OceanOnly: true, FreshBiomes: null })
            .Select(rule => rule.Kind).ToList();
        Assert.NotEmpty(oceanOnly);
        foreach (var biome in Enum.GetValues<Biome>().Where(b => b != Biome.Ocean))
            Assert.Empty(LivingIn(biome).Intersect(oceanOnly));
    }

    [Fact]
    public void ACatfishComesAloneAndATroutInASchool()
    {
        Assert.Equal((1, 1), Fish.SchoolSizeOf(WildlifeKind.Catfish));
        Assert.True(Fish.SchoolSizeOf(WildlifeKind.Trout).Max > 1);
        // The catfish keeps lower over the bed than the trout, and moves slower
        Assert.True(Fish.TuningOf(WildlifeKind.Catfish).HoverMaxBlocks < Fish.TuningOf(WildlifeKind.Trout).HoverMaxBlocks);
        Assert.True(Fish.TuningOf(WildlifeKind.Catfish).CruiseSpeed < Fish.TuningOf(WildlifeKind.Trout).CruiseSpeed);
    }

    [Theory]
    [InlineData(Fish.TroutName)]
    [InlineData(Fish.CatfishName)]
    public void ACaughtFreshwaterFishCooksIntoFoodLikeTheSeasFish(string name)
    {
        var type = EntityRegistry.Require(name);
        var fish = Assert.IsType<Fish>(WildlifeSpecies.Create(type, new Vector3(0f, 5f, 0f), spawnIn: false));

        var loot = new List<ushort>();
        type.LootTable!.Roll(new LootContext(0, 0, 0), loot);
        var raw = loot.First(id => ContentRegistry.CookRecipeForInput(id) != null);
        Assert.IsNotType<HealItem>(ItemRegistry.TryGet(raw));
        var cooked = Assert.IsType<HealItem>(ItemRegistry.TryGet(ContentRegistry.CookRecipeForInput(raw)!.ResultId));
        Assert.True(cooked.Heals > 0);
    }
}
