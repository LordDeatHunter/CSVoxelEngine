using System;
using System.Collections.Generic;

namespace VoxelEngine.Player.Look;

/// <summary>Every style a character can wear, per slot, as the content loaded them. Published once; safe to read from any
/// thread after that.</summary>
public static class LookStyles
{
    private static LookStyle[][] _bySlot = [];

    internal static void Publish(LookStyle[][] bySlot) => _bySlot = bySlot;

    /// <summary>The styles of <paramref name="slot"/> in the order the customization page lists them.</summary>
    public static IReadOnlyList<LookStyle> In(LookSlot slot) => _bySlot[(int)slot];

    /// <summary>The style <paramref name="look"/> wears in <paramref name="slot"/>: the slot's default for an id this build does
    /// not know.</summary>
    public static LookStyle Of(PlayerLook look, LookSlot slot) =>
        Find(slot, look.Style(slot)) ?? Find(slot, PlayerLook.Default.Style(slot))
        ?? throw new InvalidOperationException($"No default {slot} style is loaded.");

    private static LookStyle? Find(LookSlot slot, string id) => Array.Find(_bySlot[(int)slot], style => style.Id == id);
}
