using System.Linq;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>One tile of the character page: a style of a slot, a scar, which a second click takes off again, or a color of a part that has
/// no styles.</summary>
public readonly record struct CharacterOption(string Name, LookSlot? Slot, string? Style, LookColor Part, Rgba Color)
{
    /// <summary>The scar it is, if any.</summary>
    public Scar? Scar { get; private init; }

    public static CharacterOption Of(Scar scar) => new(scar.Name, null, scar.Id, default, default) { Scar = scar };

    /// <summary><paramref name="look"/> with this option picked.</summary>
    public PlayerLook On(PlayerLook look) => Scar is { } scar ? Scars.Toggle(look, scar) : Slot is { } slot ? look.With(slot, Style!) : look.With(Part, Color);

    /// <summary>Whether <paramref name="look"/> shows this option.</summary>
    public bool IsOn(PlayerLook look) => Scar != null ? look.ScarIds.Contains(Style!)
        : Slot is { } slot ? LookStyles.Of(look, slot).Id == Style : LookStyles.ColorOf(look, Part) == Color;

    /// <summary>The scar of <paramref name="look"/> that keeps this one from being picked, or null.</summary>
    public Scar? InTheWay(PlayerLook look) => Scar is { } scar ? Scars.InTheWay(look, scar) : null;
}
