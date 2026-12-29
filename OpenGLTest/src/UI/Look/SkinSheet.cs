namespace VoxelEngine.UI.Look;

/// <summary>
/// Where each piece lies on a look's sprite sheet. Every look's sheet has the same pieces at the same places
/// (<c>tools/generate-ui-look-art.py</c> draws them), so a look is only its picture and its colors
/// (<see cref="UiLook"/>).
/// </summary>
public static class SkinSheet
{
    /// <summary>A big panel's cast frame with its corner bosses, over the panel's floor.</summary>
    public static readonly SkinPiece Frame = new(0, 0, 140, 140, 24);

    /// <summary>The thin frame of popups, cards and the minimap, over the same floor.</summary>
    public static readonly SkinPiece SlimFrame = new(140, 0, 70, 70, 12);

    /// <summary>An item's slot, a dark well in one thin edge, and the selected one, whose stronger edge takes that one's
    /// place.</summary>
    public static readonly SkinPiece Slot = new(210, 0, 28, 28, 8);
    public static readonly SkinPiece SlotLit = new(238, 0, 28, 28, 8);

    /// <summary>The sawn-off stub on a big frame's top edge.</summary>
    public static readonly SkinPiece Sprue = new(210, 30, 18, 11, 5);

    /// <summary>A button's plate at rest, under the pointer, polished (picked) and held down, and the empty mold of one
    /// that cannot be pressed. All of one size, so one eases into another.</summary>
    public static readonly SkinPiece Plate = new(0, 140, 128, 44, 6);
    public static readonly SkinPiece PlateHover = new(128, 140, 128, 44, 6);
    public static readonly SkinPiece PlateLit = new(0, 184, 128, 44, 6);
    public static readonly SkinPiece PlatePressed = new(128, 184, 128, 44, 6);
    public static readonly SkinPiece Mold = new(0, 228, 128, 44, 6);

    /// <summary>How far a big frame reaches out of its panel's box and into it, in canvas units.</summary>
    public const float FrameOutset = 18f;
    public const float FrameInset = 10f;

    /// <summary>How far the corner bosses and the sprues stick out past a big frame.</summary>
    public const float FrameRoom = 12f;

    /// <summary>How far a thin frame reaches out of its box; it reaches as far in as the big one.</summary>
    public const float SlimOutset = 6f;
}
