using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>Alloy recipes (<c>data/recipes/alloy</c>) as data.</summary>
public sealed class AlloyRecipeTests
{
    public AlloyRecipeTests() => TestContent.EnsureLoaded();

    [Fact]
    public void EveryShippedAlloyYieldsTheSumOfItsDistinctPartsAndNoAlloyIsAPartOrATwin()
    {
        Assert.NotEmpty(ContentRegistry.AlloyRecipes);
        var results = ContentRegistry.AlloyRecipes.Select(a => a.ResultId).ToHashSet();
        var sets = new List<string>();
        foreach (var alloy in ContentRegistry.AlloyRecipes)
        {
            Assert.Equal(alloy.Parts.Sum(p => p.Ml), alloy.SetMl);
            Assert.DoesNotContain(alloy.ResultId, alloy.Parts.Select(p => p.MaterialId));
            Assert.DoesNotContain(alloy.Parts, p => results.Contains(p.MaterialId));
            sets.Add(string.Join(",", alloy.Parts.Select(p => p.MaterialId).Order()));
        }
        Assert.Equal(sets.Count, sets.Distinct().Count());
    }
}
