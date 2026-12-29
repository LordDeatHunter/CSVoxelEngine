using System.IO;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Saves;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Networking.ServerSide;

/// <summary>The inventory intents a client sends the server.</summary>
public sealed class InventoryIntentTests
{
    public InventoryIntentTests() => TestContent.EnsureLoaded();

    private static InventoryIntent RoundTrip(InventoryIntent intent)
    {
        using var writer = new PacketWriter(NetMessage.InventoryRequest);
        InventoryIntentCodec.Write(writer, intent);
        using var reader = new PacketReader(writer.ToArray());
        Assert.Equal(NetMessage.InventoryRequest, reader.Message);
        return InventoryIntentCodec.Read(reader);
    }

    [Fact]
    public void EveryActionRoundTripsTheFieldsItUses()
    {
        Assert.Equal(InventoryIntent.Select(7), RoundTrip(InventoryIntent.Select(7)));
        Assert.Equal(InventoryIntent.Drop(false), RoundTrip(InventoryIntent.Drop(false)));
        Assert.Equal(InventoryIntent.Drop(true), RoundTrip(InventoryIntent.Drop(true)));
        Assert.Equal(InventoryIntent.DropItem(200, 0, true), RoundTrip(InventoryIntent.DropItem(200, 0, true)));
        Assert.Equal(InventoryIntent.DropItem(200, 70001, false), RoundTrip(InventoryIntent.DropItem(200, 70001, false)));
        // A chosen count crosses whole, past any one chest stack
        Assert.Equal(InventoryIntent.DropItem(200, 0, 1234), RoundTrip(InventoryIntent.DropItem(200, 0, 1234)));
        Assert.Equal(InventoryIntent.EquipStackable(4, 200), RoundTrip(InventoryIntent.EquipStackable(4, 200)));
        Assert.Equal(InventoryIntent.EquipTool(9, 31), RoundTrip(InventoryIntent.EquipTool(9, 31)));
        Assert.Equal(InventoryIntent.MoveSlot(2, 7), RoundTrip(InventoryIntent.MoveSlot(2, 7)));
        Assert.Equal(InventoryIntent.ClearSlot(4), RoundTrip(InventoryIntent.ClearSlot(4)));
        Assert.Equal(InventoryIntent.CreativeGrant(17, 100), RoundTrip(InventoryIntent.CreativeGrant(17, 100)));
        Assert.Equal(InventoryIntent.CreativeClear(17), RoundTrip(InventoryIntent.CreativeClear(17)));
        Assert.Equal(InventoryIntent.CreativeClearInstance(70001), RoundTrip(InventoryIntent.CreativeClearInstance(70001)));
        Assert.Equal(InventoryIntent.CreativeQuest("some_quest", true), RoundTrip(InventoryIntent.CreativeQuest("some_quest", true)));
        Assert.Equal(InventoryIntent.CreativeQuest("some_quest", false), RoundTrip(InventoryIntent.CreativeQuest("some_quest", false)));
        Assert.Equal(InventoryIntent.PickBlock(42), RoundTrip(InventoryIntent.PickBlock(42)));
        Assert.Equal(InventoryIntent.SelectStaffSlot(3), RoundTrip(InventoryIntent.SelectStaffSlot(3)));

        // Records compare arrays by reference, so the craft is checked field by field
        var craft = RoundTrip(InventoryIntent.Craft("some_recipe", 3, [5, 6, 7]));
        Assert.Equal(NetInventoryAction.Craft, craft.Action);
        Assert.Equal("some_recipe", craft.Recipe);
        Assert.Equal(3, craft.Count);
        Assert.Equal(new ushort[] { 5, 6, 7 }, craft.Members);

        var bind = RoundTrip(InventoryIntent.BindStaffSlot(2, ["element/fire", "shape/self"]));
        Assert.Equal(NetInventoryAction.BindStaffSlot, bind.Action);
        Assert.Equal(2, bind.Slot);
        Assert.Equal(new[] { "element/fire", "shape/self" }, bind.Parts);

        var clear = RoundTrip(InventoryIntent.ClearStaffSlot(1));
        Assert.Equal(NetInventoryAction.ClearStaffSlot, clear.Action);
        Assert.Equal(1, clear.Slot);

        // A bind with no list goes out empty
        var empty = RoundTrip(new InventoryIntent(NetInventoryAction.BindStaffSlot, Slot: 0));
        Assert.Equal(NetInventoryAction.BindStaffSlot, empty.Action);
        Assert.Empty(empty.Parts!);
    }

