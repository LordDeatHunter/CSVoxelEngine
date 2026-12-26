using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>The colors a tab of the character page edits with the style worn: its main color, its accent, both or, for a nose or a
/// piece without cloth, neither. GL-free.</summary>
/// <param name="AccentLabel">What the accent colors, as its tab names it.</param>
public readonly record struct CharacterParts(LookColor? Main, LookColor? Accent, string AccentLabel)
{
    private const string UnnamedAccent = "ACCENT";

    /// <summary>Whether there is a choice between the two.</summary>
    public bool AreTwo => Main != null && Accent != null;

    /// <summary>The part edited: the accent when it is <paramref name="accent"/> that was asked for, else whichever there
    /// is.</summary>
    public LookColor? Pick(bool accent) => accent ? Accent ?? Main : Main ?? Accent;

    /// <summary>The colors of <paramref name="style"/>, or of the body for null. The features of the face are in the color of the
    /// skin, which only the body's tab edits, and hair and a beard have their color even while there are none.</summary>
    public static CharacterParts Of(LookStyle? style)
    {
        if (style == null) return new CharacterParts(LookColor.Skin, null, "");
        var main = LookColors.MainOf(style.Slot);
        var takesMain = LookColors.ArePieces(style.Slot) ? style.TakesColor : main != LookColor.Skin;
        // Eyes without art of their own are the ones drawn on the body
        var bodysEyes = style is { Slot: LookSlot.Eyes, Paint: null, Model: null };
        return new CharacterParts(takesMain ? main : null,
            style.Accent != null || bodysEyes ? LookColors.AccentOf(style.Slot) : null,
            style.AccentName?.ToUpperInvariant() ?? UnnamedAccent);
    }

    /// <summary>Whether <paramref name="part"/> is in the worn piece's own color until another is picked; skin, hair and eyes always
    /// have the character's.</summary>
    public static bool HasOwnColor(LookColor part) => PlayerLook.Default.Picked(part) == null;
}
