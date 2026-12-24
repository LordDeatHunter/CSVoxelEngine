using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.ChestFilter;

/// <summary>GL-free geometry of the magnifying glass's search screen in canvas units, centered on the canvas: a title, the
/// field, a hint, and CLEAR and CONFIRM side by side. The draw (<c>ChestFilterRenderer</c>) and the clicks
/// (<c>ChestFilterInput</c>, <c>FieldPointer</c>) read this one definition.</summary>
public static class ChestFilterLayout
{
    public const float PanelWidth = 600f;
    public const float PanelHeight = 250f;
    public const float TitleHeight = 40f;
    public const float FieldHeight = 48f;
    public const float Gap = 8f;
    public const float HintHeight = 28f;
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

    /// <summary>The search field.</summary>
    public static UiRect Field(Vector2 canvas)
    {
        var title = Title(canvas);
        return UiRect.FromTopLeft(new Vector2(title.Left, title.Bottom + Gap), new Vector2(title.Size.X, FieldHeight));
    }

    /// <summary>The hint line under the field.</summary>
    public static UiRect Hint(Vector2 canvas)
    {
        var field = Field(canvas);
        return UiRect.FromTopLeft(new Vector2(field.Left, field.Bottom + Gap), new Vector2(field.Size.X, HintHeight));
    }

    /// <summary>The CLEAR button: the bottom row's left half.</summary>
    public static UiRect ClearButton(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Bottom - ButtonHeight),
            new Vector2((content.Size.X - Gap) * 0.5f, ButtonHeight));
    }

    /// <summary>The CONFIRM button: the bottom row's right half.</summary>
    public static UiRect ConfirmButton(Vector2 canvas)
    {
        var clear = ClearButton(canvas);
        return UiRect.FromTopLeft(new Vector2(clear.Right + Gap, clear.Top), clear.Size);
    }
}
