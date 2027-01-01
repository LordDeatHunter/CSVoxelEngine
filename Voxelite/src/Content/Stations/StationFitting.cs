namespace VoxelEngine.Content.Stations;

/// <summary>
/// A found part a station needs fitted before it works (a multiblock's or a carburizer's <c>fitting</c> object): the
/// item, spent when it is fitted and handed back when the station is broken, and the one line a player is shown while
/// it is missing, which names where to look.
/// </summary>
/// <param name="ItemId">The part's item id.</param>
/// <param name="Hint">What the player is told while the part is missing.</param>
public sealed record StationFitting(ushort ItemId, string Hint);
