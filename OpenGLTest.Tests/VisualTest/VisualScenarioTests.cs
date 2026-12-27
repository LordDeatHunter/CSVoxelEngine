using System;
using System.IO;
using System.Linq;
using VoxelEngine.VisualTest;
using Xunit;

namespace VoxelEngine.Tests.VisualTest;

public sealed class VisualScenarioTests
{
    [Theory]
    [InlineData("""{ "steps": [{ "op": "dance" }] }""", "dance")]
    [InlineData("""{ "steps": [{ "op": "teleport", "pos": [1, 2] }] }""", "exactly 3")]
    [InlineData("""{ "steps": [{ "op": "teleport" }] }""", "'pos'")]
    [InlineData("""{ "steps": [{ "op": "wait", "seconds": 0 }] }""", "'seconds'")]
    [InlineData("""{ "steps": [{ "op": "walk", "seconds": 1, "keys": ["Ww"] }] }""", "Ww")]
    [InlineData("""{ "steps": [{ }] }""", "'op'")]
    [InlineData("""{ "steps": [{ "op": "give" }] }""", "block")]
    [InlineData("""{ "steps": [{ "op": "give", "block": "stone", "rarity": "mythic" }] }""", "rarity")]
    public void BadStepsThrowNamingTheProblem(string json, string fragment)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => VisualScenario.Parse(json, "bad"));
        Assert.Contains(fragment, ex.Message);
    }

    [Fact]
    public void EveryShippedScenarioLoadsAndShootsSomething()
    {
        // visual-examples/ is not copied to the build output: it sits in the game project
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "OpenGLTest", "visual-examples")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        var files = Directory.GetFiles(Path.Combine(dir.FullName, "OpenGLTest", "visual-examples"), "*.json",
            SearchOption.AllDirectories);
        Assert.NotEmpty(files);
        foreach (var file in files)
        {
            var scenario = VisualScenario.Load(file);
            Assert.True(scenario.Steps.Any(step => step.Op == "screenshot"), $"{file} takes no screenshot");
            // tools/perf-lab.ps1 reads only the profiler lines after a mark
            if (Path.GetFileName(Path.GetDirectoryName(file)) == "perf-lab")
                Assert.True(scenario.Steps.Any(step => step.Op == "mark"), $"{file} marks no phase");
        }
    }
}
