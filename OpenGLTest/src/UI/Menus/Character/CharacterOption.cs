using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>One tile of the character page: a style of a slot, or a color of a part that has no styles.</summary>
public readonly record struct CharacterOption(string Name, LookSlot? Slot, string? Style, LookColor Part, Rgba Color)
{
    /// <summary><paramref name="look"/> with this option picked.</summary>
    public PlayerLook On(PlayerLook look) => Slot is { } slot ? look.With(slot, Style!) : look.With(Part, Color);

    /// <summary>Whether <paramref name="look"/> shows this option.</summary>
    public bool IsOn(PlayerLook look) => Slot is { } slot ? LookStyles.Of(look, slot).Id == Style : LookStyles.ColorOf(look, Part) == Color;
}
