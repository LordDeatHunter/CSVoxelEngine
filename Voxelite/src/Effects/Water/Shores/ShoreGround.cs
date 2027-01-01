namespace VoxelEngine.Effects.Water.Shores;

/// <summary>What stands beside a surface, in the surface's own row.</summary>
public enum ShoreGround
{
    /// <summary>A hole or a block that is no full cube: a wave only laps at it.</summary>
    Blocked,

    /// <summary>A wall one block taller than level land, with room over it: a strong wave gets over its top.</summary>
    LowWall,

    /// <summary>A taller wall: a wave washes up it.</summary>
    Wall,

    /// <summary>A full block with room over it, whose top a wave can wash over.</summary>
    Level,

    /// <summary>Fluid that moves or has no waves, or a cell not loaded: no wave runs there.</summary>
    None,
}
