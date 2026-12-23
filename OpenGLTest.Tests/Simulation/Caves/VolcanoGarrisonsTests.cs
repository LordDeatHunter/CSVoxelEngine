using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Entities;
using VoxelEngine.Player;
using VoxelEngine.Simulation.Caves;
using VoxelEngine.WorldGen;
using VoxelEngine.WorldGen.Volcanoes;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Caves;

/// <summary>
/// When a volcano dungeon's halls are garrisoned (<see cref="VolcanoGarrisons"/>): a roused hall raises its whole
/// garrison once, each guard on its own post, then stays quiet for its quiet period; a hall that still holds guards or
/// whose posts cannot be raised yet is handled as the rule says.
/// </summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class VolcanoGarrisonsTests : System.IDisposable
{
    private readonly int _previousSeed = WorldSeed.Value;
    private readonly WorldGenProfile _previousProfile = WorldSeed.Profile;
    private readonly VolcanoSite _site;
    private readonly List<(int X, int Y, int Z, string Kind, int Tier)> _raised = [];

    public VolcanoGarrisonsTests()
    {
        TestContent.EnsureLoaded();
        WorldSeed.Apply(1337, WorldGenProfile.Dynamic);
        _site = VolcanoSites.SiteAt(-8, -4);
        Assert.True(_site.Exists && _site.Deep.Exists);
    }

    public void Dispose() => WorldSeed.Apply(_previousSeed, _previousProfile);

    // A target standing on a hall's first post
    private IMobTarget[] In(int floor)
    {
        var (x, y, z, _) = VolcanoRooms.Posts(_site, floor)[0];
        return [new StubTarget(new Vector3(x + 0.5f, y + Camera.EyeHeight, z + 0.5f))];
    }

    private bool Raise(int x, int y, int z, string kind, int tier)
    {
        _raised.Add((x, y, z, kind, tier));
        return true;
    }

    [Fact]
    public void ARousedHallRaisesEveryGuardOnItsPostOnceThenStaysQuietForItsQuietPeriod()
    {
        var garrisons = new VolcanoGarrisons();
        for (var floor = 0; floor < VolcanoRooms.Floors; floor++)
        {
            _raised.Clear();
            var targets = In(floor);
            garrisons.Update(0.1f, targets, (_, _) => false, Raise);
            var posts = VolcanoShaftSpawns.Posts(_site, floor);
            Assert.Equal(posts.Select(p => (p.X, p.GroundY, p.Z, VolcanoShaftSpawns.KindFor(p.Caster), VolcanoShaftSpawns.TierOf(floor))),
                _raised);
            Assert.True(garrisons.IsQuiet(_site, floor));

            // Standing there on, nothing more rises until the quiet period is over
            _raised.Clear();
            garrisons.Update(MobConfig.VolcanoGarrisonQuietSeconds * 0.9f, targets, (_, _) => false, Raise);
            Assert.Empty(_raised);
            garrisons.Update(MobConfig.VolcanoGarrisonQuietSeconds * 0.2f, targets, (_, _) => false, Raise);
            Assert.Equal(posts.Count, _raised.Count);
        }
    }

    [Fact]
    public void OneHallsGarrisonLeavesTheOthersArmed()
    {
        var garrisons = new VolcanoGarrisons();
        garrisons.Update(0.1f, In(0), (_, _) => false, Raise);
        Assert.True(garrisons.IsQuiet(_site, 0));
        Assert.False(garrisons.IsQuiet(_site, 1));
        Assert.False(garrisons.IsQuiet(_site, 2));
    }

    [Fact]
    public void AHallThatStillHoldsGuardsIsNotRaisedAgainAndOneThatCannotBeRaisedYetStaysArmed()
    {
        // A loaded save's guards still stand there: the hall goes quiet without a second garrison
        var garrisons = new VolcanoGarrisons();
        garrisons.Update(0.1f, In(1), (_, floor) => floor == 1, Raise);
        Assert.Empty(_raised);
        Assert.True(garrisons.IsQuiet(_site, 1));

        // No post could be raised (its chunk is not loaded yet): the hall stays armed and rises on a later update
        garrisons.Update(0.1f, In(2), (_, _) => false, (_, _, _, _, _) => false);
        Assert.False(garrisons.IsQuiet(_site, 2));
        garrisons.Update(0.1f, In(2), (_, _) => false, Raise);
        Assert.NotEmpty(_raised);
        Assert.True(garrisons.IsQuiet(_site, 2));
    }

    [Fact]
    public void NoTargetNoGarrison()
    {
        var garrisons = new VolcanoGarrisons();
        garrisons.Update(1f, [], (_, _) => false, Raise);
        // A target far from every volcano rouses nothing either
        garrisons.Update(1f, [new StubTarget(new Vector3(0.5f, 80f, 0.5f))], (_, _) => false, Raise);
        Assert.Empty(_raised);
    }
}
