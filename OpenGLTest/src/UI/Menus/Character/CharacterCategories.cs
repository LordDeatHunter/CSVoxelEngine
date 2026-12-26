using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What each tab of the character page edits: its name, its style slot (the skin has none), its color and
/// what its tiles offer. GL-free.</summary>
public static class CharacterCategories
{
    public static readonly CharacterCategory[] All = Enum.GetValues<CharacterCategory>();

    public static string Label(CharacterCategory category) => category switch
    {
        CharacterCategory.Hair => "HAIR",
        CharacterCategory.FacialHair => "FACIAL HAIR",
        CharacterCategory.Skin => "SKIN",
        CharacterCategory.Eyes => "EYES",
        CharacterCategory.Nose => "NOSE",
        CharacterCategory.Mouth => "MOUTH",
        CharacterCategory.Ears => "EARS",
        CharacterCategory.Eyewear => "EYEWEAR",
        CharacterCategory.Shirt => "SHIRT",
        CharacterCategory.Waist => "WAIST",
        CharacterCategory.Pants => "PANTS",
        CharacterCategory.Socks => "SOCKS",
        _ => "SHOES",
    };

    /// <summary>The slot whose styles the category picks from; null for one that is only a color.</summary>
    public static LookSlot? SlotOf(CharacterCategory category) => category switch
    {
        CharacterCategory.Hair => LookSlot.Hair,
        CharacterCategory.FacialHair => LookSlot.Beard,
        CharacterCategory.Eyes => LookSlot.Eyes,
        CharacterCategory.Nose => LookSlot.Nose,
        CharacterCategory.Mouth => LookSlot.Mouth,
        CharacterCategory.Ears => LookSlot.Ears,
        CharacterCategory.Eyewear => LookSlot.Eyewear,
        CharacterCategory.Shirt => LookSlot.Shirt,
        CharacterCategory.Waist => LookSlot.Waist,
        CharacterCategory.Pants => LookSlot.Pants,
        CharacterCategory.Socks => LookSlot.Socks,
        CharacterCategory.Shoes => LookSlot.Shoes,
        _ => null,
    };

    public static LookColor ColorOf(CharacterCategory category) => category switch
    {
        CharacterCategory.Skin => LookColor.Skin,
        CharacterCategory.Eyes => LookColor.Eyes,
        _ => LookColors.MainOf(SlotOf(category)!.Value),
    };

    /// <summary>The category's tiles: every style of its slot, or every preset of a category that is only a color.</summary>
    public static IReadOnlyList<CharacterOption> OptionsOf(CharacterCategory category) => SlotOf(category) is { } slot
        ? [.. LookStyles.In(slot).Select(style => new CharacterOption(style.Name, slot, style.Id, default, default))]
        : [.. ColorPresets.Of(ColorOf(category)).Select(preset =>
            new CharacterOption(preset.Name, null, null, ColorOf(category), preset.Color))];
}
