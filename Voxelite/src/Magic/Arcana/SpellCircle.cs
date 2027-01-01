using System;
using System.Collections.Generic;
using VoxelEngine.Content.Arcana;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The spell circle as a player lays it out: one heart orb in the middle and up to four ring places around it,
/// positions 0..3 in order round the circle (0 and 3 are neighbors too). Immutable; every change returns a new circle.
/// Its text form (<see cref="ToText"/>) is <c>heart:r0,r1,r2,r3</c> with <c>_</c> for an empty place
/// (<c>earth:fire,_,_,_</c>), the form a staff slot saves. <see cref="CircleCompiler"/> reads it; <see cref="CircleKey"/>
/// names the spell it makes, whichever way it is turned.
/// <code>
/// var circle = SpellCircle.Of(earth).With(0, fire).With(2, new ArcanaOrb(soul, 2));
/// </code>
/// </summary>
public sealed class SpellCircle : IEquatable<SpellCircle>
{
    private readonly ArcanaOrb?[] _ring;

    private SpellCircle(ArcanaOrb? heart, ArcanaOrb?[] ring)
    {
        Heart = heart;
        _ring = ring;
    }

    /// <summary>A circle with nothing placed.</summary>
    public static SpellCircle Empty { get; } = new(null, new ArcanaOrb?[ArcanaConfig.RingPlaces]);

    /// <summary>A circle with only a heart of <paramref name="aspect"/> at <paramref name="tier"/>.</summary>
    public static SpellCircle Of(ArcanaAspect aspect, int tier = 1) => Empty.WithHeart(new ArcanaOrb(aspect, tier));

    /// <summary>The heart orb, which sets the form; null while none is placed.</summary>
    public ArcanaOrb? Heart { get; }

    /// <summary>The ring places, positions 0..3; null for an empty one.</summary>
    public IReadOnlyList<ArcanaOrb?> Ring => _ring;

    /// <summary>How many ring places hold an orb.</summary>
    public int RingCount
    {
        get
        {
            var count = 0;
            foreach (var orb in _ring)
                if (orb != null) count++;
            return count;
        }
    }

    /// <summary>Every placed orb, the heart first, then the ring by position.</summary>
    public IEnumerable<ArcanaOrb> Orbs
    {
        get
        {
            if (Heart is { } heart) yield return heart;
            foreach (var orb in _ring)
                if (orb is { } placed) yield return placed;
        }
    }

    /// <summary>This circle with the heart set (null clears it).</summary>
    public SpellCircle WithHeart(ArcanaOrb? heart) => new(heart, _ring);

    /// <summary>This circle with ring place <paramref name="place"/> (0..3) set (null clears it).</summary>
    public SpellCircle With(int place, ArcanaOrb? orb)
    {
        if (place is < 0 or >= ArcanaConfig.RingPlaces)
            throw new ArgumentOutOfRangeException(nameof(place), place, "A ring place is 0..3.");
        var ring = (ArcanaOrb?[])_ring.Clone();
        ring[place] = orb;
        return new SpellCircle(Heart, ring);
    }

    /// <summary>The circle turned by <paramref name="steps"/> places: what was at 0 is at <paramref name="steps"/>.</summary>
    public SpellCircle Rotated(int steps)
    {
        var n = ArcanaConfig.RingPlaces;
        var ring = new ArcanaOrb?[n];
        for (var i = 0; i < n; i++) ring[((i + steps) % n + n) % n] = _ring[i];
        return new SpellCircle(Heart, ring);
    }

    /// <summary>The circle's mirror image across the line through place 0: place i goes to place -i.</summary>
    public SpellCircle Mirrored()
    {
        var n = ArcanaConfig.RingPlaces;
        var ring = new ArcanaOrb?[n];
        for (var i = 0; i < n; i++) ring[(n - i) % n] = _ring[i];
        return new SpellCircle(Heart, ring);
    }

    /// <summary><c>heart:r0,r1,r2,r3</c>, <c>_</c> for an empty place.</summary>
    public string ToText()
    {
        var parts = new string[ArcanaConfig.RingPlaces];
        for (var i = 0; i < parts.Length; i++) parts[i] = Token(_ring[i]);
        return Token(Heart) + ":" + string.Join(",", parts);
    }

    /// <summary>
    /// The circle written as <paramref name="text"/> (<see cref="ToText"/>), its aspects found by
    /// <paramref name="lookup"/> (default the loaded <see cref="ArcanaRegistry"/>); false for anything malformed or an
    /// aspect the lookup does not know.
    /// </summary>
    public static bool TryParse(string? text, out SpellCircle circle, Func<string, ArcanaAspect?>? lookup = null)
    {
        circle = Empty;
        lookup ??= ArcanaRegistry.TryGet;
        if (string.IsNullOrEmpty(text)) return false;
        var halves = text.Split(':');
        if (halves.Length != 2) return false;
        var places = halves[1].Split(',');
        if (places.Length != ArcanaConfig.RingPlaces) return false;
        if (!TryToken(halves[0], lookup, out var heart)) return false;
        var ring = new ArcanaOrb?[ArcanaConfig.RingPlaces];
        for (var i = 0; i < places.Length; i++)
            if (!TryToken(places[i], lookup, out ring[i])) return false;
        circle = new SpellCircle(heart, ring);
        return true;
    }

    private static string Token(ArcanaOrb? orb) => orb?.Key ?? ArcanaKeys.EmptyPlace;

    private static bool TryToken(string token, Func<string, ArcanaAspect?> lookup, out ArcanaOrb? orb)
    {
        orb = null;
        if (token == ArcanaKeys.EmptyPlace) return true;
        if (!ArcanaKeys.TryParse(token, lookup, out var aspect, out var tier)) return false;
        orb = new ArcanaOrb(aspect, tier);
        return true;
    }

    /// <inheritdoc/>
    public bool Equals(SpellCircle? other)
    {
        if (other is null) return false;
        if (Heart != other.Heart) return false;
        for (var i = 0; i < _ring.Length; i++)
            if (_ring[i] != other._ring[i]) return false;
        return true;
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj) => Equals(obj as SpellCircle);

    /// <inheritdoc/>
    public override int GetHashCode() => ToText().GetHashCode(StringComparison.Ordinal);

    /// <inheritdoc/>
    public override string ToString() => ToText();
}
