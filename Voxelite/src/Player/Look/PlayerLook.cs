using System;
using System.Collections.Generic;
using System.Globalization;
using VoxelEngine.Data;

namespace VoxelEngine.Player.Look;

/// <summary>
/// What a player's character looks like: its build, a style per <see cref="LookSlot"/> and the colors picked for it. Chosen on
/// the main menu, saved with the settings and sent to a server on joining. Immutable and GL-free. It keeps style ids as they
/// were given, so a look survives a style this build does not have; <see cref="LookStyles.Of"/> shows the slot's default for one.
/// A color nobody picked is the worn piece's own (<see cref="LookStyles.ColorOf"/>). It never has two scars that run into each other.
/// </summary>
public sealed class PlayerLook : IEquatable<PlayerLook>
{
    /// <summary>The longest style id a look holds.</summary>
    public const int MaxStyleLength = 32;

    /// <summary>The largest <see cref="Bust"/>; 0 is flat.</summary>
    public const int MaxBust = 3;

    /// <summary>The most scars a look holds: more than there are places for one.</summary>
    public const int MaxScars = 32;

    public static readonly LookSlot[] Slots = Enum.GetValues<LookSlot>();
    public static readonly LookColor[] Colors = Enum.GetValues<LookColor>();

    private const string ColorSuffix = "Color";
    private const string BodyKey = "body";
    private const string BustKey = "bust";
    private const string EyewearSideKey = "eyewearSide";
    private const string ClosedEyeKey = "closedEye";
    private const string ScarsKey = "scars";
    private const char ScarSeparator = ',';

    private readonly string[] _styles;
    private readonly Rgba?[] _colors;
    private readonly int _bust;
    // By id, so that the order they were picked in makes no difference
    private readonly string[] _scars;

    private PlayerLook(string[] styles, Rgba?[] colors, BodyType body, int bust, LookSide eyewearSide, LookSide? closedEye,
        string[] scars)
    {
        _styles = styles;
        _colors = colors;
        _bust = bust;
        Body = body;
        EyewearSide = eyewearSide;
        ClosedEye = closedEye;
        _scars = scars;
    }

    /// <summary>The character of a fresh install.</summary>
    public static readonly PlayerLook Default = MakeDefault();

    private static PlayerLook MakeDefault()
    {
        var colors = new Rgba?[Colors.Length];
        colors[(int)LookColor.Skin] = new Rgba(0xDC, 0xA3, 0x60);
        colors[(int)LookColor.Eyes] = new Rgba(0x3A, 0x5A, 0x8C);
        colors[(int)LookColor.Hair] = colors[(int)LookColor.Beard] = new Rgba(0x5A, 0x3A, 0x22);
        return new PlayerLook(
            ["short", "none", "normal", "small", "smile", "round", "none", "tshirt", "none", "jeans", "none", "sneakers"], colors,
            BodyType.Male, 1, LookSide.Right, null, []);
    }

    public BodyType Body { get; }

    /// <summary>The size of the bust, 0 to <see cref="MaxBust"/>; always 0 on a male body, which keeps what was picked for when
    /// it is changed back (<see cref="PickedBust"/>).</summary>
    public int Bust => Body == BodyType.Female ? _bust : 0;

    /// <summary>The bust picked, whatever the body: what is saved and sent.</summary>
    public int PickedBust => _bust;

    /// <summary>The eye a one-eyed piece of eyewear is worn on.</summary>
    public LookSide EyewearSide { get; }

    /// <summary>The eye picked to be closed for good, null for none (<see cref="LookStyles.ClosedEye"/> is the one shown).</summary>
    public LookSide? ClosedEye { get; }

    /// <summary>The ids of its scars (<see cref="Scars"/>), at most <see cref="MaxScars"/>. No two exclude each other: of those a
    /// file held against that rule the first stays. One this build does not have is kept and not shown.</summary>
    public IReadOnlyList<string> ScarIds => Scars.Together(_scars);

    public string Style(LookSlot slot) => _styles[(int)slot];

