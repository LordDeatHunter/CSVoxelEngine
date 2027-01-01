namespace VoxelEngine.Mires;

/// <summary>What a body did in a mire this frame that is worth a sound (<see cref="MireTracker"/>).</summary>
public enum MireStir : byte
{
    None,

    /// <summary>It just went in.</summary>
    Entered,

    /// <summary>It worked its way on through it.</summary>
    Worked,
}
