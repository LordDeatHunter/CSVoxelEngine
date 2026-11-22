using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Recipes;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;
using Xunit;

namespace VoxelEngine.Tests.Simulation;

/// <summary>
/// The pure vessel rules (<see cref="AlloyRules"/>) over synthetic alloys, so they hold whatever the shipped recipes
/// say: a crucible keeps to one metal and a smeltery takes any, every pending metal melts, the molten metals that make a
/// full set become the alloy without gaining or losing a milliliter, leftovers stay as they are, and when two alloys
/// share a metal the one the vessel holds more sets of goes first.
/// </summary>
public sealed class AlloyRulesTests
{
    private const byte A = 1;
    private const byte B = 2;
    private const byte Alloy = 3;
    private const byte Other = 4;
    private const byte C = 5;
    private const byte SecondAlloy = 6;
    private const int PartA = 600;
    private const int PartB = 200;

    private static readonly IReadOnlyList<AlloyRecipe> Alloys =
        [new AlloyRecipe("alloy", Alloy, [(A, PartA), (B, PartB)])];

    // A second alloy sharing part B with the first
    private static readonly IReadOnlyList<AlloyRecipe> SharingAlloys =
    [
        new AlloyRecipe("alloy", Alloy, [(A, PartA), (B, PartB)]),
        new AlloyRecipe("second", SecondAlloy, [(B, 100), (C, 100)]),
    ];

    private static CrucibleComponent Pending(params (byte Material, int Ml)[] metals) =>
        new(metals.Select(m => new CrucibleMetal(m.Material, 0, m.Ml)));

    private static CrucibleComponent Molten(params (byte Material, int Ml)[] metals) =>
        new(metals.Select(m => new CrucibleMetal(m.Material, m.Ml, 0)));

    [Fact]
    public void ACrucibleKeepsToOneMetal()
    {
        Assert.True(AlloyRules.CanMix(default, A, canAlloy: false));
        Assert.True(AlloyRules.CanMix(Pending((A, 100)), A, canAlloy: false));
        Assert.False(AlloyRules.CanMix(Pending((A, 100)), B, canAlloy: false));
        // Molten counts as much as pending does
        Assert.False(AlloyRules.CanMix(new CrucibleComponent(A, 100, 0), B, canAlloy: false));
        // A vessel already mixed elsewhere takes nothing more in a plain kiln, not even its own metals
        Assert.False(AlloyRules.CanMix(Pending((A, 100), (B, 100)), A, canAlloy: false));
    }

    [Fact]
    public void ASmelteryTakesAnyMetal()
    {
        Assert.True(AlloyRules.CanMix(Pending((A, 100)), B, canAlloy: true));
        Assert.True(AlloyRules.CanMix(Pending((A, 100)), Other, canAlloy: true));
        Assert.True(AlloyRules.CanMix(Pending((Other, 100), (Alloy, 800)), A, canAlloy: true));
    }

    [Fact]
    public void EveryPendingMetalMeltsLowestIdFirst()
    {
        Assert.Equal(0, AlloyRules.NextToMelt(Molten((A, 100))));
        Assert.Equal(A, AlloyRules.NextToMelt(Pending((B, PartB - 1), (A, PartA))));
        Assert.Equal(B, AlloyRules.NextToMelt(new CrucibleComponent([new CrucibleMetal(A, 100, 0), new CrucibleMetal(B, 0, 50)])));
    }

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
    public void OnlyMoltenMetalAlloys()
    {
        var unmelted = Pending((A, PartA), (B, PartB));
        Assert.Equal(unmelted, AlloyRules.Resolve(unmelted, Alloys));
    }

    [Fact]
    public void TheAlloyTheVesselHoldsMoreSetsOfTakesASharedMetalFirst()
    {
        // B makes one set of the first alloy, or two of the second: the second has more sets, so it takes B first
        var favorsSecond = AlloyRules.Resolve(Molten((A, PartA), (B, PartB), (C, 200)), SharingAlloys);
        Assert.Equal(PartB + 200, favorsSecond.MoltenOf(SecondAlloy));
        Assert.Equal(0, favorsSecond.MoltenOf(Alloy));
        Assert.Equal(PartA, favorsSecond.MoltenOf(A));

        // Plenty of A and little C: the first alloy has more sets and takes B
        var favorsFirst = AlloyRules.Resolve(Molten((A, PartA * 2), (B, PartB * 2), (C, 100)), SharingAlloys);
        Assert.Equal(2 * (PartA + PartB), favorsFirst.MoltenOf(Alloy));
        Assert.Equal(0, favorsFirst.MoltenOf(SecondAlloy));
        Assert.Equal(100, favorsFirst.MoltenOf(C));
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
