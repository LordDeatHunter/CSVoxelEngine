namespace VoxelEngine.Entities.Taming;

/// <summary>What a mount is doing for its stamina's sake this frame (<see cref="MountStamina.Tick"/>).</summary>
public enum MountEffort : byte
{
    /// <summary>Walking or standing on the ground, or resting unridden: the fast refill.</summary>
    Resting,

    /// <summary>In the air, afloat or flying level: the slow refill.</summary>
    Moving,

    /// <summary>A walker's sprint: a steady drain.</summary>
    Sprinting,

    /// <summary>A flyer's climb: a steady drain.</summary>
    Climbing,
}
