using System.Linq;
using VoxelEngine.Content.Quests;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The sky's own ground is a full material: skystone serves wherever stone does (the same tool rule and drop, every
/// recipe ingredient and crush that takes stone, the quests that count broken stone), and skysoil and sky grass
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
    public void SkystoneIsMinedAndDropsLikeStone()
    {
        Assert.Equal(_stone.RequiresTool, _skystone.RequiresTool);
        Assert.Equal(_stone.Tools, _skystone.Tools);
        Assert.Same(_stone.LootTable, _skystone.LootTable);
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
