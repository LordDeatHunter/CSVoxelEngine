namespace VoxelEngine.Content.Stations;

/// <summary>One thing a dry barrel keeps (an entry of its <c>barrel.stores</c>: black powder).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Cap">The most of it the barrel holds.</param>
/// <param name="FillTile">The tile its surface is drawn with, rising as it fills; null draws the item itself on the
/// floor.</param>
public sealed record BarrelStore(ushort ItemId, int Cap, string? FillTile);
