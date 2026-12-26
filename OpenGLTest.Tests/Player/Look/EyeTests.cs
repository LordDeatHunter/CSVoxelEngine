using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Config;
using VoxelEngine.Content.Models;
using VoxelEngine.Data;
using VoxelEngine.Player;
using VoxelEngine.Player.Look;
using VoxelEngine.Rendering.Actors;
using Xunit;

namespace VoxelEngine.Tests.Player.Look;

/// <summary>A character's eyes: when they blink, what shows of them with the lids down, and that each has its own iris and its own
/// lid.</summary>
public sealed class EyeTests
{
    private const float Step = 1f / 240f;
    private static readonly Rgba LeftIris = new(200, 20, 30), RightIris = new(20, 180, 60);

    private readonly PlayerRig _body;

    public EyeTests()
    {
        TestContent.EnsureLoaded();
        _body = PlayerRig.FromBbmodel(BbmodelLoader.Load(PlayerPasses.PlayerModelPath));
    }

    // Every stretch of time the eyes of a seed are not open in: its start, its length and the lids it goes through
    private static List<(float Start, float Length, EyeLids[] Lids)> Blinks(int seed, float seconds)
    {
        var blinks = new List<(float, float, EyeLids[])>();
        var lids = new List<EyeLids>();
        for (var i = 0; i * Step < seconds; i++)
        {
            var now = EyeBlink.At(i * Step, seed);
            if (now != EyeLids.Open)
            {
                if (lids.Count == 0 || lids[^1] != now) lids.Add(now);
                if (EyeBlink.At((i - 1) * Step, seed) == EyeLids.Open) blinks.Add((i * Step, 0f, []));
                continue;
            }
            if (lids.Count == 0) continue;
            blinks[^1] = (blinks[^1].Item1, i * Step - blinks[^1].Item1, [.. lids]);
            lids.Clear();
        }
        return blinks;
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(7)]
    public void ABlinkClosesTheEyesAndOpensThemAgainAtOnce(int seed)
    {
        var blinks = Blinks(seed, 300f);

        Assert.NotEmpty(blinks);
        Assert.All(blinks, blink =>
        {
            Assert.Equal([EyeLids.Half, EyeLids.Shut, EyeLids.Half], blink.Lids);
            Assert.True(blink.Length < BlinkConfig.MinGapSeconds / 4f);
        });
    }

    [Fact]
    public void BlinksComeAtIrregularMomentsWithinTheirGapsAndNowAndThenTwice()
    {
        var gaps = Enumerable.Range(0, 20).SelectMany(seed => Blinks(seed, 120f).Select(blink => blink.Start) is var starts
            ? starts.Zip(starts.Skip(1), (a, b) => b - a) : []).ToArray();
        var doubles = gaps.Count(gap => gap < BlinkConfig.MinGapSeconds / 2f);

        Assert.InRange(doubles, 1, gaps.Length / 3);
        // The second of a double one is that much nearer to the next blink
        Assert.All(gaps.Where(gap => gap >= BlinkConfig.MinGapSeconds / 2f),
            gap => Assert.InRange(gap, BlinkConfig.MinGapSeconds - 0.5f, BlinkConfig.MaxGapSeconds + 2f * Step));
        Assert.True(gaps.Max() - gaps.Where(gap => gap >= 1f).Min() > (BlinkConfig.MaxGapSeconds - BlinkConfig.MinGapSeconds) / 2f);
    }

    [Fact]
    public void CharactersOnOneClockDoNotBlinkTogether()
    {
        var first = Enumerable.Range(0, 12).Select(seed => Blinks(seed, 30f)[0].Start).ToArray();

        Assert.True(first.Distinct().Count() > first.Length * 3 / 4);
        Assert.True(first.Max() - first.Min() > BlinkConfig.MinGapSeconds);
        Assert.Equal(Blinks(3, 30f).Select(blink => blink.Start), Blinks(3, 30f).Select(blink => blink.Start));
    }

    [Fact]
    public void ACharacterThatIsNeverMovedOnKeepsItsEyesOpen() =>
        Assert.All(Enumerable.Range(-200, 400), seed => Assert.Equal(EyeLids.Open, EyeBlink.At(0f, seed)));

    // A texel of the iris, the white of an eye or a glint; the lashes are dark, the lids skin and the tears blue
    private static bool IsOpenEye(ReadOnlySpan<byte> texel) =>
        texel[3] != 0 && (texel[0] == 0 && texel[1] == 0 && texel[2] != 0 || texel[0] != texel[1] && texel[0] > 180 && texel[2] - texel[0] < 25);

    private static int OpenEyeTexels(LookImage? paint) =>
        Enumerable.Range(0, paint!.Pixels.Length / 4).Count(i => IsOpenEye(paint.Pixels.AsSpan(4 * i, 4)));

