using System;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// The one text form of an aspect at a tier, shared by the data files, saves and circle keys: the aspect id for tier 1,
/// the id with a trailing <c>+</c> for tier 2 (<c>storm+</c> is greater storm).
/// </summary>
public static class ArcanaKeys
{
    /// <summary>The suffix that marks a greater aspect.</summary>
    public const char GreaterMark = '+';

    /// <summary>The token an empty ring place writes in a circle's text form, so no aspect may have it as its id.</summary>
    public const string EmptyPlace = "_";

    /// <summary><c>fire</c> or <c>fire+</c>.</summary>
    public static string AspectKey(ArcanaAspect aspect, int tier) => tier >= 2 ? aspect.Id + GreaterMark : aspect.Id;

    /// <summary>
    /// Splits <c>fire</c> or <c>fire+</c> into the aspect <paramref name="lookup"/> finds and the tier; false for an empty
    /// key or an id the lookup does not know.
    /// </summary>
    public static bool TryParse(string? key, Func<string, ArcanaAspect?> lookup, out ArcanaAspect aspect, out int tier)
    {
        aspect = null!;
        tier = 1;
        if (string.IsNullOrEmpty(key)) return false;
        var id = key;
        if (key[^1] == GreaterMark)
        {
            id = key[..^1];
            tier = 2;
        }
        if (lookup(id) is not { } found) return false;
        aspect = found;
        return true;
    }
}
