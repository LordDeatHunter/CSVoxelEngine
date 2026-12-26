using System;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>Paints the texture of a character's body: the skin in its color, the underwear, which is always worn
/// (<see cref="LookStyles.Underwear"/>), then the face and the clothes that lie on it. A pure green texel (R = B = 0) of a paint is
/// bare: the skin shows there, or the sock or the underwear on it, whatever an earlier paint laid on it (a foot without a shoe
/// under a long trouser leg). GL-free.</summary>
public static class LookSkin
{
    // Over the socks: the shoes lie over the trouser legs, the shirt over the waistband
    private static readonly LookSlot[] PaintOrder =
    [
        LookSlot.Pants, LookSlot.Shoes, LookSlot.Shirt, LookSlot.Waist, LookSlot.Eyes, LookSlot.Nose, LookSlot.Mouth, LookSlot.Ears,
        LookSlot.Beard, LookSlot.Hair, LookSlot.Eyewear,
    ];

    /// <summary>The body texture of <paramref name="look"/>, the size of the <paramref name="body"/>'s own skin.</summary>
    public static byte[] Paint(PlayerRig body, PlayerLook look)
    {
        var bare = LookTint.Apply(body.TexturePixels, LookStyles.ColorOf(look, LookColor.Skin), LookStyles.ColorOf(look, LookColor.Eyes));
        foreach (var slot in PlayerLook.Slots) LayUnderwear(body, look, slot, bare);
        LayStyle(body, look, LookSlot.Socks, (byte[])bare.Clone(), bare);
        var skin = (byte[])bare.Clone();
        foreach (var slot in PaintOrder)
            if (LookStyles.Of(look, slot) != LookStyles.Underwear(look, slot)) LayStyle(body, look, slot, bare, skin);
        return skin;
    }

    // Under other clothes it keeps the colors it comes in: those picked are the clothes'
    private static void LayUnderwear(PlayerRig body, PlayerLook look, LookSlot slot, Span<byte> skin)
    {
        if (LookStyles.Underwear(look, slot) is not { } style) return;
        var colors = LookStyles.Of(look, slot) == style ? LookStyles.ColorsOf(look, slot) : LookStyles.OwnColors(style);
        Lay(body, style, colors, skin.ToArray(), skin);
    }

    private static void LayStyle(PlayerRig body, PlayerLook look, LookSlot slot, ReadOnlySpan<byte> bare, Span<byte> skin) =>
        Lay(body, LookStyles.Of(look, slot), LookStyles.ColorsOf(look, slot), bare, skin);

    private static void Lay(PlayerRig body, LookStyle style, (Rgba Main, Rgba? Accent) colors, ReadOnlySpan<byte> bare, Span<byte> skin)
    {
        if (style.Paint is not { } paint) return;
        if (paint.Width != body.TextureWidth || paint.Height != body.TextureHeight)
            throw new InvalidOperationException(
                $"The {style.Slot} style '{style.Id}' is painted {paint.Width}x{paint.Height}; the body is {body.TextureWidth}x{body.TextureHeight}.");
        Lay(paint.Pixels, LookTint.Apply(paint.Pixels, colors.Main, colors.Accent), bare, skin);
    }

    // What is bare is read from the paint as it was drawn: a slot may be colored pure green itself. A see-through texel
    // (stubble) lets that much of what is under it show
    private static void Lay(ReadOnlySpan<byte> paint, ReadOnlySpan<byte> tinted, ReadOnlySpan<byte> bare, Span<byte> skin)
    {
        for (var i = 0; i < paint.Length; i += 4)
        {
            var cover = paint[i + 3];
            if (cover == 0) continue;
            var isBare = paint[i] == 0 && paint[i + 1] != 0 && paint[i + 2] == 0;
            var over = isBare ? bare : tinted;
            for (var channel = i; channel < i + 3; channel++)
                skin[channel] = (byte)((over[channel] * cover + skin[channel] * (byte.MaxValue - cover)) / byte.MaxValue);
            skin[i + 3] = Math.Max(skin[i + 3], cover);
        }
    }
}
