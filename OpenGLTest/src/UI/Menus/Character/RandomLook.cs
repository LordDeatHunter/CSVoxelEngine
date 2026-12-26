using System;
using System.Collections.Generic;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>A character thrown together at random, GL-free: any style of every slot and any preset color, with half of them
/// clean-shaven, a beard in the hair's color, and trousers that are not the shirt's.</summary>
public static class RandomLook
{
    // Enough tries that a repeat of the look before is only ever down to there being no other
    private const int Tries = 16;

    /// <summary>A look other than <paramref name="current"/>.</summary>
    public static PlayerLook Pick(Random random, PlayerLook current)
    {
        var look = current;
        for (var i = 0; i < Tries && look.Equals(current); i++) look = Roll(random, current);
        return look;
    }

    private static PlayerLook Roll(Random random, PlayerLook look)
    {
        foreach (var slot in PlayerLook.Slots) look = look.With(slot, AnyOf(random, LookStyles.In(slot)).Id);
        if (random.Next(2) == 0) look = look.With(LookSlot.Beard, PlayerLook.Default.Style(LookSlot.Beard));
        foreach (var part in PlayerLook.Colors) look = look.With(part, AnyColor(random, part));
        while (look.Picked(LookColor.Pants) == look.Picked(LookColor.Shirt))
            look = look.With(LookColor.Pants, AnyColor(random, LookColor.Pants));
        return look.With(LookColor.Beard, look.Picked(LookColor.Hair));
    }

    private static Rgba AnyColor(Random random, LookColor part) => AnyOf(random, ColorPresets.Of(part)).Color;

    private static T AnyOf<T>(Random random, IReadOnlyList<T> options) => options[random.Next(options.Count)];
}
