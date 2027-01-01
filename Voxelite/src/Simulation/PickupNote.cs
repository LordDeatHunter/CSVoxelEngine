using System.Numerics;

namespace VoxelEngine.Simulation;

/// <summary>
/// What a player's own pickup shows on their HUD (<see cref="DropPickup.ShowOwn"/>): the item, how many came in, how many
/// they hold now, whether it is their first ever, and where the drop was (null for a grant, which flies in from nowhere).
/// A server sends each player their own (<see cref="Networking.PickupNoteCodec"/>).
/// </summary>
public readonly record struct PickupNote(ushort ItemId, int Count, int Total, bool First, Vector3? Position);
