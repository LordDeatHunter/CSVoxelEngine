namespace VoxelEngine.Entities.CaveMobs;

/// <summary>What has become of one breakable piece of the Magma Elemental's arena (<see cref="MagmaBreaks"/>).</summary>
public enum MagmaBreakStage : byte
{
    /// <summary>As the arena was built.</summary>
    Whole,

    /// <summary>Cracked by a heavy blow: it still carries, and it will fall.</summary>
    Cracked,

    /// <summary>Its cracks glow: it falls any moment now.</summary>
    Glowing,

    /// <summary>Fallen into the lava.</summary>
    Gone,
}
