using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.Simulation;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.Simulation.Lanterns;
using VoxelEngine.Simulation.Fluids;
using VoxelEngine.UI.InventoryPanel;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>Lantern conservation through the same inventory, click and edit paths the server uses.</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class LanternTests : IDisposable
{
    private readonly SupportTestWorld _test;
    private Inventory Inventory => _test.Player.Inventory;
    private World World => _test.World;
    private static ushort Lantern => ContentRegistry.RequireBlock("lantern").Id;
    private static ushort Burning => BlockType.LitId(Lantern);
    private static ushort Coal => ContentRegistry.RequireItem("coal").Id;
    private static ushort Slime => ContentRegistry.RequireItem("slimeball").Id;
    private static ushort Everfuel => ContentRegistry.RequireItem("everfuel").Id;

    public LanternTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(WorldSeed.Default);
        _test = new SupportTestWorld();
        Inventory.Import(new PlayerSaveData.InventoryData());
        _test.Load(4, _test.Top + 2, 4);
    }
    public void Dispose() => _test.Dispose();

    private ItemStack AcquireLantern()
    {
        Assert.True(Inventory.Add(Lantern));
        var instance = Inventory.ToolEntries().Where(r => r.ItemId == Lantern).Last().InstanceId;
        if (Inventory.SelectedToolInstance != instance) Inventory.EquipTool(Inventory.SelectedIndex, instance);
        return Inventory.GetToolStack(instance)!;
    }
    private LanternState Fuel(ItemStack stack, ushort id, int count)
    {
        Assert.True(Inventory.Add(id, count));
        var state = LanternState.Of(stack)!;
        Assert.Equal(count, state.Move(Inventory, ChestMove.DepositStack(id, count)));
        return state;
    }
    private bool Click(out RightClickOutcome outcome) => World.TryUseSelected(World.InteractionReach, _test.Player.Context, out outcome);
    private void AimAt(Vector3 cell) => _test.Player.Aim(new Vector3(cell.X + .5f, cell.Y + .5f, cell.Z + 2.5f), -Vector3.UnitZ);

    [Fact]
    public void RefusedInstancePickupLeavesEquipmentAndBothFuelOwnersUntouched()
    {
        var stack = AcquireLantern();
        var fuel = Fuel(stack, Coal, 3);
        fuel.Advance(.5f);
        Inventory.Add(_test.Stone, Inventory.BlockCapacity, autoEquip: false);
        Inventory.Select(7);
        var before = InventoryNetCodec.Encode(Inventory.Export());
        Assert.False(DropPickup.Credit(Inventory, Lantern, stack));
        var drops = new DropManager();
        drops.SpawnInstance(stack, _test.Player.Position - Vector3.UnitY * DropManager.CollectHeightOffset,
            Vector3.Zero, delay: 0f);
        var pickup = new DropPickup(World, drops, _test.Manager, null, new VoxelEngine.Particles.FireParticleSystem(),
            serverMode: true, clientMode: false);
        pickup.Update(1d / 60);
        var refused = Assert.Single(drops.Drops);
        Assert.Equal(fuel.Remaining, LanternState.Of(refused.Instance)!.Remaining);
        Assert.False(_test.Player.InventoryChanged);
        Assert.Equal(before, InventoryNetCodec.Encode(Inventory.Export()));
        Assert.Equal(2, fuel.Storage.CountOf(Coal));
        Assert.True(fuel.Remaining > 0f);
    }

    [Fact]
    public void AuthoritativeCraftsConsumeIngredientsAndCreateDistinctEmptyLanterns()
    {
        var recipe = ContentRegistry.CraftingRecipes.First(r => r.ResultId == Lantern);
        var members = recipe.Ingredients.Select(i => i.AcceptedIds[0]).ToArray();
        for (var i = 0; i < recipe.Ingredients.Length; i++)
            Inventory.Add(members[i], recipe.Ingredients[i].Count * 2);
        var intent = InventoryIntent.Craft(recipe.Name, 2, members);
        Assert.True(InventoryIntentRules.Apply(Inventory, intent, creative: false));
        var instances = Inventory.Tools.Where(t => t.DefinitionId == Lantern).ToArray();
        Assert.Equal(recipe.ResultCount * 2, instances.Length);
        Assert.Equal(instances.Length, instances.Select(t => t.InstanceId).Distinct().Count());
        Assert.All(instances, t => Assert.False(LanternState.Of(t)!.HasFuel));
        var fuel = Fuel(instances[0], Coal, 1);
        fuel.Advance(.1f);
        Assert.False(LanternState.Of(instances[1])!.HasFuel);
        Assert.False(InventoryIntentRules.Apply(Inventory, intent, creative: false));
        Assert.DoesNotContain(ContentRegistry.CraftingRecipes, r => r.ResultId == Everfuel);
    }

    [Fact]
    public void FuelIsConsumedOnDemandAndSlimeBurnsForOneQuarter()
    {
        var a = Fuel(AcquireLantern(), Coal, 2);
        var b = Fuel(AcquireLantern(), Slime, 2);
        a.Advance(.25f); b.Advance(.25f);
        Assert.Equal(LanternState.Duration(Coal), (b.Remaining + .25f) / LanternConfig.SlimeDurationShare, 4);
        Assert.Equal(1, a.Storage.CountOf(Coal));
        a.Advance(a.Remaining);
        Assert.Equal(1, a.Storage.CountOf(Coal)); // Exact exhaustion never pre-consumes the next lump.
        a.Advance(.5f);
        Assert.Equal(0, a.Storage.CountOf(Coal));
        Assert.Equal(LanternState.Duration(Coal) - .5f, a.Remaining, 4);
        a.Advance(a.Remaining + 1f);
        Assert.False(a.HasFuel);
        Assert.Equal(0f, a.Fraction);
    }

    [Fact]
    public void TaggedStorageTransfersConserveCountsAndRefuseNonFuelAndInstances()
    {
        var stack = AcquireLantern();
        var state = Fuel(stack, Coal, 3);
        var stone = _test.Stone;
        Inventory.Add(stone, 5);
        var total = Inventory.CountFor(Coal) + state.Storage.CountOf(Coal);
        Assert.Equal(0, state.Move(Inventory, ChestMove.DepositStack(stone, 2)));
        Assert.Equal(0, state.Move(Inventory, ChestMove.DepositInstance(stack.InstanceId)));
        Assert.Equal(2, state.Move(Inventory, ChestMove.Withdraw(0, 2)));
        Assert.Equal(total, Inventory.CountFor(Coal) + state.Storage.CountOf(Coal));
        Assert.Equal(0, state.Move(Inventory, ChestMove.Withdraw(LanternConfig.Slots, 0)));
        Assert.Equal(1, Inventory.CountFor(Lantern));
    }

    [Fact]
    public void ABlastDropsOneCompleteLanternAndTheStaleSweepDoesNotDuplicateIt()
    {
        var state = Fuel(AcquireLantern(), Coal, 3);
        state.Advance(.5f);
        Assert.True(World.TryPlaceSelectedBlockAt(_test.Player.Context, new Vector3(4, _test.Top, 4), Vector3.UnitY));
        var drops = new DropManager();
        drops.InstanceLoot = (id, cell) => World.Lanterns.DropRemoved(id, cell, drops);
        var tnt = new TntManager();
        tnt.Spawn(new Vector3(4, _test.Top + 1, 4), ContentRegistry.RequireBlock("tnt").Id, 0f);
        tnt.Update(.0001f, _test.Manager, drops, new FluidManager(), new FallingBlockManager());
        World.Lanterns.Update(.1f, _test.Manager, drops);
        var drop = Assert.Single(drops.Drops, d => d.BlockId == Lantern);
        Assert.Equal(state.Remaining, LanternState.Of(drop.Instance)!.Remaining);
        Assert.Equal(2, LanternState.Of(drop.Instance)!.Storage.CountOf(Coal));
        Assert.Null(World.Lanterns.Peek((4, _test.Top + 1, 4)));
        var saved = EntitySaveCodec.TryParse(EntitySaveCodec.ToBytes(new EntitySaveData
        {
            Drops = drops.Drops.Select(d => new EntitySaveData.DropData
            {
                Item = SaveNames.NameOf(d.BlockId),
                Instance = d.Instance == null ? null : InventorySaveCodec.ExportInstance(d.Instance, []),
            }).ToList(),
        }))!;
        var persisted = Assert.Single(saved.Drops!, d => d.Item == SaveNames.NameOf(Lantern));
        var restored = InventorySaveCodec.ImportInstance(0, persisted.Instance!, [])!;
        Assert.Equal(state.Remaining, LanternState.Of(restored)!.Remaining);
        Assert.Equal(2, LanternState.Of(restored)!.Storage.CountOf(Coal));
    }

    [Fact]
    public void FullInventoryPickupKeepsThePlacedFuelUntouched()
    {
        var state = Fuel(AcquireLantern(), Coal, 2);
        var cell = new Vector3(4, _test.Top, 4);
        Assert.True(World.TryPlaceSelectedBlockAt(_test.Player.Context, cell, Vector3.UnitY));
        Inventory.Add(_test.Stone, Inventory.BlockCapacity, autoEquip: false);
        var before = InventoryNetCodec.Encode(Inventory.Export());
        AimAt(cell + Vector3.UnitY);
        _test.Player.Context.RemoteSneaking = true;
        Assert.True(Click(out var result)); Assert.Equal(RightClickOutcome.LanternPickup, result);
        Assert.Equal(Burning, _test.IdAt(4, _test.Top + 1, 4));
        Assert.Equal(before, InventoryNetCodec.Encode(Inventory.Export()));
        Assert.Equal(2, LanternState.Of(World.Lanterns.Peek((4, _test.Top + 1, 4)))!.Storage.CountOf(Coal));
        Assert.Equal(2, state.Storage.CountOf(Coal));
    }

    [Fact]
    public void DropPlaceSaveAndWireRoundTripsRetainAnIndividualFuelPayload()
    {
        var stack = AcquireLantern();
        var fuel = Fuel(stack, Coal, 2); fuel.Advance(.75f);
        var remaining = fuel.Remaining;
        var inv = Inventory.Empty(); inv.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(Inventory.Export())));
        var clone = inv.GetToolStack(stack.InstanceId)!;
        Assert.Equal(remaining, LanternState.Of(clone)!.Remaining);
        Assert.True(World.ThrowSelected(false, _test.Player.Position, Vector3.UnitX, Inventory));
        Assert.Null(Inventory.GetToolStack(stack.InstanceId));
        var drop = Assert.Single(World.Drops);
        using var writer = new PacketWriter(NetMessage.EntityList);
        NetEntityCodec.Write(writer, new NetEntity(NetEntityKind.Drop, 1, drop.Position, 0, 0, 0, drop.BlockId,
            drop.Velocity, Instance: InventorySaveCodec.ExportInstance(drop.Instance!, new List<string>())));
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.EntityList, reader.Message);
        var wire = NetEntityCodec.Read(reader);
        var restoredDrop = InventorySaveCodec.ImportInstance(0, wire.Instance!, new List<string>())!;
        Assert.Equal(remaining, LanternState.Of(restoredDrop)!.Remaining);
        Assert.True(DropPickup.Credit(Inventory, wire.ItemId, restoredDrop));
        var instance = Inventory.Tools.Last();
        Assert.Equal(instance.InstanceId, Inventory.SelectedToolInstance);
        Assert.True(World.TryPlaceSelectedBlockAt(_test.Player.Context, new Vector3(4, _test.Top, 4), Vector3.UnitY));
        var saved = StationSaveCodec.TryParse(StationSaveCodec.ToBytes(new StationSaveData { Lanterns = World.Lanterns.Capture() }))!;
        var restored = new LanternManager(); restored.Restore(saved.Lanterns);
        Assert.Equal(remaining, LanternState.Of(restored.Peek((4, _test.Top + 1, 4)))!.Remaining);
        Assert.Equal(1, LanternState.Of(restored.Peek((4, _test.Top + 1, 4)))!.Storage.CountOf(Coal));
    }

    [Fact]
    public void LegacyCountsAndHotbarMigrateWithoutToolCapLossAndSurviveAnotherSave()
    {
        var count = Inventory.ToolCapacity + 3;
        var legacy = new PlayerSaveData.InventoryData
        {
            Blocks = [new() { Name = "block/lantern", Count = count }],
            Hotbar = [new() { IsTool = false, Name = "block/lantern" }],
        };
        var inventory = Inventory.Empty(); inventory.Import(legacy);
        Assert.Equal(count, inventory.CountFor(Lantern));
        Assert.True(inventory.SelectedToolInstance > 0);
        Assert.Equal(Lantern, inventory.SelectedBlockId);
        var reloaded = Inventory.Empty(); reloaded.Import(inventory.Export());
        Assert.Equal(count, reloaded.CountFor(Lantern));
        Assert.Equal(count, reloaded.ToolEntries().Select(t => t.InstanceId).Distinct().Count());
    }
}
