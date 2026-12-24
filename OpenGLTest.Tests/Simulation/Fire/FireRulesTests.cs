using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Simulation.Fire;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fire;

/// <summary>
/// The pure rules of a burning block (<see cref="FireRules"/>): fire reaches up and sideways more than down and
/// never far, a tired or rained-on fire spreads less and a storm stops it, only rain douses, and a spell's fire
/// takes kindling alone.
/// </summary>
public sealed class FireRulesTests
{
    private static IEnumerable<(int X, int Y, int Z)> Draws()
    {
        for (var i = 0; i < 4000; i++) yield return FireRules.PickReach(i / 4000f);
    }

    [Fact]
    public void FireReachesUpMoreThanDownAndNeverFartherThanItsReach()
    {
        int up = 0, level = 0, down = 0, gap = 0;
        foreach (var (x, y, z) in Draws())
        {
            Assert.False(x == 0 && y == 0 && z == 0);
            var far = Math.Max(Math.Abs(x), Math.Max(Math.Abs(y), Math.Abs(z)));
            Assert.InRange(far, 1, FireRules.MaxReach);
            if (far > 1) gap++;
            if (y > 0) up++;
            else if (y == 0) level++;
            else down++;
        }
        Assert.True(up > level && level > down && down > 0, $"up {up}, level {level}, down {down}");
        // The jump over a gap is the exception
        Assert.InRange(gap, 1, up);
    }

    [Fact]
    public void ATiredFireSpreadsLessAndASpentOneNotAtAll()
    {
        Assert.Equal(0f, FireRules.SpreadChance(0, 0f, 0f));
        var last = 0f;
        for (var vigor = 1; vigor <= FireConfig.StartVigor; vigor++)
        {
            var chance = FireRules.SpreadChance(vigor, 0f, 0f);
            Assert.True(chance > 0f && chance >= last && chance <= 1f);
            last = chance;
        }
    }

    [Fact]
    public void RainSlowsTheSpreadAStormStopsItAndOnlyTheyDouse()
    {
        var dry = FireRules.SpreadChance(FireConfig.StartVigor, 0f, 0f);
        var drizzle = FireRules.SpreadChance(FireConfig.StartVigor, 0.5f, 0f);
        var rain = FireRules.SpreadChance(FireConfig.StartVigor, 1f, 0f);
        Assert.True(dry > drizzle && drizzle > rain && rain > 0f);
        Assert.Equal(0f, FireRules.SpreadChance(FireConfig.StartVigor, 1f, 1f));

        Assert.Equal(0f, FireRules.DouseChance(0f, 0f));
        Assert.True(FireRules.DouseChance(0.5f, 0f) > 0f);
        Assert.True(FireRules.DouseChance(1f, 0f) > FireRules.DouseChance(0.5f, 0f));
        Assert.True(FireRules.DouseChance(1f, 1f) > FireRules.DouseChance(1f, 0f));
        // Heavy rain is a real danger to a fire: over its burn a log is put out more often than not
        var survives = MathF.Pow(1f - FireRules.DouseChance(1f, 0f), FireConfig.WoodBurnSeconds / FireConfig.TickSeconds);
        Assert.True(survives < 0.5f);
    }

    [Fact]
    public void ABurnRunsLongerOnABetterRollAndStaysNearTheBlocksOwnTime()
    {
        var profile = new BurnProfile(0.5f, 20f, 1f, false, false);
        var low = FireRules.RollDuration(profile, 0f);
        var high = FireRules.RollDuration(profile, 1f);
        Assert.True(0f < low && low < profile.BurnSeconds && profile.BurnSeconds < high);
    }

    [Fact]
    public void ATameFireTakesOnlyKindling()
    {
        var wood = new BurnProfile(0.5f, 20f, 1f, Kindling: false, Spills: false);
        var leaf = wood with { Kindling = true };
        Assert.True(FireRules.Takes(wood, tame: false));
        Assert.True(FireRules.Takes(leaf, tame: false));
        Assert.False(FireRules.Takes(wood, tame: true));
        Assert.True(FireRules.Takes(leaf, tame: true));
        Assert.False(FireRules.Takes(null, tame: false));
    }

    [Fact]
    public void EveryFaceNormalNamesItsOwnFace()
    {
        for (var face = 0; face < 6; face++)
            Assert.Equal(face, FireRules.FaceOf(Chunk.CubeFaces[face].normal));
        Assert.Equal(FireRules.FaceOf(Vector3.UnitY), FireRules.FaceOf(new Vector3(0.2f, 0.9f, 0.1f)));
    }
}
