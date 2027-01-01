using System;
using System.Collections.Generic;

namespace VoxelEngine.Content.Arcana;

/// <summary>
/// What every thing carries, immutable once <see cref="ArcanaSourceLoader"/> built it: an array indexed by block or item
/// id (blocks and items share one id space, so a block and its item form answer alike), the mobs by entity name and
/// the moments by id. A lookup is an array read or one dictionary probe and allocates nothing, so the HUD may ask for
/// the looked-at block every frame. Published through <see cref="ArcanaSources"/>.
/// </summary>
public sealed class ArcanaSourceTable
{
    private static readonly AspectAmount[] None = [];

    private readonly AspectAmount[]?[] _byId;
    private readonly SourceOrigin[] _origins;
    private readonly Dictionary<string, AspectAmount[]> _mobs;
    private readonly Dictionary<string, AspectAmount[]> _moments;

    internal ArcanaSourceTable(AspectAmount[]?[] byId, SourceOrigin[] origins, Dictionary<string, AspectAmount[]> mobs,
        Dictionary<string, AspectAmount[]> moments)
    {
        _byId = byId;
        _origins = origins;
        _mobs = mobs;
        _moments = moments;
    }

    /// <summary>An empty table: nothing carries anything.</summary>
    internal static ArcanaSourceTable Empty { get; } = new([], [], new(StringComparer.Ordinal), new(StringComparer.Ordinal));

    /// <summary>What the block or item <paramref name="id"/> carries, by aspect index then tier; empty for none.</summary>
    public IReadOnlyList<AspectAmount> For(ushort id) => id < _byId.Length ? _byId[id] ?? None : None;

    /// <summary>Where the aspects of <paramref name="id"/> came from.</summary>
    public SourceOrigin OriginOf(ushort id) => id < _origins.Length ? _origins[id] : SourceOrigin.None;

    /// <summary>What the entity kind <paramref name="entity"/> (its file name) carries; empty for none.</summary>
    public IReadOnlyList<AspectAmount> ForMob(string entity) => _mobs.GetValueOrDefault(entity) ?? None;

    /// <summary>What the moment <paramref name="moment"/> carries; empty for an unknown one.</summary>
    public IReadOnlyList<AspectAmount> ForMoment(string moment) => _moments.GetValueOrDefault(moment) ?? None;

    /// <summary>
    /// What a scanned thing's key (<see cref="ArcanaThings"/>: <c>block/stone</c>, <c>item/coal</c>, <c>mob/deer</c>,
    /// <c>moment/aurora</c>) carries; empty for a key nothing answers.
    /// </summary>
    public IReadOnlyList<AspectAmount> ForThing(string thing)
    {
        if (thing.StartsWith(ArcanaThings.MobPrefix, StringComparison.Ordinal))
            return ForMob(thing[ArcanaThings.MobPrefix.Length..]);
        if (thing.StartsWith(ArcanaThings.MomentPrefix, StringComparison.Ordinal))
            return ForMoment(thing[ArcanaThings.MomentPrefix.Length..]);
        return Saves.SaveNames.TryResolve(thing, out var id) ? For(id) : None;
    }

    /// <summary>Every entity name with aspects.</summary>
    public IEnumerable<string> Mobs => _mobs.Keys;
}
