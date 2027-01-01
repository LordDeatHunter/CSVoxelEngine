namespace VoxelEngine.UI.Look;

/// <summary>
/// Where each piece lies on a look's sprite sheet. Every look's sheet has the same pieces at the same places, but for what sits
/// on the edges of its big frame (<see cref="UiLook.Fittings"/>) (<c>tools/generate-ui-look-art.py</c> draws them), so a look is only its picture and its colors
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

    /// <summary>The sawn-off stub on a big frame's top edge. Only the bronze sheet has it.</summary>
    public static readonly SkinPiece Sprue = new(210, 30, 18, 11, 5);

    /// <summary>The plate riveted over the middle of a big frame's upper and lower edge, and of its sides. Only the steel sheet
    /// has them.</summary>
    public static readonly SkinPiece Strap = new(192, 238, 30, 16, 5);
    public static readonly SkinPiece StrapSide = new(226, 238, 16, 30, 5);

    /// <summary>A button's plate at rest, under the pointer, polished (picked) and held down, and the empty mold of one
    /// that cannot be pressed. All of one size, so one eases into another.</summary>
    public static readonly SkinPiece Plate = new(0, 140, 128, 44, 6);
    public static readonly SkinPiece PlateHover = new(128, 140, 128, 44, 6);
    public static readonly SkinPiece PlateLit = new(0, 184, 128, 44, 6);
    public static readonly SkinPiece PlatePressed = new(128, 184, 128, 44, 6);
    public static readonly SkinPiece Mold = new(0, 228, 128, 44, 6);

    /// <summary>The plates of a button too small for what fastens the full ones (a [?], an arrow), on the sheets of the looks that
    /// have them (<see cref="UiLook.SmallPlates"/>).</summary>
    private static readonly SkinPiece Small = new(0, 336, 28, 28, 6);
    private static readonly SkinPiece SmallHover = new(28, 336, 28, 28, 6);
    private static readonly SkinPiece SmallLit = new(56, 336, 28, 28, 6);
    private static readonly SkinPiece SmallPressed = new(84, 336, 28, 28, 6);

    /// <summary>The small plate that stands in for <paramref name="piece"/>, or the piece itself when it is no plate.</summary>
    public static SkinPiece SmallOf(SkinPiece piece) =>
        piece == Plate ? Small
        : piece == PlateHover ? SmallHover
        : piece == PlateLit ? SmallLit
        : piece == PlatePressed ? SmallPressed
        : piece;

    /// <summary>A main menu entry's taller plate, at rest and lit under the pointer.</summary>
    public static readonly SkinPiece EntryPlate = new(0, 272, 128, 62, 6);
    public static readonly SkinPiece EntryPlateLit = new(128, 272, 128, 62, 6);

    /// <summary>The bars the main menu's entries hang on: the upright stem, the branch to an entry's plate and the boss where
    /// they meet, each drawn at the sheet's thickness; and the metal that runs through the first two.</summary>
    public static readonly SkinPiece Stem = new(212, 42, 18, 62, 8);
    public static readonly SkinPiece StemMetal = new(232, 42, 10, 58, 4);
    public static readonly SkinPiece Branch = new(128, 228, 62, 20, 8);
    public static readonly SkinPiece BranchMetal = new(192, 228, 58, 10, 4);
    public static readonly SkinPiece Joint = new(128, 250, 16, 16, 7);

    /// <summary>The big frame's floor alone, from the middle of its piece: what a whole screen can be paved with.</summary>
    public static readonly SkinPiece Floor = new(24, 24, 92, 92, 0);

    /// <summary>How far a big frame reaches out of its panel's box and into it, in canvas units.</summary>
    public const float FrameOutset = 18f;
    public const float FrameInset = 10f;

    /// <summary>How far the corner bosses and the sprues stick out past a big frame.</summary>
    public const float FrameRoom = 12f;

    /// <summary>How far a thin frame reaches out of its box; it reaches as far in as the big one.</summary>
    public const float SlimOutset = 6f;
}
