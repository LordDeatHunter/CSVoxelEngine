using System;
using System.Numerics;
using VoxelEngine.Simulation.Signs;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Sign;

/// <summary>GL-free geometry of the sign's edit screen in canvas units, centered on the canvas: a title with the alignment
/// buttons at its right, one field a line,
/// a hint and DONE. The draw (<c>SignRenderer</c>) and the clicks (<c>SignInput</c>, <c>FieldPointer</c>) read this one
/// definition.</summary>
public static class SignLayout
{
    public const float PanelWidth = 640f;
    public const float PanelHeight = 420f;
    public const float TitleHeight = 40f;
    public const float FieldHeight = 48f;
    public const float FieldGap = 8f;
    public const float HintHeight = 28f;
    public const float ButtonWidth = 200f;
    public const float ButtonHeight = 44f;
    public const float AlignWidth = 104f;
    public const float AlignHeight = 32f;
    public const float AlignGap = 6f;

    // The alignments as their buttons stand, left to right
    private static readonly SignAlign[] AlignOrder = [SignAlign.Left, SignAlign.Center, SignAlign.Right];

    /// <summary>The alignments in the order of their buttons.</summary>
    public static ReadOnlySpan<SignAlign> Aligns => AlignOrder;

    /// <summary>The panel.</summary>
    public static UiRect Panel(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight));

    private static UiRect Content(Vector2 canvas) => PanelFrameLayout.Standard(Panel(canvas)).Content;

    /// <summary>The title row.</summary>
    public static UiRect Title(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
    }

    /// <summary>The button that lines the writing up by <paramref name="align"/>, at the title row's right.</summary>
    public static UiRect AlignButton(SignAlign align, Vector2 canvas)
    {
        var title = Title(canvas);
        var fromRight = AlignOrder.Length - 1 - Array.IndexOf(AlignOrder, align);
        return new UiRect(new Vector2(title.Right - AlignWidth * 0.5f - fromRight * (AlignWidth + AlignGap), title.Center.Y),
            new Vector2(AlignWidth, AlignHeight));
    }

    /// <summary>The alignment whose button is under <paramref name="point"/>, or null.</summary>
    public static SignAlign? AlignAt(Vector2 point, Vector2 canvas)
    {
        foreach (var align in AlignOrder)
            if (AlignButton(align, canvas).Contains(point))
                return align;
        return null;
    }

    /// <summary>The field of line <paramref name="line"/>, 0 at the top.</summary>
    public static UiRect Field(int line, Vector2 canvas)
    {
        var content = Content(canvas);
        var top = content.Top + TitleHeight + FieldGap + line * (FieldHeight + FieldGap);
        return UiRect.FromTopLeft(new Vector2(content.Left, top), new Vector2(content.Size.X, FieldHeight));
    }

    /// <summary>The hint line under the fields.</summary>
    public static UiRect Hint(Vector2 canvas)
    {
        var last = Field(SignConfig.Lines - 1, canvas);
        return UiRect.FromTopLeft(new Vector2(last.Left, last.Bottom + FieldGap * 0.5f), new Vector2(last.Size.X, HintHeight));
    }

    /// <summary>The DONE button.</summary>
    public static UiRect DoneButton(Vector2 canvas)
    {
        var content = Content(canvas);
        return new UiRect(new Vector2(content.Center.X, content.Bottom - ButtonHeight * 0.5f), new Vector2(ButtonWidth, ButtonHeight));
    }

    /// <summary>The line whose field is under <paramref name="point"/>, or -1.</summary>
    public static int LineAt(Vector2 point, Vector2 canvas)
    {
        for (var i = 0; i < SignConfig.Lines; i++)
            if (Field(i, canvas).Contains(point))
                return i;
        return -1;
    }
}
