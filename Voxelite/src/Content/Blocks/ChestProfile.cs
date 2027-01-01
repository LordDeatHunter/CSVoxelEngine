using System;
using System.Collections.Generic;
using System.Linq;

namespace VoxelEngine.Content.Blocks;

/// <summary>
/// What makes a block a chest, from its <c>chest</c> JSON object: how many slots it holds and, for a ruin chest, the
/// loot table it rolls the first time it is opened or broken (see <c>ChestManager</c>). A crafted chest names no table
/// and starts empty. A tiered chest (the tower chest) names one table per tier instead, and rolls the one its cell's
/// state tier picks (<see cref="TableFor"/>): worldgen stamps the tier into state bits 2-6, bits 0-1 being the chest's
/// facing. Only a chest worldgen made rolls anything: generation seals it (<see cref="SealedBit"/>, state bit 7), and a
/// chest a player places never carries the bit, so it starts empty whatever its block (a ruin chest from the creative
/// catalog or one mined out of a ruin). A chest is drawn with the shared chest model (<c>ChestModel</c>) in
/// the <see cref="Skin"/> it wears, or with a <see cref="Model"/> of its own.
/// </summary>
/// <param name="Slots">How many stacks it holds.</param>
/// <param name="LootTable">The loot table file name a never-opened chest rolls, or null.</param>
/// <param name="TierTables">The loot table per tier of a tiered chest (the last entry used for any higher tier), or
/// null.</param>
/// <param name="Skin">The name of the skin under <c>assets/textures/chests</c> the chest model wears; a loaded chest
/// block always names one that exists.</param>
/// <param name="LockKey">The item id that unlocks a locked chest (its <c>chest.lock</c>), or 0 for a chest anyone
/// opens. A locked chest is unlocked exactly when its state exists: the first opening, which creates the state, takes
/// one key from the opener (<c>ChestAccess.TryOpen</c>).</param>
/// <param name="Model">The Blockbench model of its own under <c>assets/models/block</c> it is drawn with, or null for the
/// shared chest model.</param>
public sealed record ChestProfile(int Slots, string? LootTable, IReadOnlyList<string>? TierTables = null,
    string Skin = "", ushort LockKey = 0, string? Model = null)
{
    /// <summary>Whether its first opening needs a key.</summary>
    public bool IsLocked => LockKey != 0;

    /// <summary>The first state bit of a chest's tier: bits 0-1 are a facing chest's facing.</summary>
    public const int TierShift = 2;

    /// <summary>How many tiers the five state bits between the facing and <see cref="SealedBit"/> hold.</summary>
    public const int MaxTiers = 32;

    /// <summary>The state bit generation sets on every chest it makes with a loot table: a sealed chest rolls its table
    /// (and, locked, needs its key) the first time it is used; an unsealed one is an empty chest.</summary>
    public const byte SealedBit = 0x80;

    /// <summary>Whether a chest cell's state byte carries <see cref="SealedBit"/>.</summary>
    public static bool IsSealed(byte state) => (state & SealedBit) != 0;

    /// <summary>Whether it names any loot table, so generation seals it.</summary>
    public bool HasLoot => LootTable != null || TierTables is { Count: > 0 };

    /// <summary>The state bits that carry <paramref name="tier"/> (clamped to 0..<see cref="MaxTiers"/> - 1), to OR
    /// onto a facing.</summary>
    public static byte TierState(int tier) => (byte)(Math.Clamp(tier, 0, MaxTiers - 1) << TierShift);

    /// <summary>The tier a chest cell's state byte carries.</summary>
    public static int TierOf(byte state) => (state >> TierShift) & (MaxTiers - 1);

    /// <summary>The loot table a never-opened chest with this cell state rolls: none for an unsealed chest, else a
    /// tiered chest's table for the state's tier (clamped to its last entry), else the plain <see cref="LootTable"/>.</summary>
    public string? TableFor(byte state)
    {
        if (!IsSealed(state)) return null;
        return TierTables is { Count: > 0 } tiers ? tiers[Math.Min(TierOf(state), tiers.Count - 1)] : LootTable;
    }

    /// <summary>Every loot table this chest can roll, for content checks.</summary>
    public IEnumerable<string> Tables
    {
        get
        {
            if (LootTable != null) yield return LootTable;
            if (TierTables == null) yield break;
            foreach (var table in TierTables.Distinct()) yield return table;
        }
    }
}
