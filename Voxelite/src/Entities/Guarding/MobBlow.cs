namespace VoxelEngine.Entities.Guarding;

/// <summary>What kind of blow a player (or anything else) dealt a mob: a guard turns <see cref="Melee"/>, breaks on
/// <see cref="Heavy"/> and never stops <see cref="Ranged"/> (a thrown item, a spell, shrapnel, a falling tree).</summary>
public enum MobBlow : byte
{
    /// <summary>Anything not swung in hand: never blocked.</summary>
    Ranged,

    /// <summary>A punch, a slice or a sword swing, a heavy blow let go before its full charge included.</summary>
    Melee,

    /// <summary>A fully charged heavy blow: it breaks a guard.</summary>
    Heavy,
}