    [Fact]
    public void AStructurallyImpossibleIntentIsMalformed()
    {
        // An action byte no build sends
        using (var writer = new PacketWriter(NetMessage.InventoryRequest))
        {
            writer.Write((byte)250);
            using var reader = new PacketReader(writer.ToArray());
            _ = reader.Message;
            Assert.Throws<InvalidDataException>(() => InventoryIntentCodec.Read(reader));
        }

        // More fed members than any recipe can have
        using (var writer = new PacketWriter(NetMessage.InventoryRequest))
        {
            writer.Write((byte)NetInventoryAction.Craft);
            writer.Write("recipe");
            writer.Write(1);
            writer.Write((byte)(InventoryIntentCodec.MaxCraftMembers + 1));
            using var reader = new PacketReader(writer.ToArray());
            _ = reader.Message;
            Assert.Throws<InvalidDataException>(() => InventoryIntentCodec.Read(reader));
        }

        // A frame cut short
        using (var writer = new PacketWriter(NetMessage.InventoryRequest))
        {
            writer.Write((byte)NetInventoryAction.Equip);
            writer.Write(2);
            using var reader = new PacketReader(writer.ToArray());
            _ = reader.Message;
            Assert.Throws<EndOfStreamException>(() => InventoryIntentCodec.Read(reader));
        }
    }

    [Fact]
    public void ARefusedIntentChangesNothing()
    {
        var stone = ContentRegistry.RequireBlock("stone").Id;
        var inventory = Inventory.Empty();
        inventory.Add(stone, 3);
        var before = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });

        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Select(Inventory.SlotCount), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Select(-1), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.EquipStackable(Inventory.OffhandIndex + 1, stone), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Craft("no_such_recipe", 1, []), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.CreativeGrant(stone, 1), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.CreativeGrant(stone, 0), creative: true));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.CreativeClear(stone), creative: false));
        // The world applies the throws; the inventory rules never do
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Drop(true), creative: true));

        var after = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });
        Assert.Equal(before, after);
    }

    [Fact]
    public void AnIdPastTheLoadedContentIsRefusedWithoutThrowing()
    {
        // The first id this build's content does not assign: a client with other content could name it
        var outside = BlockTables.IdCount;
        var inventory = Inventory.Empty();
        var before = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });

        Assert.False(InventoryIntentRules.Apply(inventory,
            new InventoryIntent(NetInventoryAction.CreativeGrant, Id: outside, Count: 1), creative: true));
        Assert.False(InventoryIntentRules.Apply(inventory,
            new InventoryIntent(NetInventoryAction.CreativeClear, Id: outside), creative: true));
        Assert.False(InventoryIntentRules.Apply(inventory,
            new InventoryIntent(NetInventoryAction.PickBlock, Id: outside), creative: true));
        Assert.False(InventoryIntentRules.Apply(inventory,
            new InventoryIntent(NetInventoryAction.Equip, Slot: 0, Id: outside), creative: true));

        var after = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() });
        Assert.Equal(before, after);
    }

    [Fact]
    public void ACraftMustFeedEveryIngredientWithAMemberItAccepts()
    {
        // The first recipe an inventory holding exactly its first-member ingredients can craft
        CraftingRecipe? recipe = null;
        Inventory? inventory = null;
        ushort[] members = [];
        foreach (var candidate in ContentRegistry.CraftingRecipes)
        {
            var stocked = Inventory.Empty();
            var fed = new ushort[candidate.Ingredients.Length];
            for (var i = 0; i < fed.Length; i++)
            {
                fed[i] = candidate.Ingredients[i].AcceptedIds[0];
                stocked.Add(fed[i], candidate.Ingredients[i].Count);
            }
            if (fed.Length == 0 || !stocked.CanCraftBatch(candidate, 1, (index, _) => fed[index]))
                continue;
            (recipe, inventory, members) = (candidate, stocked, fed);
            break;
        }
        Assert.NotNull(recipe);
        Assert.NotNull(inventory);
        var before = PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory!.Export() });

        // One member short, or a batch outside 1..MaxBatch: refused before anything is spent
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Craft(recipe.Name, 1, members[..^1]), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Craft(recipe.Name, 0, members), creative: false));
        Assert.False(InventoryIntentRules.Apply(inventory, InventoryIntent.Craft(recipe.Name, VoxelEngine.UI.Crafting.CraftOptions.MaxBatch + 1, members), creative: false));
        Assert.Equal(before, PlayerSaveCodec.ToBytes(new PlayerSaveData { Inventory = inventory.Export() }));

        // Fed exactly, it crafts
        Assert.True(InventoryIntentRules.Apply(inventory, InventoryIntent.Craft(recipe.Name, 1, members), creative: false));
        Assert.True(inventory.CountFor(recipe.ResultId) > 0);
    }
}
