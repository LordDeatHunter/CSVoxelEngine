using System;
using System.Collections.Generic;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>Every style a character can wear, per slot, as the content loaded them. Published once; safe to read from any
/// thread after that.</summary>
public static class LookStyles
{
    // Shown for a piece whose file names no color
    private static readonly Rgba Undyed = new(LookTint.NeutralGray, LookTint.NeutralGray, LookTint.NeutralGray);

    // What is worn under everything else, by its slot
    private const string BareChest = "none";
    private const string Underpants = "underwear";

    private static LookStyle[][] _bySlot = [];

    internal static void Publish(LookStyle[][] bySlot) => _bySlot = bySlot;

    /// <summary>The styles of <paramref name="slot"/> in the order the customization page lists them.</summary>
    public static IReadOnlyList<LookStyle> In(LookSlot slot) => _bySlot[(int)slot];

    /// <summary>The style <paramref name="look"/> wears in <paramref name="slot"/>: the slot's default for an id this build does
    /// not know, and a female character's version where the style has one.</summary>
    public static LookStyle Of(PlayerLook look, LookSlot slot)
    {
        var style = Find(slot, look.Style(slot)) ?? Find(slot, PlayerLook.Default.Style(slot))
            ?? throw new InvalidOperationException($"No default {slot} style is loaded.");
        return look.Body == BodyType.Female && style.Female is { } female ? female : style;
    }

    /// <summary>What <paramref name="look"/> wears in <paramref name="slot"/> under its clothes, whatever those are: the shorts
    /// everyone has on, and a female character's top. Null for a slot with nothing under it.</summary>
    public static LookStyle? Underwear(PlayerLook look, LookSlot slot)
    {
        var id = slot switch { LookSlot.Shirt => BareChest, LookSlot.Pants => Underpants, _ => null };
        if (id == null) return null;
        var style = Find(slot, id) ?? throw new InvalidOperationException($"The {slot} style '{id}' is not loaded.");
        return look.Body == BodyType.Female && style.Female is { } female ? female : style;
    }

    /// <summary>The color <paramref name="look"/> shows <paramref name="color"/> in: the one picked, else the one the worn piece
    /// comes in.</summary>
    public static Rgba ColorOf(PlayerLook look, LookColor color)
    {
        if (look.Picked(color) is { } picked) return picked;
        if (color == LookColor.LeftEye) return ColorOf(look, LookColor.Eyes);
        foreach (var slot in PlayerLook.Slots)
        {
            if (LookColors.AccentOf(slot) == color) return Of(look, slot).Accent ?? Undyed;
            if (LookColors.MainOf(slot) == color) return Of(look, slot).Color ?? Undyed;
        }
        return Undyed;
    }

    /// <summary>The eye <paramref name="look"/> keeps closed: the one picked, for eyes that wink the left if none is. Null for
    /// none, and for eyes that are drawn shut.</summary>
    public static LookSide? ClosedEye(PlayerLook look) => Of(look, LookSlot.Eyes).Lids is not { } lids ? null
        : look.ClosedEye ?? (lids.Wink != null ? LookSide.Left : null);

    /// <summary>The colors of the style <paramref name="look"/> wears in <paramref name="slot"/>: of its gray texels and of its
    /// accent.</summary>
    public static (Rgba Main, Rgba? Accent) ColorsOf(PlayerLook look, LookSlot slot) =>
        (ColorOf(look, LookColors.MainOf(slot)), LookColors.AccentOf(slot) is { } accent ? ColorOf(look, accent) : null);

    /// <summary>The colors <paramref name="style"/> comes in.</summary>
    internal static (Rgba Main, Rgba? Accent) OwnColors(LookStyle style) => (style.Color ?? Undyed, style.Accent);

    private static LookStyle? Find(LookSlot slot, string id) => Array.Find(_bySlot[(int)slot], style => style.Id == id);
}
