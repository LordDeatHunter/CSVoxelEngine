using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using VoxelEngine.Simulation.Dungeons;
using VoxelEngine.WorldGen.Structures;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Dungeons;

/// <summary>The site scans wait for a player's surroundings, and the wait never runs on the caller's thread.</summary>
public sealed class SiteWarmupTests
{
    [Fact]
    public void APlaceIsReadyOnceItsSitesWereAskedForInTheBackground()
    {
        var searches = new StructureSearches();
        var threads = new List<int>();
        var warmup = new SiteWarmup(searches, (_, _, _) => threads.Add(Environment.CurrentManagedThreadId));
        var eye = new Vector3(10f, 70f, -10f);

        Assert.False(warmup.Ready(eye));
        Assert.False(warmup.Ready(eye)); // still out: asked for once
        Assert.True(SpinWait.SpinUntil(() => { searches.Poll(); return warmup.Ready(eye); }, TimeSpan.FromSeconds(10)));
        Assert.NotEqual(Environment.CurrentManagedThreadId, Assert.Single(threads));

        Assert.False(warmup.Ready(eye + new Vector3(5000f, 0f, 0f))); // elsewhere is asked for on its own
    }

    [Fact]
    public void WhatIsAskedForCoversEveryScanAroundAnyPlayerOfTheArea()
    {
        var searches = new StructureSearches();
        (int X, int Z, int Reach) asked = default;
        var warmup = new SiteWarmup(searches, (x, z, reach) => asked = (x, z, reach));
        foreach (var eye in new[] { new Vector3(0f, 0f, 0f), new Vector3(-1f, 0f, 127.9f), new Vector3(300f, 0f, -4000f) })
        {
            warmup.Ready(eye);
            searches.Drain(TimeSpan.FromSeconds(10));
            var off = MathF.Max(MathF.Abs(eye.X - asked.X), MathF.Abs(eye.Z - asked.Z));
            Assert.True(asked.Reach - off >= MathF.Max(MobConfig.SleeperSpawnRadiusBlocks, ForestEntConfig.RaiseBlocks) - 1f);
        }
    }
}
