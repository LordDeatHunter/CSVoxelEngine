using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using VoxelEngine.Content.Arcana;
using VoxelEngine.Effects.Sky;
using VoxelEngine.Magic.Arcana;

namespace VoxelEngine.Magic.Book;

/// <summary>
/// The moments the book can scan (<c>assets/data/arcana/moments.json</c>) and whether one is there, GL-free: each
/// moment's id is tied here to the rule that detects it from a <see cref="MomentProbe"/> (weather, sky, place). A
/// client reads the same rules on its mirror to offer the scan; the authoritative side reads them to decide it. A
/// moment with no rule yet (<see cref="CanDetect"/> false) is never present. The wire names a moment by its place in
/// <see cref="Order"/> (the ids, sorted), which every peer of one content set shares.
/// </summary>
public static class Moments
{
    private static readonly Dictionary<string, Func<MomentProbe, bool>> Detectors = new(StringComparer.Ordinal)
    {
        ["lightning_strike"] = p => p.Open && p.LightningStruck,
        ["thunderstorm"] = p => p.Open && p.Weather.Storm >= BookConfig.StormStrength,
        ["first_snow"] = p => p.Open && p.Weather.Snow >= BookConfig.SnowStrength,
        ["sandstorm"] = p => p.Open && p.Weather.Dust >= BookConfig.DustStrength,
        ["aurora"] = p => p.Open && p.HellLayer < 0 && Aurora.Visibility(p.Coldness, p.Stars) >= BookConfig.AuroraVisibility,
        ["full_moon"] = p => p.Open && p.Night >= BookConfig.MoonNight && p.MoonOff(0.5f) <= BookConfig.MoonPhaseWindow,
        ["new_moon"] = p => p.Open && p.Night >= BookConfig.MoonNight && p.MoonOff(0f) <= BookConfig.MoonPhaseWindow,
        ["deep_hell"] = p => p.HellLayer >= BookConfig.DeepHellLayer,
        ["sky_island"] = p => p.OnSkyIsland,
        ["deep_cave"] = p => p.DeepUnderground,
        ["deep_ocean"] = p => p.InDeepWater,
        ["waterfall"] = p => p.SeesWaterfall,
        ["volcano"] = p => p.InVolcano,
        ["meteor_crater"] = p => p.InMeteorCrater,
        ["ruin"] = p => p.InRuin,
    };

    private static ArcanaCatalog? _orderOf;
    private static string[] _order = [];

    /// <summary>Every moment's id, sorted: a moment's place here is its number on the wire.</summary>
    public static IReadOnlyList<string> Order
    {
        get
        {
            var catalog = ArcanaRegistry.Catalog;
            if (ReferenceEquals(_orderOf, catalog)) return _order;
            _order = catalog.Moments.Keys.Order(StringComparer.Ordinal).ToArray();
            _orderOf = catalog;
            return _order;
        }
    }

    /// <summary>The place of moment <paramref name="id"/> in <see cref="Order"/>, -1 for an unknown one.</summary>
    public static int IndexOf(string id) => Array.IndexOf((string[])Order, id);

    /// <summary>The moment at <paramref name="index"/> of <see cref="Order"/>, or null past its end.</summary>
    public static string? At(int index) => index >= 0 && index < Order.Count ? Order[index] : null;

    /// <summary>Whether a rule detects moment <paramref name="id"/> yet.</summary>
    public static bool CanDetect(string id) => Detectors.ContainsKey(id);

    /// <summary>Whether moment <paramref name="id"/> is there for an eye at <paramref name="eye"/> looking along
    /// <paramref name="forward"/>.</summary>
    public static bool IsPresent(string id, in MomentScene scene, Vector3 eye, Vector3 forward) =>
        Detectors.TryGetValue(id, out var detect) && detect(new MomentProbe(scene, eye, forward));

    /// <summary>
    /// The moment to offer a holder there: the first one present that <paramref name="study"/> has not scanned yet,
    /// in <see cref="Order"/>; null when there is none.
    /// </summary>
    public static string? Offered(in MomentScene scene, Vector3 eye, Vector3 forward, ArcanaStudy study)
    {
        var probe = new MomentProbe(scene, eye, forward);
        foreach (var id in Order)
        {
            if (!Detectors.TryGetValue(id, out var detect) || study.Scanned.Contains(ArcanaThings.Moment(id))) continue;
            if (detect(probe)) return id;
        }
        return null;
    }
}
