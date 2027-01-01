using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Networking;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.UI.Crafting;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.UI.Crafting;

/// <summary>
/// The crafting list spends only what the player picked: a kept way is repeated and never swapped for another, the server
/// keeps the same one from the same intent, and an item standing for two ingredients is not spent once for both.
/// </summary>
public sealed class CraftChoiceTests
{
    public CraftChoiceTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AKeptWayIsRepeatedAndAsksOnceItRunsOut()
    {
        var recipe = ContentRegistry.CraftingRecipes.First(r => !r.NeedsStation && !r.BuiltAtSite && r.Ingredients.Count(i => i.HasAlternatives) == 1);
        var tag = System.Array.FindIndex(recipe.Ingredients, i => i.HasAlternatives);
        var (first, second) = (recipe.Ingredients[tag].AcceptedIds[0], recipe.Ingredients[tag].AcceptedIds[1]);
        ushort[] members = [.. recipe.Ingredients.Select((i, at) => at == tag ? second : i.AcceptedIds[0])];
        var row = new CraftRow(recipe.ResultId, "", [recipe], true);

        Inventory Stocked()
        {
            var pack = Inventory.Empty();
            for (var i = 0; i < members.Length; i++) pack.Add(members[i], recipe.Ingredients[i].Count * 2, autoEquip: false);
            pack.Add(first, recipe.Ingredients[tag].Count, autoEquip: false);
            return pack;
        }

        var client = Stocked();
        var server = Stocked();
        Assert.Equal(CraftPickState.Ask, CraftPick.Of(client, row).State);

        Assert.True(client.Craft(recipe, 1, members));
        Assert.True(InventoryIntentRules.Apply(server, InventoryIntent.Craft(recipe.Name, 1, members), creative: false));

        // The server's snapshot, which is also the save, brings the same way back
        client.Import(server.Export());
        var kept = CraftPick.Of(client, row);
        Assert.Equal(CraftPickState.Ready, kept.State);
        Assert.Equal(members, kept.Shown.Members);

        Assert.True(client.Craft(recipe, 1, kept.Shown.Members));
        Assert.False(client.Craft(recipe, 1, members));
        Assert.Equal(recipe.Ingredients[tag].Count, client.CountFor(first));
        for (var i = 0; i < members.Length; i++)
            if (i != tag) client.Add(members[i], recipe.Ingredients[i].Count, autoEquip: false);
        Assert.Equal(CraftPickState.Ask, CraftPick.Of(client, row).State);
    }

    [Fact]
    public void OneItemPickedForTwoIngredientsMustCoverBoth()
    {
        var item = ContentRegistry.RequireItem("branch").Id;
        var other = ContentRegistry.RequireItem("flint").Id;
        var recipe = new CraftingRecipe("both", ContentRegistry.RequireItem("vine").Id, 1,
            [new CraftingRecipe.Ingredient(item, 2), new CraftingRecipe.Ingredient(0, 1, "any", [item, other])]);
        var pack = Inventory.Empty();
        pack.Add(item, 2, autoEquip: false);

        Assert.False(pack.Craft(recipe, 1, [item, item]));
        Assert.Equal(2, pack.CountFor(item));
        pack.Add(item, 1, autoEquip: false);
        Assert.True(pack.Craft(recipe, 1, [item, item]));
        Assert.Equal(0, pack.CountFor(item));
    }
}
