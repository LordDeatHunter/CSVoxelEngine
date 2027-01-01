namespace VoxelEngine.Networking;

/// <summary>
/// The swing a player just made, as the server rebroadcasts it in each player list entry
/// (with a counter that moves on every new one), so other clients can play the same animation on
/// that player's model. Purely cosmetic: the intent itself is judged on its own rules.
/// </summary>
public enum NetPlayerAction : byte
{
    None = 0,
    Punch = 1,
    Slice = 2,
    SliceReturn = 3,
    Throw = 4,
    SwordCut = 5,
    SwordBackCut = 6,
    SwordChop = 7,
    /// <summary>A staff cast's gesture: the staff raised and thrust forward (PlayerModel.Cast).</summary>
    Cast = 8,
    /// <summary>A throw released from the left hand: the same swing on the other arm (added without a bump, like
    /// <see cref="Cast"/>: an older client plays nothing for an action it does not know).</summary>
    ThrowOffhand = 9,
    /// <summary>A right-click placement or use the left hand took: the jab on the other arm.</summary>
    PunchOffhand = 10,
    /// <summary>A sword's charged heavy blow coming down (protocol 88).</summary>
    SwordHeavy = 11,
    /// <summary>A dodge: a slide to the left (protocol 92, like the two after it).</summary>
    DodgeLeft = 12,
    /// <summary>A slide to the right.</summary>
    DodgeRight = 13,
    /// <summary>A slide back.</summary>
    DodgeBack = 14,
    /// <summary>A slide back and to the left (protocol 93, like the one after it).</summary>
    DodgeBackLeft = 15,
    /// <summary>A slide back and to the right.</summary>
    DodgeBackRight = 16,
    /// <summary>A timed use's wind-up began in the right hand (protocol 98, like the one after it): the use pose held for
    /// the held item's <c>use.seconds</c>.</summary>
    UseCharge = 17,
    /// <summary>The same wind-up in the left hand.</summary>
    UseChargeOffhand = 18,
    /// <summary>A blade raised for a heavy blow (protocol 104, like the one after it): held overhead until
    /// <see cref="SwordHeavy"/> brings it down or another action (or <see cref="HeavyChargeLowered"/>) ends it.</summary>
    HeavyCharge = 19,
    /// <summary>A raised heavy blow lowered without striking.</summary>
    HeavyChargeLowered = 20,
    /// <summary>A drawn bow let go with a shot (protocol 107, like the one after it): the string arm snaps back.</summary>
    BowRelease = 21,
    /// <summary>A drawn bow lowered without a shot: the arms drop. Any other timed use let go before it ran its
    /// length comes as this too (a bandage half wound, a meal put down): the wind-up ends and nothing took effect.</summary>
    BowLowered = 22,
    /// <summary>A scythe's one sweep (<see cref="Interaction.SwordSwing.ScytheReap"/>).</summary>
    ScytheReap = 23,
    /// <summary>A break began (protocol 113, like the one after it): the watchers swing the held tool at its hit pace, an
    /// axe's chop or else a punch, until <see cref="MineEnd"/> or any other action.</summary>
    MineStart = 24,
    /// <summary>A break completed or was given up: the mining swings stop.</summary>
    MineEnd = 25,
    /// <summary>The cloud boots' air jump (protocol 118): the watchers hear the poof and see the cloud ring burst
    /// under the jumper's feet. Not a swing: it leaves whatever pose the player holds alone.</summary>
    AirJump = 26,
    /// <summary>The held book raised to study something (protocol 153, like the three after it): the scanning pose,
    /// held until <see cref="BookLower"/>, a page gesture or any other action.</summary>
    BookScan = 27,
    /// <summary>The book lowered again: the scan was let go, or ended on something already studied.</summary>
    BookLower = 28,
    /// <summary>A scan wrote something new: the book lowers and a page turns.</summary>
    BookPage = 29,
    /// <summary>A scan taught an aspect: the page turns with the learned flourish.</summary>
    BookLearned = 30,
    /// <summary>A spell cast on the caster itself (protocol 169): the staff raised and folded toward the body
    /// (<see cref="Player.Posing.CastMotion"/>).</summary>
    SelfCast = 31,
    /// <summary>A whip wound up (protocol 252, like the one after it): held behind until <see cref="WhipLash"/> or any other
    /// action (<see cref="HeavyChargeLowered"/> when it was let go too early).</summary>
    WhipRaise = 32,
    /// <summary>The whip's lash let go: it rolls out and cracks where the player aims.</summary>
    WhipLash = 33,
}
