using System;
using System.Collections.Generic;
using System.Linq;
using VoxelEngine.Data;
using VoxelEngine.Player.Look;

namespace VoxelEngine.UI.Menus.Character;

/// <summary>A dressed character thrown together at random, GL-free: either body, any face, half of the men and few of the women
/// with a beard, which is in the hair's color, eyewear and something round the waist on some, two eye colors or a
/// closed eye on very few, socks where the legs show, a scar or two on few, and every
/// piece in its own or a preset color, the pants never in the shirt's.</summary>
public static class RandomLook
{
    // Enough tries that a repeat of the look before is only ever down to there being no other
    private const int Tries = 16;

    private const string None = "none";

    // The styles that leave a character undressed, which only the player picks
    private static readonly string[] Undressed = [None, "underwear"];

    private const float MaleBeards = 0.5f;
    private const float FemaleBeards = 0.05f;
    private const float Eyewear = 0.2f;
    private const float Waists = 0.4f;
    private const float SocksOnBareLegs = 0.65f;
    private const float SocksUnderPants = 0.1f;
    private const float TwoEyeColors = 0.04f;
    private const float ClosedEyes = 0.03f;
    private const float Scarred = 0.12f;
    private const float ScarredTwice = 0.35f;
    private const float OwnColors = 0.5f;
    private const float OwnAccents = 0.75f;

    /// <summary>A look other than <paramref name="current"/>.</summary>
    public static PlayerLook Pick(Random random, PlayerLook current)
    {
        var look = current;
        for (var i = 0; i < Tries && look.Equals(current); i++) look = Roll(random, current);
        return look;
    }

    private static PlayerLook Roll(Random random, PlayerLook look)
    {
        look = look.With(AnyOf(random, Enum.GetValues<BodyType>())).With(AnyOf(random, Enum.GetValues<LookSide>()));
        var female = look.Body == BodyType.Female;
        if (female) look = look.WithBust(random.Next(PlayerLook.MaxBust + 1));

        foreach (var slot in PlayerLook.Slots) look = look.With(slot, AnyOf(random, Choices(slot)).Id);
        look = Some(random, look, LookSlot.Beard, female ? FemaleBeards : MaleBeards);
        look = Some(random, look, LookSlot.Eyewear, Eyewear);
        look = Some(random, look, LookSlot.Waist, Waists);
        look = Some(random, look, LookSlot.Socks, LookStyles.Of(look, LookSlot.Pants).CoversLegs ? SocksUnderPants : SocksOnBareLegs);
        look = look.WithClosedEye(random.NextSingle() < ClosedEyes ? AnyOf(random, Enum.GetValues<LookSide>()) : null);
        return Color(random, Scar(random, look.WithoutScars()));
    }

    private static LookStyle[] Choices(LookSlot slot) => slot is LookSlot.Shirt or LookSlot.Pants
        ? [.. LookStyles.In(slot).Where(style => !Undressed.Contains(style.Id))]
        : [.. LookStyles.In(slot)];

    // One of the slot's pieces on a share of the characters
    private static PlayerLook Some(Random random, PlayerLook look, LookSlot slot, float share)
    {
        var worn = LookStyles.In(slot).Where(style => style.Id != None).ToArray();
        return look.With(slot, worn.Length > 0 && random.NextSingle() < share ? AnyOf(random, worn).Id : None);
    }

    private static PlayerLook Scar(Random random, PlayerLook look)
    {
        if (Scars.All.Count == 0 || random.NextSingle() >= Scarred) return look;
        look = look.WithScar(AnyOf(random, Scars.All).Id);
        return random.NextSingle() < ScarredTwice ? look.WithScar(AnyOf(random, Scars.All).Id) : look;
    }

    private static PlayerLook Color(Random random, PlayerLook look)
    {
        foreach (var part in PlayerLook.Colors)
            look = look.With(part, CharacterParts.HasOwnColor(part) && random.NextSingle() < OwnShare(part) ? null : AnyColor(random, part));
        while (LookStyles.ColorOf(look, LookColor.Pants) == LookStyles.ColorOf(look, LookColor.Shirt))
            look = look.With(LookColor.Pants, AnyColor(random, LookColor.Pants));
        if (random.NextSingle() >= TwoEyeColors) look = look.With(LookColor.LeftEye, null);
        return look.With(LookColor.Beard, look.Picked(LookColor.Hair));
    }

    private static float OwnShare(LookColor part) =>
        Array.Exists(PlayerLook.Slots, slot => LookColors.AccentOf(slot) == part) ? OwnAccents : OwnColors;

    private static Rgba AnyColor(Random random, LookColor part) => AnyOf(random, ColorPresets.Of(part)).Color;

    private static T AnyOf<T>(Random random, IReadOnlyList<T> options) => options[random.Next(options.Count)];
}
