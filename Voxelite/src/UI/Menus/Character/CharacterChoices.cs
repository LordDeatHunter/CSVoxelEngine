using System;
using System.Collections.Generic;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What a tab of the character page offers besides its tiles: the body type, a female body's bust, the eye a one-eyed
/// piece of eyewear is worn on, an iris of its own for each eye and the eye kept closed, the region whose scars are listed, and the line that
/// says why socks or a scar do not show. GL-free.</summary>
public static class CharacterChoices
{
    private const string HiddenSocks = "Hidden under the pants you wear";

    private const string ScarHint = "Several at once, as long as none touch";

    // The order of BodyType, of the bust's sizes and of LookSide from the wearer's left
    private static readonly string[] BodyLabels = ["MALE", "FEMALE"];
    private static readonly string[] BustLabels = ["FLAT", "SMALL", "MEDIUM", "LARGE"];
    private static readonly string[] SideLabels = ["LEFT EYE", "RIGHT EYE"];
    private static readonly LookSide[] Sides = [LookSide.Left, LookSide.Right];
    private static readonly string[] EyeColorLabels = ["OFF", "ON"];
    private static readonly string[] ClosedLabels = ["NONE", "LEFT", "RIGHT"];
    private static readonly string[] WinkLabels = ["LEFT", "RIGHT"];
    private static readonly string[] RegionLabels = ["FACE", "TORSO", "ARMS", "LEGS"];

    /// <summary>The rows of buttons <paramref name="category"/> has for <paramref name="look"/>, from the top.</summary>
    public static IReadOnlyList<CharacterChoice> Of(CharacterCategory category, PlayerLook look)
    {
        if (category == CharacterCategory.Eyewear && LookStyles.Of(look, LookSlot.Eyewear).OneEye)
            return [new CharacterChoice(CharacterHitKind.EyewearSide, null, SideLabels, look.EyewearSide == Sides[0] ? 0 : 1)];
        if (category == CharacterCategory.Eyes) return OfEyes(look);
        if (category != CharacterCategory.Body) return [];
        var body = new CharacterChoice(CharacterHitKind.BodyType, null, BodyLabels, (int)look.Body);
        return look.Body == BodyType.Female
            ? [body, new CharacterChoice(CharacterHitKind.Bust, "BUST", BustLabels, look.Bust)]
            : [body];
    }

    /// <summary>The row that picks whose scars are listed.</summary>
    public static CharacterChoice OfScars(ScarRegion region) => new(CharacterHitKind.ScarRegion, null, RegionLabels, (int)region);

    // Closed for eyes that are drawn shut: the rows stay, so that the tiles do not jump while one looks through them. Eyes that
    // wink always have one closed
    private static CharacterChoice[] OfEyes(PlayerLook look)
    {
        var open = LookStyles.Of(look, LookSlot.Eyes).Lids != null;
        var closed = LookStyles.ClosedEye(look) is { } side ? Array.IndexOf(Sides, side) : -1;
        return
        [
            new CharacterChoice(CharacterHitKind.EyeColors, "TWO COLORS", EyeColorLabels, look.Picked(LookColor.LeftEye) == null ? 0 : 1, open),
            Winks(look)
                ? new CharacterChoice(CharacterHitKind.ClosedEye, "CLOSED EYE", WinkLabels, closed)
                : new CharacterChoice(CharacterHitKind.ClosedEye, "CLOSED EYE", ClosedLabels, closed + 1, open),
        ];
    }

    private static bool Winks(PlayerLook look) => LookStyles.Of(look, LookSlot.Eyes).Lids?.Wink != null;

    // The left iris begins in the color of the right one
    private static PlayerLook WithTwoColors(PlayerLook look, bool two) =>
        two == (look.Picked(LookColor.LeftEye) != null) ? look
        : look.With(LookColor.LeftEye, two ? LookStyles.ColorOf(look, LookColor.Eyes) : null);

    // The eye a wink closes by itself is no pick
    private static PlayerLook WithClosed(PlayerLook look, int index)
    {
        LookSide? side = Winks(look) ? Sides[index] : index == 0 ? null : Sides[index - 1];
        return side == LookStyles.ClosedEye(look) ? look : look.WithClosedEye(side);
    }

    /// <summary><paramref name="look"/> with button <paramref name="index"/> of the row <paramref name="kind"/> on.</summary>
    public static PlayerLook On(PlayerLook look, CharacterHitKind kind, int index) => kind switch
    {
        CharacterHitKind.BodyType => look.With((BodyType)index),
        CharacterHitKind.Bust => look.WithBust(index),
        CharacterHitKind.EyewearSide => look.With(Sides[index]),
        CharacterHitKind.EyeColors => WithTwoColors(look, index == 1),
        CharacterHitKind.ClosedEye => WithClosed(look, index),
        _ => look,
    };

    /// <summary>A quiet line over the tiles, or null.</summary>
    public static string? Note(CharacterCategory category, PlayerLook look) =>
        category == CharacterCategory.Socks && LookStyles.Of(look, LookSlot.Pants).CoversLegs ? HiddenSocks : null;

    /// <summary>The line over the scars of <paramref name="region"/>: what hides one of them that <paramref name="look"/> has, else how
    /// they are picked.</summary>
    public static string ScarNote(ScarRegion region, PlayerLook look)
    {
        foreach (var id in look.ScarIds)
            if (Scars.Find(id) is { } scar && scar.Region == region && ScarCover.Of(look, scar) is { } slot)
                return $"{ScarPlaces.NameOf(scar)}: hidden under the {PieceName(slot)} you wear";
        return ScarHint;
    }

    private static string PieceName(LookSlot slot) => slot switch
    {
        LookSlot.Beard => "facial hair",
        LookSlot.Waist => "belt",
        _ => slot.ToString().ToLowerInvariant(),
    };
}
