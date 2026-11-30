using System;
using System.Numerics;
using VoxelEngine.Interaction;
using Xunit;

namespace VoxelEngine.Tests.Interaction;

/// <summary>A shot or throw launched on the move strays from the crosshair (<see cref="AimSpread"/>): still it flies
/// true, moving it strays within a cone that widens with speed and is capped.</summary>
public class AimSpreadTests
{
    private static readonly Vector3 Aim = Vector3.Normalize(new Vector3(0.3f, -0.2f, -1f));

    private static float AngleBetween(Vector3 a, Vector3 b) =>
        MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(a), Vector3.Normalize(b)), -1f, 1f));

    [Fact]
    public void AStillBodyShootsTrue()
    {
        var random = new Random(1);
        for (var i = 0; i < 50; i++)
            Assert.Equal(Aim, AimSpread.Stray(Aim, Vector3.Zero, random));
    }

    [Fact]
    public void AMovingBodyStraysButStaysInsideItsCone()
    {
        var random = new Random(2);
        var velocity = new Vector3(3.6f, 0f, 0f);
        var cone = AimSpread.ConeRadians(velocity);
        Assert.True(cone > 0f);
        var strayed = false;
        for (var i = 0; i < 200; i++)
        {
            var shot = AimSpread.Stray(Aim, velocity, random);
            Assert.Equal(1f, shot.Length(), 3);
            var angle = AngleBetween(Aim, shot);
            Assert.True(angle <= cone + 1e-4f, $"strayed {angle} past the cone {cone}");
            strayed |= angle > 1e-4f;
        }
        Assert.True(strayed);
    }

    [Fact]
    public void FasterStraysWiderUpToTheCap()
    {
        var walk = AimSpread.ConeRadians(new Vector3(2f, 0f, 0f));
        var run = AimSpread.ConeRadians(new Vector3(6f, 0f, 0f));
        var fall = AimSpread.ConeRadians(new Vector3(0f, -60f, 0f));
        Assert.True(run > walk);
        Assert.True(fall >= run);
        Assert.Equal(PlayerConfig.AimSpreadMaxRadians, AimSpread.ConeRadians(new Vector3(0f, -500f, 0f)));
    }

    [Fact]
    public void FallingAloneStrays() =>
        Assert.True(AimSpread.ConeRadians(new Vector3(0f, -12f, 0f)) > 0f);
}
