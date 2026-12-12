using System.Numerics;
using Xunit;

namespace VoxelEngine.Tests.Effects.Lighting;

/// <summary>
/// The warm/cool split of the day's light (<see cref="LightingConfig"/>'s sun and sky ambient colors, which
/// FrameLighting mixes and decodes): a sunlit face reads warm and a shaded one cool, so shade keeps its own color
/// instead of going a muddy gray. Relations only, so re-tuning a color never breaks a test.
/// </summary>
public sealed class DaylightSplitTests
{
    private static float Warmth(Vector3 c) => c.X / c.Z;

    [Fact]
    public void TheSunIsWarmerThanTheSkylightByDay()
    {
        Assert.True(Warmth(LightingConfig.DaySunSrgb) > 1f, "the day sun is not warm");
        Assert.True(Warmth(LightingConfig.DayAmbientSrgb) < 1f, "the day skylight is not cool");
    }

    [Fact]
    public void TheSkylightIsBrighterByDayThanByNight()
    {
        var day = LightingConfig.DayAmbientSrgb;
        var night = LightingConfig.NightAmbientSrgb;
        Assert.True(day.X > night.X && day.Y > night.Y && day.Z > night.Z);
    }
}
