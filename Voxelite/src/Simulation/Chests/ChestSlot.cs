using System;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// One slot of a chest: a stackable (a block or misc id and how many) or one tool-like instance
/// (<paramref name="Instance"/>, which keeps every component it carries, <paramref name="Count"/> 1). A restored misc
/// item can be an instance; empty is id 0.
/// </summary>
public readonly record struct ChestSlot(ushort Id, int Count, ItemStack? Instance)
{
    /// <summary>The empty slot.</summary>
    public static readonly ChestSlot Empty = default;

    /// <summary>Whether nothing is in the slot.</summary>
    public bool IsEmpty => Id == 0 || Count <= 0;

    /// <summary>The display name of what is in the slot (a rolled piece of gear by the name it earned).</summary>
    public string Name => Instance?.ResolvedName ?? Inventory.DisplayName(Id);

    /// <summary>Whether the slot holds something whose name contains <paramref name="term"/>, whatever the case.</summary>
    public bool IsNamed(string term) => !IsEmpty && Name.Contains(term, StringComparison.OrdinalIgnoreCase);
}