    [Fact]
    public void EveryPairOfOpenEyesHasLidsThatHideThemWholly()
    {
        foreach (var style in LookStyles.In(LookSlot.Eyes))
        {
            Assert.Equal(OpenEyeTexels(style.Paint) > 0, style.Lids != null);
            if (style.Lids is not { } lids) continue;
            Assert.InRange(OpenEyeTexels(lids.Half), 1, OpenEyeTexels(style.Paint) - 1);
            Assert.True(OpenEyeTexels(lids.Shut) == 0, $"{style.Id} is not shut");
            Assert.True(OpenEyeTexels(lids.Closed) == 0, $"{style.Id} is not closed");
        }
    }

    // How often the skin painted for a look shows a color in the eye on the wearer's side of the face, by where the front of the
    // head (it looks to -Z, +X is the right) has its texels
    private int Texels(PlayerLook look, EyeLids lids, LookSide side, Rgba color)
    {
        var (vertices, _) = PlayerRig.Bake(_body.Parts["Head"], Matrix4x4.Identity);
        var front = vertices.Where(v => v.Position.Z < vertices.Min(other => other.Position.Z) + 0.001f).ToArray();
        float Column(float x) => front.MinBy(v => MathF.Abs(v.Position.X - x)).Uv.X * _body.TextureWidth;
        var (outer, inner) = (Column(side == LookSide.Right ? 1f : -1f), (Column(-1f) + Column(1f)) * 0.5f);
        var (top, bottom) = (front.Min(v => v.Uv.Y) * _body.TextureHeight, front.Max(v => v.Uv.Y) * _body.TextureHeight);
        var skin = LookSkin.Paint(_body, look, lids);
        var count = 0;
        for (var y = (int)MathF.Round(MathF.Min(top, bottom)); y < (int)MathF.Round(MathF.Max(top, bottom)); y++)
            for (var x = (int)MathF.Round(MathF.Min(outer, inner)); x < (int)MathF.Round(MathF.Max(outer, inner)); x++)
            {
                var texel = skin.AsSpan(4 * (y * _body.TextureWidth + x), 3);
                if (IrisShades(color).Contains(new Rgba(texel[0], texel[1], texel[2]))) count++;
            }
        return count;
    }

    private static HashSet<Rgba> IrisShades(Rgba color) => [.. new byte[] { 74, 150, 206 }.Select(shade => LookTint.Shade(color, shade))];

    private static PlayerLook TwoColored(LookStyle style) =>
        PlayerLook.Default.With(LookSlot.Eyes, style.Id).With(LookColor.Eyes, RightIris).With(LookColor.LeftEye, LeftIris);

    [Fact]
    public void EachEyeShowsItsOwnColorOnTheWearersOwnSide()
    {
        foreach (var style in LookStyles.In(LookSlot.Eyes).Where(style => style.Lids is { Wink: null }))
        {
            var look = TwoColored(style);
            Assert.True(Texels(look, EyeLids.Open, LookSide.Left, LeftIris) > 0, style.Id);
            Assert.True(Texels(look, EyeLids.Open, LookSide.Right, RightIris) > 0, style.Id);
            Assert.Equal(0, Texels(look, EyeLids.Open, LookSide.Left, RightIris));
            Assert.Equal(0, Texels(look, EyeLids.Open, LookSide.Right, LeftIris));
            Assert.Equal(0, Texels(look, EyeLids.Shut, LookSide.Left, LeftIris) + Texels(look, EyeLids.Shut, LookSide.Right, RightIris));

            var one = look.With(LookColor.LeftEye, null);
            Assert.True(Texels(one, EyeLids.Open, LookSide.Left, RightIris) > 0, style.Id);
        }
    }

    [Theory]
    [InlineData(LookSide.Left)]
    [InlineData(LookSide.Right)]
    public void AClosedEyeStaysClosedAndTheOtherOneBlinksAlone(LookSide closed)
    {
        var other = closed == LookSide.Left ? LookSide.Right : LookSide.Left;
        var (closedIris, otherIris) = closed == LookSide.Left ? (LeftIris, RightIris) : (RightIris, LeftIris);
        foreach (var style in LookStyles.In(LookSlot.Eyes).Where(style => style.Lids != null))
        {
            var look = TwoColored(style).WithClosedEye(closed);
            foreach (var lids in Enum.GetValues<EyeLids>()) Assert.Equal(0, Texels(look, lids, closed, closedIris));
            Assert.True(Texels(look, EyeLids.Open, other, otherIris) > 0, style.Id);
            Assert.Equal(0, Texels(look, EyeLids.Shut, other, otherIris));
        }
    }

    [Fact]
    public void AWinkAlwaysHasOneEyeClosedAndEyesDrawnShutHaveNoneToClose()
    {
        foreach (var style in LookStyles.In(LookSlot.Eyes))
        {
            var look = PlayerLook.Default.With(LookSlot.Eyes, style.Id);
            Assert.Equal(style.Lids?.Wink != null, LookStyles.ClosedEye(look) != null);
            Assert.Equal(style.Lids == null ? null : LookSide.Right, LookStyles.ClosedEye(look.WithClosedEye(LookSide.Right)));
        }
    }
}
