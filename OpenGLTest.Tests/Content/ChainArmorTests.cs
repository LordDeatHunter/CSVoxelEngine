using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Items;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// The metal armor as relations over the shipped recipes: every piece of every metal set is hammered on the anvil from
/// that metal's chain with a second input beside it (a lining or plates), never crafted in the pack; the chain is itself
/// forged on the anvil from the metal, in batches, and a piece takes several batches of it; and a full set takes no
/// fewer hammer blows by hand than the set of the metal below it on the ladder.
/// </summary>
public sealed class ChainArmorTests
{
    public ChainArmorTests() => TestContent.EnsureLoaded();

    private static readonly string[] Ladder = ["lead", "bronze", "silver", "iron", "steel", "rimesteel", "magmasteel"];

    private static GearItem[] Pieces(string set) =>
        ItemRegistry.All.OfType<GearItem>().Where(i => i.Info.SetName == set).ToArray();

    // Every forge recipe on the way from the metal to one piece, and the blows they take for that piece
    private static float BlowsFor(WorkRecipe piece)
    {
        var chain = ContentRegistry.WorkRecipeForResult(piece.InputId)
                    ?? ContentRegistry.WorkRecipeForResult(ContentRegistry.QuenchRecipes.First(q => q.ResultId == piece.InputId).InputId)!;
        var chainsPerBatch = (float)chain.ResultCount
                             * (ContentRegistry.QuenchRecipes.FirstOrDefault(q => q.ResultId == piece.InputId)?.ResultCount ?? 1);
        return piece.Hits + chain.Hits * piece.InputCount / chainsPerBatch;
    }

    [Fact]
    public void EveryMetalPieceIsHammeredFromItsChainWithASecondInputAndNeverCrafted()
    {
        foreach (var set in Ladder)
        {
            var pieces = Pieces(set);
            Assert.NotEmpty(pieces);
            foreach (var piece in pieces)
            {
                Assert.Null(ContentRegistry.RecipeForResult(piece.Id));
                var recipe = ContentRegistry.WorkRecipeForResult(piece.Id);
                Assert.True(recipe != null, $"{piece.Name} is not made on a station");
                Assert.Equal("forge", recipe!.Station);
                Assert.NotEqual(0, recipe.ExtraId);
                // The chain is forged (and for a hot coil quenched) on the anvil, in batches, and the piece takes several
                var chain = ContentRegistry.WorkRecipeForResult(recipe.InputId)
                            ?? ContentRegistry.QuenchRecipes.Where(q => q.ResultId == recipe.InputId)
                                .Select(q => ContentRegistry.WorkRecipeForResult(q.InputId)).FirstOrDefault();
                Assert.True(chain is { Station: "forge" }, $"{piece.Name}'s chain is not forged");
                var batch = chain!.ResultCount * (ContentRegistry.QuenchRecipes.FirstOrDefault(q => q.ResultId == recipe.InputId)?.ResultCount ?? 1);
                Assert.True(batch > 1, $"{set} chain comes one at a time");
                Assert.True(recipe.InputCount >= 2 * batch, $"{piece.Name} takes less than two batches of chain");
                Assert.Null(ContentRegistry.RecipeForResult(recipe.InputId));
            }
        }
    }

    [Fact]
    public void AFullSetTakesNoFewerBlowsThanTheSetBelowIt()
    {
        var previous = 0f;
        foreach (var set in Ladder)
        {
            var blows = Pieces(set).Sum(p => BlowsFor(ContentRegistry.WorkRecipeForResult(p.Id)!));
            Assert.True(blows >= previous, $"the {set} set takes fewer blows than the one below it");
            previous = blows;
        }
    }
}
