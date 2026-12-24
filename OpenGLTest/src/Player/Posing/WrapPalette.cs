using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using StbImageSharp;
using VoxelEngine.Data;
using VoxelEngine.Items;

namespace VoxelEngine.Player.Posing;

/// <summary>
/// The colors a wound strip (<see cref="WrapStrip"/>) is drawn in: the lightest <see cref="WrapStrip.Shades"/> colors
/// of the wound item's own sprite, lightest first, so the strip on the arm is the cloth in the hand and never a blend
/// of it. Read once per item.
/// </summary>
internal static class WrapPalette
{
    // Plain linen, for an item whose sprite cannot be read
    private static readonly Rgba[] Fallback = [new(244, 232, 208), new(226, 208, 178), new(198, 176, 142)];

    private static readonly ConcurrentDictionary<ushort, Rgba[]> ByItem = new();

    /// <summary>The strip's shades for <paramref name="itemId"/>, lightest first.</summary>
    internal static Rgba[] Of(ushort itemId) => ByItem.GetOrAdd(itemId, Read);

    private static Rgba[] Read(ushort itemId)
    {
        if (ItemRegistry.TryGet(itemId) is not { } item) return Fallback;
        try
        {
            using var stream = File.OpenRead(item.TexturePath);
            var image = ImageResult.FromStream(stream, ColorComponents.RedGreenBlueAlpha);
            return Lightest(image.Data);
        }
        catch (IOException)
        {
            return Fallback;
        }
    }

    /// <summary>The lightest distinct opaque colors of <paramref name="rgba"/> pixels, lightest first; a sprite with
    /// fewer than <see cref="WrapStrip.Shades"/> repeats its darkest.</summary>
    internal static Rgba[] Lightest(ReadOnlySpan<byte> rgba)
    {
        var colors = new HashSet<Rgba>();
        for (var i = 0; i + 3 < rgba.Length; i += 4)
            if (rgba[i + 3] == 255) colors.Add(new Rgba(rgba[i], rgba[i + 1], rgba[i + 2]));
        if (colors.Count == 0) return Fallback;
        var sorted = new List<Rgba>(colors);
        sorted.Sort((a, b) => Luma(b).CompareTo(Luma(a)));
        var shades = new Rgba[WrapStrip.Shades];
        for (var i = 0; i < shades.Length; i++)
            shades[i] = sorted[Math.Min(i, sorted.Count - 1)];
        return shades;
    }

    private static int Luma(Rgba color) => color.R * 299 + color.G * 587 + color.B * 114;
}
