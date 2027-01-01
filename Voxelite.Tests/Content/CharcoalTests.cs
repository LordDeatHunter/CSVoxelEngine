using System.Linq;
using VoxelEngine.Content.Stations;
using VoxelEngine.Items;
using VoxelEngine.Simulation.Lanterns;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Charcoal is coal: every place that takes coal (a tag, a recipe's ingredient, a hearth's fuel, a lantern) takes
/// charcoal too, and it burns as long. Every log chars into charcoal in a kiln's bake chamber, the small way to it.
/// </summary>
public sealed class CharcoalTests
{
    public CharcoalTests() => TestContent.EnsureLoaded();

    private static Item Coal => ContentRegistry.RequireItem("coal");
    private static Item Charcoal => ContentRegistry.RequireItem("charcoal");

    [Fact]
    public void CharcoalBurnsAsLongAsCoal()
    {
        Assert.True(Charcoal.FuelSeconds > 0f);
        Assert.Equal(Coal.FuelSeconds, Charcoal.FuelSeconds);
    }

    [Fact]
    public void EveryTagThatHoldsCoalHoldsCharcoal()
    {
        var tags = ContentRegistry.Tags.Where(t => t.Value.Contains(Coal.Id)).ToList();
        Assert.NotEmpty(tags);
        Assert.All(tags, t => Assert.True(t.Value.Contains(Charcoal.Id), $"tag {t.Key} takes coal but not charcoal"));
    }

    [Fact]
    public void EveryRecipeThatTakesCoalTakesCharcoal()
    {
        var takers = ContentRegistry.Recipes.SelectMany(r => r.Ingredients.Select(i => (r.Name, i)))
            .Where(x => x.i.AcceptedIds.Contains(Coal.Id)).ToList();
        Assert.NotEmpty(takers);
        Assert.All(takers, x => Assert.True(x.i.AcceptedIds.Contains(Charcoal.Id), $"{x.Name} takes coal but not charcoal"));
        // The coke oven's, the campfire's and the machines' own recipes likewise
        var coked = ContentRegistry.DryBurnRecipeForInput(Coal.Id);
        Assert.NotNull(coked);
        Assert.Equal(coked.ResultId, ContentRegistry.DryBurnRecipeForInput(Charcoal.Id)?.ResultId);
        foreach (var cook in ContentRegistry.CookRecipes.Where(c => c.InputId == Coal.Id))
            Assert.Contains(ContentRegistry.CookRecipes, c => c.InputId == Charcoal.Id && c.ResultId == cook.ResultId);
        foreach (var crush in ContentRegistry.CrushRecipes.Where(c => c.Ingredients.Any(i => i.Id == Coal.Id)))
            Assert.Contains(ContentRegistry.CrushRecipes, c => c.Ingredients.Any(i => i.Id == Charcoal.Id) && c.ResultId == crush.ResultId);
    }

    [Fact]
    public void EveryHearthAndLanternThatBurnsCoalBurnsCharcoal()
    {
        var hearths = BlockType.Types.Values
            .SelectMany(t => new[] { (t.Name, Tag: t.Kiln?.FuelTag, Has: t.Kiln != null), (t.Name, Tag: t.Bloomery?.FuelTag, Has: t.Bloomery != null) })
            .Where(h => h.Has && StationFuel.Accepts(h.Tag, Coal)).ToList();
        Assert.NotEmpty(hearths);
        Assert.All(hearths, h => Assert.True(StationFuel.Accepts(h.Tag, Charcoal), $"{h.Name} burns coal but not charcoal"));
        Assert.True(LanternState.Accepts(Coal.Id));
        Assert.True(LanternState.Accepts(Charcoal.Id));
        Assert.Equal(LanternState.Duration(Coal.Id), LanternState.Duration(Charcoal.Id));
    }

    [Fact]
    public void EveryLogCharsIntoCharcoalInTheCokeOvenAndNoKilnMakesEitherFuel()
    {
        var logs = ContentRegistry.Tags["log"];
        Assert.NotEmpty(logs);
        foreach (var log in logs)
            Assert.Equal(Charcoal.Id, ContentRegistry.DryBurnRecipeForInput(log)?.ResultId);
        var dryBurnt = ContentRegistry.DryBurnRecipes.Select(r => r.ResultId).ToHashSet();
        Assert.DoesNotContain(ContentRegistry.BakeRecipes, r => dryBurnt.Contains(r.ResultId));
    }
}
