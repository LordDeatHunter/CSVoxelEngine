using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Core;

/// <summary>
/// A ball's rebound (<see cref="BodyMotion.Rebound"/>): only the axes the sweep stopped turn back, each
/// bounce loses speed, and a gentle impact comes to rest instead of bouncing forever.
/// </summary>
public sealed class BodyMotionReboundTests
{
    private const float Restitution = 0.6f;
    private const float MinImpact = 4f;

    [Fact]
    public void OnlyTheHitAxisTurnsBackAndItComesBackSlower()
    {
        var incoming = new Vector3(9f, -12f, 5f);

        var floor = BodyMotion.Rebound(incoming, hitX: false, hitY: true, hitZ: false, Restitution, MinImpact);
        Assert.True(floor.Y > 0f, "a ball that hit the floor falling rises again");
        Assert.True(floor.Y < -incoming.Y, "the bounce loses speed");
        Assert.Equal(incoming.X, floor.X);
        Assert.Equal(incoming.Z, floor.Z);

        var wall = BodyMotion.Rebound(incoming, hitX: true, hitY: false, hitZ: false, Restitution, MinImpact);
        Assert.True(wall.X < 0f, "a ball that hit a wall comes back off it");
        Assert.True(-wall.X < incoming.X, "the bounce loses speed");
        Assert.Equal(incoming.Y, wall.Y);
        Assert.Equal(incoming.Z, wall.Z);
    }

    [Fact]
    public void AGentleImpactRestsAndRepeatedBouncesDieOut()
    {
        var gentle = BodyMotion.Rebound(new Vector3(0f, -(MinImpact * 0.5f), 0f), false, true, false, Restitution, MinImpact);
        Assert.Equal(0f, gentle.Y);

        // Each landing arrives with the speed the last bounce left with, so the ball must come to rest
        var speed = 25f;
        var bounces = 0;
        while (speed > 0f)
        {
            speed = BodyMotion.Rebound(new Vector3(0f, -speed, 0f), false, true, false, Restitution, MinImpact).Y;
            Assert.True(++bounces < 100, "the bounces never died out");
        }
    }
}
