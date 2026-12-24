using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Sign;

/// <summary>GL-free geometry of the sign's edit screen in canvas units, centered on the canvas: a title, one field a line,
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

    /// <summary>The panel.</summary>
    public static UiRect Panel(Vector2 canvas) => new(canvas * 0.5f, new Vector2(PanelWidth, PanelHeight));

    private static UiRect Content(Vector2 canvas) => PanelFrameLayout.Standard(Panel(canvas)).Content;

    /// <summary>The title row.</summary>
    public static UiRect Title(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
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
