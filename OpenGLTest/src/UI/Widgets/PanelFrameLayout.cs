using System;
using System.Numerics;
using VoxelEngine.UI.Look;

namespace VoxelEngine.UI.Widgets;

/// <summary>
/// The frame every panel and card shares: the part of the look's frame that lies inside the outer rectangle (the rest
/// reaches out of it, <see cref="SkinSheet.FrameOutset"/>) and the content area left once it and the padding are taken
/// out. GL-free; the renderer draws the frame around <see cref="Outer"/>.
/// </summary>
public readonly record struct PanelFrameLayout(UiRect Outer, float BorderWidth, float Padding)
{
    /// <summary>The standard frame: the look's rim and small padding.</summary>
    public static PanelFrameLayout Standard(UiRect outer) => new(outer, SkinSheet.FrameInset, UiTheme.Space.Sm);

    /// <summary>Where the panel's own content goes: inside the border, padded.</summary>
    public UiRect Content
    {
        get
        {
            var inset = BorderWidth + Padding;
            return UiRect.FromTopLeft(new Vector2(Outer.Left + inset, Outer.Top + inset),
                new Vector2(MathF.Max(0f, Outer.Size.X - 2f * inset), MathF.Max(0f, Outer.Size.Y - 2f * inset)));
        }
    }
}
