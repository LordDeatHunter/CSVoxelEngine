using System;
using System.Collections.Generic;
using System.Numerics;
using VoxelEngine.Content.Stations;
using VoxelEngine.Simulation;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Electricity;

/// <summary>
/// What each battery standing in one world holds, in kilojoules, by its cell. The charge moves onto the item when the
/// battery is broken and back off it when it is set down (<see cref="ChargeComponent"/>), so it is never lost or doubled;
/// a battery whose chunk is not loaded keeps its own. A client holds the server's numbers. Main thread only.
/// </summary>
public sealed class BatteryCharges
{
    private readonly Dictionary<(int X, int Y, int Z), float> _charges = [];

    /// <summary>Every charge by its cell.</summary>
    public IReadOnlyDictionary<(int X, int Y, int Z), float> All => _charges;

    /// <summary>What the battery at <paramref name="cell"/> holds.</summary>
    public float At((int X, int Y, int Z) cell) => _charges.GetValueOrDefault(cell);

    /// <summary>Sets what the battery at <paramref name="cell"/> holds.</summary>
    public void Set((int X, int Y, int Z) cell, float kilojoules)
    {
        if (kilojoules > 0f) _charges[cell] = kilojoules;
        else _charges.Remove(cell);
    }

    /// <summary>Forgets every charge (before a client takes the server's).</summary>
    public void Clear() => _charges.Clear();

    /// <summary>A battery was set down with the charge of <paramref name="stack"/> (none of its own for a bare one).</summary>
    public void Place((int X, int Y, int Z) cell, ItemStack? stack) => Set(cell, Of(stack));

    /// <summary>The loot of a broken battery: its item with its charge. False for any other block.</summary>
    internal bool DropRemoved(ushort blockId, Vector3 cell, DropManager drops)
    {
        if (ProfileOf(blockId) is not { } profile) return false;
        var stack = new ItemStack(0, blockId);
        if (_charges.Remove(cell.BlockCell(), out var charge)) stack.Set(Fit(charge, profile));
        drops.SpawnInstance(stack, cell + new Vector3(0.5f));
        return true;
    }

    /// <summary>The profile of the battery <paramref name="id"/>, or null when it is none.</summary>
    public static ElectricProfile? ProfileOf(ushort id) =>
        BlockType.ById[id]?.Electric is { Kind: ElectricKind.Battery } profile ? profile : null;

    /// <summary>What a battery item holds.</summary>
    public static float Of(ItemStack? stack) => stack?.Get<ChargeComponent>().Kilojoules ?? 0f;

    /// <summary>A charge as a battery of <paramref name="profile"/> can hold it.</summary>
    public static ChargeComponent Fit(float kilojoules, ElectricProfile profile) =>
        new(float.IsFinite(kilojoules) ? Math.Clamp(kilojoules, 0f, profile.Capacity) : 0f);
}
