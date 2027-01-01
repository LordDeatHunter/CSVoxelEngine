namespace VoxelEngine.Simulation.Chests;

/// <summary>What a player asks of an open chest.</summary>
public enum ChestMoveKind : byte
{
    /// <summary>Move units of a stackable from the inventory into the chest (<see cref="ChestMove.Id"/>, <see cref="ChestMove.Count"/>).</summary>
    DepositStack = 0,

    /// <summary>Move one inventory instance from the inventory into the chest (<see cref="ChestMove.Id"/> is its instance id).</summary>
    DepositInstance = 1,

    /// <summary>Move units out of a chest slot into the inventory (<see cref="ChestMove.Slot"/>, <see cref="ChestMove.Count"/>).</summary>
    Withdraw = 2,

    /// <summary>Move everything the inventory has room for out of the chest.</summary>
    LootAll = 3,

    /// <summary>Move every stackable of an id the chest already holds from the inventory into the chest.</summary>
    QuickStack = 4,

    /// <summary>Move a whole chest slot into the inventory (<see cref="ChestMove.Slot"/>) and show it in the hotbar slot
    /// it was dropped on (<see cref="ChestMove.Id"/>).</summary>
    WithdrawToHotbar = 5,

    /// <summary>Put units of any item into the chest (<see cref="ChestMove.Id"/>, <see cref="ChestMove.Count"/>), making what
    /// the player does not own; only for a player who is creative where the move is judged.</summary>
    CreativeDeposit = 6,
}

/// <summary>
/// One move between a player's inventory and the chest they have open. A <see cref="Count"/> of 0 or less means
/// everything (a shift-click), except in a creative deposit, which names its count. Which fields are read depends on the <see cref="Kind"/>.
/// </summary>
public readonly record struct ChestMove(ChestMoveKind Kind, int Slot = 0, int Id = 0, int Count = 1)
{
    public static ChestMove DepositStack(ushort id, int count) => new(ChestMoveKind.DepositStack, Id: id, Count: count);

    public static ChestMove DepositInstance(int instanceId) => new(ChestMoveKind.DepositInstance, Id: instanceId);

    public static ChestMove CreativeDeposit(ushort id, int count) => new(ChestMoveKind.CreativeDeposit, Id: id, Count: count);

    public static ChestMove Withdraw(int slot, int count) => new(ChestMoveKind.Withdraw, Slot: slot, Count: count);

    public static ChestMove WithdrawToHotbar(int slot, int hotbarSlot) =>
        new(ChestMoveKind.WithdrawToHotbar, Slot: slot, Id: hotbarSlot);

    public static ChestMove LootAll() => new(ChestMoveKind.LootAll);

    public static ChestMove QuickStack() => new(ChestMoveKind.QuickStack);
}
