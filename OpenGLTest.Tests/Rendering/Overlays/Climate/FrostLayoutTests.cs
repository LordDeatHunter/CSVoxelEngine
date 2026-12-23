using System;
using System.Linq;
using System.Numerics;
using VoxelEngine.Rendering.Overlays.Climate;
using Xunit;

namespace VoxelEngine.Tests.Rendering.Overlays.Climate;

/// <summary>
/// The frost crystals' layout (<see cref="FrostLayout"/>): what the frost may cover at a full gauge, and how it grows
/// and melts, blade by blade.
/// </summary>
public class FrostLayoutTests
{
    private static readonly float[] Aspects = [16f / 9f, 4f / 3f, 21f / 9f];

    [Fact]
    public void TheMiddleOfTheScreenStaysClearEvenAtAFullGauge()
    {
        foreach (var aspect in Aspects)
        {
            var mesh = FrostLayout.Build(aspect);
            var halfW = aspect * FrostLayout.ClearCenter * 0.5f;
            var halfH = FrostLayout.ClearCenter * 0.5f;
            var center = new Vector2(aspect * 0.5f, 0.5f);
            foreach (var element in mesh.Elements)
            {
                var tip = element.Root + element.Axis * element.Length - center;
                Assert.True(Math.Abs(tip.X) > halfW || Math.Abs(tip.Y) > halfH,
                    $"a {(element.Fern ? "fern" : "blade")} reaches into the clear middle at aspect {aspect}");
            }
        }
    }

    [Fact]
    public void TheCornersReachFurthestAndNoMoreThanAThirdOfTheWayToTheCenter()
    {
        foreach (var aspect in Aspects)
        {
            var elements = FrostLayout.Build(aspect).Elements;
            var cornerToCenter = new Vector2(aspect * 0.5f, 0.5f).Length();
            Vector2[] corners = [Vector2.Zero, new(aspect, 0f), new(aspect, 1f), new(0f, 1f)];
            float FromCorner(FrostLayout.Element e) => corners.Min(c => Vector2.Distance(c, e.Root));

            // Nothing reaches past a third of the way from its corner to the center
            Assert.All(elements, e => Assert.True(e.Length <= FrostLayout.CornerReach * cornerToCenter + 1e-4f));
            // The frost along the middle of an edge stays clearly shorter than the corners' biggest blades
            var longestAtCorner = elements.Where(e => FromCorner(e) < 0.05f).Max(e => e.Length);
            var longestMidEdge = elements.Where(e => FromCorner(e) > 0.4f).Max(e => e.Length);
            Assert.True(longestMidEdge < longestAtCorner * 0.6f,
                $"the middle of an edge grows frost as long as a corner at aspect {aspect}");
        }
    }

    [Fact]
    public void BladesGrowOneByOneAsTheGaugeRisesSoNewOnesKeepAppearing()
    {
        var elements = FrostLayout.Build(16f / 9f).Elements;
        int Started(float intensity) => elements.Count(e => FrostLayout.Growth(intensity, e.Start, e.Duration) > 0f);
        int Finished(float intensity) => elements.Count(e => FrostLayout.Growth(intensity, e.Start, e.Duration) >= 1f);

        // Nothing at zero, everything full at a full gauge
        Assert.Equal(0, Started(0f));
        Assert.Equal(elements.Count, Finished(1f));
        // Between, every step up starts or finishes more of them, never fewer, and no single step brings them all
        var previous = 0;
        for (var i = 1; i <= 10; i++)
        {
            var started = Started(i / 10f);
            Assert.True(started >= previous);
            previous = started;
        }
        var counts = Enumerable.Range(1, 9).Select(i => Started(i / 10f)).Distinct().Count();
        Assert.True(counts >= 4, "the blades appear at a handful of distinct moments, not all at once");
        Assert.True(Finished(0.5f) < elements.Count && Finished(0.5f) > 0);
    }

    [Fact]
    public void AMeltingBladeThinsBeforeItShortens()
    {
        // Growing back down, a blade's width share falls faster than its length share
        foreach (var g in new[] { 0.25f, 0.5f, 0.75f })
            Assert.True(FrostLayout.WidthShare(g, fern: false) < g);
        Assert.Equal(1f, FrostLayout.WidthShare(1f, fern: false));
        Assert.Equal(0f, FrostLayout.WidthShare(0f, fern: false));
    }

    [Fact]
    public void TheSameAspectAlwaysLaysTheFrostOutTheSameWay()
    {
        var a = FrostLayout.Build(16f / 9f);
        var b = FrostLayout.Build(16f / 9f);
        Assert.Equal(a.Vertices, b.Vertices);
        Assert.Equal(0, a.Vertices.Length % FrostLayout.FloatsPerVertex);
        Assert.Equal(0, a.VertexCount % 3);
    }
}
