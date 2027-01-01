using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Electricity;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Building;
using VoxelEngine.Tests.Interaction;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Building;

/// <summary>
/// Building sites in a live world: whatever is brought to one is in the pack, in the site or on the ground, never lost and
/// never twice, through filling, swapping, breaking, a blast and finishing; a finished site is the machine that would have
/// been placed there; and a save brings back what was in it, a battery with its charge.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class BuildingSiteTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly (int X, int Y, int Z) _cell;

    public BuildingSiteTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top + 1, 8);
        _cell = (10, _world.Top + 1, 8);
        var context = _world.Player.Context;
        _world.Player.Aim(context.Eye, Vector3.Normalize(new Vector3(10.5f, _world.Top + 1.4f, 8.5f) - context.Eye));
    }

    public void Dispose() => _world.Dispose();

    private static CraftingRecipe Frame => ContentRegistry.SiteRecipeFor(ContentRegistry.RequireBlock("stamp_mill_frame").Id)!;

    private Inventory Pack => _world.Player.Inventory;

    private BuildingSite Begin(CraftingRecipe recipe)
    {
        Assert.True(_world.World.RightClick.Site.TryPlace(_world.Player.Context, new Vector3(_cell.X, _world.Top, _cell.Z),
            Vector3.UnitY, recipe));
        return _world.World.Stations.Sites.At(_cell)!;
    }

    private void Click()
    {
        Assert.True(_world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out var outcome));
        Assert.Equal(RightClickOutcome.Site, outcome);
    }

    // Every unit of an id there is: carried, in the site, on the ground
    private int Everywhere(ushort id) => Pack.CountFor(id) + (_world.World.Stations.Sites.At(_cell)?.CountOf(id) ?? 0)
        + _world.World.Drops.Where(d => d.BlockId == id).Sum(d => d.Count);

    [Fact]
    public void PartsMoveThroughFillSwapAndBreakWithoutBeingLostOrDoubled()
    {
        var recipe = Frame;
        var choice = Array.FindIndex(recipe.Ingredients, i => i.HasAlternatives);
        var (first, second) = (recipe.Ingredients[choice].AcceptedIds[0], recipe.Ingredients[choice].AcceptedIds[1]);
        var plain = recipe.Ingredients[0];
        // More than it needs of one part, too little of the rest
        var given = new Dictionary<ushort, int> { [plain.Id] = plain.Count + 5, [first] = 10, [second] = 10 };
        foreach (var (id, count) in given) Pack.Add(id, count);
        var site = Begin(recipe);

        void AllThere()
        {
            foreach (var (id, count) in given) Assert.Equal(count, Everywhere(id));
        }

        Pack.PickBlock(first);
        Click();
        Assert.True(site.IsFilled(0) && site.IsFilled(choice));
        Assert.Equal(first, site.MemberIn(choice));
        AllThere();

        // Another one in hand takes the first one's place, and the first comes back to the pack
        Pack.PickBlock(second);
        Click();
        Assert.Equal((second, 0, 10), (site.MemberIn(choice), site.CountOf(first), Pack.CountFor(first)));
        AllThere();

        // A click with nothing more to bring changes nothing
        Click();
        AllThere();

        Assert.True(_world.Break(_cell.X, _cell.Y, _cell.Z));
        Assert.Null(_world.World.Stations.Sites.At(_cell));
        AllThere();
        _world.World.Stations.Sites.Update(_world.Manager, _world.World.DropSpawner);
        AllThere();
    }

    [Fact]
    public void ASiteWhoseBlockIsBlownAwayDropsItsPartsOnce()
    {
        var part = Frame.Ingredients[0];
        Pack.Add(part.Id, part.Count);
        Begin(Frame);
        Click();
        // A raw clear, as a blast leaves it: no editor hook runs
        _world.Set(_cell.X, _cell.Y, _cell.Z, 0);
        for (var i = 0; i < 3; i++) _world.World.Stations.Sites.Update(_world.Manager, _world.World.DropSpawner);
        Assert.Null(_world.World.Stations.Sites.At(_cell));
        Assert.Equal(part.Count, Everywhere(part.Id));
    }

    [Fact]
    public void AnEmptySiteLeavesNothing()
    {
        Begin(Frame);
        Assert.True(_world.Break(_cell.X, _cell.Y, _cell.Z));
        Assert.Empty(_world.World.Drops);
    }

    [Fact]
    public void EveryBigMachineIsBuiltFromExactlyItsRecipeAndStandsAsIfPlaced()
    {
        var recipes = ContentRegistry.CraftingRecipes.Where(r => r.BuiltAtSite).ToList();
        Assert.NotEmpty(recipes);
        foreach (var recipe in recipes)
        {
            // What placing the finished block here gives
            var hit = new Vector3(_cell.X, _world.Top, _cell.Z);
            Assert.True(_world.Place(recipe.ResultId, hit, Vector3.UnitY));
            var placed = (_world.IdAt(_cell.X, _cell.Y, _cell.Z), _world.StateAt(_cell.X, _cell.Y, _cell.Z));
            _world.Set(_cell.X, _cell.Y, _cell.Z, 0);

            var site = Begin(recipe);
            // The last part a few units short, so it takes two trips
            foreach (var part in recipe.Ingredients) Pack.Add(part.AcceptedIds[0], part.Count);
            var last = recipe.Ingredients.First(i => i.Count > 1 && !i.HasAlternatives).Id;
            Pack.Remove(last, 1);
            if (recipe.Ingredients.FirstOrDefault(i => i.HasAlternatives) is { MemberIds: { } members }) Pack.PickBlock(members[0]);
            Click();
            Assert.False(site.IsComplete);
            Assert.Equal(0, Pack.CountFor(recipe.ResultId));

            Pack.Add(last, 1);
            Click();
            Assert.Equal(placed, (_world.IdAt(_cell.X, _cell.Y, _cell.Z), _world.StateAt(_cell.X, _cell.Y, _cell.Z)));
            Assert.Null(_world.World.Stations.Sites.At(_cell));
            Assert.All(recipe.Ingredients, part => Assert.Equal(0, Everywhere(part.AcceptedIds[0])));
            _world.Set(_cell.X, _cell.Y, _cell.Z, 0);
        }
    }

    [Fact]
    public void ABigMachineIsNeverMadeInTheList()
    {
        foreach (var part in Frame.Ingredients) Pack.Add(part.AcceptedIds[0], part.Count);
        Pack.NearStations.Add(Frame.StationKey);
        Assert.False(Pack.TryCraft(Frame));
        // Its row gives the ghost instead
        var row = new CraftRow(Frame.ResultId, "", [Frame], true);
        Assert.Equal(CraftPickState.Site, CraftPick.Of(Pack, row).State);
    }

    [Fact]
    public void ASavedSiteComesBackWithEveryPartAndABatteryWithItsCharge()
    {
        var recipe = ContentRegistry.SiteRecipeFor(ContentRegistry.RequireBlock("lithium_battery").Id)!;
        var battery = ContentRegistry.RequireBlock("battery").Id;
        var charged = new ItemStack(0, battery);
        charged.Set(BatteryCharges.Fit(5f, BatteryCharges.ProfileOf(battery)!));
        Pack.AddInstance(charged);
        var counted = recipe.Ingredients.First(i => i.Id != battery);
        Pack.Add(counted.Id, counted.Count - 1);
        Begin(recipe);
        Click();

        var json = JsonSerializer.Serialize(_world.World.Stations.Sites.Capture());
        var loaded = new BuildingSiteManager();
        Assert.Equal(0, loaded.Restore(JsonSerializer.Deserialize<List<BuildingSiteData>>(json)));
        var site = loaded.At(_cell)!;
        Assert.Same(recipe, site.Recipe);
        Assert.Equal(counted.Count - 1, site.CountOf(counted.Id));
        Assert.Equal(BatteryCharges.Of(charged), BatteryCharges.Of(Assert.Single(site.Instances)));
    }
}
