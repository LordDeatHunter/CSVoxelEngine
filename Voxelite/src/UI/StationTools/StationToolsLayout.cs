using System;
using System.Numerics;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.StationTools;

/// <summary>
/// GL-free geometry of a crafting station's tool window in canvas units, centered on the canvas: a title row, a hint line,
/// one row of slots and a CLOSE button. The panel grows with the slots, up to the most upgrades a station lists. The draw
/// (<c>StationToolsRenderer</c>) and the clicks (<c>StationToolsInput</c>) read this one definition.
/// </summary>
public static class StationToolsLayout
{
    public const float MinPanelWidth = 560f;
    public const float PanelHeight = 280f;
    public const float SlotSize = 84f;

    private const float FramePadding = 48f;
    private const float TitleHeight = 40f;
    private const float HintHeight = 28f;
    private const float Gap = UiTheme.Space.Md;
    private const float ButtonWidth = 200f;
    private const float ButtonHeight = 44f;

    private static float RowWidth(int slots) => slots * (SlotSize + Gap) - Gap;

    /// <summary>The panel of a station with <paramref name="slots"/> slots.</summary>
    public static UiRect Panel(int slots, Vector2 canvas) =>
        new(canvas * 0.5f, new Vector2(MathF.Max(MinPanelWidth, RowWidth(slots) + FramePadding), PanelHeight));

    private static UiRect Content(int slots, Vector2 canvas) => PanelFrameLayout.Standard(Panel(slots, canvas)).Content;

    /// <summary>The title row.</summary>
    public static UiRect Title(int slots, Vector2 canvas)
    {
        var content = Content(slots, canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top), new Vector2(content.Size.X, TitleHeight));
    }

    /// <summary>The hint line under the title.</summary>
    public static UiRect Hint(int slots, Vector2 canvas)
    {
        var content = Content(slots, canvas);
        return UiRect.FromTopLeft(new Vector2(content.Left, content.Top + TitleHeight), new Vector2(content.Size.X, HintHeight));
    }

    /// <summary>Slot <paramref name="index"/> of <paramref name="slots"/>, in a centered row under the hint.</summary>
    public static UiRect Slot(int index, int slots, Vector2 canvas)
    {
        var content = Content(slots, canvas);
        return UiRect.FromTopLeft(
            new Vector2(content.Center.X - RowWidth(slots) * 0.5f + index * (SlotSize + Gap),
                content.Top + TitleHeight + HintHeight + Gap),
            new Vector2(SlotSize));
    }

    /// <summary>The CLOSE button, centered at the bottom of the panel.</summary>
    public static UiRect CloseButton(int slots, Vector2 canvas)
    {
        var content = Content(slots, canvas);
        return new UiRect(new Vector2(content.Center.X, content.Bottom - ButtonHeight * 0.5f),
            new Vector2(ButtonWidth, ButtonHeight));
    }

    /// <summary>The slot under <paramref name="point"/>, or -1.</summary>
    public static int SlotAt(Vector2 point, int slots, Vector2 canvas)
    {
        for (var index = 0; index < slots; index++)
            if (Slot(index, slots, canvas).Contains(point)) return index;
        return -1;
    }
}
