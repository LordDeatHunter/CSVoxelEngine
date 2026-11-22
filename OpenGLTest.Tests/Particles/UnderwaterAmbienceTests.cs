using System;
using System.Numerics;
using VoxelEngine.Particles;
using Xunit;

namespace VoxelEngine.Tests.Particles;

/// <summary>The rules of the underwater ambience that need no world: its rates, its profiles and its vent hash.</summary>
public sealed class UnderwaterAmbienceTests
{
    [Fact]
    public void MotesScaleWithOpenWaterAndVanishInAPond()
    {
        Assert.Equal(0f, UnderwaterAmbience.MotesPerSecond(0f));
        Assert.True(UnderwaterAmbience.MotesPerSecond(0.5f) > 0f);
        Assert.True(UnderwaterAmbience.MotesPerSecond(1f) > UnderwaterAmbience.MotesPerSecond(0.5f));
        Assert.Equal(UnderwaterAmbience.MotesPerSecond(1f), UnderwaterAmbience.MotesPerSecond(3f));
    }

    [Fact]
    public void AVentIsAPureHashInsideItsOwnCell()
    {
        var found = 0;
        for (var cx = -20; cx <= 20; cx++)
        for (var cz = -20; cz <= 20; cz++)
        {
            var has = UnderwaterAmbience.TryGetVent(cx, cz, out var x, out var z);
            Assert.Equal(has, UnderwaterAmbience.TryGetVent(cx, cz, out var x2, out var z2));
            if (!has) continue;
            found++;
            Assert.Equal((x, z), (x2, z2));
            Assert.Equal(cx, (int)MathF.Floor((float)x / ParticleConfig.VentCellBlocks));
            Assert.Equal(cz, (int)MathF.Floor((float)z / ParticleConfig.VentCellBlocks));
        }
        Assert.InRange(found, 1, 41 * 41 - 1);
    }

    [Fact]
    public void AMoteSinksAndAVentBubbleOutrunsAnExhaledOne()
    {
        Assert.True(BubbleProfile.Mote.Rise < 0f);
        Assert.True(BubbleProfile.Vent.Rise > BubbleProfile.Exhale.Rise);
        Assert.True(BubbleProfile.Mote.Opacity < BubbleProfile.Exhale.Opacity);

        // The profile's opacity caps what a particle ever shows
        var mote = new BubbleParticle(Vector3.Zero, BubbleProfile.Mote, new Random(1));
        Assert.True(mote.Alpha <= BubbleProfile.Mote.Opacity);
    }
}
