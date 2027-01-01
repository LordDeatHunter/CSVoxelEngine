using System;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// The canonical key of the spell a circle makes: the smallest (ordinal) text form among its four turns and their
/// mirror images, so a ring turned or flipped is the same spell, and the book, the discovered set and the server all
/// name it alike. It parses back as a circle (<see cref="SpellCircle.TryParse"/>) that compiles to the same reading.
/// </summary>
public static class CircleKey
{
    /// <summary>The key of <paramref name="circle"/>.</summary>
    public static string Of(SpellCircle circle)
    {
        string? best = null;
        var mirrored = circle.Mirrored();
        for (var steps = 0; steps < ArcanaConfig.RingPlaces; steps++)
        {
            Keep(circle.Rotated(steps).ToText());
            Keep(mirrored.Rotated(steps).ToText());
        }
        return best!;

        void Keep(string text)
        {
            if (best == null || string.CompareOrdinal(text, best) < 0) best = text;
        }
    }

    /// <summary>Whether <paramref name="key"/> is a key: it parses and is already canonical.</summary>
    public static bool IsKey(string? key) =>
        SpellCircle.TryParse(key, out var circle) && string.Equals(Of(circle), key, StringComparison.Ordinal);
}
