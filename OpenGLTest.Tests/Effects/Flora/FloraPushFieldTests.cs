using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Effects.Flora;
using VoxelEngine.Entities;
using VoxelEngine.Networking;
using VoxelEngine.Networking.Client;
using VoxelEngine.Settings;
using Xunit;

namespace VoxelEngine.Tests.Effects.Flora;

/// <summary>Whose bodies push plants at each level (<see cref="FloraBodies"/>), which of them get a place and how their
/// push eases in and out (<see cref="FloraPushField"/>).</summary>
[Collection("Worldgen seed")]
[Trait("Isolation", "Seed")]
public sealed class FloraPushFieldTests
{
    private const float Frame = 1f / 60f;

    public FloraPushFieldTests() => TestContent.EnsureLoaded();

    private static FloraBody Body(object owner, float x) => new(owner, new Vector3(x, 0f, 0f), 0.3f, 1.8f);

    private static void Run(FloraPushField field, float seconds, params FloraBody[] bodies)
    {
        for (var t = 0f; t < seconds; t += Frame) field.Update(bodies, Vector3.Zero, Frame);
    }

    // The strength at x, 0 where nothing pushes
    private static float StrengthAt(FloraPushField field, float x)
    {
        for (var i = 0; i < field.Count; i++)
            if (field.At[i].X == x)
                return field.Bodies[i].Y;
        return 0f;
    }

    [Fact]
    public void EachLevelAddsBodiesToTheOneBeforeOnAClientToo()
    {
        var world = new World(null!, null!, null!, null!, null!, null!, null, null, clientMode: true);
        try
        {
            var other = new RemotePlayerSnapshot(7, "Other", new Vector3(3f, 60f, 4f), 0f, 0f);
            world.ClientMirror.SyncRemotePlayers([other], selfId: 1);
            world.ClientMirror.ApplyNetworkEntities([new NetEntity(NetEntityKind.Hellbrute, 7, new Vector3(4f, 60f, 4f), 1f, 30, 0, 0, Vector3.Zero)]);
            world.RefreshMobs();
            var mob = Assert.Single(world.Mobs);

            var bodies = new List<FloraBody>();
            object[] Owners(int level)
            {
                FloraBodies.Gather(level, world.Camera, world.RemotePlayers, world.Mobs, bodies);
                return bodies.Select(b => b.Owner).ToArray();
            }

            Assert.Empty(Owners(FloraPushLevels.Disabled));
            Assert.Equal([world.Camera], Owners(FloraPushLevels.PlayerOnly));
            Assert.Equal([world.Camera, world.RemotePlayers[0]], Owners(FloraPushLevels.AllPlayers));
            Assert.Equal([world.Camera, world.RemotePlayers[0], mob], Owners(FloraPushLevels.AllMobs));
            // A body stands on its feet, wherever its own position is kept
            Assert.All(bodies, b => Assert.True(b.Feet.Y < (b.Owner is Mob m ? m.Position.Y : b.Owner == world.Camera ? world.Camera.Position.Y : other.Eye.Y)));
        }
        finally
        {
            world.SaveAndDispose();
        }
    }

    [Fact]
    public void ABodyEasesInAndItsPlantsEaseBackWhereItLastStood()
    {
        var field = new FloraPushField();
        var body = Body(new object(), 2f);
        field.Update([body], Vector3.Zero, Frame);
        var first = StrengthAt(field, 2f);
        Run(field, FloraPushConfig.EaseSeconds + Frame, body);
        var full = StrengthAt(field, 2f);
        Assert.True(first < full * 0.1f, $"snapped to {first} of {full}");

        var previous = full;
        for (var t = 0f; t < FloraPushConfig.EaseSeconds - Frame * 2f; t += Frame)
        {
            field.Update([], Vector3.Zero, Frame);
            var strength = StrengthAt(field, 2f);
            Assert.True(strength < previous + 1e-6f && strength > 0f && previous - strength < full * 0.2f, $"{previous} to {strength}");
            previous = strength;
        }

        Run(field, Frame * 5f);
        Assert.Equal(0, field.Count);
    }

    [Fact]
    public void ABodyIsFollowedAsItWalksButEasesOverWhenItIsPutElsewhere()
    {
        var field = new FloraPushField();
        var owner = new object();
        Run(field, 1f, Body(owner, 1f));
        var full = StrengthAt(field, 1f);

        field.Update([Body(owner, 1.2f)], Vector3.Zero, Frame);
        Assert.Equal(1, field.Count);
        Assert.Equal(full, StrengthAt(field, 1.2f));

        const float away = 20f;
        field.Update([Body(owner, away)], Vector3.Zero, Frame);
        Assert.True(StrengthAt(field, 1.2f) > full * 0.8f, "the plants left behind snapped back");
        Assert.True(StrengthAt(field, away) < full * 0.1f, "the plants over there snapped aside");
        Run(field, 1f, Body(owner, away));
        Assert.Equal(1, field.Count);
        Assert.Equal(full, StrengthAt(field, away));
    }

    [Fact]
    public void TheNearestBodiesWinAndADisplacedOneEasesOut()
    {
        var field = new FloraPushField();
        // Listed farthest first, more than there is room for
        var crowd = Enumerable.Range(1, FloraPushConfig.MaxBodies + 6).Reverse().Select(i => Body(new object(), i)).ToArray();
        Run(field, 1f, crowd);
        Assert.Equal(FloraPushConfig.MaxBodies, field.Count);
        for (var i = 0; i < field.Count; i++) Assert.True(field.At[i].X <= FloraPushConfig.MaxBodies);

        // One comes in nearer than all: the farthest gives up its place over a moment, then the new one eases in
        FloraBody[] joined = [.. crowd, Body(new object(), 0.5f)];
        field.Update(joined, Vector3.Zero, Frame);
        Assert.True(StrengthAt(field, FloraPushConfig.MaxBodies) > 0f);
        Run(field, 1.5f, joined);
        Assert.True(StrengthAt(field, 0.5f) > 0f);
        Assert.Equal(0f, StrengthAt(field, FloraPushConfig.MaxBodies));

        Run(field, 1f, Body(new object(), FloraPushConfig.ViewBlocks + 5f));
        Assert.Equal(0, field.Count);
    }

    [Fact]
    public void TheBoundsHoldAllTheGroundABodyReachesAndSmallBodiesPushLess()
    {
        var field = new FloraPushField();
        FloraBody[] bodies = [Body(new object(), -3f), new(new object(), new Vector3(6f, 0f, 4f), 0.1f, 0.2f)];
        Run(field, 1f, bodies);
        foreach (var body in bodies)
        {
            var reach = body.Radius + FloraPushConfig.ReachBlocks;
            Assert.True(field.Bounds.X <= body.Feet.X - reach && field.Bounds.Y <= body.Feet.Z - reach);
            Assert.True(field.Bounds.Z >= body.Feet.X + reach && field.Bounds.W >= body.Feet.Z + reach);
        }

        Assert.InRange(StrengthAt(field, 6f), 0.01f, StrengthAt(field, -3f) * 0.99f);
    }
}
