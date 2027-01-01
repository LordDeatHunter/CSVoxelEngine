namespace VoxelEngine.Simulation.Fire;

/// <summary>Why a cell stopped burning.</summary>
public enum FireEnd : byte
{
    /// <summary>It burned through: the block is gone, in sparks and ash.</summary>
    Burnt = 0,

    /// <summary>Water, rain or frost put it out: the block stands, steaming.</summary>
    Doused = 1,

    /// <summary>It went out by itself (a spark's few seconds) or its block was taken from under it.</summary>
    Gone = 2,
}
