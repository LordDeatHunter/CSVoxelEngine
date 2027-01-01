namespace VoxelEngine.Content.Stations;

/// <summary>One thing a dry barrel keeps (an entry of its <c>barrel.stores</c>: black powder).</summary>
/// <param name="ItemId">The item.</param>
/// <param name="Cap">The most of it the barrel holds.</param>
/// <param name="FillTile">The tile its surface is drawn with, rising as it fills, or for a fuse its cord; null draws the item
/// itself on the floor.</param>
/// <param name="Charge">What a full store of it goes off as when fire or a blast reaches the barrel, or null for what does
/// not explode (<see cref="Simulation.Barrels.BarrelRules.ChargeOf"/>).</param>
/// <param name="FuseSeconds">How long each of them burns before the charge beside it goes off; 0 for what is no fuse.</param>
public sealed record BarrelStore(ushort ItemId, int Cap, string? FillTile, ExplosiveProfile? Charge = null, float FuseSeconds = 0f);
