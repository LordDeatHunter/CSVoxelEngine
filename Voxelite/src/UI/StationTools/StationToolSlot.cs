using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.UI.StationTools;

/// <summary>One slot of a crafting station's tool window: an upgrade the station takes, the item that sets it and how it
/// is called ("a saw"), the tool on the station now (null for an empty slot) and whether the player has room for
/// it.</summary>
public readonly record struct StationToolSlot(ushort ItemId, string Label, ItemStack? Tool, bool Fits);
