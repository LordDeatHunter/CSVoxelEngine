using VoxelEngine.Content.Recipes;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// A full fluid bucket spent in a craft leaves its empty bucket (<see cref="Items.Item.CraftRemainderId"/>): the oil
/// bucket in the temporary plastic recipe comes back as a bucket, and the craft is refused when there is no room for it.
/// </summary>
public sealed class CraftRemainderTests
{
    private static ushort OilBucket => ContentRegistry.RequireItem("oil_bucket").Id;
    private static ushort Bucket => ContentRegistry.RequireItem("iron_bucket").Id;
    private static ushort Coal => ContentRegistry.RequireItem("coal").Id;
    private static ushort Plastic => ContentRegistry.RequireItem("plastic_bar").Id;
    private static CraftingRecipe PlasticRecipe => ContentRegistry.RecipeByName("plastic_bar_from_oil")!;

    public CraftRemainderTests() => TestContent.EnsureLoaded();

    [Fact]
    public void AnOilBucketSpentOnPlasticComesBackEmpty()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(OilBucket));
        Assert.True(inventory.Add(Coal));
        inventory.NearStations.Add(PlasticRecipe.StationKey);

        Assert.True(inventory.TryCraft(PlasticRecipe));

        Assert.Equal(PlasticRecipe.ResultCount, inventory.CountFor(Plastic));
        Assert.Equal(0, inventory.CountFor(OilBucket));
        Assert.Equal(1, inventory.CountFor(Bucket));
        Assert.Equal(0, inventory.CountFor(Coal));
    }

    [Fact]
    public void OnlyAFullFluidBucketLeavesARemainder()
    {
        Assert.Equal(Bucket, ContentRegistry.RequireItem("oil_bucket").CraftRemainderId);
        Assert.Equal(Bucket, ContentRegistry.RequireItem("water_bucket").CraftRemainderId);
        // The empty bucket's use scoops (its use result is a full bucket), and a plain material has no use at all
        Assert.Equal(0, ContentRegistry.RequireItem("iron_bucket").CraftRemainderId);
        Assert.Equal(0, ContentRegistry.RequireItem("coal").CraftRemainderId);
    }

    [Fact]
    public void ACraftWithNoRoomForTheEmptyBucketIsRefused()
    {
        var inventory = Inventory.Empty();
        Assert.True(inventory.Add(OilBucket));
        Assert.True(inventory.Add(Coal));
        inventory.NearStations.Add(PlasticRecipe.StationKey);
        // Fill the tool pool to the brim: the oil bucket's slot frees for the empty one, so the craft still fits
        var tools = Inventory.CategoryOf(Bucket)!.Value;
        while (inventory.UsedOf(tools) < Inventory.CapacityOf(tools))
            Assert.True(inventory.Add(Bucket));
        Assert.True(inventory.CanCraft(PlasticRecipe));
        // Full materials leave no room for the plastic: refused, and nothing is spent
        var materials = Inventory.CategoryOf(Plastic)!.Value;
        var filler = ContentRegistry.RequireItem("plank").Id;
        Assert.True(inventory.Add(filler, Inventory.CapacityOf(materials) - inventory.UsedOf(materials)));
        Assert.False(inventory.TryCraft(PlasticRecipe));
        Assert.Equal(1, inventory.CountFor(OilBucket));
    }
}
