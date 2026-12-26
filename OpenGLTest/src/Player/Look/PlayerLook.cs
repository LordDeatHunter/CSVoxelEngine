using System;
using System.Collections.Generic;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>
/// What a player's character looks like: a style per <see cref="LookSlot"/> and a color per <see cref="LookColor"/>. Chosen on
/// the main menu, saved with the settings and sent to a server on joining. Immutable and GL-free. It keeps style ids as they
/// were given, so a look survives a style this build does not have; <see cref="LookStyles.Of"/> shows the slot's default for one.
/// </summary>
public sealed class PlayerLook : IEquatable<PlayerLook>
{
    /// <summary>The longest style id a look holds.</summary>
    public const int MaxStyleLength = 32;

    public static readonly LookSlot[] Slots = Enum.GetValues<LookSlot>();
    public static readonly LookColor[] Colors = Enum.GetValues<LookColor>();

    private const string ColorSuffix = "Color";

    private readonly string[] _styles;
    private readonly Rgba[] _colors;

    private PlayerLook(string[] styles, Rgba[] colors)
    {
        _styles = styles;
        _colors = colors;
    }

    /// <summary>The character of a fresh install.</summary>
    public static readonly PlayerLook Default = new(
        ["short", "none", "tshirt", "jeans", "sneakers"],
        [new(0xDC, 0xA3, 0x60), new(0x3A, 0x5A, 0x8C), new(0x5A, 0x3A, 0x22), new(0x5A, 0x3A, 0x22), new(0x5E, 0xA0, 0x3C),
            new(0x2B, 0x62, 0xAE), new(0x3A, 0x34, 0x36)]);

    public string Style(LookSlot slot) => _styles[(int)slot];

    public Rgba Color(LookColor color) => _colors[(int)color];

    /// <summary>The color a slot's style is drawn in.</summary>
    public Rgba ColorOf(LookSlot slot) => Color(ColorFor(slot));

    /// <summary>Which color belongs to <paramref name="slot"/>.</summary>
    public static LookColor ColorFor(LookSlot slot) => LookColor.Hair + (int)slot;

    /// <summary>Whether <paramref name="style"/> can be a style's id, whether or not this build has it: 1 to
    /// <see cref="MaxStyleLength"/> lowercase ASCII letters, digits, <c>_</c> and <c>-</c>.</summary>
    public static bool IsStyleId(string? style)
    {
        if (style is null || style.Length is 0 or > MaxStyleLength) return false;
        foreach (var c in style)
            if (!char.IsAsciiLetterLower(c) && !char.IsAsciiDigit(c) && c is not ('_' or '-')) return false;
        return true;
    }

    /// <summary>This look with another style; one that is no id (<see cref="IsStyleId"/>) changes nothing.</summary>
    public PlayerLook With(LookSlot slot, string style)
    {
        if (!IsStyleId(style) || style == Style(slot)) return this;
        var styles = (string[])_styles.Clone();
        styles[(int)slot] = style;
        return new PlayerLook(styles, _colors);
    }

    /// <summary>This look with another color, always opaque.</summary>
    public PlayerLook With(LookColor color, Rgba value)
    {
        value = value.WithAlpha(byte.MaxValue);
        if (value == Color(color)) return this;
        var colors = (Rgba[])_colors.Clone();
        colors[(int)color] = value;
        return new PlayerLook(_styles, colors);
    }

    /// <summary>The look as the settings file holds it: <c>"hair": "short"</c>, <c>"hairColor": "#5A3A22"</c>.</summary>
    public Dictionary<string, string> Save()
    {
        var saved = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var slot in Slots) saved[KeyOf(slot)] = Style(slot);
        foreach (var color in Colors) saved[KeyOf(color)] = HexColor.Format(Color(color));
        return saved;
    }

    /// <summary>The look <see cref="Save"/> wrote; whatever is missing or unreadable keeps the default's.</summary>
    public static PlayerLook Load(IReadOnlyDictionary<string, string>? saved)
    {
        var look = Default;
        if (saved == null) return look;
        foreach (var slot in Slots)
            if (saved.TryGetValue(KeyOf(slot), out var style)) look = look.With(slot, style);
        foreach (var color in Colors)
            if (saved.TryGetValue(KeyOf(color), out var hex) && HexColor.TryParse(hex, out var value)) look = look.With(color, value);
        return look;
    }

    private static string KeyOf(LookSlot slot) => slot.ToString().ToLowerInvariant();

    private static string KeyOf(LookColor color) => color.ToString().ToLowerInvariant() + ColorSuffix;

    /// <inheritdoc />
    public bool Equals(PlayerLook? other) => ReferenceEquals(this, other) ||
        other != null && _styles.AsSpan().SequenceEqual(other._styles) && _colors.AsSpan().SequenceEqual(other._colors);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as PlayerLook);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        foreach (var style in _styles) hash.Add(style);
        foreach (var color in _colors) hash.Add(color);
        return hash.ToHashCode();
    }
}
