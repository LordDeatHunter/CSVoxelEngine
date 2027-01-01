using VoxelEngine.Data;

namespace VoxelEngine.UI;

/// <summary>
/// How one pixel-bevel box looks (<see cref="Bevel"/>): a vertical fill gradient, a dark outline, a light band along
/// the top and left edges and a dark one along the bottom and right (swap them for a sunken box) and corners cut by a
/// pixel staircase. Widths are in art pixels (<see cref="Bevel.PixelSize"/> canvas units each).
/// </summary>
/// <param name="FillTop">The fill at the top edge.</param>
/// <param name="FillBottom">The fill at the bottom edge.</param>
/// <param name="Outline">The outermost ring.</param>
/// <param name="Light">The band under the outline along the top and left edges.</param>
/// <param name="Dark">The band under the outline along the bottom and right edges.</param>
/// <param name="Chamfer">How many pixels each corner is cut by (0 = square).</param>
/// <param name="OutlinePixels">The outline's width (0 = none).</param>
/// <param name="BevelPixels">The light and dark bands' width (0 = flat).</param>
public readonly record struct BevelStyle(Rgba FillTop, Rgba FillBottom, Rgba Outline, Rgba Light, Rgba Dark,
    int Chamfer = 2, int OutlinePixels = 1, int BevelPixels = 1)
{
    /// <summary>A flat vertical gradient with no outline, bands or cut corners (a list's edge fade).</summary>
    public static BevelStyle Gradient(Rgba top, Rgba bottom) => new(top, bottom, top, top, bottom, 0, 0, 0);

    /// <summary>The box edged in <paramref name="color"/> alone: the ring takes the place of its own edge lines, so a marked
    /// box never shows a border inside a border.</summary>
    public BevelStyle Ringed(Rgba color) => this with { Outline = color, Light = FillTop, Dark = FillBottom };

    /// <summary>Every color of <paramref name="a"/> moved <paramref name="t"/> of the way to <paramref name="b"/>'s; the
    /// shape (corners and widths) stays <paramref name="a"/>'s. A hover or press easing in.</summary>
    public static BevelStyle Lerp(in BevelStyle a, in BevelStyle b, float t) => t <= 0f
        ? a
        : a with
        {
            FillTop = Rgba.Lerp(a.FillTop, b.FillTop, t),
            FillBottom = Rgba.Lerp(a.FillBottom, b.FillBottom, t),
            Outline = Rgba.Lerp(a.Outline, b.Outline, t),
            Light = Rgba.Lerp(a.Light, b.Light, t),
            Dark = Rgba.Lerp(a.Dark, b.Dark, t),
        };
}
