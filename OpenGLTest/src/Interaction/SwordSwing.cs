namespace VoxelEngine.Interaction;

/// <summary>
/// The three swings of a sword's chain (<see cref="Content.Blocks.AttackPattern.Sword"/>), in the
/// order the combo runs them (<see cref="SwordCombo"/>): a diagonal cut down from high on the
/// right to low on the left, a rising back cut from low on the left up to the right, and an
/// overhead chop straight down. Each has its own reach, power, pace and animation
/// (<see cref="SwordSwings"/>, <see cref="Player.PlayerModel.SwordDuration"/>).
/// </summary>
public enum SwordSwing : byte
{
    /// <summary>The opener: a wide diagonal cut, high right to low left, over the forward hemisphere.</summary>
    Cut = 0,

    /// <summary>The second swing: a quicker rising cut back from low left to high right, at reduced power.</summary>
    BackCut = 1,

    /// <summary>The finisher: a slow overhead chop straight down onto the one target under the aim, at the
    /// highest power and a heavier shove.</summary>
    Chop = 2,

    /// <summary>An axe's mining swing: a quick overhead chop that is not part of the sword's chain
    /// (<see cref="SwordSwings.Next"/> never reaches it). Its length follows the axe's hit pace
    /// (<see cref="Player.PlayerModel.StartAxeChop"/>), so each hit lands as the blade comes down.</summary>
    AxeChop = 3,

    /// <summary>An axe splitting a log stood on a stump: the finisher's slow overhead blow straight down, at the pace of
    /// <see cref="Config.StumpConfig.SplitSwingSeconds"/>. Not part of the sword's chain either.</summary>
    AxeSplit = 4,

    /// <summary>A smithing hammer's blow on an anvil: the hammer raised overhead, held a beat and brought straight down
    /// onto the work, lasting <see cref="Config.BloomeryConfig.HammerSwingSeconds"/>; the hit lands as it comes down
    /// (<see cref="LeftClickAction"/>). Not part of the sword's chain either.</summary>
    HammerStrike = 5,

    /// <summary>A sword's charged heavy blow (<see cref="Items.HeavyProfile"/>): the blade held up overhead while it
    /// charges, then brought straight down onto what is under the aim at the item's damage factor, with a big shove.
    /// Outside the chain: the chain starts over at the cut after it.</summary>
    Heavy = 6,

    /// <summary>A scythe's one swing (<see cref="Content.Blocks.AttackPattern.Scythe"/>, <see cref="ReapSwing"/>): a
    /// wide, low sweep from far out on the right across to the left, then a slow pull back to the carry, lasting
    /// <see cref="Config.ScytheConfig.ReapSeconds"/>. Not part of the sword's chain.</summary>
    ScytheReap = 7,
}
