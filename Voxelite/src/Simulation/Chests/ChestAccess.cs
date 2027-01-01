using System;
using System.Numerics;
using VoxelEngine.Chunks;
using VoxelEngine.Content.Blocks;
using VoxelEngine.Items;
using VoxelEngine.UI.InventoryPanel;

namespace VoxelEngine.Simulation.Chests;

/// <summary>
/// The rules of reaching and using a chest as a player, GL-free and shared by singleplayer and a server: the chest
/// must be a loaded chest block within reach of the player's eye (a little slack for movement), a locked chest
/// (<see cref="ChestProfile.IsLocked"/>) takes one key from its opener the first time and is refused without one, a chest
/// in a part of its structure that is not open yet (<see cref="ChunkManager.IsChestBarred"/>) is refused to everybody, and a
/// move is a <see cref="ChestMove"/> judged by <see cref="ChestTransfer"/>.
/// </summary>
public static class ChestAccess
{
    /// <summary>Extra blocks of reach a held-open chest allows beyond the interaction reach, so a step back does not slam it shut.</summary>
    public const float ReachSlackBlocks = 1.5f;

    /// <summary>The toast a chest that is barred (<see cref="ChunkManager.IsChestBarred"/>) answers a hand with.</summary>
    public const string BarredMessage = "Sealed until the way here is open";

    /// <summary>Whether a chest cell is within <paramref name="reach"/> blocks (plus the slack) of an eye.</summary>
    public static bool InReach(Vector3 eye, int x, int y, int z, float reach) =>
        Vector3.Distance(eye, new Vector3(x + 0.5f, y + 0.5f, z + 0.5f)) <= reach + ReachSlackBlocks;

    /// <summary>
    /// Opens the chest at a cell for a player at <paramref name="eye"/>: its state, created (and a ruin chest rolled)
    /// on first use. A locked chest's first opening takes one of its key from <paramref name="opener"/>. Null, taking
    /// nothing, when the cell is out of reach, unloaded or not a chest, barred, or still locked and the opener (none for a
    /// chest that is already open) holds no key.
    /// </summary>
    public static ChestState? TryOpen(ChestManager chests, ChunkManager chunks, Vector3 eye, int x, int y, int z,
        float reach, Inventory? opener = null)
    {
        if (!InReach(eye, x, y, z, reach) || chunks.IsChestBarred(x, y, z)) return null;
        if (IsLocked(chests, chunks, x, y, z, out var key) && (opener == null || opener.Remove(key, 1) == 0))
            return null;
        return chests.Open(chunks, x, y, z);
    }

    /// <summary>Whether the chest at a loaded cell is a sealed locked chest (one worldgen made,
    /// <see cref="ChestProfile.IsSealed"/>) never opened yet (no state exists), and its key; a placed one is never
    /// locked. On a client, which holds no chest state, every sealed locked chest reads locked.</summary>
    public static bool IsLocked(ChestManager chests, ChunkManager chunks, int x, int y, int z, out ushort key)
    {
        key = 0;
        if (!chunks.TryGetCell(x, y, z, out var id, out var state) || BlockType.ById[id]?.Chest is not { } profile)
            return false;
        key = profile.LockKey;
        return key != 0 && ChestProfile.IsSealed(state) && chests.Peek(x, y, z) == null;
    }

    /// <summary>The toast a refused opening of a locked chest shows.</summary>
    public static string LockedMessage(ushort key) =>
        $"Locked: needs a {(ItemRegistry.TryGet(key)?.Name ?? "key")}";

    /// <summary>
    /// Applies one move to an inventory and an open chest. Returns how many units moved (0 when refused: nothing held,
    /// no room on either side, a slot outside the chest, or a deposit of something that does not move that way).
    /// <paramref name="creative"/> is the player's mode on the side that judges the move; without it a
    /// <see cref="ChestMoveKind.CreativeDeposit"/> is refused.
    /// </summary>
    public static int Apply(Inventory inventory, ChestState chest, in ChestMove move, bool creative = false) => move.Kind switch
    {
        ChestMoveKind.DepositStack when BlockTables.IsAssignedId(move.Id) =>
            ChestTransfer.Deposit(inventory, chest, (ushort)move.Id, move.Count <= 0 ? int.MaxValue : move.Count),
        ChestMoveKind.CreativeDeposit when creative && BlockTables.IsAssignedId(move.Id) =>
            ChestTransfer.CreativeDeposit(inventory, chest, (ushort)move.Id, move.Count),
        ChestMoveKind.DepositInstance => ChestTransfer.DepositInstance(inventory, chest, move.Id) ? 1 : 0,
        ChestMoveKind.Withdraw => ChestTransfer.Withdraw(inventory, chest, move.Slot, move.Count),
        ChestMoveKind.WithdrawToHotbar => ChestTransfer.WithdrawToHotbar(inventory, chest, move.Slot, move.Id),
        ChestMoveKind.LootAll => ChestTransfer.LootAll(inventory, chest),
        ChestMoveKind.QuickStack => ChestTransfer.QuickStack(inventory, chest),
        _ => 0,
    };
}
