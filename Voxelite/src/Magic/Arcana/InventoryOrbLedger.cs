using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// An <see cref="IOrbLedger"/> over a player's <see cref="Inventory"/>: orbs are stackable items found by name
/// (<see cref="OrbItem.ItemName"/>). An orb whose item does not exist (a greater fused orb has none) counts as none held
/// and never fits, so a bind that needs it is refused rather than half done.
/// </summary>
public sealed class InventoryOrbLedger(Inventory inventory) : IOrbLedger
{
    /// <summary>This run's item id for <paramref name="orb"/>, or null when no such item is loaded.</summary>
    public static ushort? IdOf(OrbItem orb) =>
        ContentRegistry.TryResolveItem(orb.ItemName, out var id) ? id : null;

    /// <inheritdoc/>
    public int CountOf(OrbItem orb) => IdOf(orb) is { } id ? inventory.CountFor(id) : 0;

    /// <inheritdoc/>
    public bool Fits(IReadOnlyDictionary<OrbItem, int> delta)
    {
        var net = new Dictionary<InventoryCategory, int>();
        foreach (var (orb, change) in delta)
        {
            if (change == 0) continue;
            if (IdOf(orb) is not { } id || Inventory.IsInstanceKind(id) || Inventory.RoomOf(id) is not { } room)
                return false;
            if (change < 0 && inventory.CountFor(id) < -change) return false;
            net[room] = net.GetValueOrDefault(room) + change;
        }
        foreach (var (room, change) in net)
            if (change > 0 && inventory.UsedOf(room) + change > Inventory.CapacityOf(room)) return false;
        return true;
    }

    /// <inheritdoc/>
    public void Apply(IReadOnlyDictionary<OrbItem, int> delta)
    {
        // Takes first, so the gives land in the room they free
        foreach (var (orb, change) in delta)
            if (change < 0) inventory.Remove(IdOf(orb)!.Value, -change);
        foreach (var (orb, change) in delta)
            if (change > 0) inventory.Add(IdOf(orb)!.Value, change, autoEquip: false);
    }
}
