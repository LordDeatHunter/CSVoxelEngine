using System;
using System.Numerics;
using VoxelEngine.Juice;
using Xunit;
using static VoxelEngine.Config.StationDisplayConfig;

namespace VoxelEngine.Tests.Juice;

/// <summary>
/// The clay shaping on a pool station (<see cref="ClayShaping"/>): one lump gives itself up to the piece growing in its
/// place, every hit eases the work on, squashes and stretches both without losing volume and throws off bits that land
/// and vanish, and all of it is a pure function of what a client mirrors, so every player sees the same.
/// </summary>
public sealed class ClayShapingTests
{
    private const int Total = 5;

    [Fact]
    public void TheShownProgressEasesOnToEachHitAndNeverFallsBack()
    {
        for (var hits = 1; hits < Total; hits++)
        {
            var last = -1f;
            for (var t = 0f; t <= HitSeconds * 1.5f; t += HitSeconds / 40f)
            {
                var shown = ClayShaping.Progress(hits, Total, t);
                Assert.True(shown >= last - 1e-5f, $"hit {hits} fell back at {t}");
                Assert.InRange(shown, (hits - 1) / (float)Total - 1e-5f, hits / (float)Total + 1e-5f);
                last = shown;
            }
            Assert.Equal(hits / (float)Total, ClayShaping.Progress(hits, Total, float.PositiveInfinity), 5);
        }
    }

    [Fact]
    public void TheLumpGivesItselfUpAsThePieceGrowsOutOfIt()
    {
        var before = ClayShaping.At(0f, float.PositiveInfinity);
        Assert.True(before.LumpSize > 0f);
        Assert.Equal(0f, before.PieceSize);

        var lastLump = float.MaxValue;
        var lastPiece = 0f;
        for (var p = 0.01f; p <= 1f; p += 0.01f)
        {
            var pose = ClayShaping.At(p, float.PositiveInfinity);
            Assert.True(pose.LumpSize <= lastLump + 1e-6f && pose.PieceSize >= lastPiece - 1e-6f, $"at {p}");
            Assert.True(pose.PieceSize > 0f);
            lastLump = pose.LumpSize;
            lastPiece = pose.PieceSize;
        }
        Assert.Equal(0f, ClayShaping.At(1f, float.PositiveInfinity).LumpSize, 4);
    }

    [Fact]
    public void AHitFlattensFirstThenStretchesAndSettlesKeepingTheVolume()
    {
        Assert.True(ClayShaping.At(0.4f, 0f).Height < 1f);
        var stretched = false;
        for (var t = 0f; t < HitSeconds; t += HitSeconds / 60f)
        {
            var pose = ClayShaping.At(0.4f, t);
            stretched |= pose.Height > 1f;
            Assert.Equal(1f, pose.Height * pose.Width * pose.Width, 3);
        }
        Assert.True(stretched);
        Assert.Equal(1f, ClayShaping.At(0.4f, HitSeconds * 0.999f).Height, 2);
        Assert.Equal(1f, ClayShaping.At(0.4f, float.PositiveInfinity).Height);
    }

    [Fact]
    public void BitsFlyOutFromTheLumpLandAndVanishWithTheHit()
    {
        const float radius = 0.1f;
        for (var i = 0; i < Bits; i++)
        {
            Assert.Equal(default, ClayShaping.BitAt(i, 3, float.PositiveInfinity, radius));
            Assert.Equal(default, ClayShaping.BitAt(i, 3, HitSeconds, radius));
            Assert.Equal(default, ClayShaping.BitAt(i, 3, -0.01f, radius));

            var rose = false;
            for (var t = 0f; t < HitSeconds; t += HitSeconds / 60f)
            {
                var bit = ClayShaping.BitAt(i, 3, t, radius);
                Assert.True(bit.Offset.Y >= 0f, $"bit {i} sank into the table at {t}");
                Assert.True(new Vector2(bit.Offset.X, bit.Offset.Z).Length() >= radius - 1e-4f);
                rose |= bit.Offset.Y > 0f;
            }
            Assert.True(rose, $"bit {i} never left the table");
            Assert.True(ClayShaping.BitAt(i, 3, HitSeconds * 0.99f, radius).Size < ClayShaping.BitAt(i, 3, 0f, radius).Size);
        }
    }

    [Fact]
    public void TheSameHitThrowsTheSameBitsAndTheNextHitOthers()
    {
        var differs = false;
        for (var i = 0; i < Bits; i++)
        {
            Assert.Equal(ClayShaping.BitAt(i, 7, 0.2f, 0.1f), ClayShaping.BitAt(i, 7, 0.2f, 0.1f));
            differs |= ClayShaping.BitAt(i, 7, 0.2f, 0.1f) != ClayShaping.BitAt(i, 8, 0.2f, 0.1f);
        }
        Assert.True(differs);
    }

    [Fact]
    public void ASquashStretchStartsFlatRingsAndEndsAtRest()
    {
        Assert.Equal(-1f, MathUtils.SquashStretch(0f, 1.5f), 4);
        Assert.Equal(0f, MathUtils.SquashStretch(1f, 1.5f), 4);
        var peak = 0f;
        for (var t = 0f; t <= 1f; t += 0.01f)
        {
            Assert.InRange(MathUtils.SquashStretch(t, 1.5f), -1f, 1f);
            peak = MathF.Max(peak, MathUtils.SquashStretch(t, 1.5f));
        }
        Assert.True(peak > 0f);
    }
}
