using System;
using System.Collections.Generic;

namespace VoxelEngine.UI;

/// <summary>What <see cref="TextBlock.Fit"/> decided for a block of text.</summary>
/// <param name="Lines">The lines to draw, top to bottom.</param>
/// <param name="Scale">The draw scale: the requested one, or shrunk toward the floor.</param>
/// <param name="LineHeight">The step from one line's top to the next at <paramref name="Scale"/>.</param>
/// <param name="Truncated">Whether text was cut, so the full text belongs in a hover tooltip.</param>
public sealed record FittedBlock(IReadOnlyList<string> Lines, float Scale, float LineHeight, bool Truncated)
{
    /// <summary>The height the lines take.</summary>
    public float Height => Lines.Count * LineHeight;
}

/// <summary>
/// The UI's overflow rule for a box of text, GL-free against an injected measure: wrap at the requested scale; when
/// the lines do not fit the box's height, shrink (never below the floor share) until they do; only at the floor cut
/// the last line that fits with an ellipsis and report it (<see cref="FittedBlock.Truncated"/>). A layout that can
/// grow its box measures first (<see cref="Fit"/> with an unbounded height) and sizes the box to
/// <see cref="FittedBlock.Height"/>, so the cut is the last resort of a box that cannot grow.
/// </summary>
public static class TextBlock
{
    // Shrink steps tried between the requested scale and the floor
    private const int ShrinkSteps = 6;

    /// <summary>
    /// Fits <paramref name="text"/> into a box of <paramref name="maxWidth"/> by <paramref name="maxHeight"/>
    /// (<see cref="float.PositiveInfinity"/> for a box that grows), each line taking
    /// <paramref name="lineHeightPerScale"/> times the scale. At least one line is always kept, so a box shorter
    /// than one line still shows its first line.
    /// </summary>
    public static FittedBlock Fit(string? text, float maxWidth, float maxHeight, float scale, float lineHeightPerScale,
        TextFit.ScaledMeasure measure, float minScaleShare = UiConfig.TextMinScaleShare)
    {
        if (string.IsNullOrEmpty(text))
            return new FittedBlock([], scale, lineHeightPerScale * scale, false);

        var floor = scale * Math.Clamp(minScaleShare, 0.01f, 1f);
        for (var step = 0; step <= ShrinkSteps; step++)
        {
            var s = scale + (floor - scale) * step / ShrinkSteps;
            var lines = Wrap(text, maxWidth, s, measure);
            if (lines.Count <= LinesThatFit(maxHeight, lineHeightPerScale * s))
                return new FittedBlock(lines, s, lineHeightPerScale * s, false);
        }

        // Even the floor overflows: keep the lines that fit and cut the last of them
        var cut = Wrap(text, maxWidth, floor, measure);
        var kept = LinesThatFit(maxHeight, lineHeightPerScale * floor);
        var rest = string.Join(' ', cut.GetRange(kept - 1, cut.Count - kept + 1));
        cut.RemoveRange(kept - 1, cut.Count - kept + 1);
        cut.Add(TextFit.SingleLine(rest + TextFit.Ellipsis, floor, maxWidth, measure, minScaleShare: 1f).Text);
        return new FittedBlock(cut, floor, lineHeightPerScale * floor, true);
    }

    private static int LinesThatFit(float maxHeight, float lineHeight) =>
        float.IsPositiveInfinity(maxHeight) ? int.MaxValue : Math.Max(1, (int)(maxHeight / lineHeight + 1e-3f));

    private static List<string> Wrap(string text, float maxWidth, float scale, TextFit.ScaledMeasure measure)
    {
        var lines = new List<string>();
        TextWrap.Wrap(text, maxWidth, s => measure(s, scale), lines);
        return lines;
    }
}
