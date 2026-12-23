using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Arcana;
using Xunit;
using Xunit.Abstractions;

namespace VoxelEngine.Tests.Content.Arcana;

/// <summary>
/// What carries which aspects (<see cref="ArcanaSources"/>) over the shipped content: everything obtainable carries
/// something, every aspect can be learned from things that exist, no loop of recipes multiplies what carries aspects,
/// and the derivation is deterministic. Prints the coverage report.
/// </summary>
public sealed class ArcanaSourceTests(ITestOutputHelper output)
{
    private static string ArcanaFolder => Path.Combine(TestContent.FindAssetsRoot(), "data", "arcana");

    [Fact]
    public void CoverageReport()
    {
        TestContent.EnsureLoaded();
        output.WriteLine(ArcanaCoverageReport.Build());
    }

    [Fact]
    public void EveryObtainableThingAndEveryMobCarriesSomething()
    {
        TestContent.EnsureLoaded();
        var bare = ArcanaCoverageReport.Obtainable().Where(id => ArcanaSources.For(id).Count == 0)
            .Select(id => VoxelEngine.Saves.SaveNames.NameOf(id) ?? id.ToString())
            .Concat(VoxelEngine.Entities.EntityRegistry.ByName.Keys.Where(m => ArcanaSources.ForMob(m).Count == 0)).ToList();
        Assert.True(bare.Count == 0, string.Join(", ", bare));
    }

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

    [Fact]
    public void ABlockAndItsItemFormAnswerAlikeAndAMultiblockPartLikeItsAnchor()
    {
        TestContent.EnsureLoaded();
        foreach (var type in BlockType.Types.Values.Where(t => t.MultiblockAnchorId != 0))
            Assert.Equal(ArcanaSources.For(type.MultiblockAnchorId), ArcanaSources.For(type.Id));
        var block = BlockType.Types.Values.First(t => ArcanaSources.For(t.Id).Count > 0);
        Assert.Equal(ArcanaSources.For(block.Id), ArcanaSources.ForThing(ArcanaThings.Of(block.Id)!));
    }

    [Fact]
    public void ACraftedThingCarriesLessThanItsInputs()
    {
        TestContent.EnsureLoaded();
        var table = ArcanaSources.Table;
        var checkedAny = false;
        foreach (var recipe in ContentRegistry.Recipes)
        {
            if (table.OriginOf(recipe.ResultId) != SourceOrigin.Recipe) continue;
            if (recipe.Ingredients.Any(i => i.IsTag)) continue;
            var input = recipe.Ingredients.Sum(i => Total(i.Id) * i.Count);
            // The result may have been derived from a cheaper recipe than this one, never from a richer one
            Assert.True(Total(recipe.ResultId) * recipe.ResultCount <= input, $"{recipe.Name} gains aspects");
            checkedAny = true;
        }
        Assert.True(checkedAny);

        int Total(ushort id) => table.For(id).Sum(a => a.Amount);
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

    [Fact]
    public void TheTableIsTheSameEveryTimeItIsBuilt()
    {
        TestContent.EnsureLoaded();
        var again = ArcanaSourceLoader.Read(ArcanaFolder, ArcanaRegistry.Catalog);
        foreach (var id in ArcanaSourceLoader.Things())
            Assert.Equal(ArcanaSources.For(id), again.For(id));
    }

    [Fact]
    public void AnUnknownThingInASourceFileIsRefusedNamingTheFile()
    {
        TestContent.EnsureLoaded();
        var root = Path.Combine(Path.GetTempPath(), "arcana-sources-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sources"));
            File.WriteAllText(Path.Combine(root, "sources", "broken.json"), """{ "things": { "moonrock": { "earth": 1 } } }""");
            var error = Assert.Throws<InvalidOperationException>(() => ArcanaSourceLoader.Read(root, ArcanaRegistry.Catalog));
            Assert.Contains("broken.json", error.Message);

            File.WriteAllText(Path.Combine(root, "sources", "broken.json"), """{ "things": { "stone": { "quartz": 1 } } }""");
            error = Assert.Throws<InvalidOperationException>(() => ArcanaSourceLoader.Read(root, ArcanaRegistry.Catalog));
            Assert.Contains("broken.json", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    [Fact]
    public void AThingListedTwiceIsRefused()
    {
        TestContent.EnsureLoaded();
        var root = Path.Combine(Path.GetTempPath(), "arcana-sources-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(Path.Combine(root, "sources"));
            File.WriteAllText(Path.Combine(root, "sources", "a.json"), """{ "things": { "stone": { "earth": 1 } } }""");
            File.WriteAllText(Path.Combine(root, "sources", "b.json"), """{ "things": { "stone": { "earth": 2 } } }""");
            var error = Assert.Throws<InvalidOperationException>(() => ArcanaSourceLoader.Read(root, ArcanaRegistry.Catalog));
            Assert.Contains("b.json", error.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
