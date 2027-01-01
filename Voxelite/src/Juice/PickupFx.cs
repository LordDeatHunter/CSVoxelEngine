using System.Numerics;
using VoxelEngine.Items;

namespace VoxelEngine.Juice;

/// <summary>
/// One drop a player collected, as the server tells the players near it (<see cref="Networking.PickupFxCodec"/>):
/// the item, the rarity it showed (its stack's roll, else the item's) and where the drop was last, which is all a
/// client needs to play the pickup's sparkle (<see cref="PickupSparkle"/>) and sound. Purely cosmetic.
/// </summary>
public readonly record struct PickupFx(ushort ItemId, Rarity Rarity, Vector3 Position);
