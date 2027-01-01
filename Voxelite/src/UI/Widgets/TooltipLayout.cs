using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.UI.Look;

namespace VoxelEngine.UI.Widgets;

/// <summary>A laid-out tooltip: its box on the canvas, the lines to draw (already wrapped) and whether
/// lines were dropped to fit the line cap.</summary>
public readonly record struct TooltipBox(UiRect Box, IReadOnlyList<string> Lines, bool Clamped);

/// <summary>The row or cell of a list a tooltip is for, the card holding that list and the panel's other card, in canvas
/// units: a list's tooltip stands beside them instead of at the pointer, over the list.</summary>
public readonly record struct TooltipBeside(UiRect Row, UiRect Card, UiRect Other);

/// <summary>
/// Tooltip geometry, GL-free against an injected measure: each source line wraps to a maximum width, the
/// whole text is clamped to a line count (the last kept line ends in an ellipsis), the box hugs the text
/// and is placed beside the anchor, flipped or pushed so it never leaves the canvas. A list's tooltip
/// (<see cref="TooltipBeside"/>) is level with its row, in free room outside the panel, else over the other card.
/// </summary>
public static class TooltipLayout
{
    /// <summary>Offset of the box from the anchor (the pointer).</summary>
    public static readonly Vector2 AnchorOffset = new(16f, 18f);

    public static TooltipBox Compute(IReadOnlyList<string> sourceLines, Vector2 anchor, Vector2 canvas,
        float maxTextWidth, int maxLines, float lineHeight, TextMeasure measure, float footerHeight = 0f,
        TooltipBeside? beside = null)
    {
        var padding = UiTheme.Space.Md;
        var lines = new List<string>();
        foreach (var source in sourceLines)
            TextWrap.Wrap(source, maxTextWidth, measure, lines);

        var clamped = maxLines > 0 && lines.Count > maxLines;
        if (clamped)
        {
            lines.RemoveRange(maxLines, lines.Count - maxLines);
            lines[^1] = TextFit.SingleLine(lines[^1] + TextFit.Ellipsis, 1f, maxTextWidth,
                (text, _) => measure(text), minScaleShare: 1f).Text;
        }

        var textWidth = 0f;
        foreach (var line in lines)
            textWidth = MathF.Max(textWidth, measure(line));

        var size = new Vector2(textWidth + padding * 2f, lines.Count * lineHeight + padding * 2f + footerHeight);
        var topLeft = anchor + AnchorOffset;
        if (beside is { } list)
            topLeft = new Vector2(BesideLeft(list, size.X, canvas.X), list.Row.Top);
        else
        {
            if (topLeft.X + size.X > canvas.X) topLeft.X = anchor.X - AnchorOffset.X - size.X;
            if (topLeft.Y + size.Y > canvas.Y) topLeft.Y = anchor.Y - AnchorOffset.Y - size.Y;
        }
        topLeft.X = Math.Clamp(topLeft.X, 0f, MathF.Max(0f, canvas.X - size.X));
        topLeft.Y = Math.Clamp(topLeft.Y, 0f, MathF.Max(0f, canvas.Y - size.Y));
        return new TooltipBox(UiRect.FromTopLeft(topLeft, size), lines, clamped);
    }

    // Outside the panel on the list's own side, then outside it on the other, else next to the list's card, over the other one
    private static float BesideLeft(in TooltipBeside list, float width, float canvasWidth)
    {
        const float gap = SkinSheet.FrameOutset + UiTheme.Space.Xs;
        var beforeAll = MathF.Min(list.Card.Left, list.Other.Left) - gap - width;
        var pastAll = MathF.Max(list.Card.Right, list.Other.Right) + gap;
        var onLeft = list.Card.Left < list.Other.Left;
        var (own, far) = onLeft ? (beforeAll, pastAll) : (pastAll, beforeAll);
        if (own >= 0f && own + width <= canvasWidth) return own;
        if (far >= 0f && far + width <= canvasWidth) return far;
        return onLeft ? list.Card.Right + gap : list.Card.Left - gap - width;
    }
}
