using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>The pure vessel rules (<see cref="AlloyRules"/>) over synthetic alloys, so they hold whatever the shipped
/// recipes say.</summary>
public sealed class AlloyRulesTests
{
    private const byte A = 1;
    private const byte B = 2;
    private const byte Alloy = 3;
    private const int PartA = 600;
    private const int PartB = 200;

    private static readonly IReadOnlyList<AlloyRecipe> Alloys =
        [new AlloyRecipe("alloy", Alloy, [(A, PartA), (B, PartB)])];

    private static CrucibleComponent Molten(params (byte Material, int Ml)[] metals) =>
        new(metals.Select(m => new CrucibleMetal(m.Material, m.Ml, 0)));

    [Theory]
    [InlineData(600, 200)]
    [InlineData(1300, 450)]
    [InlineData(300, 300)]
    [InlineData(599, 200)]
    public void ResolveConservesEveryMilliliterAndLeavesNoFullSet(int moltenA, int moltenB)
    {
        var before = Molten((A, moltenA), (B, moltenB));
        var after = AlloyRules.Resolve(before, Alloys);

        Assert.Equal(before.TotalMl, after.TotalMl);
        // The parts that went into the alloy are exactly the alloy that came out, in the recipe's ratio
        var usedA = moltenA - after.MoltenOf(A);
        var usedB = moltenB - after.MoltenOf(B);
        Assert.Equal(usedA + usedB, after.MoltenOf(Alloy));
        Assert.Equal(usedA * PartB, usedB * PartA);
        // What is left cannot make another set, and a second pass changes nothing
        Assert.True(after.MoltenOf(A) < PartA || after.MoltenOf(B) < PartB);
        Assert.Equal(after, AlloyRules.Resolve(after, Alloys));
    }

    [Fact]
    public void TheOrderTheMetalsWentInChangesNothing()
    {
        var charges = new (byte Material, int Ml)[] { (A, 200), (A, 200), (B, 100), (A, 200), (B, 100), (B, 100) };
        var results = new[] { charges, charges.Reverse().ToArray(), charges.OrderBy(c => c.Material).ToArray() }
            .Select(order => AlloyRules.Resolve(
                order.Aggregate(default(CrucibleComponent), (c, charge) => c.With(charge.Material, charge.Ml, 0)), Alloys))
            .ToArray();
        Assert.All(results, r => Assert.Equal(results[0], r));
    }
}
