using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Interaction;
using VoxelEngine.Simulation.Logistics;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>
/// The smeltery (the alloy furnace, its own vessel) in a live world, through the player's right-click chain: a metal in
/// hand charges it straight in, an empty hand claims the click for its metal list, a pick through the smeltery's clicks
/// says what its faucets pour, and a right-click on a faucet set against it pours that metal into the mold under the
/// faucet and stops it again; iron blooms and coke pack into its carburizer by hand and a bellows at a tuyere heats it;
/// and water quenches a hot forged part in hand.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class SmelteryWorldTests : IDisposable
{
    private SupportTestWorld? _world;

    public SmelteryWorldTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
    }

    public void Dispose() => _world?.Dispose();

    private static BlockType Smeltery => BlockType.Types.Values.First(t => t.Kiln is { IsVessel: true });

    private Vector3 BuildSmeltery()
    {
        _world = new SupportTestWorld();
        var anchor = new Vector3(2, _world.Top + 1, 2);
        _world.Load(6, _world.Top + 3, 6);
        var size = Smeltery.CubeSize();
        foreach (var (dx, dy, dz) in CubeCells.Offsets(size))
            _world.Set((int)anchor.X + dx, (int)anchor.Y + dy, (int)anchor.Z + dz, Smeltery.CubeSource());
        Assert.True(_world.World.Edits.TryConvertMultiblock(anchor + new Vector3(1, 1, size - 1), Vector3.UnitZ,
            Smeltery, -Vector3.UnitZ));
        return anchor;
    }

    // Selects the first hotbar slot that holds nothing
    private static void EmptyHand(Inventory inventory)
    {
        for (var i = 0; i < Inventory.SlotCount && inventory.HeldItem != null; i++)
            inventory.Select(i);
        Assert.Null(inventory.HeldItem);
    }

    private bool Use(out RightClickOutcome outcome) =>
        _world!.World.RightClick.TryUseSelected(World.InteractionReach, _world.Player.Context, out outcome);

    [Fact]
    public void AMetalInHandChargesItAndAnEmptyHandOpensItsMetalList()
    {
        var anchor = BuildSmeltery();
        var player = _world!.Player;
        var inventory = player.Inventory;
        var copper = ContentRegistry.RequireItem("copper_ingot").Id;
        var melt = ContentRegistry.MeltRecipeForInput(copper)!;
        Assert.True(inventory.Add(copper, 2));

        // From in front of the firemouth, looking north at the middle of the front face
        var front = anchor + new Vector3(1.5f, 1.5f, Smeltery.CubeSize());
        var eye = front + new Vector3(0f, 0f, 2.5f);
        player.Aim(eye, Vector3.Normalize(front - eye));
        Assert.True(inventory.PickBlock(copper));
        Assert.True(Use(out _));
        var state = _world.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        Assert.Equal(melt.AmountMl, state.Contents.PendingOf(melt.MaterialId));
        Assert.False(state.HasCrucible);

        // An empty hand claims the click for the list, and the list's pick is what the faucets pour
        EmptyHand(inventory);
        Assert.True(Use(out var outcome));
        Assert.Equal(RightClickOutcome.MetalList, outcome);
        state.Contents = state.Contents.With(melt.MaterialId, melt.AmountMl, -melt.AmountMl);
        Assert.True(_world.World.Interactions.Smeltery.Select(_world.World.RightClick.LastMetalListCell, melt.MaterialId));
        Assert.Equal(melt.MaterialId, state.SelectedMaterial);
    }

    [Fact]
    public void BloomsAndCokePackInByHandAndABellowsAtATuyereHeatsTheCarburizer()
    {
        var anchor = BuildSmeltery();
        var state = _world!.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        var profile = state.Profile.Carburize!;
        var player = _world.Player;
        var inventory = player.Inventory;
        // A bloom straight from the bloomery: a cold one would heat here instead
        var bloom = HotMetals.HotOf(profile.InputId);
        Assert.True(inventory.Add(bloom));
        Assert.True(inventory.Add(profile.CarburizerId));
        Assert.True(inventory.Add(profile.Fitting!.ItemId));
        var front = anchor + new Vector3(1.5f, 1.5f, Smeltery.CubeSize());
        var eye = front + new Vector3(0f, 0f, 2.5f);
        player.Aim(eye, Vector3.Normalize(front - eye));
        // A bloom is refused until the retort is fitted
        Assert.True(inventory.PickBlock(bloom));
        Assert.True(Use(out _));
        Assert.Equal(0, state.Carburizer.Blooms);
        Assert.True(inventory.PickBlock(profile.Fitting.ItemId));
        Assert.True(Use(out _));
        Assert.True(state.Carburizer.Fitted);
        Assert.True(inventory.PickBlock(bloom));
        Assert.True(Use(out _));
        Assert.True(inventory.PickBlock(profile.CarburizerId));
        Assert.True(Use(out _));
        Assert.True(state.Carburizer.HasPair);

        var coal = ContentRegistry.RequireItem("coal");
        Assert.True(_world.World.Stations.Kilns.TryAddFuel(anchor, coal));
        Assert.True(_world.World.Stations.Kilns.Ignite(anchor));

        // A bellows on the first tuyere cell of the structure as it was built
        var size = Smeltery.CubeSize();
        var tuyere = Enumerable.Range(-1, size + 2)
            .SelectMany(dx => Enumerable.Range(-1, size + 2).Select(dz => (dx, 0, dz)))
            .First(d => profile.IsTuyere(d, state.Facing, size));
        var bellows = new Vector3(anchor.X + tuyere.dx, anchor.Y, anchor.Z + tuyere.dz);
        _world.Set((int)bellows.X, (int)bellows.Y, (int)bellows.Z, BlockType.Types.Values.First(b => b.IsBellows).Id);
        var feetOnTop = bellows + new Vector3(0.5f, 1f, 0.5f);
        state.Carburizer.Heat = 0.2f;
        Assert.True(_world.World.Stations.PressBellows(feetOnTop, 0.3f, 1.2f));
        Assert.True(state.Carburizer.Heat > 0.2f);
    }

    [Fact]
    public void ARightClickOnWaterWetsFlourButNoLongerCoolsHotMetal()
    {
        _world = new SupportTestWorld();
        var (x, y, z) = (6, _world.Top + 1, 6);
        _world.Load(x, y, z);
        _world.Set(x, y, z, ContentRegistry.RequireBlock("water").Id);
        var recipe = ContentRegistry.QuenchRecipes.First();
        var player = _world.Player;
        var inventory = player.Inventory;
        Assert.True(inventory.Add(recipe.InputId));
        Assert.True(inventory.PickBlock(recipe.InputId));
        var target = new Vector3(x + 0.5f, y + 0.5f, z + 0.5f);
        var eye = target + new Vector3(0f, 1.6f, 2f);
        player.Aim(eye, Vector3.Normalize(target - eye));

        Assert.True(Use(out _));
        Assert.Equal(0, inventory.CountFor(recipe.InputId));
        Assert.Equal(recipe.ResultCount, inventory.CountFor(recipe.ResultId));

        var hot = HotMetals.Pairs.Values.First();
        Assert.True(inventory.Add(hot));
        Assert.True(inventory.PickBlock(hot));
        Use(out _);
        Assert.Equal((1, 0), (inventory.CountFor(hot), inventory.CountFor(HotMetals.ColdOf(hot))));
    }

    [Fact]
    public void AFaucetAgainstItPoursIntoTheMoldBelowAndStopsOnASecondClick()
    {
        var anchor = BuildSmeltery();
        var state = _world!.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        var copper = ContentRegistry.MoltenMaterialByName("copper")!.Id;
        var recipe = ContentRegistry.CastRecipesList.First(r => r.MaterialId == copper && r.AmountMl > 100);
        state.Contents = new CrucibleComponent(copper, recipe.AmountMl * 2, 0);

        // A faucet against the east wall, a mold under it
        var faucet = anchor + new Vector3(Smeltery.CubeSize(), 1, 1);
        var mold = faucet - Vector3.UnitY;
        _world.Set((int)mold.X, (int)mold.Y, (int)mold.Z, recipe.MoldId);
        _world.Set((int)faucet.X, (int)faucet.Y, (int)faucet.Z, ContentRegistry.RequireBlock("faucet").Id);

        var player = _world.Player;
        var inventory = player.Inventory;
        EmptyHand(inventory);
        var target = faucet + new Vector3(0.5f, 0.6f, 0.5f);
        var eye = target + new Vector3(2.5f, 0f, 0f);
        player.Aim(eye, Vector3.Normalize(target - eye));
        Assert.True(Use(out _));
        var cast = _world.World.Stations.Casting.StateAt((int)mold.X, (int)mold.Y, (int)mold.Z);
        Assert.NotNull(cast);
        Assert.True(cast!.Pouring);

        _world.World.Stations.Casting.Update(0.5f, _world.Manager, _world.World.DropSpawner, player.Context, World.InteractionReach,
            _world.World.Stations.Kilns);
        Assert.True(cast.FilledMl > 0);
        Assert.Equal(recipe.AmountMl * 2 - cast.FilledMl, state.Contents.MoltenOf(copper));

        // A second click stops it, keeping what was poured
        Assert.True(Use(out _));
        Assert.False(cast.Pouring);
        var kept = cast.FilledMl;
        _world.World.Stations.Casting.Update(0.5f, _world.Manager, _world.World.DropSpawner, player.Context, World.InteractionReach,
            _world.World.Stations.Kilns);
        Assert.Equal(kept, cast.FilledMl);
    }

    /// <summary>A bucket never goes into the furnace: it takes the molten metal standing in it, at the furnace and at its
    /// faucet, up to what it holds.</summary>
    [Fact]
    public void ABucketInHandFillsWithTheMoltenMetalAndNeverGoesIn()
    {
        var anchor = BuildSmeltery();
        var state = _world!.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        var copper = ContentRegistry.MoltenMaterialByName("copper")!.Id;
        var inventory = _world.Player.Inventory;
        EmptyHand(inventory);
        var bucket = ContentRegistry.RequireItem("iron_bucket");
        Assert.True(inventory.AddInstance(new ItemStack(1, bucket)));
        var instance = inventory.ToolEntries().Last(t => t.ItemId == bucket.Id).InstanceId;
        if (inventory.SelectedToolInstance != instance) Assert.True(inventory.EquipTool(inventory.SelectedIndex, instance));

        var front = anchor + new Vector3(1.5f, 1.5f, Smeltery.CubeSize());
        var eye = front + new Vector3(0f, 0f, 2.5f);
        _world.Player.Aim(eye, Vector3.Normalize(front - eye));
        Assert.True(Use(out _));
        Assert.Equal(bucket.Id, inventory.GetToolStack(instance)!.Item.Id);
        Assert.Equal(0, state.Bake.InputCount);

        state.Contents = new CrucibleComponent(copper, 300, 0);
        Assert.True(Use(out _));
        Assert.Equal(300, inventory.GetToolStack(instance)!.Get<CrucibleComponent>().MoltenOf(copper));
        Assert.Equal(0, state.Contents.MoltenMl);

        var faucet = anchor + new Vector3(Smeltery.CubeSize(), 1, 1);
        _world.Set((int)faucet.X, (int)faucet.Y, (int)faucet.Z, ContentRegistry.RequireBlock("faucet").Id);
        var target = faucet + new Vector3(0.5f, 0.6f, 0.5f);
        eye = target + new Vector3(2.5f, 0f, 0f);
        _world.Player.Aim(eye, Vector3.Normalize(target - eye));
        var capacity = inventory.GetToolStack(instance)!.Item.CrucibleCapacityMl;
        state.Contents = new CrucibleComponent(copper, capacity, 0);
        Assert.True(Use(out _));
        Assert.Equal(capacity, inventory.GetToolStack(instance)!.Get<CrucibleComponent>().MoltenOf(copper));
        Assert.Equal(300, state.Contents.MoltenOf(copper));
    }

    [Fact]
    public void AFluidPipePullingFromItPoursItsMetalIntoAMoldAtTheOtherEndWithNoStream()
    {
        var anchor = BuildSmeltery();
        var state = _world!.World.Stations.Kilns.StateAt((int)anchor.X, (int)anchor.Y, (int)anchor.Z)!;
        var copper = ContentRegistry.MoltenMaterialByName("copper")!.Id;
        var recipe = ContentRegistry.CastRecipesList.First(r => r.MaterialId == copper && r.AmountMl > 100);
        state.Contents = new CrucibleComponent(copper, recipe.AmountMl * 2, 0);

        // A fluid pipe against the east wall at the floor, a mold east of the pipe
        var pipe = anchor + new Vector3(Smeltery.CubeSize(), 0, 1);
        var mold = pipe + Vector3.UnitX;
        _world.Set((int)pipe.X, (int)pipe.Y, (int)pipe.Z, ContentRegistry.RequireBlock("fluid_pipe").Id);
        _world.Set((int)mold.X, (int)mold.Y, (int)mold.Z, recipe.MoldId);
        var pipes = _world.World.Stations.FluidPipes;
        void Transfer() => pipes.Update(PipeConfig.FluidTransferSeconds, _world.Manager, _world.World.Stations.Smithing.Barrels,
            _ => false, (_, _) => false);
        var key = ((int)pipe.X, (int)pipe.Y, (int)pipe.Z);

        // Both ends deliver by default: nothing pours
        Transfer();
        Assert.Null(_world.World.Stations.Casting.StateAt((int)mold.X, (int)mold.Y, (int)mold.Z));

        // The smeltery's side pulls: the mold starts pouring the smeltery's metal, drawn without a faucet's stream
        const int west = 2;
        pipes.Ports.Set(key, west, SideRole.Input);
        Transfer();
        var cast = _world.World.Stations.Casting.StateAt((int)mold.X, (int)mold.Y, (int)mold.Z);
        Assert.True(cast is { Pouring: true, FromFaucet: false });
        _world.World.Stations.Casting.Update(0.5f, _world.Manager, _world.World.DropSpawner, _world.Player.Context,
            World.InteractionReach, _world.World.Stations.Kilns);
        Assert.True(cast!.FilledMl > 0);
        Assert.Equal(recipe.AmountMl * 2 - cast.FilledMl, state.Contents.MoltenOf(copper));
    }
}
