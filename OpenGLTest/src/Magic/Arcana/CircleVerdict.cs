namespace VoxelEngine.Magic.Arcana;

/// <summary>
/// Why a circle cannot be compiled, bound or cast as it is: one enum for the compile step
/// (<see cref="CircleCompiler"/>), a staff's limits (<see cref="StaffArcanaLimits.Check"/>), the player's knowledge
/// and the orbs a bind spends (<see cref="CircleBinding.TryBind"/>). A screen shows <see cref="SpellText.Verdict"/>.
/// </summary>
public enum CircleVerdict : byte
{
    /// <summary>Nothing stands in the way.</summary>
    Ok,

    /// <summary>No heart orb: a circle needs one to have a form.</summary>
    NoHeart,

    /// <summary>The staff has no slot with that index.</summary>
    NoSuchSlot,

    /// <summary>More ring orbs than the staff has ring places.</summary>
    RingTooLarge,

    /// <summary>An orb of a group the staff does not allow (for a fusion: either parent's group).</summary>
    GroupNotAllowed,

    /// <summary>A greater orb on a staff that allows only normal ones.</summary>
    TierNotAllowed,

    /// <summary>An orb whose aspect, at its tier, the player has not learned.</summary>
    NotLearned,

    /// <summary>The player lacks a filled orb the circle needs.</summary>
    MissingOrbs,

    /// <summary>The empty orbs the bind gives back would not fit the inventory.</summary>
    NoRoom,

    /// <summary>The staff cannot hold circles at all (it declares no <c>arcana</c> limits).</summary>
    NotAnArcanaStaff,
}
