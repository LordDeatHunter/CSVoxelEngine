using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Content.Stations;
using VoxelEngine.Interaction;
using VoxelEngine.Player;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.WorkStations;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// A workbench's upgrades (<see cref="StationUpgrade"/>): a right-click with an upgrade's item sets it on both halves and
/// spends one (creative spends nothing), a copy already there is refused for free, its tool keeps the wear of every craft
/// through the window's take, a break and a save, a plain click still opens the bench, breaking either half drops every
/// upgrade with the bench, each half shows only the upgrades it carries, and a recipe naming an upgrade crafts only near a bench that
/// carries it itself.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class WorkbenchUpgradeTests : IDisposable
{
    private readonly SupportTestWorld _world;
    private readonly int _y;

    public WorkbenchUpgradeTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _world = new SupportTestWorld();
        _world.Load(8, _world.Top, 8);
        _y = _world.Top + 1;
    }

    public void Dispose()
    {
        _world.Dispose();
        try
        {
            WorldSeed.Apply(WorldSeed.Default);
        }
        catch (InvalidOperationException)
        {
        }
    }

    private static BlockType Bench => ContentRegistry.RequireBlock("workbench");
    private static StationUpgrade First => Bench.Upgrades[0];
    private static StationUpgrade Last => Bench.Upgrades[^1];

    // A bench with its main half at (x, z) facing as the state says (north: its side half one cell along -X); returns x
    private int PlaceBench(int x, int z, byte state = 0)
    {
        Assert.True(Bench.Upgrades.Length >= 2, "the workbench lists fewer than two upgrades");
        _world.Set(x, _y, z, Bench.Id, state);
        var side = new Vector3(x, _y, z) + TallBlock.SideOffset(state & 3);
        _world.Set((int)side.X, _y, (int)side.Z, Bench.SideHalfId, state);
        return x;
    }

    private Vector3 SideOf(int x, int z) => new Vector3(x, _y, z) + TallBlock.SideOffset(_world.StateAt(x, _y, z) & 3);

    private void Hold(ushort id, int count = 1)
    {
        Assert.True(_world.Player.Inventory.Add(id, count));
        Assert.True(_world.Player.Inventory.PickBlock(id));
    }

    // A right-click aimed at the top of the cell, which a bench's hitbox covers wall to wall
    private bool Click(Vector3 cell, bool sneaking = false, bool creative = false)
    {
        var eye = new Vector3(8.5f, _y + Camera.EyeHeight, 8.5f);
        _world.Player.Aim(eye, Vector3.Normalize(cell + new Vector3(0.5f, 0.9f, 0.5f) - eye));
        _world.Player.Context.RemoteSneaking = sneaking;
        _world.Player.Context.IsCreative = creative;
        return _world.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out _);
    }

    [Fact]
    public void AnUpgradesItemSetsItOnBothHalvesSpendingOneAndACopyIsRefusedForFree()
    {
        var x = PlaceBench(8, 6);
        var side = SideOf(x, 6);
        Hold(First.ItemId, 2);

        // Clicked on the side half: both halves carry it, the facing kept, one item spent
        Assert.True(Click(side));
        var state = _world.StateAt(x, _y, 6);
        Assert.True(First.IsSet(state));
        Assert.Equal(state, _world.StateAt((int)side.X, _y, (int)side.Z));
        Assert.Equal(0, state & 3);
        Assert.Equal(1, _world.Player.Inventory.CountFor(First.ItemId));

        // The second is refused: the click is claimed, nothing spent, nothing changed
        Assert.True(_world.Player.Inventory.PickBlock(First.ItemId));
        Assert.True(Click(new Vector3(x, _y, 6)));
        Assert.Equal(state, _world.StateAt(x, _y, 6));
        Assert.Equal(1, _world.Player.Inventory.CountFor(First.ItemId));
    }

    [Fact]
    public void ACreativeClickSetsAnUpgradeWithoutSpendingIt()
    {
        var x = PlaceBench(8, 6);
        Hold(Last.ItemId);
        Assert.True(Click(new Vector3(x, _y, 6), creative: true));
        Assert.True(Last.IsSet(_world.StateAt(x, _y, 6)));
        Assert.Equal(1, _world.Player.Inventory.CountFor(Last.ItemId));
    }

    // Takes the first upgrade off as a click in the bench's window does, into a pack of its own
    private bool Take(Vector3 cell, Inventory pack)
    {
        var eye = new Vector3(8.5f, _y + Camera.EyeHeight, 8.5f);
        return _world.World.Interactions.Upgrades.TryTake(cell.BlockCell(), First.Index, new PlayerContext(pack) { Eye = eye });
    }

    private static int UsesOf(ItemStack tool) => tool.Get<DurabilityComponent>().UsesLeft;

    [Fact]
    public void AToolKeepsItsWearOnTheBenchInTheWindowAndInTheDrop()
    {
        var x = PlaceBench(8, 6);
        var cell = new Vector3(x, _y, 6);
        var inventory = _world.Player.Inventory;
        Hold(First.ItemId);
        var held = inventory.GetToolStack(inventory.SelectedToolInstance)!;
        held.Damage(UsesOf(held) - 5);
        Assert.True(Click(cell));

        // Two crafts beside the bench wear it by two
        var recipe = RecipeFor(First);
        foreach (var ingredient in recipe.Ingredients) inventory.Add(ingredient.Id, ingredient.Count * 2);
        _world.World.Interactions.Upgrades.RefreshNear(inventory, _world.Player.Position);
        Assert.True(inventory.TryCraft(recipe, 2, null));

        // A full pack takes nothing and the tool stays; the first with room takes it, worn, and the next finds none
        var full = Inventory.Empty();
        while (full.CanAccept(First.ItemId)) full.Add(First.ItemId);
        Assert.False(Take(cell, full));
        Assert.True(First.IsSet(_world.StateAt(x, _y, 6)));
        var pack = Inventory.Empty();
        Assert.True(Take(SideOf(x, 6), pack));
        Assert.Equal(3, UsesOf(Assert.Single(pack.Tools)));
        Assert.False(Take(cell, Inventory.Empty()));
        var side = SideOf(x, 6);
        Assert.Equal(0, (_world.StateAt(x, _y, 6) | _world.StateAt((int)side.X, _y, (int)side.Z)) & ~3);

        // Set again, a break of the other half drops it as worn
        Assert.True(inventory.AddInstance(pack.Tools.Single()));
        Assert.True(inventory.PickBlock(First.ItemId));
        Assert.True(Click(cell));
        var before = _world.World.Drops.Count;
        Assert.True(_world.Break((int)side.X, _y, (int)side.Z));
        var drop = Assert.Single(_world.World.Drops.Skip(before), d => d.BlockId == First.ItemId);
        Assert.Equal(3, UsesOf(drop.Instance!));
    }

    [Fact]
    public void ABatchStopsAtTheCraftThatBreaksTheToolWhichLeavesTheBench()
    {
        var x = PlaceBench(8, 6, First.StateBit);
        var inventory = _world.Player.Inventory;
        var tool = new ItemStack(0, First.ItemId);
        tool.Damage(UsesOf(tool) - 2);
        _world.World.StationTools.Put((x, _y, 6), First, tool);
        var recipe = RecipeFor(First);
        foreach (var ingredient in recipe.Ingredients) inventory.Add(ingredient.Id, ingredient.Count * 3);
        _world.World.Interactions.Upgrades.RefreshNear(inventory, _world.Player.Position);

        var before = inventory.CountFor(recipe.ResultId);
        Assert.True(inventory.TryCraft(recipe, 3, null));
        Assert.Equal(before + recipe.ResultCount * 2, inventory.CountFor(recipe.ResultId));
        Assert.False(First.IsSet(_world.StateAt(x, _y, 6)));
        Assert.False(inventory.TryCraft(recipe));
    }

    [Fact]
    public void ASavedToolComesBackWithItsWearAndABenchFromBeforeToolsWereKeptHasAnUnwornOne()
    {
        var tools = new StationToolManager();
        var worn = new ItemStack(0, First.ItemId);
        worn.Damage(3);
        tools.Put((1, 2, 3), First, worn);
        var saved = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { StationTools = tools.Capture() }))!;

        var restored = new StationToolManager();
        Assert.Equal(0, restored.Restore(saved.StationTools));
        Assert.Equal(UsesOf(worn), UsesOf(restored.ToolAt((1, 2, 3), First)));

        var x = PlaceBench(8, 6, First.StateBit);
        var pack = Inventory.Empty();
        Assert.True(Take(new Vector3(x, _y, 6), pack));
        Assert.Equal(UsesOf(new ItemStack(0, First.ItemId)), UsesOf(Assert.Single(pack.Tools)));
    }

    [Fact]
    public void ABlockThatIsNoUpgradeOpensTheBenchInsteadOfChangingIt()
    {
        var x = PlaceBench(8, 6);
        Hold(_world.Stone);
        Assert.True(Click(new Vector3(x, _y, 6)));
        Assert.Equal(BlockType.Air, _world.IdAt(x, _y + 1, 6));
        Assert.Equal(0, _world.StateAt(x, _y, 6) & ~3);
    }

    [Fact]
    public void BreakingEitherHalfDropsEveryUpgradeWithTheBench()
    {
        foreach (var sideFirst in new[] { true, false })
        {
            var x = PlaceBench(sideFirst ? 4 : 10, 6, (byte)(First.StateBit | Last.StateBit));
            var side = SideOf(x, 6);
            var before = _world.World.Drops.Count;
            Assert.True(sideFirst ? _world.Break((int)side.X, _y, (int)side.Z) : _world.Break(x, _y, 6));
            var dropped = _world.World.Drops.Skip(before).ItemIds().ToList();
            Assert.Contains(Bench.Id, dropped);
            Assert.Contains(First.ItemId, dropped);
            Assert.Contains(Last.ItemId, dropped);
        }
    }

    [Fact]
    public void ABlastOnEitherHalfTakesTheWholeBenchAndGivesItAndItsUpgradesBackOnce()
    {
        foreach (var sideHit in new[] { true, false })
        {
            var x = PlaceBench(sideHit ? 4 : 12, 6, (byte)(First.StateBit | Last.StateBit));
            var main = new Vector3(x, _y, 6);
            var side = SideOf(x, 6);
            // A blast always gives back what a player built; ground it merely scatters gives it back by chance
            _world.Manager.MarkPlayerPlaced(x, _y, 6);
            _world.Manager.MarkPlayerPlaced((int)side.X, _y, (int)side.Z);
            var hit = sideHit ? side : main;
            var other = sideHit ? main : side;

            // Centered just inside the blast's reach of one half and out of the other's, beyond the hit half
            var away = Vector3.Normalize(hit - other);
            var drops = new VoxelEngine.Simulation.DropManager();
            var tnt = new VoxelEngine.Simulation.TntManager();
            tnt.Spawn(hit + away * (VoxelEngine.Simulation.TntManager.BlastRadius - 0.25f), ContentRegistry.RequireBlock("tnt").Id, 0f);
            tnt.Update(1e-4f, _world.Manager, drops, new VoxelEngine.Simulation.Fluids.FluidManager(),
                new VoxelEngine.Simulation.FallingBlockManager());
            Assert.Single(tnt.Blasts);

            Assert.Equal(BlockType.Air, _world.IdAt((int)hit.X, _y, (int)hit.Z));
            Assert.Equal(BlockType.Air, _world.IdAt((int)other.X, _y, (int)other.Z));

            // Whatever is left there afterwards, a break cannot add a second bench or a second set of upgrades
            var before = _world.World.Drops.Count;
            _world.Break((int)other.X, _y, (int)other.Z);
            var ids = drops.Drops.ItemIds().Concat(_world.World.Drops.Skip(before).ItemIds())
                .ToList();
            Assert.Equal(1, ids.Count(id => id == Bench.Id));
            Assert.Equal(1, ids.Count(id => id == First.ItemId));
            Assert.Equal(1, ids.Count(id => id == Last.ItemId));
        }
    }

    [Fact]
    public void ASideHalfLeftAloneDropsNothingWhileAMainHalfLeftAloneStillGivesTheBench()
    {
        // A pair split before blasts took both halves (an old save): the main half already gave the bench back
        var state = (byte)(First.StateBit | Last.StateBit);
        _world.Set(4, _y, 6, Bench.SideHalfId, state);
        var before = _world.World.Drops.Count;
        Assert.True(_world.Break(4, _y, 6));
        Assert.Empty(_world.World.Drops.Skip(before));

        // A main half whose side went never dropped anything, so it still owes the bench and its upgrades
        _world.Set(12, _y, 6, Bench.Id, state);
        before = _world.World.Drops.Count;
        Assert.True(_world.Break(12, _y, 6));
        var ids = _world.World.Drops.Skip(before).ItemIds().ToList();
        Assert.Contains(Bench.Id, ids);
        Assert.Contains(First.ItemId, ids);
    }

    [Fact]
    public void AnyBreakThatRollsTheBenchesLootDropsWhatItsStateSaysItCarries()
    {
        // A blast, a support pop and a hand break all hand the station's loot its state byte
        var drops = new VoxelEngine.Simulation.DropManager();
        drops.SpawnLoot(Bench.Id, Vector3.Zero, state: First.StateBit);
        var ids = drops.Drops.ItemIds().ToList();
        Assert.Contains(First.ItemId, ids);
        Assert.DoesNotContain(Last.ItemId, ids);

        // The side half drops nothing of its own, so a pair never drops its upgrades twice
        var side = new VoxelEngine.Simulation.DropManager();
        side.SpawnLoot(Bench.SideHalfId, Vector3.Zero, state: (byte)(First.StateBit | Last.StateBit));
        Assert.Empty(side.Drops);
    }

    [Fact]
    public void EachHalfShowsOnlyTheUpgradesItCarriesAndABareStateIsThePlainBench()
    {
        var side = BlockType.ById[Bench.SideHalfId]!;
        for (byte facing = 0; facing < 4; facing++)
        {
            // An old world's bench (facing bits only) draws exactly the plain facing shape
            Assert.Same(Bench.RotatedModels![facing], Bench.ModelForState(facing));
            foreach (var upgrade in Bench.Upgrades)
            {
                var with = (byte)(facing | upgrade.StateBit);
                Assert.Equal(upgrade.Model != null, !ReferenceEquals(Bench.ModelForState(facing), Bench.ModelForState(with)));
                Assert.Equal(upgrade.SideModel != null, !ReferenceEquals(side.ModelForState(facing), side.ModelForState(with)));
            }
        }
        Assert.Contains(Bench.Upgrades, u => u.Model != null);
        Assert.Contains(Bench.Upgrades, u => u.SideModel != null);
    }

    [Fact]
    public void AnUpgradeRecipeCraftsOnlyNearABenchThatCarriesItItself()
    {
        var firstRecipe = RecipeFor(First);
        var lastRecipe = RecipeFor(Last);
        var inventory = _world.Player.Inventory;
        foreach (var recipe in new[] { firstRecipe, lastRecipe })
        foreach (var ingredient in recipe.Ingredients)
            inventory.Add(ingredient.Id, ingredient.Count * 4);
        var near = inventory.NearStations;
        var eye = new Vector3(8.5f, _y + Camera.EyeHeight, 8.5f);

        // A plain bench in reach: the plain recipes, not the upgraded ones
        PlaceBench(6, 6);
        CraftingStations.Refresh(near, _world.Manager, eye);
        Assert.Contains((int)Bench.Id, near);
        Assert.False(inventory.CanCraft(firstRecipe));
        Assert.False(inventory.TryCraft(firstRecipe));

        // Upgraded with the first: its recipe crafts, the last's still does not
        _world.Set(6, _y, 6, Bench.Id, First.StateBit);
        CraftingStations.Refresh(near, _world.Manager, eye);
        Assert.True(inventory.TryCraft(firstRecipe));
        Assert.False(inventory.CanCraft(lastRecipe));

        // A second bench carrying the last: each recipe crafts at its own bench
        PlaceBench(10, 10, Last.StateBit);
        CraftingStations.Refresh(near, _world.Manager, eye);
        Assert.True(inventory.TryCraft(firstRecipe));
        Assert.True(inventory.TryCraft(lastRecipe));

        // Out of reach of both: refused
        CraftingStations.Refresh(near, _world.Manager,
            eye + new Vector3(PlayerConfig.CraftingStationReachBlocks + 6f, 0f, 0f));
        Assert.False(inventory.CanCraft(firstRecipe));
        Assert.False(inventory.CanCraft(lastRecipe));
    }

    // A recipe needing the upgrade whose every ingredient is one id and whose result is no ingredient of it
    private static CraftingRecipe RecipeFor(StationUpgrade upgrade) =>
        ContentRegistry.CraftingRecipes.First(r => r.StationId == Bench.Id && r.UpgradeIndex == upgrade.Index
            && r.Ingredients.All(i => !i.IsTag) && r.Ingredients.All(i => i.Id != r.ResultId));
}
