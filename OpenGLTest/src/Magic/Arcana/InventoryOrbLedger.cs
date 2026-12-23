using System;
using System.Collections.Generic;
using VoxelEngine.Content;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// An <see cref="IOrbLedger"/> over a player's <see cref="Inventory"/>: orbs are stackable items found by name
/// (<see cref="OrbItem.ItemName"/>). An orb whose item does not exist (none ship yet) counts as none held and never fits,
/// so a bind that needs it is refused rather than half done.
/// </summary>
public sealed class InventoryOrbLedger(Inventory inventory, Func<OrbItem, ushort?>? idOf = null) : IOrbLedger
{
    private readonly Func<OrbItem, ushort?> _idOf = idOf ?? DefaultId;

    /// <summary>This run's item id for <paramref name="orb"/>, or null when no such item is loaded.</summary>
    public static ushort? DefaultId(OrbItem orb) =>
        ContentRegistry.TryResolveItem(orb.ItemName, out var id) ? id : null;

    /// <inheritdoc/>
    public int CountOf(OrbItem orb) => _idOf(orb) is { } id ? inventory.CountFor(id) : 0;

    /// <inheritdoc/>
    public bool Fits(IReadOnlyDictionary<OrbItem, int> delta)
    {
        var net = new Dictionary<InventoryCategory, int>();
        foreach (var (orb, change) in delta)
        {
            if (change == 0) continue;
            if (_idOf(orb) is not { } id || Inventory.CategoryOf(id) is not { } category
                || category is InventoryCategory.Tools or InventoryCategory.Gear) return false;
            if (change < 0 && inventory.CountFor(id) < -change) return false;
            net[category] = net.GetValueOrDefault(category) + change;
        }
        foreach (var (category, change) in net)
            if (change > 0 && inventory.UsedOf(category) + change > Inventory.CapacityOf(category)) return false;
        return true;
    }

    /// <inheritdoc/>
    public void Apply(IReadOnlyDictionary<OrbItem, int> delta)
    {
        // Takes first, so the gives land in the room they free
        foreach (var (orb, change) in delta)
            if (change < 0) inventory.Remove(_idOf(orb)!.Value, -change);
        foreach (var (orb, change) in delta)
            if (change > 0) inventory.Add(_idOf(orb)!.Value, change, autoEquip: false);
    }
}
