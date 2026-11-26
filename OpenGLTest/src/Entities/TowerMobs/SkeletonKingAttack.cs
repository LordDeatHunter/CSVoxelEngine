namespace VoxelEngine.Entities.TowerMobs;

/// <summary>What the Skeleton King's brain (<see cref="SkeletonKingBrain.Choose"/>) picks for one decision.</summary>
public enum SkeletonKingAttack
{
    /// <summary>No attack: the king walks at its target.</summary>
    None,

    /// <summary>The bludgeon: a telegraphed club smash over a cone in front of the king (a shield can block it), with a
    /// weak shockwave ring past it that a jump clears.</summary>
    Slam,

    /// <summary>The bone volley: an aimed core of bones led at the moving target, plus a narrow fan.</summary>
    Volley,

    /// <summary>The summon: a wave of skeletons rising around the king.</summary>
    Summon,

    /// <summary>The block rise (the bone eruption): one line per phase of ground bursting up toward the target.</summary>
    Eruption,

    /// <summary>The bone rain (phase 3): marked spots on the roof that bones fall on.</summary>
    Rain,

    /// <summary>The grave charge (phase 2 on): a telegraphed straight rush that a sidestep dodges.</summary>
    Charge,

    /// <summary>The bone cage (phase 2 on): a ring of marked spots with one gap, bursting after a beat.</summary>
    Cage,

    /// <summary>The whirlwind (phase 3): a low 360-degree club sweep that a jump clears.</summary>
    Whirl,

    /// <summary>The roar that opens the second form (phase 3): a push away from the king, no damage.</summary>
    Roar,
}
