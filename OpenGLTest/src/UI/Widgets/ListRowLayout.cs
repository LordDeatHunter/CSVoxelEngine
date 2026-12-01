using System;
using System.Numerics;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// One list row: a status accent bar along its left edge, an icon after it, the name and a right-aligned count, with
/// the name given only the width the count leaves, and an optional subline (a durability bar) under the name.
/// <paramref name="Trailing"/> is the width kept free at the right for the row's own buttons (the creative catalog's
/// grant buttons). GL-free; positions and the name budget come from here, never from the renderer.
/// </summary>
public readonly record struct ListRowLayout(UiRect Row, float IconSize, float Trailing = 0f)
{
    /// <summary>Width of the status accent bar along the row's left edge.</summary>
    public const float AccentWidth = 4f;

    /// <summary>Width of the bar a row with a subline draws under its name.</summary>
    public const float SublineWidth = 140f;

    /// <summary>Side of the hotbar key chip over the icon's top-left corner.</summary>
    public const float ChipSize = 19f;

    // How far the name rises and the subline drops from the row's middle when a row has a subline
    private const float SublineLift = 4f;
    private const float SublineDrop = 11f;
    // How far the hotbar chip's center sits inside the icon's corner
    private const float ChipInset = 4f;

    private static float Pad => UiTheme.Space.Md;

    /// <summary>The status accent bar, flush with the row's left edge and as tall as the row.</summary>
    public UiRect Accent => UiRect.FromTopLeft(new Vector2(Row.Left, Row.Top), new Vector2(AccentWidth, Row.Size.Y));

    public UiRect Icon => new(new Vector2(Row.Left + Pad + IconSize * 0.5f, Row.Center.Y), new Vector2(IconSize));

    /// <summary>The hotbar key chip, centered just inside the icon's top-left corner.</summary>
    public UiRect HotbarChip =>
        new(Icon.Center - new Vector2(IconSize * 0.5f - ChipInset), new Vector2(ChipSize));

    /// <summary>Left edge of the name text.</summary>
    public float NameLeft => Icon.Right + UiTheme.Space.Sm;

    /// <summary>The name's vertical middle: raised when a subline sits under it.</summary>
    public float NameCenterY(bool subline) => Row.Center.Y - (subline ? SublineLift : 0f);

    /// <summary>The subline bar under the name, starting at the name's left edge.</summary>
    public Vector2 SublineCenter => new(NameLeft + SublineWidth * 0.5f, Row.Center.Y + SublineDrop);

    /// <summary>The right edge a count ends at: the right padding, left of any trailing buttons.</summary>
    public float CountRight => Row.Right - Pad - Trailing;

    /// <summary>Left edge of a right-aligned count of <paramref name="countWidth"/>.</summary>
    public float CountLeft(float countWidth) => CountRight - countWidth;

    /// <summary>The width the name may use before it meets the count (never negative; with no count it
    /// runs to the right padding).</summary>
    public float NameWidth(float countWidth) =>
        MathF.Max(0f, (countWidth > 0f ? CountLeft(countWidth) - UiTheme.Space.Sm : CountRight) - NameLeft);
}
