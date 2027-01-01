using System.Collections.Generic;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;
using VoxelEngine.UI.Widgets;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What the character page shows: the open tab and its tiles, the look being edited and the saved one, the color
/// picker, the preview's turn and the list's scroll. Written by <see cref="CharacterController"/>; the renderer only reads
/// it and steps its easings.</summary>
public sealed class CharacterView
{
    public CharacterCategory Category { get; internal set; }

    /// <summary>The part of the body whose scars the scars' tab lists.</summary>
    public ScarRegion Region { get; internal set; }

    /// <summary>The rows of buttons over the open tab's tiles.</summary>
    public IReadOnlyList<CharacterChoice> Choices =>
        Category == CharacterCategory.Scars ? [CharacterChoices.OfScars(Region)] : CharacterChoices.Of(Category, Draft);

    // The scars' line, which takes a look at every paint worn, and what it was made for
    private (PlayerLook Look, ScarRegion Region, string Text)? _scarNote;

    /// <summary>The quiet line over the open tab's tiles, or null.</summary>
    public string? Note
    {
        get
        {
            if (Category != CharacterCategory.Scars) return CharacterChoices.Note(Category, Draft);
            if (_scarNote is not { } note || !ReferenceEquals(note.Look, Draft) || note.Region != Region)
                _scarNote = note = (Draft, Region, CharacterChoices.ScarNote(Region, Draft));
            return note.Text;
        }
    }

    /// <summary>The open tab's tiles.</summary>
    public IReadOnlyList<CharacterOption> Options { get; internal set; } = [];

    /// <summary>The look as it is saved.</summary>
    public PlayerLook Saved { get; internal set; } = PlayerLook.Default;

    /// <summary>The look as it is edited, which the preview wears.</summary>
    public PlayerLook Draft { get; internal set; } = PlayerLook.Default;

    /// <summary>Whether leaving now would lose something.</summary>
    public bool IsChanged => !Draft.Equals(Saved);

    /// <summary>The colors given to the pieces that are not worn now.</summary>
    internal PieceColors Pieces { get; } = new();

    /// <summary>The left eye's color when it last had its own during this visit, for when it gets one again.</summary>
    internal Rgba? LeftEye { get; set; }

    private LookSlot? Slot => CharacterCategories.SlotOf(Category);

    /// <summary>The colors the open tab edits.</summary>
    public CharacterParts Parts => Category == CharacterCategory.Scars ? default : CharacterParts.Of(Slot is { } slot ? LookStyles.Of(Draft, slot) : null,
        CharacterCategories.Label(Category), Draft.Picked(LookColor.LeftEye) != null);

    /// <summary>Whether the accent's tab was picked over the picker, which counts while there is one.</summary>
    public bool WantsAccent { get; internal set; }

    /// <summary>What the picker colors; null while there is nothing to color.</summary>
    public LookColor? Part => Parts.Pick(WantsAccent);

    /// <summary>The color of <see cref="Part"/>.</summary>
    public ColorPickerState Picker { get; } = new();

    /// <summary>Whether the hex field has the keyboard.</summary>
    public bool HexFocused { get; internal set; }

    /// <summary>The tiles' scroll offset, in canvas units.</summary>
    public SmoothScroll Scroll { get; } = new();

    public Turntable Turntable { get; } = new();

    /// <summary>Whether the popup asks what to do with unsaved changes.</summary>
    public bool IsConfirming { get; internal set; }

    /// <summary>What the pointer is dragging: the preview, the scrollbar or a part of the picker.</summary>
    public CharacterHitKind Drag { get; internal set; }

    /// <summary>The edited look with <paramref name="option"/> picked, a piece of clothing in its own colors or those it was given
    /// before.</summary>
    public PlayerLook With(in CharacterOption option) => option.Slot is { } slot && LookColors.ArePieces(slot)
        ? Pieces.PutOn(Draft, slot, option.Style!)
        : option.On(Draft);

    /// <summary>What the tile of <paramref name="option"/> shows.</summary>
    public PlayerLook OnTile(in CharacterOption option) => option.Scar is { } scar
        ? CharacterCategories.ForTile(scar, Draft) : CharacterCategories.ForTiles(Category, With(option));

    /// <summary>What the open tab is about, which a zoomed preview stays on.</summary>
    public FigureShot Shot => Category == CharacterCategory.Scars ? FigureShot.Region(Region) : FigureShot.Tile(Category, Draft);

    /// <summary>How the tile of <paramref name="option"/> is framed.</summary>
    public FigureShot ShotOf(in CharacterOption option) => option.Scar is { } scar ? FigureShot.Tile(scar) : Shot;

    /// <summary>What was picked for <paramref name="part"/> before the edit: as saved, or nothing (the piece's own color) when the
    /// saved look wears another piece. A left eye that had none was in the color of the right one.</summary>
    public Rgba? PickedBefore(LookColor part) => part == LookColor.LeftEye ? LookStyles.ColorOf(Saved, part)
        : Slot is { } slot && LookColors.ArePieces(slot) && Saved.Style(slot) != Draft.Style(slot) ? null
        : Saved.Picked(part);

    /// <summary>The color of <see cref="PickedBefore"/>.</summary>
    public Rgba ColorBefore(LookColor part) => LookStyles.ColorOf(Draft.With(part, PickedBefore(part)), part);

    /// <summary>Whether the open tab offers its piece's own colors back: whether what is edited has one.</summary>
    public bool OffersDefault => Part is { } part && CharacterParts.HasOwnColor(part);

    /// <summary>The edited look with every color of the open tab that has one of its own back at it.</summary>
    public PlayerLook InOwnColors()
    {
        var look = Draft;
        var parts = Parts;
        if (parts.Main is { } main && CharacterParts.HasOwnColor(main)) look = look.With(main, null);
        if (parts.Accent is { } accent && CharacterParts.HasOwnColor(accent)) look = look.With(accent, null);
        return look;
    }

    /// <summary>Moves the easings on to <paramref name="timeSeconds"/>, once a frame.</summary>
    public void Step(float timeSeconds)
    {
        Scroll.Step(timeSeconds);
        Turntable.Step(timeSeconds, Shot.Focus);
    }
}
