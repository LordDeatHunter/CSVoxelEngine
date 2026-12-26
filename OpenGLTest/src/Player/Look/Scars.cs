using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Player.Look;

/// <summary>Every scar a character can have, as the content loaded them, and which of them do not go together: measured once from
/// their paints, never listed. Published once; safe to read from any thread after that.</summary>
public static class Scars
{
    private static Scar[] _all = [];
    private static Dictionary<string, int> _index = [];
    private static bool[,] _exclude = new bool[0, 0];

    /// <summary>Every scar, in the order the customization page lists them.</summary>
    public static IReadOnlyList<Scar> All => _all;

    internal static void Publish(Scar[] scars)
    {
        var spots = Array.ConvertAll(scars, scar => ScarOverlap.SpotsOf(scar.Paint));
        var exclude = new bool[scars.Length, scars.Length];
        for (var a = 0; a < scars.Length; a++)
            for (var b = 0; b < a; b++)
                exclude[a, b] = exclude[b, a] = scars[a].SharesPlaceWith(scars[b]) || ScarOverlap.Touch(spots[a], spots[b]);
        _all = scars;
        _index = Enumerable.Range(0, scars.Length).ToDictionary(i => scars[i].Id, StringComparer.Ordinal);
        _exclude = exclude;
    }

    /// <summary>The scar called <paramref name="id"/>, or null for one this build does not have.</summary>
    public static Scar? Find(string id) => _index.TryGetValue(id, out var i) ? _all[i] : null;

    /// <summary>Whether no character has both: they share a place, or their texels meet or touch (<see cref="ScarOverlap"/>). A scar
    /// this build does not have excludes none.</summary>
    public static bool Exclude(string a, string b) => _index.TryGetValue(a, out var i) && _index.TryGetValue(b, out var j) && _exclude[i, j];
}
