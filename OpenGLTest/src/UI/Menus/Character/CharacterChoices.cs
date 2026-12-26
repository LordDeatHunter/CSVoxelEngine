using System.Collections.Generic;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What a tab of the character page offers besides its tiles: the body type, a female body's bust and the eye a one-eyed
/// piece of eyewear is worn on, and the line that says why socks do not show. GL-free.</summary>
public static class CharacterChoices
{
    private const string HiddenSocks = "Hidden under the pants you wear";

    // The order of BodyType, of the bust's sizes and of LookSide from the wearer's left
    private static readonly string[] BodyLabels = ["MALE", "FEMALE"];
    private static readonly string[] BustLabels = ["FLAT", "SMALL", "MEDIUM", "LARGE"];
    private static readonly string[] SideLabels = ["LEFT EYE", "RIGHT EYE"];
    private static readonly LookSide[] Sides = [LookSide.Left, LookSide.Right];

    /// <summary>The rows of buttons <paramref name="category"/> has for <paramref name="look"/>, from the top.</summary>
    public static IReadOnlyList<CharacterChoice> Of(CharacterCategory category, PlayerLook look)
    {
        if (category == CharacterCategory.Eyewear && LookStyles.Of(look, LookSlot.Eyewear).OneEye)
            return [new CharacterChoice(CharacterHitKind.EyewearSide, null, SideLabels, look.EyewearSide == Sides[0] ? 0 : 1)];
        if (category != CharacterCategory.Body) return [];
        var body = new CharacterChoice(CharacterHitKind.BodyType, null, BodyLabels, (int)look.Body);
        return look.Body == BodyType.Female
            ? [body, new CharacterChoice(CharacterHitKind.Bust, "BUST", BustLabels, look.Bust)]
            : [body];
    }

    /// <summary><paramref name="look"/> with button <paramref name="index"/> of the row <paramref name="kind"/> on.</summary>
    public static PlayerLook On(PlayerLook look, CharacterHitKind kind, int index) => kind switch
    {
        CharacterHitKind.BodyType => look.With((BodyType)index),
        CharacterHitKind.Bust => look.WithBust(index),
        CharacterHitKind.EyewearSide => look.With(Sides[index]),
        _ => look,
    };

    /// <summary>A quiet line over the tiles, or null.</summary>
    public static string? Note(CharacterCategory category, PlayerLook look) =>
        category == CharacterCategory.Socks && LookStyles.Of(look, LookSlot.Pants).CoversLegs ? HiddenSocks : null;
}
