using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI;
using Xunit;

namespace VoxelEngine.Tests.UI;

/// <summary>The pixel bevel's rules (<see cref="Bevel"/>, the twin of ui-fragment.glsl's <c>PixelBevel</c>).</summary>
public sealed class BevelTests
{
    private static readonly Vector2[] Sizes = [new(320f, 56f), new(41f, 17f), new(600f, 900f), new(12f, 12f)];

    private static readonly BevelStyle[] Styles =
    [
        UiTheme.Bevels.Panel, UiTheme.Bevels.Button, UiTheme.Bevels.Chip, UiTheme.Bevels.Inset,
        UiTheme.Bevels.Panel with { Chamfer = 0 },
        UiTheme.Bevels.Panel with { BevelPixels = 3, OutlinePixels = 2 },
    ];

    private static readonly BevelStyle Plain = UiTheme.Bevels.Panel;

    // Pixel centers across the box, so a sample never sits on a pixel boundary
    private static Vector2 Pixel(int x, int y) => new((x + 0.5f) * Bevel.PixelSize, (y + 0.5f) * Bevel.PixelSize);

    [Fact]
    public void TheCornersAreCutOnlyWhenTheStyleHasAChamfer()
    {
        foreach (var size in Sizes)
        foreach (var style in Styles)
        {
            var corner = Bevel.Classify(Pixel(0, 0), size, style);
            Assert.Equal(style.Chamfer > 0 ? BevelBand.Outside : BevelBand.Outline, corner);
        }
    }

    [Fact]
    public void ASquareBoxIsDrawnEverywhere()
    {
        var style = Plain with { Chamfer = 0 };
        var size = new Vector2(80f, 40f);
        for (var x = 0; x < 40; x++)
        for (var y = 0; y < 20; y++)
            Assert.NotEqual(BevelBand.Outside, Bevel.Classify(Pixel(x, y), size, style));
    }

    [Fact]
    public void TheMiddleOfEveryEdgeIsOutlineThenTheEdgesBandThenFill()
    {
        var style = Plain;
        var size = new Vector2(200f, 100f);
        var midX = size.X * 0.5f;
        var midY = size.Y * 0.5f;
        var px = Bevel.PixelSize;
        Assert.Equal(BevelBand.Outline, Bevel.Classify(new Vector2(midX, px * 0.5f), size, style));
        Assert.Equal(BevelBand.Light, Bevel.Classify(new Vector2(midX, px * 1.5f), size, style));
        Assert.Equal(BevelBand.Light, Bevel.Classify(new Vector2(px * 1.5f, midY), size, style));
        Assert.Equal(BevelBand.Dark, Bevel.Classify(new Vector2(midX, size.Y - px * 1.5f), size, style));
        Assert.Equal(BevelBand.Dark, Bevel.Classify(new Vector2(size.X - px * 1.5f, midY), size, style));
        Assert.Equal(BevelBand.Fill, Bevel.Classify(new Vector2(midX, midY), size, style));
    }

    [Fact]
    public void TheShapeIsMirrorSymmetricAndOnlyTheBandsSwapSides()
    {
        foreach (var size in Sizes)
        foreach (var style in Styles)
        {
            var columns = (int)(size.X / Bevel.PixelSize);
            var rows = (int)(size.Y / Bevel.PixelSize);
            for (var x = 0; x < columns; x++)
            for (var y = 0; y < rows; y++)
            {
                var p = Pixel(x, y);
                var mirrored = new Vector2(size.X - p.X, size.Y - p.Y);
                Assert.Equal(Shape(Bevel.Classify(p, size, style)), Shape(Bevel.Classify(mirrored, size, style)));
            }
        }

        // Outline, fill and the cut keep their place; light and dark are both "a band"
        static BevelBand Shape(BevelBand band) => band == BevelBand.Dark ? BevelBand.Light : band;
    }

    [Fact]
    public void TheOutlineIsAsWideAsTheStyleSays()
    {
        var size = new Vector2(200f, 100f);
        foreach (var width in new[] { 0, 1, 3 })
        {
            var style = Plain with { OutlinePixels = width };
            var outlined = 0;
            for (var y = 0; y < 25; y++)
                if (Bevel.Classify(new Vector2(size.X * 0.5f, (y + 0.5f) * Bevel.PixelSize), size, style) ==
                    BevelBand.Outline)
                    outlined++;
            Assert.Equal(width, outlined);
        }
    }

    [Fact]
    public void TheFillGradesFromItsTopColorToItsBottomColor()
    {
        var style = BevelStyle.Gradient(new Rgba(200, 0, 0), new Rgba(0, 0, 200));
        var size = new Vector2(100f, 200f);
        var top = Bevel.Shade(new Vector2(50f, 1f), size, style);
        var middle = Bevel.Shade(new Vector2(50f, 100f), size, style);
        var bottom = Bevel.Shade(new Vector2(50f, 199f), size, style);
        Assert.True(top.R > middle.R && middle.R > bottom.R);
        Assert.True(top.B < middle.B && middle.B < bottom.B);
    }

    [Fact]
    public void TheUniformsCarryTheBoxTheStyleAndThePixelSize()
    {
        var style = UiTheme.Bevels.Button;
        var inputs = Bevel.For(style, new Vector2(320f, 56f));
        Assert.Equal(new Vector4(320f, 56f, Bevel.PixelSize, style.Chamfer), inputs.Box);
        Assert.Equal(new Vector4(style.OutlinePixels, style.BevelPixels, 0f, 0f), inputs.Shape);
        Assert.Equal(style.Light.ToVector4(), inputs.Light);
        Assert.Equal(style.Dark.ToVector4(), inputs.Dark);
    }

    [Fact]
    public void ALerpedStyleStartsAtTheFirstEndsAtTheSecondAndKeepsTheFirstsShape()
    {
        var a = UiTheme.Bevels.Button;
        var b = UiTheme.Bevels.ButtonHover with { Chamfer = 7 };
        Assert.Equal(a, BevelStyle.Lerp(a, b, 0f));
        var full = BevelStyle.Lerp(a, b, 1f);
        Assert.Equal(b.Light, full.Light);
        Assert.Equal(b.FillTop, full.FillTop);
        Assert.Equal(a.Chamfer, full.Chamfer);
    }
}
