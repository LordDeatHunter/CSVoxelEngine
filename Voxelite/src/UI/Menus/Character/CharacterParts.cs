using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>The colors a tab of the character page edits with the style worn: its main color, its accent, both or, for a nose or a
/// piece without cloth, neither. Eyes of two colors have the left iris for the first and the right one for the second. GL-free.</summary>
/// <param name="MainLabel">What the main color colors, as its tab names it while there are two.</param>
/// <param name="AccentLabel">What the accent colors, as its tab names it.</param>
public readonly record struct CharacterParts(LookColor? Main, LookColor? Accent, string MainLabel, string AccentLabel)
{
    private const string UnnamedAccent = "ACCENT";

    /// <summary>Whether there is a choice between the two.</summary>
    public bool AreTwo => Main != null && Accent != null;

    /// <summary>The part edited: the accent when it is <paramref name="accent"/> that was asked for, else whichever there
    /// is.</summary>
    public LookColor? Pick(bool accent) => accent ? Accent ?? Main : Main ?? Accent;

    /// <summary>The colors of <paramref name="style"/>, or of the body for null. The features of the face are in the color of the
    /// skin, which only the body's tab edits, and hair and a beard have their color even while there are none.</summary>
    /// <param name="label">What the piece itself is called.</param>
    /// <param name="twoEyes">Whether each eye has its own color.</param>
    public static CharacterParts Of(LookStyle? style, string label = "", bool twoEyes = false)
    {
        if (style == null) return new CharacterParts(LookColor.Skin, null, label, "");
        if (style is { Slot: LookSlot.Eyes, Accent: not null } && twoEyes)
            return new CharacterParts(LookColor.LeftEye, LookColor.Eyes, "LEFT EYE", "RIGHT EYE");
        var main = LookColors.MainOf(style.Slot);
        var takesMain = LookColors.ArePieces(style.Slot) ? style.TakesColor : main != LookColor.Skin;
        return new CharacterParts(takesMain ? main : null,
            style.Accent != null ? LookColors.AccentOf(style.Slot) : null, label,
            style.AccentName?.ToUpperInvariant() ?? UnnamedAccent);
    }

    /// <summary>Whether <paramref name="part"/> is in the worn piece's own color until another is picked; skin, hair and eyes always
    /// have the character's.</summary>
    public static bool HasOwnColor(LookColor part) => part != LookColor.LeftEye && PlayerLook.Default.Picked(part) == null;
}
