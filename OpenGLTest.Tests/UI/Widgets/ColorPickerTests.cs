using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI.Widgets;
using Xunit;

namespace VoxelEngine.Tests.UI.Widgets;

/// <summary>The color picker's math: colors survive the wheel, a drag stops at the edges and the handles keep their place.</summary>
public sealed class ColorPickerTests
{
    private static readonly ColorPickerLayout Layout = new(UiRect.FromTopLeft(new Vector2(100f, 50f), new Vector2(330f, 560f)), 18);

    [Fact]
    public void EveryColorComesBackFromTheWheelUnchanged()
    {
        for (var r = 0; r <= 255; r += 15)
        for (var g = 0; g <= 255; g += 15)
        for (var b = 0; b <= 255; b += 15)
        {
            var color = new Rgba((byte)r, (byte)g, (byte)b);
            Assert.Equal(color, Hsv.FromRgb(color).ToRgb());
        }
    }

    [Fact]
    public void ADragPastTheEdgesHoldsTheHandleAtThem()
    {
        var picker = new ColorPickerState();
        picker.Set(new Rgba(40, 90, 200));
        var hue = picker.Handles.H;

        picker.Press(ColorPickerPart.Square, Layout, Layout.Square.Center);
        picker.DragTo(Layout, new Vector2(9000f, -9000f));
        Assert.Equal(new Hsv(hue, 1f, 1f), picker.Handles);
        picker.DragTo(Layout, new Vector2(-9000f, 9000f));
        Assert.Equal(new Hsv(hue, 0f, 0f), picker.Handles);

        picker.Press(ColorPickerPart.Hue, Layout, Layout.Hue.Center);
        picker.DragTo(Layout, new Vector2(-9000f, 0f));
        Assert.Equal(0f, picker.Handles.H);
        picker.DragTo(Layout, new Vector2(9000f, 0f));
        Assert.Equal(1f, picker.Handles.H);
    }

    [Fact]
    public void ADragPutsTheHandleUnderThePointer()
    {
        var picker = new ColorPickerState();
        var at = new Vector2(Layout.Square.Left + 70f, Layout.Square.Top + 40f);
        picker.Press(ColorPickerPart.Square, Layout, at);
        var handle = Layout.HandleOf(picker.Handles);
        Assert.Equal(at.X, handle.X, 1);
        Assert.Equal(at.Y, handle.Y, 1);

        picker.Press(ColorPickerPart.Hue, Layout, Layout.Hue.Center);
        Assert.Equal(Layout.Hue.Center.X, Layout.HueHandleX(picker.Handles), 1);
        picker.EndDrag();
        var held = picker.Handles;
        picker.DragTo(Layout, Layout.Square.Center);
        Assert.Equal(held, picker.Handles);
    }

    [Fact]
    public void AColorDraggedThroughBlackOrGrayKeepsItsHue()
    {
        var picker = new ColorPickerState();
        picker.Set(new Rgba(40, 200, 90));
        var hue = picker.Handles.H;
        picker.Press(ColorPickerPart.Square, Layout, new Vector2(Layout.Square.Right, Layout.Square.Bottom));
        Assert.Equal(Rgba.Black, picker.Color);
        picker.DragTo(Layout, new Vector2(Layout.Square.Right, Layout.Square.Top));

        Assert.Equal(new Hsv(hue, 1f, 1f).ToRgb(), picker.Color);

        picker.Set(new Rgba(128, 128, 128));
        Assert.Equal(hue, picker.Handles.H);
    }

    [Theory]
    [InlineData("#3A5A8C")]
    [InlineData("3a5a8c")]
    [InlineData(" 3A5A8C ")]
    public void ATypedColorIsTakenHoweverItIsWritten(string text)
    {
        var picker = new ColorPickerState();
        picker.Hex.Set(text);

        Assert.True(picker.ReadHex());
        Assert.Equal(new Rgba(0x3A, 0x5A, 0x8C), picker.Color);
        Assert.False(picker.ReadHex());
        Assert.Equal(text, picker.Hex.Text);
    }

    [Fact]
    public void ADragWritesItsColorInTheHexField()
    {
        var picker = new ColorPickerState();
        picker.Hex.Set("nonsense");
        picker.Press(ColorPickerPart.Hue, Layout, Layout.Hue.Center);

        Assert.True(picker.HexIsValid);
        Assert.Equal(HexColor.Format(picker.Color), picker.Hex.Text);
        Assert.False(picker.ReadHex());
    }
}
