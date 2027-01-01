using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>What each tab of the character page edits: its name, its style slot (the body has none) and what its tiles offer.
/// GL-free.</summary>
public static class CharacterCategories
{
    /// <summary>The tabs row by row: the body and the head over what is worn.</summary>
    public static readonly CharacterCategory[][] Rows =
    [
        [
            CharacterCategory.Body, CharacterCategory.Hair, CharacterCategory.FacialHair, CharacterCategory.Eyes,
            CharacterCategory.Nose, CharacterCategory.Mouth, CharacterCategory.Ears, CharacterCategory.Scars,
        ],
        [
            CharacterCategory.Eyewear, CharacterCategory.Shirt, CharacterCategory.Waist, CharacterCategory.Pants,
            CharacterCategory.Socks, CharacterCategory.Shoes,
        ],
    ];

    public static readonly CharacterCategory[] All = Enum.GetValues<CharacterCategory>();

    // What leaves the legs bare enough to judge a sock by, the barest first
    private static readonly string[] BareLegs = ["underwear", "shorts"];

    public static string Label(CharacterCategory category) => category switch
    {
        CharacterCategory.Body => "BODY",
        CharacterCategory.Hair => "HAIR",
        CharacterCategory.FacialHair => "FACIAL HAIR",
        CharacterCategory.Eyes => "EYES",
        CharacterCategory.Nose => "NOSE",
        CharacterCategory.Mouth => "MOUTH",
        CharacterCategory.Ears => "EARS",
        CharacterCategory.Scars => "SCARS",
        CharacterCategory.Eyewear => "EYEWEAR",
        CharacterCategory.Shirt => "SHIRT",
        CharacterCategory.Waist => "WAIST",
        CharacterCategory.Pants => "PANTS",
        CharacterCategory.Socks => "SOCKS",
        _ => "SHOES",
    };

    /// <summary>The slot whose styles the category picks from; null for the body, whose tiles are skin tones, and for the
    /// scars.</summary>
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

    /// <summary>The category's tiles for a body of <paramref name="body"/>'s type: every style of its slot, under the name it has
    /// on that body, or every skin tone.</summary>
    public static IReadOnlyList<CharacterOption> OptionsOf(CharacterCategory category, BodyType body) => SlotOf(category) is { } slot
        ? [.. LookStyles.In(slot).Select(style => new CharacterOption(NameOn(style, body), slot, style.Id, default, default))]
        : [.. ColorPresets.Of(LookColor.Skin).Select(preset =>
            new CharacterOption(preset.Name, null, null, LookColor.Skin, preset.Color))];

    /// <summary>A tile for every scar of <paramref name="region"/>.</summary>
    public static IReadOnlyList<CharacterOption> OptionsOf(ScarRegion region) =>
        [.. Scars.All.Where(scar => scar.Region == region).Select(CharacterOption.Of)];

    private static string NameOn(LookStyle style, BodyType body) =>
        body == BodyType.Female && style.Female is { } female ? female.Name : style.Name;

    /// <summary><paramref name="look"/> without what hides the category's part, as its tiles show it: eyes and noses without
    /// eyewear, a mouth without a beard, ears under short hair, and socks on legs without long pants or shoes.</summary>
    public static PlayerLook ForTiles(CharacterCategory category, PlayerLook look) => category switch
    {
        CharacterCategory.Eyes or CharacterCategory.Nose => look.With(LookSlot.Eyewear, "none"),
        CharacterCategory.Mouth => look.With(LookSlot.Beard, "none").With(LookSlot.Eyewear, "none"),
        CharacterCategory.Ears => look.With(LookSlot.Hair, "buzz_cut").With(LookSlot.Eyewear, "none"),
        CharacterCategory.Socks => look.With(LookSlot.Pants, FirstLoaded(LookSlot.Pants, BareLegs)).With(LookSlot.Shoes, "none"),
        _ => look,
    };

    /// <summary><paramref name="look"/> with <paramref name="scar"/> alone and without what would hide it, as its tile shows it: no long
    /// hair, beard or eyewear, below the head no shirt and pants, and on the legs no socks or shoes.</summary>
    public static PlayerLook ForTile(Scar scar, PlayerLook look)
    {
        look = look.WithoutScars().WithScar(scar.Id).With(LookSlot.Hair, "buzz_cut").With(LookSlot.Beard, "none").With(LookSlot.Eyewear, "none");
        if (scar.Region == ScarRegion.Face) return look;
        look = look.With(LookSlot.Shirt, "none").With(LookSlot.Waist, "none").With(LookSlot.Pants, FirstLoaded(LookSlot.Pants, BareLegs));
        return scar.Region == ScarRegion.Legs ? look.With(LookSlot.Socks, "none").With(LookSlot.Shoes, "none") : look;
    }

    private static string FirstLoaded(LookSlot slot, string[] ids) =>
        ids.First(id => LookStyles.In(slot).Any(style => style.Id == id));
}
