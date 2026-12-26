using System;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>Paints the texture of a character's body: the skin in its color, then the clothes that lie on it. GL-free.</summary>
public static class LookSkin
{
    // The shoes lie over the trouser legs and the shirt over the waistband
    private static readonly LookSlot[] PaintOrder = [LookSlot.Pants, LookSlot.Shoes, LookSlot.Shirt, LookSlot.Beard, LookSlot.Hair];

    /// <summary>The body texture of <paramref name="look"/>, the size of the <paramref name="body"/>'s own skin.</summary>
    public static byte[] Paint(PlayerRig body, PlayerLook look)
    {
        var skin = LookTint.Apply(body.TexturePixels, look.Color(LookColor.Skin), look.Color(LookColor.Eyes));
        foreach (var slot in PaintOrder)
        {
            if (LookStyles.Of(look, slot) is not { Paint: { } paint } style) continue;
            if (paint.Width != body.TextureWidth || paint.Height != body.TextureHeight)
                throw new InvalidOperationException(
                    $"The {slot} style '{style.Id}' is painted {paint.Width}x{paint.Height}; the body is {body.TextureWidth}x{body.TextureHeight}.");
            Lay(LookTint.Apply(paint.Pixels, look.ColorOf(slot)), skin);
        }
        return skin;
    }

    // A see-through texel (stubble) lets that much of the skin show
    private static void Lay(ReadOnlySpan<byte> paint, Span<byte> skin)
    {
        for (var i = 0; i + 3 < skin.Length; i += 4)
        {
            var cover = paint[i + 3];
            if (cover == 0) continue;
            for (var channel = i; channel < i + 3; channel++)
                skin[channel] = (byte)((paint[channel] * cover + skin[channel] * (byte.MaxValue - cover)) / byte.MaxValue);
            skin[i + 3] = Math.Max(skin[i + 3], cover);
        }
    }
}
