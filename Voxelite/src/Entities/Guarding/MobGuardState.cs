namespace VoxelEngine.Entities.Guarding;

/// <summary>Where a mob's guard is (<see cref="MobGuard"/>).</summary>
public enum MobGuardState : byte
{
    /// <summary>Down and ready to rise when threatened.</summary>
    Down,

    /// <summary>Decided to guard: the reaction delay before it is up, cancelled by a swing or the threat leaving.</summary>
    Reacting,

    /// <summary>Up: frontal melee blows are blocked.</summary>
    Up,

    /// <summary>Lowered (after a hold or a block): it cannot rise until the cooldown has run out.</summary>
    Cooldown,

    /// <summary>A heavy blow broke it: the mob staggers, open to every hit.</summary>
    Staggered,
}
