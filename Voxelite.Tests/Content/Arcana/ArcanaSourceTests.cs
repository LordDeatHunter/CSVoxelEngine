using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Content.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Content.Arcana;

/// <summary>What carries which aspects (<see cref="ArcanaSources"/>) over the shipped content.</summary>
public sealed class ArcanaSourceTests
{
    [Fact]
    public void EveryAspectAndItsGreaterVersionCanBeLearnedFromThingsThatExist()
    {
        TestContent.EnsureLoaded();
        var carriers = ArcanaCoverageReport.Carriers();
        foreach (var aspect in ArcanaRegistry.Catalog.Base)
        {
            Assert.True(carriers.GetValueOrDefault(aspect.Id) >= aspect.Studies, $"{aspect.Id} has too few carriers");
            Assert.True(carriers.GetValueOrDefault(aspect.Id + "+") >= aspect.Greater.Studies,
                $"greater {aspect.Id} has too few carriers");
        }
    }

    /// <summary>
    /// No cycle of recipes among things that carry aspects returns more units than it consumed (which would create
    /// aspects from nothing, round after round). Each recipe is an edge from each input to each output weighted by
    /// output count over input count, ignoring the other inputs, so the check is stricter than the game; a melt and a
    /// cast of the same metal compose into one edge. A positive cycle in log weights is a gaining loop.
    /// </summary>
    [Fact]
    public void NoRecipeLoopCreatesAspects()
    {
        TestContent.EnsureLoaded();
        var makings = RecipeMakings.All();
        var edges = new List<(int From, int To, double Log, string Name)>();
        bool Carries(int node) => node < AspectMaking.MaterialBase && ArcanaSources.For((ushort)node).Count > 0;
        foreach (var making in makings)
            foreach (var input in making.Inputs)
                foreach (var from in input.Nodes)
                    foreach (var (to, count) in making.Outputs)
                        edges.Add((from, to, Math.Log(count / input.Count), making.Name));

        var nodes = edges.SelectMany(e => new[] { e.From, e.To }).Distinct().ToList();
        // Materials only pass through: keep them, but a cycle must touch a carrying thing to matter
        var gaining = new List<string>();
        foreach (var start in nodes.Where(Carries))
        {
            var best = nodes.ToDictionary(n => n, _ => double.NegativeInfinity);
            best[start] = 0;
            for (var round = 0; round < 12; round++)
                foreach (var (from, to, log, _) in edges)
                    if (best[from] > double.NegativeInfinity && best[from] + log > best[to] + 1e-9)
                        best[to] = best[from] + log;
            if (best[start] > 1e-9) gaining.Add(VoxelEngine.Saves.SaveNames.NameOf((ushort)start) ?? start.ToString());
        }
        Assert.Empty(gaining);
    }
}
