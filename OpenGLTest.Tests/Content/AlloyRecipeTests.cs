using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Recipes;
using Xunit;

namespace VoxelEngine.Tests.Content;

/// <summary>
/// Alloy recipes (<c>data/recipes/alloy</c>) as data: a set yields exactly the sum of its parts,
/// and the loader refuses a recipe a smeltery could not resolve unambiguously (a lone part, a
/// part that is the result, a repeated part, an alloy as a part or a part as an alloy, the same
/// parts as another alloy, an unknown material, an amount out of range).
/// </summary>
public sealed class AlloyRecipeTests
{
    private const string Path = "recipes/alloy/test.json";

    public AlloyRecipeTests() => TestContent.EnsureLoaded();

    private static AlloyRecipeDefinition Definition(string? result, params (string? Fluid, int? Ml)[] parts) => new()
    {
        Result = result,
        Parts = parts.Select(p => new AlloyRecipeDefinition.PartDefinition { Fluid = p.Fluid, Ml = p.Ml }).ToList(),
    };

    // Two molten materials that are no shipped alloy's result and that no shipped alloy takes together, a material that
    // is neither a part nor a result, and a shipped alloy's result
    private static (string Free1, string Free2, string Result, string Alloy) Names()
    {
        bool IsResult(byte id) => ContentRegistry.AlloyRecipes.Any(a => a.ResultId == id);
        bool IsPart(byte id) => ContentRegistry.AlloyRecipes.Any(a => a.HasPart(id));
        var candidates = ContentRegistry.MoltenMaterials.Where(m => !IsResult(m.Id)).ToArray();
        foreach (var a in candidates)
        foreach (var b in candidates)
        {
            if (a.Id >= b.Id) continue;
            if (ContentRegistry.AlloyRecipes.Any(r => r.HasPart(a.Id) && r.HasPart(b.Id) && r.Parts.Count == 2)) continue;
            var result = ContentRegistry.MoltenMaterials.FirstOrDefault(m =>
                m.Id != a.Id && m.Id != b.Id && !IsResult(m.Id) && !IsPart(m.Id));
            if (result == null) continue;
            var alloy = ContentRegistry.MoltenMaterialById(ContentRegistry.AlloyRecipes[0].ResultId)!.Name;
            return (a.Name, b.Name, result.Name, alloy);
        }
        Assert.Fail("the test needs two molten materials no alloy takes together and a third outside every alloy");
        return default;
    }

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

    [Fact]
    public void AWellFormedRecipeCompiles()
    {
        var (free1, free2, result, _) = Names();
        var alloy = RecipeLoader.CompileAlloyRecipe(Definition(result, (free1, 30), (free2, 70)), Path, "test");
        Assert.Equal(ContentRegistry.MoltenMaterialByName(result)!.Id, alloy.ResultId);
        Assert.Equal(100, alloy.SetMl);
    }

    [Fact]
    public void ARecipeACrucibleCouldNotResolveIsRefused()
    {
        var (free1, free2, result, alloy) = Names();
        var bronze = ContentRegistry.AlloyRecipes[0];
        var twinParts = bronze.Parts.Select(p => (ContentRegistry.MoltenMaterialById(p.MaterialId)!.Name, (int?)p.Ml)).ToArray();
        var aPart = twinParts[0].Item1;
        AlloyRecipeDefinition[] bad =
        [
            Definition(result, (free1, 100)),                       // a lone part
            Definition(free1, (free1, 100), (free2, 100)),          // the result is a part
            Definition(result, (free1, 100), (free1, 100)),         // a repeated part
            Definition(result, (free1, 100), (alloy, 100)),         // another alloy as a part
            Definition(aPart, (free1, 100), (free2, 100)),          // a part of another alloy as the result
            Definition(result, twinParts),                          // the same parts as another alloy
            Definition(result, (free1, 100), ("no_such_metal", 100)),
            Definition("no_such_metal", (free1, 100), (free2, 100)),
            Definition(result, (free1, 0), (free2, 100)),
            Definition(result, (free1, null), (free2, 100)),
        ];
        foreach (var definition in bad)
        {
            var error = Assert.Throws<InvalidOperationException>(() => RecipeLoader.CompileAlloyRecipe(definition, Path, "test"));
            Assert.Contains(Path, error.Message);
        }
    }
}
