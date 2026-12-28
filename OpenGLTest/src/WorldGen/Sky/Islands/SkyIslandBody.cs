using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using VoxelEngine.WorldGen.Sky.Caves;
using VoxelEngine.WorldGen.Sky.Wonders;
using VoxelEngine.WorldGen.Sky.Wonders.Platforms;

namespace VoxelEngine.WorldGen.Sky.Islands;

/// <summary>
/// The finished land of one organic island (<see cref="SkyIslandPlan.Body"/>): every column's spans, bottom up, built
/// once by <see cref="SkyIslandBuilder"/> and read by the stamp and every query alike, so a point query equals the stamp
/// by construction. All of it is one connected body. A column may hold several spans: land under an overhang, a hole or
/// an arch. Immutable.
/// </summary>
public sealed class SkyIslandBody
{
    private readonly int _x0, _z0, _sizeX, _sizeZ;
    // The spans of column i are _spans[_first[i] .. _first[i + 1]]
    private readonly int[] _first;
    private readonly SkySpan[] _spans;

    internal SkyIslandBody(int x0, int z0, int sizeX, int sizeZ, int[] first, SkySpan[] spans, SkyBiome biome,
        SkyIslandFeature feature = SkyIslandFeature.None, int featureX = 0, int featureZ = 0, SkyRoom? room = null,
        SkySpill? spill = null, SkyCaves? caves = null, HangingSite[]? platforms = null)
    {
        (_x0, _z0, _sizeX, _sizeZ, _first, _spans) = (x0, z0, sizeX, sizeZ, first, spans);
        Biome = biome;
        (Feature, FeatureX, FeatureZ) = (feature, featureX, featureZ);
        (Room, Spill, Caves, Platforms) = (room, spill, caves, platforms);
        LowY = int.MaxValue;
        HighY = int.MinValue;
        foreach (var span in spans)
        {
            LowY = Math.Min(LowY, span.Bottom);
            HighY = Math.Max(HighY, span.Water);
        }
    }

    /// <summary>The sky biome the whole island wears: its center's.</summary>
    public SkyBiome Biome { get; }

    /// <summary>The feature its land took, which may be none although the plan rolled one.</summary>
    public SkyIslandFeature Feature { get; }

    /// <summary>The column in the middle of the feature.</summary>
    public int FeatureX { get; }
    public int FeatureZ { get; }

    /// <summary>The room in a hollow island, null in any other.</summary>
    internal SkyRoom? Room { get; }

    /// <summary>The outlet of an island whose pond spills over its rim, null on any other.</summary>
    internal SkySpill? Spill { get; }

    /// <summary>The caves in a large island, whatever feature it carries, null in one without.</summary>
    internal SkyCaves? Caves { get; }

    /// <summary>The places the sky people's platforms hang at under the island, null under any other.</summary>
    internal HangingSite[]? Platforms { get; }

    /// <summary>The lowest and the highest cell of the island, its water included and its flora aside.</summary>
    public int LowY { get; }
    public int HighY { get; }

    /// <summary>The columns the island lies in, inclusive.</summary>
    public int MinX => _x0;
    public int MinZ => _z0;
    public int MaxX => _x0 + _sizeX - 1;
    public int MaxZ => _z0 + _sizeZ - 1;

    /// <summary>The spans of world column (<paramref name="x"/>, <paramref name="z"/>), bottom up: empty in open sky.</summary>
    public ReadOnlySpan<SkySpan> At(int x, int z)
    {
        x -= _x0;
        z -= _z0;
        if ((uint)x >= (uint)_sizeX || (uint)z >= (uint)_sizeZ) return default;
        var i = x * _sizeZ + z;
        return _spans.AsSpan(_first[i], _first[i + 1] - _first[i]);
    }

    /// <summary>The highest span of the column, the one under open sky: false where there is no land.</summary>
    public bool TryTop(int x, int z, out SkySpan span)
    {
        var spans = At(x, z);
        span = spans.IsEmpty ? default : spans[^1];
        return !spans.IsEmpty;
    }

