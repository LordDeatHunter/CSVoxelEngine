namespace VoxelEngine.Player.Ledge;

/// <summary>What one frame of a ledge hold (<see cref="LedgeClimb.Step"/>) came to.</summary>
public enum LedgeStep : byte
{
    /// <summary>The body still hangs or climbs.</summary>
    Holding,

    /// <summary>The hands let go: the body falls from where it is.</summary>
    Released,

    /// <summary>The climb is done: the body stands on top.</summary>
    Finished,
}
