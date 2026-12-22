using System;
using System.Collections.Generic;
using Xunit;

namespace VoxelEngine.Tests.Core;

public sealed class LaunchModeTests
{
    private static Func<string, string?> Env(Dictionary<string, string> values) =>
        name => values.TryGetValue(name, out var value) ? value : null;

    [Fact]
    public void AnyDevOverrideBypassesTheMenuButTimeAloneDoesNot()
    {
        foreach (var variable in new[] { LaunchMode.ScriptVariable, LaunchMode.SpawnVariable, LaunchMode.LookVariable })
            Assert.True(LaunchMode.BypassesMenu(Env(new() { [variable] = "1,2,3" })));

        Assert.False(LaunchMode.BypassesMenu(Env(new() { ["VOXEL_TIME"] = "147" })));

        Assert.False(LaunchMode.BypassesMenu(Env(new()
        {
            [LaunchMode.ScriptVariable] = " ",
            [LaunchMode.SpawnVariable] = "\t",
            [LaunchMode.LookVariable] = "",
        })));

        Assert.False(LaunchMode.BypassesMenu(Env(new())));
    }

    [Fact]
    public void NonFiniteButNonblankPoseOverridesStillBypassTheMenu()
    {
        Assert.True(LaunchMode.BypassesMenu(Env(new() { [LaunchMode.SpawnVariable] = "NaN,1,2" })));
        Assert.True(LaunchMode.BypassesMenu(Env(new() { [LaunchMode.LookVariable] = "1,Infinity" })));
    }

    [Fact]
    public void OnlyAWholeNumberPicksAnotherSeedAndTheSeedAloneKeepsTheMenu()
    {
        Assert.Equal(-42, LaunchMode.Seed(Env(new() { [LaunchMode.SeedVariable] = " -42 " })));
        foreach (var text in new[] { "", "12.5", "seed", "99999999999" })
            Assert.Equal(WorldSeed.Default, LaunchMode.Seed(Env(new() { [LaunchMode.SeedVariable] = text })));
        Assert.False(LaunchMode.BypassesMenu(Env(new() { [LaunchMode.SeedVariable] = "42" })));
    }
}
