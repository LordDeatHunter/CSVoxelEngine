using System;
using System.Numerics;
using VoxelEngine.Data;
using VoxelEngine.UI.Menus;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// The color a picker holds, GL-free: moved by a drag over its square or its hue strip, typed as hex or set outright (a
/// preset). The handles keep their own place (<see cref="Handles"/>), so a color dragged to black or gray does not lose its
/// hue. The hex field takes a color the moment its text is one (<see cref="ReadHex"/>); a text that is none is marked
/// (<see cref="HexIsValid"/>) and changes nothing.
/// </summary>
public sealed class ColorPickerState
{
    // Room for a # and for the spaces a pasted color often brings along
    private const int HexMaxLength = HexColor.Digits + 4;

    private string _readHex = "";

    /// <summary>The color picked.</summary>
    public Rgba Color { get; private set; } = Rgba.White;

    /// <summary>Where the handles are.</summary>
    public Hsv Handles { get; private set; }

    /// <summary>The hex field's text.</summary>
    public TextFieldState Hex { get; } = new(HexMaxLength);

    /// <summary>Whether the hex field's text is a color.</summary>
    public bool HexIsValid => HexColor.TryParse(Hex.Text, out _);

    /// <summary>What is being dragged: the square, the hue strip or nothing.</summary>
    public ColorPickerPart Drag { get; private set; }

    /// <summary>Puts <paramref name="color"/> in the picker and writes it in the hex field.</summary>
    public void Set(Rgba color)
    {
        Take(color);
        ShowHex();
    }

    /// <summary>Starts dragging <paramref name="part"/> (the square or the strip; anything else drags nothing) from
    /// <paramref name="point"/>, where its handle goes at once.</summary>
    public void Press(ColorPickerPart part, in ColorPickerLayout layout, Vector2 point)
    {
        Drag = part is ColorPickerPart.Square or ColorPickerPart.Hue ? part : ColorPickerPart.None;
        DragTo(layout, point);
    }

    /// <summary>Moves the dragged handle to <paramref name="point"/>, held at the edge outside its part.</summary>
    public void DragTo(in ColorPickerLayout layout, Vector2 point)
    {
        switch (Drag)
        {
            case ColorPickerPart.Square:
                var (s, v) = layout.ShadeAt(point);
                Handles = Handles with { S = s, V = v };
                break;
            case ColorPickerPart.Hue:
                Handles = Handles with { H = layout.HueAt(point) };
                break;
            default:
                return;
        }
        Color = Handles.ToRgb();
        ShowHex();
    }

    public void EndDrag() => Drag = ColorPickerPart.None;

    /// <summary>Takes the hex field's text if it changed since it was last read and is a color; whether the color did.</summary>
    public bool ReadHex()
    {
        if (Hex.Text == _readHex) return false;
        _readHex = Hex.Text;
        if (!HexColor.TryParse(Hex.Text, out var typed) || typed == Color) return false;
        Take(typed);
        return true;
    }

    /// <summary>Writes the picked color in the hex field, in place of a text that is none or a short one.</summary>
    public void ShowHex()
    {
        Hex.Set(HexColor.Format(Color));
        _readHex = Hex.Text;
    }

    private void Take(Rgba color)
    {
        Color = color;
        Handles = Hsv.FromRgb(color, Handles);
    }
}