    /// <summary>The same island with the highest spans of some columns changed (<paramref name="tops"/>) and
    /// <paramref name="feature"/> on it, with its <paramref name="spill"/> where it has one.</summary>
    internal SkyIslandBody With(SkyIslandFeature feature, int featureX, int featureZ, Dictionary<(int X, int Z), SkySpan> tops,
        SkySpill? spill = null)
    {
        var spans = (SkySpan[])_spans.Clone();
        foreach (var ((x, z), span) in tops)
            spans[_first[(x - _x0) * _sizeZ + z - _z0 + 1] - 1] = span;
        return new SkyIslandBody(_x0, _z0, _sizeX, _sizeZ, _first, spans, Biome, feature, featureX, featureZ, spill: spill);
    }

    /// <summary>The same island with every span of some columns replaced (<paramref name="columns"/>, bottom up) and
    /// <paramref name="room"/> in it; what the change cut off from the biggest part of it is dropped.</summary>
    internal SkyIslandBody Carved(SkyIslandFeature feature, int featureX, int featureZ, SkyRoom room,
        Dictionary<(int X, int Z), SkySpan[]> columns)
    {
        var (first, spans) = Replaced(columns);
        return new SkyIslandBody(_x0, _z0, _sizeX, _sizeZ, first, spans, Biome, feature, featureX, featureZ, room);
    }

    /// <summary>The same island, its feature kept, with every span of some columns replaced (<paramref name="columns"/>, bottom
    /// up) and <paramref name="caves"/> in it; what the change cut off from the biggest part of it is dropped.</summary>
    internal SkyIslandBody WithCaves(SkyCaves caves, Dictionary<(int X, int Z), SkySpan[]> columns)
    {
        var (first, spans) = Replaced(columns);
        return new SkyIslandBody(_x0, _z0, _sizeX, _sizeZ, first, spans, Biome, Feature, FeatureX, FeatureZ, Room, Spill, caves, Platforms);
    }

    private (int[] First, SkySpan[] Spans) Replaced(Dictionary<(int X, int Z), SkySpan[]> columns)
    {
        var first = new int[_sizeX * _sizeZ + 1];
        var spans = new List<SkySpan>(_spans.Length + columns.Count);
        for (var i = 0; i < _sizeX * _sizeZ; i++)
        {
            first[i] = spans.Count;
            if (columns.TryGetValue((_x0 + i / _sizeZ, _z0 + i % _sizeZ), out var carved)) spans.AddRange(carved);
            else spans.AddRange(_spans.AsSpan(_first[i], _first[i + 1] - _first[i]));
        }

        first[^1] = spans.Count;
        SkySpanParts.KeepLargest(_sizeX, _sizeZ, first, ref spans);
        return (first, spans.ToArray());
    }

    /// <summary>The same island with <paramref name="feature"/>, platforms hanging at <paramref name="sites"/>, and the columns of
    /// <paramref name="shafts"/> cut out of it, each inside level land, so nothing comes loose.</summary>
    internal SkyIslandBody Hung(SkyIslandFeature feature, HangingSite[] sites, HashSet<(int X, int Z)> shafts)
    {
        var first = _first;
        var spans = _spans;
        if (shafts.Count > 0)
        {
            first = new int[_first.Length];
            var kept = new List<SkySpan>(_spans.Length);
            for (var i = 0; i < _first.Length - 1; i++)
            {
                first[i] = kept.Count;
                if (!shafts.Contains((_x0 + i / _sizeZ, _z0 + i % _sizeZ))) kept.AddRange(_spans.AsSpan(_first[i], _first[i + 1] - _first[i]));
            }

            first[^1] = kept.Count;
            spans = kept.ToArray();
        }

        return new SkyIslandBody(_x0, _z0, _sizeX, _sizeZ, first, spans, Biome, feature, sites[0].X, sites[0].Z, platforms: sites);
    }

    // The level spots asked for so far: a structure asks for its own again in every chunk it reaches
    private readonly ConcurrentDictionary<(int Half, int MaxStep, ulong Roll), (int X, int Z)?> _level = new();

    /// <summary>A spot of level ground on the island's own top, under open sky and dry: every column within
    /// <paramref name="half"/> of it stands within <paramref name="maxStep"/> of its height. Of all such spots (on a grid
    /// of <see cref="SkyIslandGround.LevelGrid"/>) <paramref name="roll"/> picks one; false when there is none.</summary>
    internal bool TryLevel(int half, int maxStep, ulong roll, out int x, out int z)
    {
        var spot = _level.GetOrAdd((half, maxStep, roll), static (key, body) => SkyIslandGround.PickLevel(body, key.Half, key.MaxStep, key.Roll), this);
        (x, z) = spot ?? default;
        return spot != null;
    }
}
