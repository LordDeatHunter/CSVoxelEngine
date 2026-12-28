namespace VoxelEngine.Mires;

/// <summary>What a body in a mire does this frame, which decides how it sinks (<see cref="MireRules"/>).</summary>
public enum MireEffort : byte
{
    /// <summary>Standing still or crouching.</summary>
    Still,

    /// <summary>Walking.</summary>
    Walk,

    /// <summary>Walking slowly against solid ground: it works its way up.</summary>
    Climb,

    /// <summary>Jumping or sprinting: it goes under.</summary>
    Struggle,
}
