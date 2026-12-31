using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.StatusEffects;
using VoxelEngine.Interaction;
using VoxelEngine.Items;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Drying;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Weather;
using VoxelEngine.WorldGen;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The sky's harvest from the plant to its use, a player's right-clicks in a live world: millet from the seed to a food,
/// tea from the bush over the drying rack to a drink that does something, a lantern pod from its stalk to food and drink.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SkyHarvestChainTests : IDisposable
{
    private const int X = 8, Z = 6;
    private readonly SupportTestWorld _world;
    private readonly int _ground;

    public SkyHarvestChainTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _ground = _world.Top;
        _world.Load(X, _ground, Z);
        _world.Player.Inventory.Import(new PlayerSaveData.InventoryData());
    }

    public void Dispose() => _world.Dispose();

    private static ushort Item(string name) => ContentRegistry.RequireItem(name).Id;
    private static BlockType Block(string name) => ContentRegistry.RequireBlock(name);

    private bool Click(int x, int y, int z, float height = 0.5f)
    {
        var player = _world.Player;
        var target = new Vector3(x + 0.5f, y + height, z + 0.5f);
        player.Aim(player.Context.Eye, Vector3.Normalize(target - player.Context.Eye));
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, player.Context, out _);
    }

    private void Hold(ushort id, int count = 1)
    {
        Assert.True(_world.Player.Inventory.Add(id, count));
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    private bool Dropped(ushort id) => _world.World.Drops.Any(d => d.BlockId == id);

    // Crafts it out of its ingredients, at a kettle hearth and nowhere else when the recipe asks for one
    private void Craft(ushort result)
    {
        var recipe = ContentRegistry.RecipeForResult(result)!;
        var inventory = _world.Player.Inventory;
        foreach (var ingredient in recipe.Ingredients)
            Assert.True(inventory.Add(ingredient.Id, ingredient.Count));
        if (recipe.NeedsStation)
        {
            _world.Set(X + 2, _ground + 1, Z + 1, _world.Stone);
            CraftingStations.Refresh(inventory.NearStations, _world.Manager, _world.Player.Context.Eye);
            Assert.False(inventory.TryCraft(recipe));
            _world.Set(X + 2, _ground + 1, Z + 1, Block("kettle_hearth").Id);
            CraftingStations.Refresh(inventory.NearStations, _world.Manager, _world.Player.Context.Eye);
        }
        Assert.True(inventory.TryCraft(recipe));
        Assert.True(inventory.CountFor(result) > 0);
        _world.Set(X + 2, _ground + 1, Z + 1, BlockType.Air);
    }

    // Drinks the held cup and returns whether the effect came on; the cup is spent
    private void Drink(string name)
    {
        var drink = Assert.IsType<DrinkItem>(ContentRegistry.RequireItem(name));
        var player = _world.Player;
        var effect = StatusEffectRegistry.Require(drink.Profile.Effect);
        Hold(drink.Id);
        var had = player.Inventory.CountFor(drink.Id);
        Assert.True(Click(X + 3, _ground, Z));
        Assert.Equal(had - 1, player.Inventory.CountFor(drink.Id));
        // The cup comes back
        Assert.Equal(1, player.Inventory.CountFor(drink.Profile.ReturnsId));
        Assert.Equal(drink.Profile.Seconds, player.Status.Effects.RemainingSeconds(effect), 2);

        // A second cup waits until the first has worn off
        Assert.True(player.Inventory.Add(drink.Id));
        Assert.True(player.Inventory.PickBlock(drink.Id));
        had = player.Inventory.CountFor(drink.Id);
        Click(X + 3, _ground, Z);
        Assert.Equal(had, player.Inventory.CountFor(drink.Id));
    }

    private void AssertFeeds(ushort id)
    {
        var food = Assert.IsType<HealItem>(ItemRegistry.TryGet(id));
        var status = _world.Player.Status;
        status.TakeDamage(food.Heals + 5);
        var before = status.Health;
        Hold(id);
        Click(X + 3, _ground, Z);
        Assert.Equal(before + food.Heals, status.Health);
    }

    [Fact]
    public void AMilletSeedGrowsToAHarvestThatBecomesFoodAndSeed()
    {
        var crop = Block("millet_crop");
        _world.Set(X, _ground, Z, Block("farmland").Id);
        _world.Set(X + 1, _ground, Z, Block("water").Id);
        Hold(Item("millet_seeds"));
        Assert.True(Click(X, _ground, Z, 0.95f));
        Assert.Equal(crop.Id, _world.IdAt(X, _ground + 1, Z));

        for (var tick = 0; tick < crop.StageCount; tick++)
            _world.World.RandomTicks.ForceTick(_world.Manager, X, _ground, Z);
        Assert.True(crop.Harvest!.IsRipe(_world.StateAt(X, _ground + 1, Z)));

        Assert.True(Click(X, _ground + 1, Z));
        Assert.Equal(crop.Harvest.Reset, _world.StateAt(X, _ground + 1, Z));
        Assert.True(Dropped(Item("millet")));

        Craft(Item("millet_seeds"));
        AssertFeeds(ContentRegistry.CookRecipeForInput(Item("millet"))!.ResultId);
    }

    [Fact]
    public void TeaIsPickedDriedOnARackBrewedAndDrunkAndItsBushGrowsBack()
    {
        var bush = Block("tea_bush");
        _world.Set(X, _ground + 1, Z, bush.Id, bush.Harvest!.Ripe);
        Assert.True(Click(X, _ground + 1, Z));
        Assert.True(Dropped(Item("tea_leaves")));
        Assert.False(bush.Harvest.IsRipe(_world.StateAt(X, _ground + 1, Z)));
        _world.World.RandomTicks.ForceTick(_world.Manager, X, _ground + 1, Z);
        Assert.True(bush.Harvest.IsRipe(_world.StateAt(X, _ground + 1, Z)));

        // Hung on the rack by the player's own clicks, dried by the world's frame, taken off by an empty hand
        var rack = Block("windcedar_drying_rack");
        _world.Set(X, _ground + 1, Z, rack.Id);
        Hold(Item("tea_leaves"), 2);
        Assert.True(Click(X, _ground + 1, Z, 0.6f));
        Assert.True(Click(X, _ground + 1, Z, 0.6f));
        var inventory = _world.Player.Inventory;
        Assert.Equal(0, inventory.CountFor(Item("tea_leaves")));
        var recipe = rack.Drying!.RecipeFor(Item("tea_leaves"))!;
        for (var t = 0f; t <= recipe.Seconds + 1f; t += 0.5f)
            _world.World.Stations.Smithing.Update(0.5f, _world.Manager, _world.World.DropSpawner, WeatherState.Clear);
        Assert.True(Click(X, _ground + 1, Z, 0.6f));
        Assert.Equal(2, inventory.CountFor(Item("dried_tea")));

        Craft(Item("cloud_tea"));
        Drink("cloud_tea");
    }

    [Fact]
    public void MilkIsDrunkASipAtATimeUntilLessThanOneIsLeftAndTheLastDropLeavesTheEmptyBucket()
    {
        var milk = ContentRegistry.MoltenMaterialByName("milk")!.Id;
        var bucket = Assert.IsType<CrucibleItem>(ContentRegistry.RequireItem("milk_bucket"));
        var ml = bucket.Sip!.Ml;
        var inventory = _world.Player.Inventory;
        Hold(bucket.Id);
        var stack = inventory.GetToolStack(inventory.SelectedToolInstance)!;

        // A sip and a bit: one drink, and the bit stays
        stack.Set(new CrucibleComponent([new CrucibleMetal(milk, ml + 1, 0)]));
        Assert.True(Click(X + 3, _ground, Z));
        Assert.Equal(1, stack.Get<CrucibleComponent>().MoltenOf(milk));
        Click(X + 3, _ground, Z);
        Assert.Equal(1, stack.Get<CrucibleComponent>().MoltenOf(milk));

        stack.Set(new CrucibleComponent([new CrucibleMetal(milk, ml, 0)]));
        Assert.True(Click(X + 3, _ground, Z));
        Assert.Equal(Item("iron_bucket"), inventory.SelectedBlockId);
    }

    [Fact]
    public void RainKeepsARackFromDryingAndTheSkyAboveTheCloudsNeverDoes()
    {
        var rainy = new SupportTestWorld(Biome.Forest, 0.5f, 0.6f);
        try
        {
            rainy.Load(X, rainy.Top, Z);
            var rain = WeatherState.Of(WeatherKind.Rain, 1f);
            var over = WorldGenerationConfig.SkyIslandBottomY + 8;
            Assert.Equal(DryingAir.Dry, DryingRules.AirAt(rainy.Manager, WeatherState.Clear, X, rainy.Top + 1, Z));
            Assert.Equal(DryingAir.Wet, DryingRules.AirAt(rainy.Manager, rain, X, rainy.Top + 1, Z));
            rainy.Load(X, over, Z);
            Assert.Equal(DryingAir.Dry, DryingRules.AirAt(rainy.Manager, rain, X, over, Z));
        }
        finally
        {
            rainy.Dispose();
        }
    }

    [Fact]
    public void ALanternPodHangsIsPickedRipensAgainAndFeedsAndIsBrewed()
    {
        var pod = Block("hanging_lantern_pod");
        var (y, item) = (_ground + 3, Item("lantern_pod"));
        _world.Set(X, y + 1, Z, _world.Stone);
        _world.Set(X, y, Z, pod.Id);
        Assert.True(Click(X, y, Z));
        Assert.True(Dropped(item));
        Assert.False(pod.Harvest!.IsRipe(_world.StateAt(X, y, Z)));
        _world.World.RandomTicks.ForceTick(_world.Manager, X, y, Z);
        Assert.True(pod.Harvest.IsRipe(_world.StateAt(X, y, Z)));

        AssertFeeds(item);
        Craft(Item("pod_dumpling"));
        AssertFeeds(Item("pod_dumpling"));
        Craft(Item("pod_cordial"));
        Drink("pod_cordial");

        // It hangs from what is over it
        Assert.True(_world.Break(X, y + 1, Z));
        Assert.Equal(BlockType.Air, _world.IdAt(X, y, Z));
    }
}
