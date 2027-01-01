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
        var index = Enumerable.Range(0, scars.Length).ToDictionary(i => scars[i].Id, StringComparer.Ordinal);
        // The index last: the content loads beside the main thread, which may save the settings, look and all, meanwhile
        _all = scars;
        _exclude = exclude;
        _index = index;
    }

    /// <summary>The scar called <paramref name="id"/>, or null for one this build does not have.</summary>
    public static Scar? Find(string id) => _index.TryGetValue(id, out var i) ? _all[i] : null;

    /// <summary>Whether no character has both: they share a place, or their texels meet or touch (<see cref="ScarOverlap"/>). A scar
    /// this build does not have excludes none.</summary>
    public static bool Exclude(string a, string b) => _index.TryGetValue(a, out var i) && _index.TryGetValue(b, out var j) && _exclude[i, j];

    /// <summary><paramref name="look"/> with <paramref name="scar"/> put on in place of another kind on the same place, or taken off if it
    /// has it already. One that a scar of another place is in the way of changes nothing.</summary>
    public static PlayerLook Toggle(PlayerLook look, Scar scar)
    {
        var ids = look.ScarIds;
        if (ids.Contains(scar.Id)) return look.WithoutScar(scar.Id);
        if (InTheWay(look, scar) != null) return look;
        foreach (var id in ids)
            if (Find(id) is { } other && other.SharesPlaceWith(scar)) look = look.WithoutScar(id);
        return look.WithScar(scar.Id);
    }

    /// <summary>The scar <paramref name="look"/> has on another place that runs into <paramref name="scar"/>, or null.</summary>
    public static Scar? InTheWay(PlayerLook look, Scar scar)
    {
        foreach (var id in look.ScarIds)
            if (Find(id) is { } other && !other.SharesPlaceWith(scar) && Exclude(id, scar.Id)) return other;
        return null;
    }

    /// <summary>Those of <paramref name="ids"/> that go together: each that no earlier one kept excludes. A look read before the scars
    /// were loaded (the settings file is) could not be judged then.</summary>
    internal static string[] Together(string[] ids)
    {
        if (!Array.Exists(ids, id => Array.Exists(ids, other => Exclude(id, other)))) return ids;
        var kept = new List<string>();
        foreach (var id in ids)
            if (!kept.Exists(other => Exclude(other, id))) kept.Add(id);
        return [.. kept];
    }
}
