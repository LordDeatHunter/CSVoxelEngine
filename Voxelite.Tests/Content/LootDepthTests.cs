using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using VoxelEngine.Content.Definitions;
using VoxelEngine.Content.Loot;
using Xunit;

namespace VoxelEngine.Tests.Content;

public sealed class LootDepthTests
{
    public LootDepthTests() => TestContent.EnsureLoaded();

    private static LootTableDefinition Parse(string json) =>
        JsonSerializer.Deserialize<LootTableDefinition>(json, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static LootTable Compile(string name, string json) =>
        LootTableCompiler.CompileLootTable(name, Parse(json), $"data/loot/{name}.json");

    private static List<LootStack> Stacks(LootTable table, int seed, int y = 0)
    {
        var into = new List<LootStack>();
        table.RollStacks(new LootContext(0, y, 0), into, new Random(seed));
        return into;
    }

    [Fact]
    public void ASeededRollIsAPureFunctionOfItsSeed()
    {
        var table = ContentRegistry.LootTableFor("ruin_underground")!;
        for (var seed = 0; seed < 25; seed++)
            Assert.Equal(Stacks(table, seed), Stacks(table, seed));

        var all = Enumerable.Range(0, 60).Select(s => string.Join(",", Stacks(table, s))).Distinct().Count();
        Assert.True(all > 10, "different seeds should give different contents");
    }

    [Fact]
    public void ATableThatContainsItselfThroughAChainIsRefusedNamingItsFile()
    {
        var a = Compile("a", """{ "pools": [ { "entries": [ { "table": "b" } ] } ] }""");
        var b = Compile("b", """{ "pools": [ { "entries": [ { "table": "a" } ] } ] }""");
        var tables = new Dictionary<string, LootTable> { ["a"] = a, ["b"] = b };
        var paths = new Dictionary<string, string> { ["a"] = "data/loot/a.json", ["b"] = "data/loot/b.json" };

        var error = Assert.Throws<InvalidOperationException>(() => LootTableCompiler.ResolveNested(tables, paths));
        Assert.Contains("data/loot/", error.Message);

        var missing = Compile("m", """{ "pools": [ { "entries": [ { "table": "nowhere" } ] } ] }""");
        Assert.Throws<InvalidOperationException>(() =>
            LootTableCompiler.ResolveNested(new Dictionary<string, LootTable> { ["m"] = missing }, new Dictionary<string, string>()));
    }
}
