using System;
using System.IO;
using System.Linq;
using VoxelEngine.Content.Arcana;
using Xunit;

namespace VoxelEngine.Tests.Content.Arcana;

/// <summary>
/// What the arcana files must be (<see cref="ArcanaLoader"/>): a small valid set in a temp folder loads, and each kind
/// of inconsistency is refused with an error naming the offending file.
/// </summary>
public sealed class ArcanaLoaderTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "arcana-loader-" + Guid.NewGuid().ToString("N"));

    public ArcanaLoaderTests()
    {
        Directory.CreateDirectory(Path.Combine(_root, "aspects"));
        Directory.CreateDirectory(Path.Combine(_root, "fusions"));
        File.WriteAllText(Path.Combine(_root, "traits.json"),
            """{ "t": { "name": "T", "verb": "ts", "description": "d", "self": "s", "cost": 1 } }""");
        Aspect("hot", "\"opposite\": \"cold\",");
        Aspect("cold", "\"opposite\": \"hot\",");
        Aspect("wet", "");
        Fusion("steamy", "hot", "wet");
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Aspect(string id, string extra) => File.WriteAllText(Path.Combine(_root, "aspects", id + ".json"),
        $$"""
          { "name": "{{id}}", "adjective": "A", "description": "d", "color": "#102030", "group": "everyday", {{extra}}
            "studies": 2, "heart": { "form": "f", "noun": "N", "text": "a thing", "self": "s", "held": false, "cost": 1, "power": 1,
            "reach": 1, "size": 1, "duration": 0 }, "ring": { "t": 1 }, "greater": { "studies": 1, "adds": { "t": 1 }, "text": "x" } }
          """);

    private void Fusion(string id, string first, string second) =>
        File.WriteAllText(Path.Combine(_root, "fusions", id + ".json"),
            $$"""
              { "name": "{{id}}", "adjective": "A", "description": "d", "color": "#405060", "parents": ["{{first}}", "{{second}}"],
                "ring": { "t": 2 }, "greater": { "adds": { "t": 1 }, "text": "x" } }
              """);

    private void Refused(string file)
    {
        var error = Assert.Throws<InvalidOperationException>(() => ArcanaLoader.Read(_root));
        Assert.Contains(file, error.Message);
    }

    [Fact]
    public void AValidSetLoadsWithMutualOppositesAndItsFusion()
    {
        var catalog = ArcanaLoader.Read(_root);
        var hot = catalog.TryGet("hot")!;
        Assert.Same(catalog.TryGet("cold"), hot.Opposite);
        Assert.Same(hot, hot.Opposite!.Opposite);
        Assert.Null(catalog.TryGet("wet")!.Opposite);
        var steamy = catalog.FusionOf(hot, catalog.TryGet("wet")!);
        Assert.Same(steamy, catalog.FusionOf(catalog.TryGet("wet")!, hot));
        Assert.Same(hot.Heart, steamy!.Heart);
        Assert.Equal(Enumerable.Range(0, catalog.All.Count), catalog.All.Select(a => a.Index));
    }

    [Fact]
    public void AnOppositeThatDoesNotNameItBackIsRefused()
    {
        Aspect("cold", "\"opposite\": \"wet\",");
        Refused("aspects");
    }

    [Fact]
    public void AnOppositeNamedOnlyOneWayIsRefused()
    {
        Aspect("cold", "");
        Refused("hot.json");
    }

    [Fact]
    public void AFusionOfOppositesIsRefused()
    {
        Fusion("nothing", "hot", "cold");
        Refused("nothing.json");
    }

    [Fact]
    public void AFusionOfAFusionIsRefused()
    {
        Fusion("deeper", "steamy", "cold");
        Refused("deeper.json");
    }

    [Fact]
    public void TwoFusionsOfOnePairAreRefused()
    {
        Fusion("vapor", "wet", "hot");
        Refused("vapor.json");
    }

    [Fact]
    public void AnUnknownOppositeIsRefused()
    {
        Aspect("hot", "\"opposite\": \"lukewarm\",");
        Refused("hot.json");
    }

    [Fact]
    public void AnUnknownTraitIsRefused()
    {
        File.WriteAllText(Path.Combine(_root, "traits.json"),
            """{ "u": { "name": "U", "verb": "us", "description": "d", "self": "s", "cost": 1 } }""");
        Refused("cold.json");
    }

    [Fact]
    public void AnUnknownAspectInAMomentIsRefused()
    {
        File.WriteAllText(Path.Combine(_root, "moments.json"),
            """{ "storm": { "name": "Storm", "description": "d", "aspects": { "thunder": 2 } } }""");
        Refused("moments.json");
    }

    [Fact]
    public void ABadColorIsRefused()
    {
        File.WriteAllText(Path.Combine(_root, "aspects", "wet.json"),
            File.ReadAllText(Path.Combine(_root, "aspects", "wet.json")).Replace("#102030", "blue"));
        Refused("wet.json");
    }

    [Fact]
    public void TheShippedDataLoadsAndEveryOppositeIsMutual()
    {
        TestContent.EnsureLoaded();
        var catalog = ArcanaRegistry.Catalog;
        Assert.NotEmpty(catalog.Base);
        foreach (var aspect in catalog.Base)
            if (aspect.Opposite is { } opposite) Assert.Same(aspect, opposite.Opposite);
        foreach (var fused in catalog.Fused)
        {
            var (first, second) = fused.Parents!.Value;
            Assert.NotSame(first.Opposite, second);
        }
    }

    [Fact]
    public void TheShippedAspectColorsAreToldApart()
    {
        TestContent.EnsureLoaded();
        var colors = ArcanaRegistry.Catalog.Base.Select(a => a.ColorSrgb).ToList();
        for (var i = 0; i < colors.Count; i++)
            for (var j = i + 1; j < colors.Count; j++)
                Assert.True(System.Numerics.Vector3.Distance(colors[i], colors[j]) > 0.15f,
                    $"{ArcanaRegistry.Catalog.Base[i].Id} and {ArcanaRegistry.Catalog.Base[j].Id} are too alike");
    }
}
