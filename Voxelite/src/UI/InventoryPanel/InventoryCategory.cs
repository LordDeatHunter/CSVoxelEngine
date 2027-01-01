namespace VoxelEngine.UI.InventoryPanel;

/// <summary>Both the storage pool an id belongs to (<see cref="Inventory.CategoryOf"/>) and the panel tab that lists it and
/// whose shared cap it counts against (<see cref="Inventory.RoomOf"/>).</summary>
public enum InventoryCategory
{
    Blocks,
    Tools,
    Misc,
    Crafting,

    /// <summary>Wearable gear: instances like tools, but a pool and a cap of their own.</summary>
    Gear,
}
