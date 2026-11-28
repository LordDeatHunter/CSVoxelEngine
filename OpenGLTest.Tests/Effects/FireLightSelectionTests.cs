using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Lighting;
using Xunit;

namespace VoxelEngine.Tests.Effects;

/// <summary>
/// The shader has a few point-light slots and a world can burn far more lanterns than that (an outpost has dozens),
/// so the slots go to the lights nearest the eye, whatever order the world lists them in.
/// </summary>
public sealed class FireLightSelectionTests
{
    private static FireLight At(float x) => new(new Vector3(x, 0, 0), Vector3.One, 1f);

    [Fact]
    public void TheNearestLightsWinTheSlotsWhateverTheListOrder()
    {
        // The far lights are listed first, as a world's dictionary order can put them
        List<FireLight> lights = [At(90), At(70), At(50), At(30), At(3), At(1), At(2), At(40)];
        var picked = new int[3];
        var count = FireLightSelection.Nearest(lights, Vector3.Zero, picked);

        Assert.Equal(3, count);
        Assert.Equal([5, 6, 4], picked);
    }

    [Fact]
    public void FewerLightsThanSlotsAreAllKept()
    {
        List<FireLight> lights = [At(5), At(2)];
        Span<int> picked = stackalloc int[4];
        var count = FireLightSelection.Nearest(lights, Vector3.Zero, picked);

        Assert.Equal(2, count);
        Assert.Equal(1, picked[0]);
        Assert.Equal(0, picked[1]);
    }
}
