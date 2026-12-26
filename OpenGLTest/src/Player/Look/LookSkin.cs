using System;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>Paints the texture of a character's body: the skin in its color, the underwear, which is always worn
/// (<see cref="LookStyles.Underwear"/>), then the face and the clothes that lie on it. A pure green texel (R = B = 0) of a paint is
/// bare: the skin shows there, or the sock or the underwear on it, whatever an earlier paint laid on it (a foot without a shoe
/// under a long trouser leg). The eyes are laid one by one, each with its own lids and iris. The scars
/// (<see cref="ScarPaint"/>) are part of the skin. GL-free.</summary>
public static class LookSkin
{
    // Over the socks: the shoes lie over the trouser legs, the shirt over the waistband
    private static readonly LookSlot[] PaintOrder =
    [
        LookSlot.Pants, LookSlot.Shoes, LookSlot.Shirt, LookSlot.Waist, LookSlot.Eyes, LookSlot.Nose, LookSlot.Mouth, LookSlot.Ears,
        LookSlot.Beard, LookSlot.Hair, LookSlot.Eyewear,
    ];

    // The texture's column between the two eyes, on the front of the head; the wearer's left eye is before it
    private const int BetweenTheEyes = 48;

    /// <summary>The body texture of <paramref name="look"/>, the size of the <paramref name="body"/>'s own skin, with the lids of
    /// the eyes that are not kept closed at <paramref name="lids"/>.</summary>
    public static byte[] Paint(PlayerRig body, PlayerLook look, EyeLids lids = EyeLids.Open)
    {
        var bare = LookTint.Apply(body.TexturePixels, LookStyles.ColorOf(look, LookColor.Skin));
        var scars = ScarPaint.Of(look);
        scars?.LayOn(bare);
        foreach (var slot in PlayerLook.Slots) LayUnderwear(body, look, slot, bare);
        LayStyle(body, look, LookSlot.Socks, null, (byte[])bare.Clone(), bare);
        var skin = (byte[])bare.Clone();
        foreach (var slot in PaintOrder)
            if (slot == LookSlot.Eyes) LayEyes(body, look, lids, scars, bare, skin);
            else if (LookStyles.Of(look, slot) != LookStyles.Underwear(look, slot)) LayStyle(body, look, slot, scars, bare, skin);
        return skin;
    }

    /// <summary>The paint that <paramref name="side"/>'s eye of <paramref name="look"/> is taken from while the lids are at
    /// <paramref name="lids"/>, null for a style without any. In every one the iris is in pure blue texels.</summary>
    internal static LookImage? EyePaint(PlayerLook look, LookSide side, EyeLids lids)
    {
        var style = LookStyles.Of(look, LookSlot.Eyes);
        if (style.Lids is not { } down) return style.Paint;
        if (LookStyles.ClosedEye(look) == side) return down.Closed;
        return lids switch { EyeLids.Half => down.Half, EyeLids.Shut => down.Shut, _ => style.Paint };
    }

    private static void LayEyes(PlayerRig body, PlayerLook look, EyeLids lids, ScarPaint? scars, ReadOnlySpan<byte> bare, Span<byte> skin)
    {
        var style = LookStyles.Of(look, LookSlot.Eyes);
        var skinColor = LookStyles.ColorOf(look, LookColor.Skin);
        Lay(body, style, EyePaint(look, LookSide.Left, lids), (skinColor, LookStyles.ColorOf(look, LookColor.LeftEye)), scars, bare, skin,
            0, BetweenTheEyes);
        Lay(body, style, EyePaint(look, LookSide.Right, lids), (skinColor, LookStyles.ColorOf(look, LookColor.Eyes)), scars, bare, skin,
            BetweenTheEyes, body.TextureWidth);
    }

    // Under other clothes it keeps the colors it comes in: those picked are the clothes'
    private static void LayUnderwear(PlayerRig body, PlayerLook look, LookSlot slot, Span<byte> skin)
    {
        if (LookStyles.Underwear(look, slot) is not { } style) return;
        var colors = LookStyles.Of(look, slot) == style ? LookStyles.ColorsOf(look, slot) : LookStyles.OwnColors(style);
        Lay(body, style, style.Paint, colors, null, skin.ToArray(), skin, 0, body.TextureWidth);
    }

    private static void LayStyle(PlayerRig body, PlayerLook look, LookSlot slot, ScarPaint? scars, ReadOnlySpan<byte> bare, Span<byte> skin)
    {
        var style = LookStyles.Of(look, slot);
        Lay(body, style, style.Paint, LookStyles.ColorsOf(look, slot), scars, bare, skin, 0, body.TextureWidth);
    }

    // Lays the texture columns from one to before another of a style's paint, and the scars on over a feature of the face
    private static void Lay(PlayerRig body, LookStyle style, LookImage? laid, (Rgba Main, Rgba? Accent) colors, ScarPaint? scars,
        ReadOnlySpan<byte> bare, Span<byte> skin, int from, int to)
    {
        if (laid is not { } paint) return;
        if (paint.Width != body.TextureWidth || paint.Height != body.TextureHeight)
            throw new InvalidOperationException(
                $"The {style.Slot} style '{style.Id}' is painted {paint.Width}x{paint.Height}; the body is {body.TextureWidth}x{body.TextureHeight}.");
        var tinted = LookTint.Apply(paint.Pixels, colors.Main, colors.Accent);
        for (var row = 0; row < tinted.Length; row += 4 * paint.Width)
        {
            var texels = (row + 4 * from)..(row + 4 * to);
            Lay(paint.Pixels.AsSpan(texels), tinted.AsSpan(texels), bare[texels], skin[texels]);
            scars?.LayOver(style.Slot, paint.Pixels, texels, skin);
        }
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
