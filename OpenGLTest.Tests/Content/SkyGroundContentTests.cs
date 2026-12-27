using System.Linq;
using VoxelEngine.Content.Quests;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The sky's own ground is a full material: skystone serves wherever stone does (the same tool rule, every
/// recipe ingredient and crush that takes stone, the quests that count broken stone), the cobble it breaks into wherever
/// cobblestone does, and skysoil and sky grass
/// wherever dirt and grass do (tilling, worms, the tags that list the ground's soil), with the sky grass spreading over
/// its own soil and falling back to it.
/// </summary>
public sealed class SkyGroundContentTests
{
    private readonly BlockType _stone;
    private readonly BlockType _skystone;
    private readonly BlockType _dirt;
    private readonly BlockType _skysoil;
    private readonly BlockType _grass;
    private readonly BlockType _skyGrass;

    public SkyGroundContentTests()
    {
        TestContent.EnsureLoaded();
        _stone = ContentRegistry.RequireBlock("stone");
        _skystone = ContentRegistry.RequireBlock("skystone");
        _dirt = ContentRegistry.RequireBlock("dirt");
        _skysoil = ContentRegistry.RequireBlock("skysoil");
        _grass = ContentRegistry.RequireBlock("grass");
        _skyGrass = ContentRegistry.RequireBlock("sky_grass");
    }

    [Fact]
    public void SkystoneIsMinedLikeStoneAndBreaksIntoItsOwnCobble()
    {
        Assert.Equal(_stone.RequiresTool, _skystone.RequiresTool);
        Assert.Equal(_stone.Tools, _skystone.Tools);
        // One cobble of its own kind for each drop of stone's
        var cobble = ContentRegistry.RequireBlock("cobblestone").Id;
        var skyCobble = ContentRegistry.RequireBlock("cobbled_skystone").Id;
        Assert.Equal(_stone.LootTable!.AllEntries().Select(e => e.Item == cobble ? skyCobble : e.Item),
            _skystone.LootTable!.AllEntries().Select(e => e.Item));
    }

    [Fact]
    public void CobbledSkystoneServesWhereverCobblestoneDoes()
    {
        var cobble = ContentRegistry.RequireBlock("cobblestone");
        var skyCobble = ContentRegistry.RequireBlock("cobbled_skystone");
        Assert.Equal(cobble.RequiresTool, skyCobble.RequiresTool);
        Assert.Equal(cobble.Tools, skyCobble.Tools);

        // Everything but cutting the block into its own slabs, stairs and walls, which each cobble does for itself
        var taking = ContentRegistry.Recipes.Where(r => r.Ingredients.Any(i => i.Accepts(cobble.Id)))
            .Where(r => BlockType.ById[r.ResultId]?.Name.StartsWith("cobblestone_") != true).ToList();
        Assert.NotEmpty(taking);
        foreach (var recipe in taking)
            Assert.True(recipe.Ingredients.Any(i => i.Accepts(skyCobble.Id)), $"recipe {recipe.Name} takes cobblestone but not cobbled skystone");
        foreach (var part in new[] { "slab", "stairs", "wall" })
            Assert.Contains(ContentRegistry.Recipes, r => r.ResultId == ContentRegistry.RequireBlock("cobbled_skystone_" + part).Id
                                                          && r.Ingredients.Any(i => i.Accepts(skyCobble.Id)));

        foreach (var crush in ContentRegistry.CrushRecipes.Where(c => c.InputId == cobble.Id))
            Assert.Contains(ContentRegistry.CrushRecipes, c => c.InputId == skyCobble.Id && c.ResultId == crush.ResultId
                                                                && c.ResultCount == crush.ResultCount);
        foreach (var (tag, members) in ContentRegistry.Tags.Where(t => t.Value.Contains(cobble.Id)))
            Assert.True(members.Contains(skyCobble.Id), $"tag {tag} lists cobblestone but not cobbled skystone");
    }

    [Fact]
    public void EveryRecipeAndCrushThatTakesStoneTakesSkystone()
    {
        var takingStone = 0;
        foreach (var recipe in ContentRegistry.Recipes)
        foreach (var ingredient in recipe.Ingredients.Where(i => i.Accepts(_stone.Id)))
        {
            takingStone++;
            Assert.True(ingredient.Accepts(_skystone.Id), $"recipe {recipe.Name} takes stone but not skystone");
        }

        Assert.True(takingStone > 0);
        foreach (var crush in ContentRegistry.CrushRecipes.Where(c => c.InputId == _stone.Id))
            Assert.Contains(ContentRegistry.CrushRecipes, c => c.InputId == _skystone.Id && c.ResultId == crush.ResultId
                                                                && c.ResultCount == crush.ResultCount);
    }

    [Fact]
    public void EveryQuestThatCountsBrokenStoneCountsSkystone()
    {
        var counting = QuestRegistry.Book.Quests.SelectMany(q => q.Requirements)
            .Where(r => r.Counts(QuestRequirementKind.Break, _stone.Id)).ToList();
        Assert.NotEmpty(counting);
        Assert.All(counting, r => Assert.True(r.Counts(QuestRequirementKind.Break, _skystone.Id)));
    }

    [Fact]
    public void SkysoilAndSkyGrassServeWhereverDirtAndGrassDo()
    {
        foreach (var (ground, sky) in new[] { (_dirt, _skysoil), (_grass, _skyGrass) })
        {
            Assert.Equal(ground.TillsToId, sky.TillsToId);
            Assert.Equal(ground.Worms, sky.Worms);
            foreach (var (tag, members) in ContentRegistry.Tags.Where(t => t.Value.Contains(ground.Id)))
                Assert.True(members.Contains(sky.Id), $"tag {tag} lists {ground.Name} but not {sky.Name}");
        }
    }

    [Fact]
    public void SkyGrassSpreadsOverSkysoilAndDiesBackToIt()
    {
        Assert.Equal(_grass.RandomTick, _skyGrass.RandomTick);
        Assert.Equal(_skysoil.Id, _skyGrass.RandomTickTargetId);
        Assert.Equal(_skysoil.Id, _skyGrass.RandomTickBecomesId);
        Assert.Contains(_skyGrass.LootTable!.AllEntries(), e => e.Item == _skysoil.Id);
    }
}
