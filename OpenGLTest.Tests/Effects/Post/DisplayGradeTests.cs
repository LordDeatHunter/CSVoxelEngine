using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Effects.Post;
using Xunit;

namespace VoxelEngine.Tests.Effects.Post;

/// <summary>
/// The post pass's display grade (<see cref="Tonemap.Grade"/>, the twin of post-fragment.glsl's Grade): the contrast
/// curve and the vibrance. Rules only, checked at the shipped knobs and at a stronger setting, so re-tuning them never
/// breaks a test.
/// </summary>
public sealed class DisplayGradeTests
{
    private const float Eps = 1e-5f;

    // The shipped knobs and a deliberately strong setting, so a rule cannot pass only because the grade is faint
    public static IEnumerable<object[]> Settings() =>
    [
        [PostProcessConfig.GradeContrast, PostProcessConfig.GradeVibrance, PostProcessConfig.GradeVibranceWhiteStart],
        [1f, 1f, 0.6f],
    ];

    private static float Chroma(Vector3 c) => MathF.Max(c.X, MathF.Max(c.Y, c.Z)) - MathF.Min(c.X, MathF.Min(c.Y, c.Z));

    // A coarse grid over the display cube
    private static IEnumerable<Vector3> Colors()
    {
        for (var r = 0; r <= 10; r++)
        for (var g = 0; g <= 10; g++)
        for (var b = 0; b <= 10; b++)
            yield return new Vector3(r, g, b) / 10f;
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void GraysStayNeutral(float contrast, float vibrance, float whiteStart)
    {
        for (var i = 0; i <= 100; i++)
        {
            var c = Tonemap.Grade(new Vector3(i / 100f), contrast, vibrance, whiteStart);
            Assert.InRange(MathF.Abs(c.X - c.Y), 0f, Eps);
            Assert.InRange(MathF.Abs(c.Y - c.Z), 0f, Eps);
        }
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void BlackAndWhiteStayPut(float contrast, float vibrance, float whiteStart)
    {
        Assert.Equal(Vector3.Zero, Tonemap.Grade(Vector3.Zero, contrast, vibrance, whiteStart));
        var white = Tonemap.Grade(Vector3.One, contrast, vibrance, whiteStart);
        Assert.InRange(white.X, 1f - Eps, 1f);
        Assert.InRange(white.Y, 1f - Eps, 1f);
        Assert.InRange(white.Z, 1f - Eps, 1f);
    }

    [Fact]
    public void ZeroStrengthIsTheIdentity()
    {
        foreach (var c in Colors())
        {
            var graded = Tonemap.Grade(c, 0f, 0f, PostProcessConfig.GradeVibranceWhiteStart);
            Assert.InRange(Vector3.Distance(c, graded), 0f, Eps);
        }
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void OutputStaysInDisplayRange(float contrast, float vibrance, float whiteStart)
    {
        foreach (var c in Colors())
        {
            var g = Tonemap.Grade(c, contrast, vibrance, whiteStart);
            Assert.True(g.X is >= 0f and <= 1f && g.Y is >= 0f and <= 1f && g.Z is >= 0f and <= 1f, $"{c} -> {g}");
        }
    }

    [Theory]
    [MemberData(nameof(Settings))]
    public void EachChannelIsMonotonicInItsInput(float contrast, float vibrance, float whiteStart)
    {
        // Raising one input channel never lowers that output channel, so the grade cannot invert a gradient or a texel
        // ramp
        const int steps = 40;
        for (var axis = 0; axis < 3; axis++)
        for (var a = 0; a <= 8; a++)
        for (var b = 0; b <= 8; b++)
        {
            var previous = -1f;
            for (var i = 0; i <= steps; i++)
            {
                var v = i / (float)steps;
                var c = axis switch
                {
                    0 => new Vector3(v, a / 8f, b / 8f),
                    1 => new Vector3(a / 8f, v, b / 8f),
                    _ => new Vector3(a / 8f, b / 8f, v),
                };
                var g = Tonemap.Grade(c, contrast, vibrance, whiteStart);
                var o = axis switch { 0 => g.X, 1 => g.Y, _ => g.Z };
                Assert.True(o >= previous - Eps, $"channel {axis} falls at {c}");
                previous = o;
            }
        }
    }

    [Theory]
    [InlineData(PostProcessConfig.GradeVibrance, PostProcessConfig.GradeVibranceWhiteStart)]
    [InlineData(1f, 0.6f)]
    public void TheVibranceNeverLowersSaturation(float vibrance, float whiteStart)
    {
        foreach (var c in Colors())
            Assert.True(Chroma(Tonemap.Grade(c, 0f, vibrance, whiteStart)) >= Chroma(c) - Eps, $"{c} lost chroma");
    }

    [Fact]
    public void MutedColorsGainMoreThanSaturatedOnes()
    {
        // The same mid luma, one muted olive and one strong green: the muted one gains the bigger share of its chroma
        var muted = new Vector3(0.45f, 0.5f, 0.4f);
        var strong = new Vector3(0.2f, 0.7f, 0.1f);
        var vibrance = PostProcessConfig.GradeVibrance;
        var whiteStart = PostProcessConfig.GradeVibranceWhiteStart;
        var mutedGain = Chroma(Tonemap.Grade(muted, 0f, vibrance, whiteStart)) / Chroma(muted);
        var strongGain = Chroma(Tonemap.Grade(strong, 0f, vibrance, whiteStart)) / Chroma(strong);

        Assert.True(mutedGain > 1f);
        Assert.True(mutedGain > strongGain, $"muted x{mutedGain} vs saturated x{strongGain}");
    }

    [Fact]
    public void NearWhitesKeepTheirTint()
    {
        // Snow with a faint blue cast moves by less than half an 8-bit step (invisible after the dither), while the same
        // cast at mid luma is boosted
        var vibrance = PostProcessConfig.GradeVibrance;
        var whiteStart = PostProcessConfig.GradeVibranceWhiteStart;
        var snow = new Vector3(0.97f, 0.98f, 1f);
        var mid = snow - new Vector3(0.5f);

        Assert.InRange(Vector3.Distance(snow, Tonemap.Grade(snow, 0f, vibrance, whiteStart)), 0f, 0.5f / 255f);
        Assert.True(Chroma(Tonemap.Grade(mid, 0f, vibrance, whiteStart)) > Chroma(mid) + Eps);
    }

    [Theory]
    [InlineData(PostProcessConfig.GradeContrast)]
    [InlineData(1f)]
    public void TheContrastDarkensShadowsAndBrightensHighlights(float contrast)
    {
        var dark = Tonemap.Grade(new Vector3(0.25f), contrast, 0f, 1f);
        var bright = Tonemap.Grade(new Vector3(0.75f), contrast, 0f, 1f);
        Assert.True(dark.X < 0.25f);
        Assert.True(bright.X > 0.75f);
    }
}
