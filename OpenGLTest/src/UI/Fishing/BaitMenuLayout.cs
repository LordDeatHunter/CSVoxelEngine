using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Fishing;

/// <summary>
/// GL-free geometry of the fishing rod's bait menu in canvas units (see <see cref="UiCanvas"/>), centered on the canvas:
/// a title row, a line naming the bait on the hook, a two-column grid of bait cards (icon, name, count) and the TAKE OFF
/// and CLOSE buttons side by side at the bottom. The draw (<c>BaitMenuRenderer</c>) and the clicks (<c>FishingInput</c>)
/// read this one definition through <see cref="HitAt"/>.
/// </summary>
public static class BaitMenuLayout
{
    public const float PanelWidth = 560f;
    public const float PanelHeight = 440f;
    public const float TitleHeight = 40f;
    public const float CurrentLineHeight = 28f;
    public const float CardHeight = 56f;
    public const int Columns = 2;
    public const float Gap = 10f;
    public const float ButtonWidth = 180f;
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

    /// <summary>The line under the title naming the bait on the hook.</summary>
    public static UiRect CurrentLine(Vector2 canvas)
    {
        var content = Content(canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top + TitleHeight),
            new Vector2(content.Size.X, CurrentLineHeight));
    }

    /// <summary>The TAKE OFF button, left of center at the bottom.</summary>
    public static UiRect TakeOffButton(Vector2 canvas) => BottomButton(canvas, -1f);

    /// <summary>The CLOSE button, right of center at the bottom.</summary>
    public static UiRect CloseButton(Vector2 canvas) => BottomButton(canvas, 1f);

    private static UiRect BottomButton(Vector2 canvas, float side)
    {
        var content = Content(canvas);
        var offset = side * (ButtonWidth + Gap) * 0.5f;
        return new UiRect(new Vector2(content.Center.X + offset, content.Bottom - ButtonHeight * 0.5f),
            new Vector2(ButtonWidth, ButtonHeight));
    }

    /// <summary>The card grid, between the current-bait line and the buttons.</summary>
    public static UiRect Grid(Vector2 canvas)
    {
        var content = Content(canvas);
        var top = content.Top + TitleHeight + CurrentLineHeight + Gap;
        var bottom = content.Bottom - ButtonHeight - Gap;
        return UiRect.FromTopLeft(new Vector2(content.Left, top), new Vector2(content.Size.X, MathF.Max(0f, bottom - top)));
    }

    /// <summary>How many cards the grid shows: whole rows of <see cref="Columns"/> that fit its height.</summary>
    public static int Capacity(Vector2 canvas) => Columns * (int)((Grid(canvas).Size.Y + Gap) / (CardHeight + Gap));

    /// <summary>Card <paramref name="index"/>, filling the grid row by row.</summary>
    public static UiRect Card(int index, Vector2 canvas)
    {
        var grid = Grid(canvas);
        var width = (grid.Size.X - Gap * (Columns - 1)) / Columns;
        var column = index % Columns;
        var row = index / Columns;
        return UiRect.FromTopLeft(new Vector2(grid.Left + column * (width + Gap), grid.Top + row * (CardHeight + Gap)),
            new Vector2(width, CardHeight));
    }

    /// <summary>What <paramref name="point"/> lands on with <paramref name="cardCount"/> baits listed (only the first
    /// <see cref="Capacity"/> are shown); <paramref name="card"/> is the card's index for <see cref="BaitMenuHitKind.Bait"/>,
    /// -1 otherwise.</summary>
    public static BaitMenuHitKind HitAt(Vector2 point, Vector2 canvas, int cardCount, out int card)
    {
        card = -1;
        if (!Panel(canvas).Contains(point)) return BaitMenuHitKind.None;
        if (CloseButton(canvas).Contains(point)) return BaitMenuHitKind.Close;
        if (TakeOffButton(canvas).Contains(point)) return BaitMenuHitKind.TakeOff;
        var shown = Math.Min(cardCount, Capacity(canvas));
        for (var i = 0; i < shown; i++)
        {
            if (!Card(i, canvas).Contains(point)) continue;
            card = i;
            return BaitMenuHitKind.Bait;
        }
        return BaitMenuHitKind.Panel;
    }
}
