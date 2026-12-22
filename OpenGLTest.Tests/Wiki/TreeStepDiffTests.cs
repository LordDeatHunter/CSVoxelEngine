using System.Collections.Generic;
using VoxelEngine.Tests.Support;
using VoxelEngine.WikiExport;
using VoxelEngine.WorldGen.Trees;
using Xunit;

namespace VoxelEngine.Tests.Wiki;

public class TreeStepDiffTests
{
    private static readonly TreeStepDiff.Cell Wood = new(TreeStepDiff.WoodKind, 3);
    private static readonly TreeStepDiff.Cell Leaf = new(TreeStepDiff.LeafKind, 5);

    [Fact]
    public void TheDiffOfTwoEqualMapsIsEmpty()
    {
        var map = new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> { [(0, 1, 0)] = Wood, [(0, 2, 0)] = Leaf };
        var step = TreeStepDiff.Between(map, new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell>(map));
        Assert.Empty(step.Set);
        Assert.Empty(step.Del);
    }

    [Fact]
    public void AChangedStateIsWrittenAndAVanishedCellIsRemoved()
    {
        var before = new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> { [(0, 1, 0)] = Wood, [(1, 1, 0)] = Leaf };
        var after = new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> { [(0, 1, 0)] = new(TreeStepDiff.WoodKind, 9) };

        var step = TreeStepDiff.Between(before, after);

        Assert.Equal([0, 1, 0, 0, 9], step.Set);
        Assert.Equal([1, 1, 0], step.Del);
    }

    [Fact]
    public void ReplayingEveryStepReproducesTheGrownTreeAtThatStepForEverySpecies()
    {
        TestContent.EnsureLoaded();
        foreach (var species in TreeSpeciesRegistry.All)
        {
            // The exporter's own map of each step, which is CellsAt at that step's pulse count
            var grown = new List<Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell>>();
            var steps = TreeExporter.GrowSteps(species, WorldSeed.Default, out _, out var pulses, grown);
            Assert.Equal(pulses.Count, steps.Count);
            // Every pulse up to maturity is a step, so the slider's maturity index is the maturity pulse count
            for (var n = 0; n <= species.MaturityStepsMax; n++) Assert.Equal(n, pulses[n]);

            var replayed = new Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell>();
            for (var n = 0; n < steps.Count; n++)
            {
                TreeStepDiff.Apply(replayed, steps[n]);
                Assert.True(grown[n].Count == replayed.Count && !MissingOrDifferent(grown[n], replayed),
                    $"{species.Name} diverges from its grown tree at step {n} ({pulses[n]} pulses)");
            }
        }
    }

    [Fact]
    public void AFedSpeciesIsExportedPastMaturityUntilFeedingAddsNothingAndItsSpiralIsItsOwnKind()
    {
        TestContent.EnsureLoaded();
        var stalk = TreeSpeciesRegistry.Require("magic_stalk");
        var pulses = TreeExporter.PulsesOf(stalk, WorldSeed.Default);
        Assert.True(pulses[^1] > stalk.MaturityStepsMax * 10, $"the stalk's samples stop at {pulses[^1]} pulses");
        for (var n = 1; n < pulses.Count; n++) Assert.True(pulses[n] > pulses[n - 1]);

        var full = TreeExporter.CellsAt(stalk, WorldSeed.Default, pulses[^1], 0);
        Assert.Contains(full.Values, c => c.Kind == TreeStepDiff.OtherKind);
        Assert.Contains(full.Values, c => c.Kind == TreeStepDiff.LeafKind);

        // A species with no ceiling stops at maturity
        var oak = TreeSpeciesRegistry.Require("oak");
        Assert.Equal(oak.MaturityStepsMax, TreeExporter.PulsesOf(oak, WorldSeed.Default)[^1]);
    }

    private static bool MissingOrDifferent(
        Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> expected,
        Dictionary<(int X, int Y, int Z), TreeStepDiff.Cell> actual)
    {
        foreach (var (p, cell) in expected)
            if (!actual.TryGetValue(p, out var other) || other != cell) return true;
        return false;
    }
}
