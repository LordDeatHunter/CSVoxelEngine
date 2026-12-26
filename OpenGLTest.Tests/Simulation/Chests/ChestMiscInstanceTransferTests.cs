using System.Linq;
using System.Text;
using VoxelEngine.Content;
using VoxelEngine.Items;
using VoxelEngine.Networking;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Chests;

/// <summary>Accepted saved misc instances remain complete chest instances during moves and station saves.</summary>
public sealed class ChestMiscInstanceTransferTests
{
    private const int SavedInstanceId = 481;
    private const string SavedDisplayName = "Saved chest copy";

    public ChestMiscInstanceTransferTests() => TestContent.EnsureLoaded();

    [Fact]
    public void ADepositedSavedMiscInstanceCanBeWithdrawnWithRoom()
    {
        var (inventory, itemId) = ImportSavedMiscInstance();
        var source = inventory.GetToolStack(SavedInstanceId)!;
        Assert.Equal(SavedDisplayName, source.ResolvedName);
        var chest = new ChestState(2);

        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.DepositInstance(SavedInstanceId)));
        Assert.Null(inventory.GetToolStack(SavedInstanceId));
        Assert.Equal(0, inventory.SelectedToolInstance);
        Assert.Equal(0, inventory.OffhandToolInstance);
        Assert.True(inventory.Hotbar[0].IsEmpty);
        Assert.Equal(itemId, chest[0].Id);
        Assert.Equal(SavedDisplayName, chest[0].Instance!.ResolvedName);

        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.Withdraw(0, 0)));
        Assert.True(chest.IsEmpty);
        var restoredEntry = Assert.Single(inventory.ToolEntries(), entry => entry.ItemId == itemId);
        Assert.True(restoredEntry.InstanceId > 0);
        Assert.NotEqual(SavedInstanceId, restoredEntry.InstanceId);
        Assert.Equal(SavedDisplayName, inventory.GetToolStack(restoredEntry.InstanceId)!.ResolvedName);
    }

    [Fact]
    public void ADepositedSavedMiscInstanceSurvivesStationSaveReload()
    {
        var (inventory, itemId) = ImportSavedMiscInstance();
        var chest = new ChestState(2);
        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.DepositInstance(SavedInstanceId)));
        Assert.Equal(itemId, chest[0].Id);
        Assert.Equal(SavedDisplayName, chest[0].Instance!.ResolvedName);

        var data = new StationSaveData { Chests = [ChestSaveCodec.Export(4, 5, 6, chest)] };
        var bytes = StationSaveCodec.ToBytes(data);
        var parsed = StationSaveCodec.TryParse(bytes);
        Assert.NotNull(parsed?.Chests);
        var dropped = new System.Collections.Generic.List<string>();
        var restored = ChestSaveCodec.Import(parsed!.Chests![0], dropped)!;
        using var writer = new PacketWriter(NetMessage.ChestContents);
        ChestNetCodec.WriteOpenContents(writer, ChestTarget.AtCell(4, 5, 6), chest);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.ChestContents, reader.Message);
        var networkContents = ChestNetCodec.ReadContents(reader);
        Assert.NotNull(networkContents);
        Assert.Equal(SavedDisplayName, networkContents!.Value.Contents[0].Instance!.ResolvedName);

        Assert.Equal(itemId, restored[0].Id);
        Assert.NotNull(restored[0].Instance);
        Assert.Equal(SavedDisplayName, restored[0].Instance!.ResolvedName);
        Assert.Empty(dropped);
    }

    [Fact]
    public void AFullRoomKeepsAMiscInstanceInTheChestUntilThereIsRoom()
    {
        var (inventory, itemId) = ImportSavedMiscInstance();
        var chest = new ChestState(2);
        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.DepositInstance(SavedInstanceId)));
        // The instance takes the room of the tab that lists it, beside that tab's stacks
        var room = Inventory.RoomOf(itemId)!.Value;
        var fillerId = ItemRegistry.All.First(candidate => candidate.Id != itemId
            && Inventory.CategoryOf(candidate.Id) == InventoryCategory.Misc && Inventory.RoomOf(candidate.Id) == room).Id;
        Assert.True(inventory.Add(fillerId, Inventory.CapacityOf(room)));
        Assert.False(inventory.Add(fillerId));

        Assert.Equal(0, ChestAccess.Apply(inventory, chest, ChestMove.Withdraw(0, 0)));
        Assert.Equal(SavedDisplayName, chest[0].Instance!.ResolvedName);
        Assert.Equal(1, inventory.Remove(fillerId, 1));
        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.Withdraw(0, 0)));
        Assert.True(chest.IsEmpty);
        var restored = Assert.Single(inventory.ToolEntries(), entry => entry.ItemId == itemId);
        Assert.Equal(SavedDisplayName, inventory.GetToolStack(restored.InstanceId)!.ResolvedName);
    }

    [Fact]
    public void AddInstanceStillRejectsAPlaceableBlock()
    {
        var inventory = Inventory.Empty();
        var stone = ContentRegistry.RequireBlock("stone").Id;

        Assert.False(inventory.AddInstance(new ItemStack(0, stone)));
        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Blocks));
        Assert.Equal(0, inventory.UsedOf(InventoryCategory.Tools));
    }

    [Fact]
    public void AStackOfTheSameMiscDefinitionStillUsesTheStackTransferPath()
    {
        var (inventory, itemId) = ImportSavedMiscInstance();
        Assert.False(Inventory.IsInstanceKind(itemId));
        Assert.True(inventory.Add(itemId, 3));
        var chest = new ChestState(2);

        Assert.Equal(2, ChestAccess.Apply(inventory, chest, ChestMove.DepositStack(itemId, 2)));
        Assert.Equal(1, inventory.CountFor(itemId));
        Assert.Equal(2, chest.CountOf(itemId));
        Assert.Null(chest[0].Instance);
    }

    [Fact]
    public void ExhaustedIdsRefuseRestoredMiscWithdrawalWithoutChangingEitherOwner()
    {
        var item = ItemRegistry.All.First(candidate => Inventory.CategoryOf(candidate.Id) == InventoryCategory.Misc);
        var name = SaveNames.NameOf(item.Id)!;
        var json = "{\"Inventory\":{\"Tools\":[{\"InstanceId\":481,\"Name\":\"" + name
            + "\",\"CustomName\":\"Saved chest copy\",\"Enchantments\":{\"preserved\":3}}],"
            + "\"Hotbar\":[{\"IsTool\":true,\"ToolInstance\":481}],"
            + "\"Offhand\":{\"IsTool\":true,\"ToolInstance\":481},"
            + "\"NextToolInstance\":-2147483648}}";
        var saved = PlayerSaveCodec.TryParse(Encoding.UTF8.GetBytes(json));
        Assert.NotNull(saved?.Inventory);
        var inventory = Inventory.Empty();
        inventory.Import(saved!.Inventory!);
        var template = inventory.GetToolStack(481)!;
        Assert.Equal("Saved chest copy", template.ResolvedName);
        Assert.Equal(3, template.EnchantmentLevel("preserved"));
        Assert.Equal(Inventory.ExhaustedInstanceId, inventory.NextToolInstance);

        var chest = new ChestState(2);
        Assert.Equal(1, ChestAccess.Apply(inventory, chest, ChestMove.DepositInstance(481)));
        Assert.True(inventory.UsedOf(InventoryCategory.Tools) < Inventory.ToolCapacity);
        var retained = chest[0].Instance!;
        var chestVersion = chest.Version;
        var inventoryBytes = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });
        var chestBytes = StationSaveCodec.ToBytes(new StationSaveData
            { Chests = [ChestSaveCodec.Export(1, 2, 3, chest)] });
        var knownBefore = inventory.Known.ToHashSet();
        var hotbarBefore = inventory.Hotbar.ToArray();
        var gained = 0;
        inventory.Gained += _ => gained++;

        Assert.Equal(0, ChestAccess.Apply(inventory, chest, ChestMove.Withdraw(0, 0)));

        Assert.Same(retained, chest[0].Instance);
        Assert.Equal(item.Id, chest[0].Id);
        Assert.Equal(chestVersion, chest.Version);
        Assert.Equal("Saved chest copy", retained.ResolvedName);
        Assert.Equal(3, retained.EnchantmentLevel("preserved"));
        Assert.Equal(inventoryBytes, PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() }));
        Assert.Equal(knownBefore, inventory.Known);
        Assert.Equal(hotbarBefore, inventory.Hotbar);
        Assert.Equal(0, gained);

        var reloadedData = StationSaveCodec.TryParse(chestBytes);
        Assert.NotNull(reloadedData?.Chests);
        var dropped = new System.Collections.Generic.List<string>();
        var reloaded = ChestSaveCodec.Import(reloadedData!.Chests![0], dropped)!;
        Assert.Empty(dropped);
        Assert.Equal(item.Id, reloaded[0].Id);
        Assert.Equal("Saved chest copy", reloaded[0].Instance!.ResolvedName);
        Assert.Equal(3, reloaded[0].Instance!.EnchantmentLevel("preserved"));
    }

    private static (Inventory Inventory, ushort ItemId) ImportSavedMiscInstance()
    {
        var item = ItemRegistry.All.First(candidate => Inventory.CategoryOf(candidate.Id) == InventoryCategory.Misc);
        var saveName = SaveNames.NameOf(item.Id)!;
        var json = "{\"Inventory\":{\"Tools\":[{\"InstanceId\":" + SavedInstanceId
            + ",\"Name\":\"" + saveName + "\",\"CustomName\":\"" + SavedDisplayName
            + "\"}],\"Hotbar\":[{\"IsTool\":true,\"ToolInstance\":" + SavedInstanceId
            + "}],\"Offhand\":{\"IsTool\":true,\"ToolInstance\":" + SavedInstanceId
            + "},\"NextToolInstance\":" + (SavedInstanceId + 1) + "}}";
        var parsed = PlayerSaveCodec.TryParse(Encoding.UTF8.GetBytes(json));
        Assert.NotNull(parsed?.Inventory);

        var inventory = Inventory.Empty();
        inventory.Import(parsed!.Inventory!);
        Assert.Equal(item.Id, inventory.GetToolStack(SavedInstanceId)!.DefinitionId);
        Assert.Equal(SavedInstanceId, inventory.SelectedToolInstance);
        Assert.Equal(SavedInstanceId, inventory.OffhandToolInstance);
        return (inventory, item.Id);
    }
}