    /// <summary>The color picked for <paramref name="color"/>, or null for the worn piece's own.</summary>
    public Rgba? Picked(LookColor color) => _colors[(int)color];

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
        return new PlayerLook(styles, _colors, Body, _bust, EyewearSide, ClosedEye, _scars);
    }

    /// <summary>This look with another color, always opaque, or with null the worn piece's own.</summary>
    public PlayerLook With(LookColor color, Rgba? value)
    {
        value = value?.WithAlpha(byte.MaxValue);
        if (value == Picked(color)) return this;
        var colors = (Rgba?[])_colors.Clone();
        colors[(int)color] = value;
        return new PlayerLook(_styles, colors, Body, _bust, EyewearSide, ClosedEye, _scars);
    }

    /// <summary>This look as it shows while an accessory is worn on the eyes: <paramref name="style"/>, in the colors it comes
    /// in, in place of the character's own eyewear. Null, with none worn, is this look. Only ever drawn, never saved or sent.</summary>
    public PlayerLook WearingEyewear(string? style) => style == null
        ? this
        : With(LookSlot.Eyewear, style).With(LookColor.Eyewear, null).With(LookColor.EyewearAccent, null);

    public PlayerLook With(BodyType body) => body == Body ? this : new PlayerLook(_styles, _colors, body, _bust, EyewearSide, ClosedEye, _scars);

    /// <summary>This look with a bust of <paramref name="size"/>, held to 0 to <see cref="MaxBust"/>; it shows on a female
    /// body.</summary>
    public PlayerLook WithBust(int size)
    {
        size = Math.Clamp(size, 0, MaxBust);
        return size == _bust ? this : new PlayerLook(_styles, _colors, Body, size, EyewearSide, ClosedEye, _scars);
    }

    public PlayerLook With(LookSide eyewearSide) =>
        eyewearSide == EyewearSide ? this : new PlayerLook(_styles, _colors, Body, _bust, eyewearSide, ClosedEye, _scars);

    /// <summary>This look with <paramref name="side"/>'s eye closed for good, or null for none.</summary>
    public PlayerLook WithClosedEye(LookSide? side) =>
        side == ClosedEye ? this : new PlayerLook(_styles, _colors, Body, _bust, EyewearSide, side, _scars);

    /// <summary>This look with one more scar; one that is no id, that a scar it has excludes, or that is one too many changes
    /// nothing.</summary>
    public PlayerLook WithScar(string id)
    {
        var scars = Scars.Together(_scars);
        if (!IsStyleId(id) || scars.Length >= MaxScars) return this;
        foreach (var other in scars)
            if (other == id || Scars.Exclude(other, id)) return this;
        string[] more = [.. scars, id];
        Array.Sort(more, StringComparer.Ordinal);
        return WithScars(more);
    }

    public PlayerLook WithoutScar(string id) =>
        Array.IndexOf(_scars, id) < 0 ? this : WithScars(Array.FindAll(_scars, other => other != id));

    public PlayerLook WithoutScars() => _scars.Length == 0 ? this : WithScars([]);

    private PlayerLook WithScars(string[] scars) => new(_styles, _colors, Body, _bust, EyewearSide, ClosedEye, scars);

    /// <summary>The look as the settings file holds it: <c>"hair": "short"</c>, <c>"hairColor": "#5A3A22"</c>,
    /// <c>"body": "female"</c>, <c>"scars": "abs_claws,nose_cut"</c>. A color nobody picked, an eye not closed and no scars are left
    /// out.</summary>
    public Dictionary<string, string> Save()
    {
        var saved = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [BodyKey] = KeyOf(Body),
            [BustKey] = _bust.ToString(CultureInfo.InvariantCulture),
            [EyewearSideKey] = KeyOf(EyewearSide),
        };
        if (ClosedEye is { } closed) saved[ClosedEyeKey] = KeyOf(closed);
        if (ScarIds is { Count: > 0 } scars) saved[ScarsKey] = string.Join(ScarSeparator, scars);
        foreach (var slot in Slots) saved[KeyOf(slot)] = Style(slot);
        foreach (var color in Colors)
            if (Picked(color) is { } picked) saved[KeyOf(color) + ColorSuffix] = HexColor.Format(picked);
        return saved;
    }

    /// <summary>The look <see cref="Save"/> wrote; whatever is missing or unreadable keeps the default's.</summary>
    public static PlayerLook Load(IReadOnlyDictionary<string, string>? saved)
    {
        var look = Default;
        if (saved == null) return look;
        foreach (var body in Enum.GetValues<BodyType>())
            if (saved.GetValueOrDefault(BodyKey) == KeyOf(body)) look = look.With(body);
        foreach (var side in Enum.GetValues<LookSide>())
        {
            if (saved.GetValueOrDefault(EyewearSideKey) == KeyOf(side)) look = look.With(side);
            if (saved.GetValueOrDefault(ClosedEyeKey) == KeyOf(side)) look = look.WithClosedEye(side);
        }
        if (int.TryParse(saved.GetValueOrDefault(BustKey), NumberStyles.None, CultureInfo.InvariantCulture, out var bust))
            look = look.WithBust(bust);
        foreach (var slot in Slots)
            if (saved.TryGetValue(KeyOf(slot), out var style)) look = look.With(slot, style);
        foreach (var color in Colors)
            if (saved.TryGetValue(KeyOf(color) + ColorSuffix, out var hex) && HexColor.TryParse(hex, out var value))
                look = look.With(color, value);
        foreach (var scar in saved.GetValueOrDefault(ScarsKey)?.Split(ScarSeparator, StringSplitOptions.TrimEntries) ?? [])
            look = look.WithScar(scar);
        return look;
    }

    // "ShirtAccent" is "shirtAccent"
    private static string KeyOf<T>(T part) where T : struct, Enum
    {
        var name = part.ToString();
        return char.ToLowerInvariant(name[0]) + name[1..];
    }

    /// <inheritdoc />
    public bool Equals(PlayerLook? other) => ReferenceEquals(this, other) ||
        other != null && Body == other.Body && _bust == other._bust && EyewearSide == other.EyewearSide && ClosedEye == other.ClosedEye &&
        _scars.AsSpan().SequenceEqual(other._scars) && _styles.AsSpan().SequenceEqual(other._styles) &&
        _colors.AsSpan().SequenceEqual(other._colors);

    /// <inheritdoc />
    public override bool Equals(object? obj) => Equals(obj as PlayerLook);

    /// <inheritdoc />
    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Body);
        hash.Add(_bust);
        hash.Add(EyewearSide);
        hash.Add(ClosedEye);
        foreach (var scar in _scars) hash.Add(scar);
        foreach (var style in _styles) hash.Add(style);
        foreach (var color in _colors) hash.Add(color);
        return hash.ToHashCode();
    }
}
