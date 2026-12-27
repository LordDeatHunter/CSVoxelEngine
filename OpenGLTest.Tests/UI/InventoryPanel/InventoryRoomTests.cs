using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.Simulation.Chests;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.InventoryPanel;

/// <summary>Whose room a thing takes.</summary>
public sealed class InventoryRoomTests
{
    public InventoryRoomTests() => TestContent.EnsureLoaded();

    private static ushort Lantern => ContentRegistry.RequireBlock("lantern").Id;
    private static ushort Stone => ContentRegistry.RequireBlock("stone").Id;
    private static ushort Bucket => ContentRegistry.RequireItem("iron_bucket").Id;
    private static ushort Pickaxe => ContentRegistry.RequireItem("primitive_pickaxe").Id;
    private static ushort Flint => ContentRegistry.RequireItem("flint").Id;
    private static CraftingRecipe PickaxeRecipe => ContentRegistry.RecipeForResult(Pickaxe)!;

    // An inventory whose tools' room has exactly this many places left, taken by instances
    private static Inventory WithToolRoom(int left)
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(Bucket, Inventory.ToolCapacity - left, autoEquip: false));
        Assert.Equal(left, inventory.RoomFor(Pickaxe));
        return inventory;
    }

    private static void AddMaterials(Inventory inventory, CraftingRecipe recipe)
    {
        foreach (var ingredient in recipe.Ingredients)
            Assert.True(inventory.Add(ingredient.AcceptedIds[0], ingredient.Count, autoEquip: false));
    }

    [Fact]
    public void CraftingAToolNeedsToolsRoomAndNotMaterialsRoom()
    {
        var inventory = WithToolRoom(0);
        AddMaterials(inventory, PickaxeRecipe);
        var session = new CraftingSession();
        session.Select(PickaxeRecipe);
        session.AutoFeed(inventory);
        var craft = InventoryIntent.Craft(PickaxeRecipe.Name, 1,
            PickaxeRecipe.Ingredients.Select(i => i.AcceptedIds[0]).ToArray());

        // The page, the inventory and the server's replay all refuse it, and nothing is spent
        Assert.False(session.IsReady(inventory));
        Assert.False(inventory.CanCraft(PickaxeRecipe));
        Assert.False(InventoryIntentRules.Apply(inventory, craft, creative: false));
        Assert.All(PickaxeRecipe.Ingredients, i => Assert.Equal(i.Count, inventory.CountFor(i.AcceptedIds[0])));

        Assert.True(inventory.RemoveTool(inventory.ToolEntries()[0].InstanceId));
        Assert.True(session.IsReady(inventory));
        Assert.True(InventoryIntentRules.Apply(inventory, craft, creative: false));
        Assert.Equal(1, inventory.CountFor(Pickaxe));
        Assert.Equal(Inventory.ToolCapacity, inventory.UsedOf(InventoryCategory.Tools));
    }

    [Fact]
    public void AToolSpentOnACraftFreesItsPlaceForTheToolItMakes()
    {
        var recipe = ContentRegistry.RecipeByName("webshot_bow")!;
        Assert.Equal(InventoryCategory.Tools, Inventory.RoomOf(recipe.ResultId));
        var spent = recipe.Ingredients.Where(i => Inventory.RoomOf(i.AcceptedIds[0]) == InventoryCategory.Tools)
            .Sum(i => i.Count);
        Assert.True(spent >= recipe.ResultCount);

        var inventory = WithToolRoom(spent);
        inventory.NearStations.Add(recipe.StationKey);
        AddMaterials(inventory, recipe);
        Assert.False(inventory.CanAccept(recipe.ResultId));
        Assert.True(inventory.TryCraft(recipe));
        Assert.Equal(recipe.ResultCount, inventory.CountFor(recipe.ResultId));
    }

    [Fact]
    public void AChestGivesOutOnlyTheToolsThatFit()
    {
        var inventory = WithToolRoom(2);
        var chest = new ChestState(1);
        chest.Set(0, new ChestSlot(Pickaxe, 5, null));

        Assert.Equal(2, ChestTransfer.Withdraw(inventory, chest, 0, 0));
        Assert.Equal(3, chest[0].Count);
        Assert.Equal(0, ChestTransfer.Withdraw(inventory, chest, 0, 0));
        Assert.Equal(3, chest[0].Count);
    }

    [Fact]
    public void AnOverfullSaveLoadsWholeAndTakesNoMoreUntilThereIsRoom()
    {
        const int pickaxes = Inventory.ToolCapacity * 2;
        const int buckets = 8;
        const int lanterns = 9;
        var instances = Enumerable.Repeat(Bucket, buckets).Concat(Enumerable.Repeat(Lantern, lanterns))
            .Select((id, i) => new PlayerSaveData.ToolData { InstanceId = i + 1, Name = SaveNames.NameOf(id) }).ToList();
        var save = new PlayerSaveData.InventoryData
        {
            Blocks = [new() { Name = SaveNames.NameOf(Stone), Count = Inventory.BlockCapacity }],
            Misc =
            [
                new() { Name = SaveNames.NameOf(Flint), Count = Inventory.MiscCapacity - pickaxes },
                new() { Name = SaveNames.NameOf(Pickaxe), Count = pickaxes },
            ],
            Tools = instances,
            Hotbar =
            [
                new() { IsTool = false, Name = SaveNames.NameOf(Pickaxe) },
                new() { IsTool = true, ToolInstance = 1 },
            ],
            Offhand = new() { IsTool = true, ToolInstance = buckets + 1 },
        };

        void HoldsEverything(Inventory held, int flint)
        {
            Assert.Equal(pickaxes, held.CountFor(Pickaxe));
            Assert.Equal(flint, held.CountFor(Flint));
            Assert.Equal(Inventory.BlockCapacity, held.CountFor(Stone));
            Assert.Equal(buckets, held.CountFor(Bucket));
            Assert.Equal(lanterns, held.CountFor(Lantern));
            Assert.Equal(Pickaxe, held.IdAt(0));
            Assert.Equal(Bucket, held.IdAt(1));
            Assert.Equal(Lantern, held.OffhandId);
        }

        var inventory = Inventory.Empty();
        inventory.Import(save);
        HoldsEverything(inventory, Inventory.MiscCapacity - pickaxes);
        foreach (var id in new List<ushort> { Pickaxe, Bucket, Lantern, Stone })
        {
            Assert.Equal(0, inventory.RoomFor(id));
            Assert.False(inventory.Add(id));
        }

        // The materials' room the pickaxes left can be filled, and that too survives a save and a server's snapshot
        Assert.Equal(pickaxes, inventory.AddUpTo(Flint, Inventory.MiscCapacity));
        var reloaded = Inventory.Empty();
        var bytes = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });
        reloaded.Import(PlayerSaveCodec.TryParse(bytes)!.Inventory!);
        HoldsEverything(reloaded, Inventory.MiscCapacity);
        var mirror = Inventory.Empty();
        mirror.Import(InventoryNetCodec.Decode(InventoryNetCodec.Encode(inventory.Export())));
        HoldsEverything(mirror, Inventory.MiscCapacity);

        // One place under the cap, and the tools take again
        inventory.Remove(Pickaxe, inventory.UsedOf(InventoryCategory.Tools) - Inventory.ToolCapacity);
        Assert.False(inventory.Add(Bucket));
        inventory.Remove(Pickaxe, 1);
        Assert.True(inventory.Add(Bucket));
    }
}
