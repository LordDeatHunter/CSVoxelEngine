using System.Numerics;
using VoxelEngine.Items;
using VoxelEngine.Networking.ServerSide;
using VoxelEngine.Player;
using VoxelEngine.Player.Glide;
using Xunit;

namespace VoxelEngine.Tests.Player;

/// <summary>The glider (<see cref="GlideWing"/>), driven through the real <see cref="PlayerPhysics"/> where the keys
/// matter.</summary>
public sealed class GlideTests
{
    private static readonly GlideProfile Leaf = new(14f, 2.4f, 26f, 13f, "leaf");

    public GlideTests() => TestContent.EnsureLoaded();

    [Fact]
    public void TheServerTakesAGlideDownAndRefusesAClimb()
    {
        var claim = new GlideClaim();
        var eye = new Vector3(0f, 100f, 0f);
        Assert.True(claim.Judge(true, 0.0, 0.05, eye, eye, false, Leaf, 100));
        for (var i = 1; i < 200; i++)
        {
            var next = eye + new Vector3(Leaf.Speed, -Leaf.Sink, 0f) * 0.05f;
            Assert.True(claim.Judge(true, i * 0.05, 0.05, eye, next, false, Leaf, 100));
            eye = next;
        }
        Assert.False(claim.Judge(true, 10.0, 0.05, eye, eye + new Vector3(0f, 0.5f, 0f), false, Leaf, 100));
        Assert.False(claim.IsOpen);
    }

    [Fact]
    public void AParachuteOpenedInAFastFallSettlesAndTheServerHoldsItOpenAllTheWayDown()
    {
        var peel = new GlideProfile(7f, 3f, 7f, 3f, "peel", Parachute: true);
        var wing = new GlideWing();
        var claim = new GlideClaim();
        const float step = 0.05f;
        var eye = new Vector3(0f, 200f, 0f);
        // Straight down is where a glider would dive
        Assert.True(wing.TryOpen(peel, new Vector3(12f, -60f, 0f), -Vector3.UnitY));
        Assert.True(claim.Judge(true, 0.0, step, eye, eye, false, peel, 100));
        var velocity = Vector3.Zero;
        for (var i = 1; i < 200; i++)
        {
            velocity = wing.Step(step, -Vector3.UnitY, Vector2.Zero, 0f);
            Assert.True(claim.Judge(true, i * step, step, eye, eye + velocity * step, false, peel, 100));
            eye += velocity * step;
        }
        Assert.Equal(-peel.Sink, velocity.Y, 2);
        Assert.Equal(0f, velocity.X, 2);
    }

    [Fact]
    public void TheServerRefusesAClimbMadeOfStepsTooSmallToSee()
    {
        var claim = new GlideClaim();
        var eye = new Vector3(0f, 100f, 0f);
        Assert.True(claim.Judge(true, 0.0, 0.05, eye, eye, false, Leaf, 100));
        var held = true;
        for (var i = 1; i < 200 && held; i++)
        {
            var next = eye + new Vector3(0f, GlideConfig.ServerRiseSlackBlocks * 0.5f, 0f);
            held = claim.Judge(true, i * 0.05, 0.05, eye, next, false, Leaf, 100);
            eye = next;
        }
        Assert.False(held);
    }
}
