using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>An aspect icon's place on a page: whatever the room and the GUI scale, its texels stay whole and even.</summary>
public sealed class AspectIconLayoutTests
{
    [Theory]
    [InlineData(0.5f)]
    [InlineData(0.75f)]
    [InlineData(0.8333333f)]
    [InlineData(1f)]
    [InlineData(1.25f)]
    [InlineData(1.3333333f)]
    [InlineData(2f)]
    public void EveryTexelCoversTheSameWholeWindowPixels(float pixelScale)
    {
        for (var room = 8f; room <= 200f; room += 3.7f)
        {
            var rect = AspectIconLayout.Place(new Vector2(411.3f, 97.6f), room, pixelScale);

            var side = rect.Size.X * pixelScale;
            var texels = AspectIconLayout.IsHalf(rect.Size.X, pixelScale) ? AspectIconLayout.HalfTexels : AspectIconLayout.Texels;
            AssertWhole(side / texels);
            AssertWhole(rect.Left * pixelScale);
            AssertWhole(rect.Top * pixelScale);
            Assert.Equal(rect.Size.X, rect.Size.Y);
        }
    }

    [Fact]
    public void AnIconStaysCenteredToThePixel()
    {
        var center = new Vector2(411.3f, 97.6f);

        var rect = AspectIconLayout.Place(center, 60f, 1.25f);

        Assert.True(Vector2.Distance(rect.Center, center) * 1.25f < 1f);
    }

    [Fact]
    public void MoreRoomNeverMakesTheIconSmaller()
    {
        var last = 0;
        for (var room = 1; room <= 400; room++)
        {
            var side = AspectIconLayout.PixelsFor(room);
            Assert.True(side >= last);
            last = side;
        }
    }

    [Fact]
    public void RoomForAWholeIconIsNeverGivenTheHalf()
    {
        for (var room = AspectIconLayout.Texels; room <= 400; room++)
            Assert.True(AspectIconLayout.PixelsFor(room) >= AspectIconLayout.Texels);
    }

    private static void AssertWhole(float value) => Assert.InRange(MathF.Abs(value - MathF.Round(value)), 0f, 2e-3f);
}
