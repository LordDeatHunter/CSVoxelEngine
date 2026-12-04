using System.Numerics;
using VoxelEngine.Simulation.Fishing;
using Xunit;

namespace VoxelEngine.Tests.Simulation.Fishing;

/// <summary>The cast's rules: a quick tap casts nothing, a longer wind-up throws harder up to full, and the lure leaves
/// in front of the eye a little above the aim.</summary>
public sealed class FishingCastTests
{
    [Fact]
    public void ATapCastsNothingAndAFullWindUpDoes()
    {
        Assert.False(FishingCast.Casts(FishingCast.ChargeOf(0f)));
        Assert.True(FishingCast.Casts(FishingCast.ChargeOf(FishingConfig.CastChargeSeconds)));
        Assert.Equal(1f, FishingCast.ChargeOf(FishingConfig.CastChargeSeconds * 3f));
    }

    [Fact]
    public void ALongerWindUpThrowsHarder()
    {
        var previous = 0f;
        for (var held = 0f; held <= FishingConfig.CastChargeSeconds; held += FishingConfig.CastChargeSeconds / 8f)
        {
            var power = FishingCast.PowerOf(FishingCast.ChargeOf(held));
            Assert.True(power >= previous, $"holding {held}s threw softer than a shorter hold");
            previous = power;
        }
        Assert.True(FishingCast.PowerOf(1f) > FishingCast.PowerOf(FishingConfig.CastMinCharge));
        Assert.Equal(1f, FishingCast.PowerOf(1f));
    }

    [Fact]
    public void TheLureLeavesInFrontOfTheEyeALittleAboveTheAim()
    {
        var eye = new Vector3(3f, 10f, -2f);
        var (start, velocity) = FishingCast.Launch(eye, Vector3.UnitX, 20f, 1f);

        Assert.True(start.X > eye.X);
        Assert.True(velocity.X > 0f);
        Assert.True(velocity.Y > 0f, "a level cast left without its lift");
        Assert.Equal(20f, velocity.Length(), 3);
    }
}
