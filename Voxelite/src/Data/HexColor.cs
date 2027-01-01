using System;
using System.Globalization;

namespace VoxelEngine.Data;

/// <summary>Opaque colors as text: written <c>#RRGGBB</c>, read with or without the <c>#</c>, in the long or the short
/// (<c>RGB</c>) form.</summary>
public static class HexColor
{
    /// <summary>The digits of the long form.</summary>
    public const int Digits = 6;

    private const int ShortDigits = 3;

    public static string Format(Rgba color) => $"#{color.R:X2}{color.G:X2}{color.B:X2}";

    public static bool TryParse(string? text, out Rgba color)
    {
        color = Rgba.Black;
        var digits = text.AsSpan().Trim();
        if (digits.StartsWith("#")) digits = digits[1..];
        if (digits.Length is not (Digits or ShortDigits)
            || !uint.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out var value))
            return false;
        color = digits.Length == Digits
            ? new Rgba((byte)(value >> 16), (byte)(value >> 8), (byte)value)
            : new Rgba(Doubled(value >> 8), Doubled(value >> 4), Doubled(value));
        return true;
    }

    // One hex digit repeated: 0xF is 0xFF
    private static byte Doubled(uint nibble) => (byte)((nibble & 0xF) * 0x11);
}
